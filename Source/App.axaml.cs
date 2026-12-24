using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace AudionSystemManager;

public partial class App : Application
{
    // Normal-step sizes; a step adds the same amount to every one of them.
    static readonly (string Key, double Normal)[] FontSizes =
    {
        ("FontBase", 13), ("FontPanel", 12), ("FontHeader", 11), ("FontButton", 10.5),
        ("FontHint", 9), ("FontSwitch", 10.5), ("FontCaption", 10.5),
    };

    /// <summary>
    /// How far the rim of a button or a control is muted towards the ground of that control: 0.5 leaves half of its colour. A rim in the full
    /// colour of its accent was louder than the control it frames. Selected options and the download action use half that contrast.
    /// </summary>
    public const double RimMute = 0.5;

    // A rim, the colour it is made of, the ground of the control it frames. The colours stay in the palette of App.axaml; the styles take
    // the Rim... brushes, made here. Cards, the pieces of the header and the lines between rows are not controls: they keep their colours.
    static readonly (string Key, string Ink, string Ground)[] Rims =
    {
        ("RimButton", "BorderSoft", "ButtonBg"), ("RimButtonHover", "Quasar", "ButtonBg"),
        ("RimRun", "RunBorder", "RunBg"), ("RimWarn", "WarnBorder", "WarnBg"),
        ("RimDanger", "DangerBorder", "DangerBg"), ("RimDangerHover", "BurnInk", "DangerBg"),
        ("RimAmber", "AmberBorder", "ButtonBg"), ("RimLink", "SeaBorder", "SeaBg"),
        ("RimDownload", "DownloadBorder", "DownloadBg"), ("RimUpdate", "UpdateBorder", "UpdateBg"),
        ("RimChip", "SwitchBorder", "SwitchBg"), ("RimChipHover", "Quasar", "SwitchBg"), ("RimChipOn", "Quasar", "SwitchOn"),
        ("RimPick", "PinBorder", "PinBg"),
        ("RimAppPwsh", "AppInkPwsh", "AppBgPwsh"), ("RimAppPwshHover", "AppInkPwsh", "SwitchBg"),
        ("RimAppTerminal", "AppInkTerminal", "AppBgTerminal"), ("RimAppTerminalHover", "AppInkTerminal", "SwitchBg"),
        ("RimAppPython", "AppInkPython", "AppBgPython"), ("RimAppPythonHover", "AppInkPython", "SwitchBg"),
        ("RimAppVsCode", "AppInkVsCode", "AppBgVsCode"), ("RimAppVsCodeHover", "AppInkVsCode", "SwitchBg"),
        ("RimAppGit", "AppInkGit", "AppBgGit"), ("RimAppGitHover", "AppInkGit", "SwitchBg"),
        ("RimAppAi", "AppInkAi", "AppBgAi"), ("RimAppAiHover", "AppInkAi", "SwitchBg"),
        ("RimField", "BorderSoft", "InputBg"), ("RimKey", "BorderSoft", "HeaderBg"),
    };

    /// <summary>
    /// Makes the brushes of the rims for the theme as it is now. Called at the start and when the theme changes; the development pictures
    /// call it with other mutings to show them side by side.
    /// </summary>
    public static void ApplyRims(double mute = RimMute)
    {
        if (Current is not { } app) return;
        var theme = app.ActualThemeVariant;
        foreach (var (key, ink, ground) in Rims)
        {
            if (!app.TryGetResource(ink, theme, out var a) || a is not ISolidColorBrush from) continue;
            if (!app.TryGetResource(ground, theme, out var b) || b is not ISolidColorBrush to) continue;
            var amount = key is "RimPick" or "RimUpdateAct" ? (1 + mute) / 2 : mute;
            byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * amount, MidpointRounding.AwayFromZero);
            app.Resources[key] = new ImmutableSolidColorBrush(Color.FromRgb(Mix(from.Color.R, to.Color.R), Mix(from.Color.G, to.Color.G), Mix(from.Color.B, to.Color.B)));
        }
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        ApplyRims();
        ActualThemeVariantChanged += (_, _) => ApplyRims();
        // Tooltips come after 1500 ms, as in every Audion program: at 400 they sprang up under the mouse on
        // its way anywhere. No quick show for the neighbour, either.
        ToolTip.TipProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            control.SetValue(ToolTip.ShowDelayProperty, 1500);
            control.SetValue(ToolTip.BetweenShowDelayProperty, 0);
            control.PointerEntered -= KeepTipOffThePointer;
            control.PointerEntered += KeepTipOffThePointer;
        });
        // The mark of the chosen item of a menu (the tool in the menu of the tray) is tangerine. The theme sets its colour on the dot itself,
        // which no style can change: the dot is coloured when it appears.
        Control.LoadedEvent.AddClassHandler<Avalonia.Controls.Shapes.Ellipse>((dot, _) =>
        {
            if (dot.Parent is ContentControl { Name: "PART_ToggleIconPresenter" } && Current?.TryGetResource("Tangerine", Current.ActualThemeVariant, out var ink) == true && ink is Avalonia.Media.IBrush brush)
                dot.Fill = brush;
        });
    }

    /// <summary>
    /// A tip is a window of its own, and a click that lands on it never reaches the button beneath - on the real mouse nine clicks in ten were
    /// lost that way at the bottom row, where the screen has no room below the pointer and the tip is slid up over it. So a tip never stands
    /// on a button: it is anchored to the control's edge - below it, or above when there is no room below - and the user sees where
    /// the button is under the hand. (A big area, a card or a field, keeps the tip at the pointer: nothing to hide there.)
    /// </summary>
    static void KeepTipOffThePointer(object? sender, PointerEventArgs e)
    {
        if (sender is not Control control || TopLevel.GetTopLevel(control) is not { } top) return;
        var screen = top.Screens?.ScreenFromVisual(control);
        if (screen == null || control.Bounds.Height > TipBigArea)
        {
            control.ClearValue(ToolTip.PlacementProperty);
            control.ClearValue(ToolTip.VerticalOffsetProperty);
            return;
        }
        var origin = control.PointToScreen(new Point(0, 0));
        var scaling = screen.Scaling;
        var below = screen.WorkingArea.Bottom - (origin.Y + control.Bounds.Height * scaling);
        var above = origin.Y - screen.WorkingArea.Y;
        var need = TipRoom * scaling;
        var underneath = below >= need || (above < need && below >= above);
        // The offset of a tip is 20 px downward (for the pointer's placement); for an edge of the control a small gap is enough.
        control.SetValue(ToolTip.PlacementProperty, underneath ? PlacementMode.Bottom : PlacementMode.Top);
        control.SetValue(ToolTip.VerticalOffsetProperty, underneath ? 4.0 : -4.0);
    }

    /// <summary>A control taller than this (device-independent pixels) is an area, not a button: its tip stays at the pointer.</summary>
    const double TipBigArea = 120;

    /// <summary>The height the longest tip may need, in device-independent pixels.</summary>
    const double TipRoom = 340;

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>-1 smaller, 0 normal, +1 larger. Normal reads well at 125% scaling; a 100% screen needs the larger step.</summary>
    public static void SetFontStep(int step)
    {
        if (Current is null) return;
        double add = step switch { < 0 => -1, > 0 => 1.5, _ => 0 };
        foreach (var (key, normal) in FontSizes) Current.Resources[key] = normal + add;
        Views.PixelGrid.Apply(Views.PixelGrid.Scale);
    }

    public static void SetTheme(string theme)
    {
        if (Current is null) return;
        Current.RequestedThemeVariant = theme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
    }
}
