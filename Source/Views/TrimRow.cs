using System;
using Avalonia;
using Avalonia.Controls;

namespace AudionSystemManager.Views;

/// <summary>
/// A row of a card that never runs out of it: the caption, the light and the buttons take what they need, and one text - a version with a
/// path - takes what is left and no more, ending in an ellipsis when it is longer (the whole text is in its tip). The buttons stand right
/// after the text, not at the far edge. A horizontal stack gives its children an endless width - a long path then ran out of the card - and
/// a grid with a star column put the buttons at the far edge.
/// </summary>
public sealed class TrimRow : Panel
{
    public double Spacing { get; set; } = 10;

    /// <summary>The child that gets the width that is left.</summary>
    public Control? Flex { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        double used = 0, height = 0;
        var visible = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            visible++;
            if (child == Flex) continue;
            child.Measure(new Size(double.PositiveInfinity, available.Height));
            used += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        used += Math.Max(0, visible - 1) * Spacing;
        if (Flex is { IsVisible: true } flex)
        {
            var room = double.IsInfinity(available.Width) ? double.PositiveInfinity : Math.Max(0, available.Width - used);
            flex.Measure(new Size(room, available.Height));
            used += flex.DesiredSize.Width;
            height = Math.Max(height, flex.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(available.Width) ? used : Math.Min(used, available.Width), height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            var size = child.DesiredSize;
            // every child stands in the middle of the row's height, as in the rows of the cards made by Ui.HStack
            child.Arrange(new Rect(x, Math.Max(0, (final.Height - size.Height) / 2), size.Width, size.Height));
            x += size.Width + Spacing;
        }
        return final;
    }
}
