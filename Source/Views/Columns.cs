using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

namespace AudionSystemManager.Views;

/// <summary>
/// The cards of a page in two columns with a line between them: on the left what there is (the state, what stands on the machine), on the
/// right what to do with it (the install, the options, the folder, the settings). A card goes right by <see cref="SetRight"/>; one that
/// says nothing goes left. Each column stacks its cards in the order they were added. Narrower than <see cref="Breakpoint"/> the page is one
/// column again: the left cards, then the right ones - nothing is squeezed into half a width it cannot hold.
/// </summary>
public sealed class Columns : Panel
{
    public static readonly AttachedProperty<bool> RightProperty = AvaloniaProperty.RegisterAttached<Columns, Control, bool>("Right");

    public static void SetRight(Control control, bool value) => control.SetValue(RightProperty, value);
    public static bool GetRight(Control control) => control.GetValue(RightProperty);

    /// <summary>The space between two cards of a column, and the width of the gutter with the line in its middle.</summary>
    public double Spacing { get; set; } = 12;
    public double Gutter { get; set; } = 29;

    /// <summary>Below this width the page is one column.</summary>
    public double Breakpoint { get; set; } = 1100;

    // the line between the columns: a child of its own (a Panel draws nothing itself), in the colour of the rims of the theme
    readonly Border _line = new() { Width = 1, IsHitTestVisible = false };

    public Columns()
    {
        Ui.Paint(_line, Border.BackgroundProperty, "BorderSoft");
        Children.Add(_line);
    }

    bool Wide(double width) => !double.IsInfinity(width) && width >= Breakpoint;

    IEnumerable<Control> Shown => Children.Where(c => c != _line && c.IsVisible);

    /// <summary>One column: the left cards first, then the right ones.</summary>
    IEnumerable<Control> Stacked => Shown.Where(c => !GetRight(c)).Concat(Shown.Where(GetRight));

    protected override Size MeasureOverride(Size available)
    {
        _line.Measure(new Size(1, 0));
        if (!Wide(available.Width))
        {
            double height = 0, width = 0;
            foreach (var c in Stacked)
            {
                c.Measure(new Size(available.Width, double.PositiveInfinity));
                height += c.DesiredSize.Height + Spacing;
                width = Math.Max(width, c.DesiredSize.Width);
            }
            return new Size(double.IsInfinity(available.Width) ? width : available.Width, Math.Max(0, height - Spacing));
        }
        var column = (available.Width - Gutter) / 2;
        double left = 0, right = 0;
        foreach (var c in Shown)
        {
            c.Measure(new Size(column, double.PositiveInfinity));
            if (GetRight(c)) right += c.DesiredSize.Height + Spacing; else left += c.DesiredSize.Height + Spacing;
        }
        return new Size(available.Width, Math.Max(0, Math.Max(left, right) - Spacing));
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (!Wide(final.Width))
        {
            double y = 0;
            foreach (var c in Stacked)
            {
                c.Arrange(new Rect(0, y, final.Width, c.DesiredSize.Height));
                y += c.DesiredSize.Height + Spacing;
            }
            _line.Arrange(default);
            return final;
        }
        var column = (final.Width - Gutter) / 2;
        double left = 0, right = 0;
        foreach (var c in Shown)
        {
            if (GetRight(c))
            {
                c.Arrange(new Rect(column + Gutter, right, column, c.DesiredSize.Height));
                right += c.DesiredSize.Height + Spacing;
            }
            else
            {
                c.Arrange(new Rect(0, left, column, c.DesiredSize.Height));
                left += c.DesiredSize.Height + Spacing;
            }
        }
        // the line runs as long as the longer column, and only when there are cards on both sides of it
        var height = left > 0 && right > 0 ? Math.Max(left, right) - Spacing : 0;
        _line.Arrange(new Rect(Math.Round(column + Gutter / 2), 0, 1, height));
        return final;
    }
}
