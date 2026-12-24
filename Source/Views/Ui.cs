using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using AudionSystemManager.Core;

namespace AudionSystemManager.Views;

/// <summary>
/// Small builders, so a view reads as its layout: buttons, chips, cards, dots, icons. Texts are written in Russian (the
/// source language) and translated where they are shown - the walker in Lang catches them after a build.
/// </summary>
public static class Ui
{
    /// <summary>
    /// The icon a caption calls for, so the same word carries the same picture in every section. A caption not listed has
    /// no icon; "brand:slug" is a mark from Simple Icons, anything else a Lucide icon (Source\Icons.cs).
    /// </summary>
    static readonly Dictionary<string, string> AutoIcons = new()
    {
        ["СКАЧАТЬ"] = "download", ["СКАЧАТЬ MSI"] = "download", ["СКАЧАТЬ ZIP"] = "download", ["СКАЧАТЬ УСТАНОВЩИК"] = "download",
        ["УСТАНОВИТЬ"] = "package-check", ["ПЕРЕУСТАНОВИТЬ"] = "package-check", ["ОБНОВИТЬ"] = "refresh-cw", ["РАЗВЕРНУТЬ"] = "package-check",
        ["РАЗВЕРНУТЬ ЗАНОВО"] = "package-check", ["ЗАПУСТИТЬ"] = "play", ["ПРОВЕРИТЬ"] = "search", ["ОБНОВИТЬ PIP"] = "refresh-cw",
        ["ОБНОВИТЬ PIP У ВСЕХ"] = "refresh-cw", ["ПЕРЕНЕСТИ НАСТРОЙКИ"] = "sliders-horizontal", ["ТОЛЬКО НАСТРОЙКИ"] = "sliders-horizontal",
        ["ТОЛЬКО РАСШИРЕНИЯ"] = "puzzle", ["НАСТРОЙКИ И РАСШИРЕНИЯ"] = "puzzle",
        ["ВЫБРАТЬ…"] = "folder-open", ["ОТКРЫТЬ"] = "folder-open", ["ПАПКА"] = "folder-open", ["ПАПКА ЖУРНАЛОВ"] = "folder-open", ["ПАПКА ЗАГРУЗОК"] = "folder-open",
        ["ПО УМОЛЧАНИЮ"] = "rotate-ccw", ["В КОРЗИНУ"] = "trash", ["ОЧИСТИТЬ"] = "trash", ["ВСЁ В КОРЗИНУ"] = "trash",
        ["В БЛОКНОТЕ"] = "file-text", ["ОТКРЫТЬ ФАЙЛ"] = "file-text", ["КОПИРОВАТЬ"] = "copy",
        ["ВЗЯТЬ С МАШИНЫ"] = "import", ["ВОЙТИ"] = "log-in", ["ВЫЙТИ"] = "log-out", ["УСТАНОВИТЬ ШРИФТ"] = "type", ["ОБНОВИТЬ РАСШИРЕНИЯ"] = "refresh-cw",
        ["ПЕРЕНЕСТИ ПРОФИЛЬ"] = "sliders-horizontal", ["ОТКРЫТЬ ПРОФИЛЬ"] = "file-text", ["ОБНОВИТЬ ВСЕ"] = "refresh-cw",
        ["F1 DOCS"] = "book-open", ["ДОКУМЕНТАЦИЯ"] = "book-open", ["РЕЛИЗЫ"] = "brand:github", ["РЕПОЗИТОРИЙ"] = "brand:github",
    };

    static string? Auto(string text) => AutoIcons.TryGetValue(text, out var icon) ? icon : null;

    public static Button Btn(string text, Action click, string? classes = null, string? tip = null, string? icon = null)
    {
        var b = new Button { Content = BuildContent(text, icon ?? Auto(text)) };
        if (text == "СКАЧАТЬ" || text.StartsWith("СКАЧАТЬ ", StringComparison.Ordinal)) b.Classes.Add("download");
        AutomationProperties(b, LabelOf(text));
        if (classes != null) foreach (var c in classes.Split(' ')) b.Classes.Add(c);
        if (tip != null) ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A button with its name and a short second line under it.</summary>
    public static Button Btn2(string text, string hint, Action click, string? classes = null, string? tip = null, string? icon = null)
    {
        var b = Btn(text, click, classes, tip, icon);
        var name = BuildContent(text, icon ?? Auto(text));
        Control nameControl = name as Control ?? new TextBlock { Text = (string)name };
        nameControl.HorizontalAlignment = HorizontalAlignment.Center;
        b.Content = new StackPanel { Children = { nameControl, HintLine(hint) } };
        return b;
    }

    static TextBlock HintLine(string hint)
    {
        var t = new TextBlock { Text = hint };
        t.Classes.Add("hint");
        return t;
    }

    static void AutomationProperties(Control c, string name) => Avalonia.Automation.AutomationProperties.SetName(c, name);

    public static ToggleButton Chip(string text, string? tip = null, bool pick = false)
    {
        var t = new ToggleButton { Content = BuildContent(text, null) };
        t.Classes.Add("switch");
        if (pick) t.Classes.Add("pick");
        AutomationProperties(t, LabelOf(text));
        if (tip != null) ToolTip.SetTip(t, tip);
        return t;
    }

    // ------------------------------------------------------------ icons

    /// <summary>
    /// The content of a button or a chip. A text may carry its own picture: "icon:moon" (the picture alone) or
    /// "brand:google|GOOGLE" (a brand mark, then the word). Without one, the caption's icon from AutoIcons goes before it.
    /// A plain string comes back as a string, so Lang's walker translates it as before.
    /// </summary>
    public static object BuildContent(string text, string? icon, double size = 13)
    {
        if (text.StartsWith("icon:", StringComparison.Ordinal) || text.StartsWith("brand:", StringComparison.Ordinal) || text.StartsWith("logo:", StringComparison.Ordinal))
        {
            var bar = text.IndexOf('|');
            var spec = bar < 0 ? text : text[..bar];
            text = bar < 0 ? "" : text[(bar + 1)..];
            icon = spec.StartsWith("icon:", StringComparison.Ordinal) ? spec[5..] : spec;
        }
        if (icon == null) return Label(text);
        var glyph = IconOf(icon, size);
        if (text.Length == 0) return glyph;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { glyph, Label(text) },
        };
    }

    /// <summary>A word made elsewhere (the window's own buttons): placed by <see cref="PixelGrid"/> like a caption.</summary>
    public static void PixelWord(TextBlock word) => PixelGrid.Word(word);

    /// <summary>The caption of a button or a chip: <see cref="PixelGrid"/> puts it in the middle of the control on whole pixels.</summary>
    public static TextBlock Label(string text)
    {
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        PixelGrid.Word(label);
        return label;
    }

    /// <summary>The words of a caption without the picture spec in front of them.</summary>
    static string LabelOf(string text)
    {
        if (text.StartsWith("icon:", StringComparison.Ordinal) || text.StartsWith("brand:", StringComparison.Ordinal) || text.StartsWith("logo:", StringComparison.Ordinal))
        {
            var bar = text.IndexOf('|');
            return bar < 0 ? text[(text.IndexOf(':') + 1)..] : text[(bar + 1)..];
        }
        return text;
    }

    static Control IconOf(string spec, double size) =>
        spec.StartsWith("brand:", StringComparison.Ordinal) ? Brand(spec[6..], size)
        : spec.StartsWith("logo:", StringComparison.Ordinal) ? Logo(spec[5..], size) : Icon(spec, size);

    /// <summary>An icon by its spec: "logo:python", "brand:github" or a Lucide name. The picture of a section on its switch and in its title.</summary>
    public static Control Glyph(string spec, double size = 13) => IconOf(spec, size);

    /// <summary>Rewrites the words of a button that has an icon: the icon stays.</summary>
    public static void SetLabel(ContentControl button, string text)
    {
        if (button is Button action)
            SetClass(action, "update", text == Lang.T("ОБНОВИТЬ"));
        if (button.Content is TextBlock caption) caption.Text = text;
        else if (button.Content is Panel panel && panel.Children.OfType<TextBlock>().FirstOrDefault() is { } label) label.Text = text;
        else button.Content = text;
        // the name UI Automation and screen readers give follows the label, not the one the button was made with
        AutomationProperties(button, LabelOf(text));
    }

    /// <summary>
    /// A Lucide icon: strokes of width 2 on a 24 grid, scaled to the size. Unless an ink is named, it takes the colour the
    /// button paints its content with - so it follows hover, disabled and every class of the button.
    /// </summary>
    public static Control Icon(string name, double size = 13, bool filled = false, string? ink = null)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(Icons.Lucide[name]),
            StrokeThickness = 2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
        };
        if (ink != null)
        {
            Paint(path, Shape.StrokeProperty, ink);
            if (filled) Paint(path, Shape.FillProperty, ink);
        }
        else
        {
            path.Bind(Shape.StrokeProperty, FollowPresenter());
            if (filled) path.Bind(Shape.FillProperty, FollowPresenter());
        }
        return Frame(path, size);
    }

    /// <summary>A brand mark in its own colour; a mark too dark for a dark window takes the colour of the text instead.</summary>
    public static Control Brand(string slug, double size = 13)
    {
        var (hex, data) = Icons.Brands[slug];
        var colour = Color.Parse(hex);
        var path = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(data) };
        if (0.299 * colour.R + 0.587 * colour.G + 0.114 * colour.B < 70) path.Bind(Shape.FillProperty, FollowPresenter());
        else path.Fill = new SolidColorBrush(colour);
        return Frame(path, size);
    }

    /// <summary>A logo of several colours (Python, VS Code), drawn as its paths are on their 600 grid, in its own colours in both themes.</summary>
    public static Control Logo(string name, double size = 13)
    {
        var canvas = new Canvas { Width = 600, Height = 600 };
        foreach (var (hex, data) in Icons.Logos[name])
        {
            var path = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(data) };
            var colour = Color.Parse(hex);
            // a black logo (OpenAI, Grok) is drawn in the colour of the text: black on the dark window would not be seen
            if (0.299 * colour.R + 0.587 * colour.G + 0.114 * colour.B < 70) Paint(path, Avalonia.Controls.Shapes.Shape.FillProperty, "TextMain");
            else path.Fill = new SolidColorBrush(colour);
            canvas.Children.Add(path);
        }
        var box = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Child = canvas };
        PixelGrid.Marker(box, size);
        return box;
    }

    /// <summary>The picture of an icon: <see cref="PixelGrid"/> gives it a side of whole pixels and puts it in the middle of the word beside it.</summary>
    static Control Frame(Avalonia.Controls.Shapes.Path path, double size)
    {
        var box = new Viewbox
        {
            Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 24, Height = 24, Children = { path } },
        };
        PixelGrid.Marker(box, size);
        return box;
    }

    static Avalonia.Data.Binding FollowPresenter() => new("Foreground")
    {
        RelativeSource = new Avalonia.Data.RelativeSource(Avalonia.Data.RelativeSourceMode.FindAncestor)
        {
            AncestorType = typeof(Avalonia.Controls.Presenters.ContentPresenter),
        },
        FallbackValue = Brushes.Gray,
    };

    /// <summary>
    /// An icon as a picture, for the menu of the tray (it takes pictures, not shapes): the Lucide strokes in a colour of the theme, drawn in as
    /// many pixels as the icon takes on this screen (20 for 16 points at 125%). The picture is made at 96 dpi: a menu item takes a picture's
    /// size in pixels for points, and one made at the screen's dpi was cut to its upper left corner.
    /// </summary>
    public static Avalonia.Media.Imaging.Bitmap? IconBitmap(string name, string ink, double points = 16)
    {
        try
        {
            if (Application.Current is not { } app) return null;
            var pixels = Math.Max(1, (int)Math.Round(points * PixelGrid.Scale));
            var key = (name, ink, pixels, app.ActualThemeVariant.Key?.ToString());
            if (IconPictures.TryGetValue(key, out var made)) return made;
            var brush = app.TryGetResource(ink, app.ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;
            // the path is scaled in its geometry (a Viewbox drawn outside a window does not scale what is in it)
            var geometry = Geometry.Parse(Icons.Lucide[name]);
            geometry.Transform = new ScaleTransform(pixels / 24.0, pixels / 24.0);
            var path = new Avalonia.Controls.Shapes.Path
            {
                Data = geometry, Stroke = brush, StrokeThickness = 2 * pixels / 24.0, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            };
            var box = new Canvas { Width = pixels, Height = pixels, Children = { path } };
            box.Measure(new Size(pixels, pixels));
            box.Arrange(new Rect(0, 0, pixels, pixels));
            var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(pixels, pixels), new Vector(96, 96));
            bitmap.Render(box);
            return IconPictures[key] = bitmap;
        }
        catch { return null; }
    }

    static readonly Dictionary<(string, string, int, string?), Avalonia.Media.Imaging.Bitmap> IconPictures = new();

    /// <summary>A button that is only a picture (a star, a cross): the glyph style, quiet until the pointer is on it.</summary>
    public static Button IconBtn(string icon, Action click, string? classes = null, string? tip = null, bool filled = false, double size = 15)
    {
        var b = new Button { Content = Icon(icon, size, filled) };
        b.Classes.Add("glyph");
        if (classes != null) foreach (var c in classes.Split(' ')) b.Classes.Add(c);
        AutomationProperties(b, icon);
        if (tip != null) ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    // ------------------------------------------------------------ text and layout

    public static TextBlock Text(string text, string? classes = null)
    {
        var t = new TextBlock { Text = text };
        if (classes != null) foreach (var c in classes.Split(' ')) t.Classes.Add(c);
        Lang.Follow(t);
        return t;
    }

    public static TextBlock Note(string text) => Text(text, "note");

    public static StackPanel VStack(double spacing = 6, params Control[] children)
    {
        var p = new StackPanel { Spacing = spacing };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static StackPanel HStack(double spacing = 6, params Control[] children)
    {
        // A row is centred by its children: the class hrow takes from a button the margin below it that a wrapping row needs for its lines
        // (App.axaml): in a row that margin lifts the button half of it above the text and the dot. Its words stand in the middle of the row
        // on whole pixels (PixelGrid), as the words of its buttons stand in the middle of the buttons.
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        p.Classes.Add("hrow");
        foreach (var c in children)
        {
            c.VerticalAlignment = VerticalAlignment.Center;
            if (c is TextBlock word) PixelGrid.Word(word);
            // A caption at the head of a row ("Обход:", "Служба:") stands in a column of its own that every such row of the card shares
            // (the card is its scope, see <see cref="Card"/>): what follows it - a dot, a button - starts at the same distance from the edge,
            // whatever the spacing of the row (the cell makes up the difference to the widest gap, 10).
            if (p.Children.Count == 0 && c is TextBlock caption && caption.Classes.Contains("caption"))
            {
                var cell = new Grid
                {
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Math.Max(0, CaptionGap - spacing), 0),
                    ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "caption" } },
                };
                cell.Classes.Add("hcell");
                cell.Children.Add(caption);
                p.Children.Add(cell);
                continue;
            }
            p.Children.Add(c);
        }
        return p;
    }

    /// <summary>The gap between the caption at the head of a row and what follows it, the same in every row.</summary>
    const double CaptionGap = 10;

    public static WrapPanel Wrap(params Control[] children)
    {
        var p = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    /// <summary>A block with a title over its content, on the card ground.</summary>
    public static Border Card(string title, Control body, string? tip = null, Control? right = null, Control? icon = null)
    {
        var head = Text(title, "cardtitle");
        if (tip != null) ToolTip.SetTip(head, tip);
        Control heading = icon == null ? head : HStack(7, icon, head);
        var stack = new StackPanel { Spacing = 8 };
        if (right == null) stack.Children.Add(heading);
        else
        {
            // Links to GitHub and the like stand in the upper right corner of the card, on the line of its title: no row of their own.
            heading.VerticalAlignment = VerticalAlignment.Center;
            right.HorizontalAlignment = HorizontalAlignment.Right; right.VerticalAlignment = VerticalAlignment.Center;
            right.Classes.Add("head");
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
            row.Classes.Add("hrow");
            PixelGrid.Word(head);
            Grid.SetColumn(heading, 0); Grid.SetColumn(right, 1);
            row.Children.Add(heading); row.Children.Add(right);
            stack.Children.Add(row);
        }
        stack.Children.Add(body);
        var card = new Border { Child = stack };
        card.Classes.Add("card");
        Grid.SetIsSharedSizeScope(card, true);   // the captions of the rows of the card share one column (see HStack)
        return card;
    }

    public static Border Rule()
    {
        var b = new Border();
        b.Classes.Add("rule");
        return b;
    }

    /// <summary>A round status light in one of the palette colours (a theme resource name).</summary>
    public static Ellipse Dot(string resource, double size = 9)
    {
        var e = new Ellipse { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        Paint(e, Shape.FillProperty, resource);
        PixelGrid.Marker(e, size);
        return e;
    }

    public static void SetDot(Ellipse e, string resource) => Paint(e, Shape.FillProperty, resource);

    /// <summary>Colours a property by a resource of the theme, following the theme when it is switched.</summary>
    public static void Paint(Control c, AvaloniaProperty property, string resource) =>
        c.Bind(property, c.GetResourceObservable(resource));

    public static void Ink(TextBlock t, string resource) => Paint(t, TextBlock.ForegroundProperty, resource);

    public static void SetClass(Control c, string name, bool on)
    {
        if (on && !c.Classes.Contains(name)) c.Classes.Add(name);
        else if (!on && c.Classes.Contains(name)) c.Classes.Remove(name);
    }

    public static string LevelInk(Level level) => level switch
    {
        Level.Ok => "Run", Level.Note => "SeaInk", Level.Warn => "AmberInk", _ => "BurnInk",
    };

    public static TextBox Field(bool multi = false, double height = 0)
    {
        var t = new TextBox();
        if (multi) { t.Classes.Add("field"); t.AcceptsReturn = true; }
        else { t.Classes.Add("quick"); PixelGrid.Field(t); }
        if (height > 0) t.Height = height;
        return t;
    }

    /// <summary>A row of chips of which exactly one is on. Texts and ids come in pairs; the state lives in Selected.</summary>
    public sealed class ChipGroup
    {
        readonly List<(string Id, ToggleButton Chip)> _items = new();
        public WrapPanel Panel { get; } = new();
        public string Selected { get; private set; } = "";
        public event Action<string>? Changed;

        public ChipGroup(IEnumerable<(string Id, string Text, string? Tip)> items, string selected, bool pick = false)
        {
            foreach (var (id, text, tip) in items)
            {
                var chip = Chip(text, tip, pick);
                chip.Click += (_, _) => Select(id, true);
                _items.Add((id, chip));
                Panel.Children.Add(chip);
            }
            Select(selected, false);
        }

        public void Select(string id, bool raise)
        {
            if (_items.All(i => i.Id != id)) id = _items.Count > 0 ? _items[0].Id : "";
            Selected = id;
            foreach (var (i, chip) in _items) chip.IsChecked = i == id;
            if (raise) Changed?.Invoke(id);
        }

        public void SetEnabled(bool enabled) { foreach (var (_, chip) in _items) chip.IsEnabled = enabled; }

        /// <summary>None chosen: what is set is none of the chips (another terminal, say).</summary>
        public void Clear() { Selected = ""; foreach (var (_, chip) in _items) chip.IsChecked = false; }
    }

    /// <summary>Keeps the text of a caption where code rewrites it often: translated at once, tooltip kept.</summary>
    public static void Tip(Control c, string text) => ToolTip.SetTip(c, text);

    public static string Ago(DateTime when)
    {
        var span = DateTime.Now - when;
        if (span.TotalMinutes < 1) return Lang.T("только что");
        if (span.TotalHours < 1) return Lang.F("{0} мин назад", (int)span.TotalMinutes);
        if (span.TotalDays < 1) return Lang.F("{0} ч назад", (int)span.TotalHours);
        if (span.TotalDays < 60) return Lang.F("{0} дн назад", (int)span.TotalDays);
        return when.ToString("dd.MM.yyyy");
    }
}
