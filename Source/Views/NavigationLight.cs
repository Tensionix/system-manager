using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;

namespace AudionSystemManager.Views;

// A transparent layer in the same coordinate system as the header or scrolling rail.
// Only the hovered button is painted. Labels, focus, hit testing and layout stay put.
internal sealed class NavigationLight : Control
{
    const double Fade = 160, Delay = 90, Sweep = 390;
    readonly Stopwatch _clock = new();
    Button? _button;
    double _level, _from;
    bool _over, _motion, _pending;
    Point _pointer;

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool ReadSystemSetting(uint action, uint param, out int value, uint flags);

    // SPI_GETCLIENTAREAANIMATION
    internal static bool MotionAllowed => ReadSystemSetting(0x1042, 0, out var enabled, 0) && enabled != 0;

    internal static Panel Wrap(Control content, IEnumerable<Button> buttons)
    {
        var light = new NavigationLight { IsHitTestVisible = false, ClipToBounds = true };
        foreach (var b in buttons)
        {
            b.TemplateApplied += (_, e) =>
            {
                if (!MotionAllowed || e.NameScope.Find<ContentPresenter>("PART_ContentPresenter") is not { } face) return;
                var duration = TimeSpan.FromMilliseconds(Fade);
                face.Transitions = new Transitions
                {
                    new BrushTransition { Property = ContentPresenter.BorderBrushProperty, Duration = duration },
                    new BrushTransition { Property = ContentPresenter.BackgroundProperty, Duration = duration }
                };
            };
            b.PointerEntered += (_, e) => light.Enter(b, e.GetPosition(b));
            b.PointerMoved += (_, e) =>
            {
                if (light._button != b || !light._motion || !light._over) return;
                light._pointer = e.GetPosition(b);
                light.InvalidateVisual();
            };
            b.PointerExited += (_, _) => light.Leave(b);
        }
        return new Panel { Children = { content, light } };
    }

    bool Selected => _button is ToggleButton { IsChecked: true };

    internal void Enter(Button button, Point point)
    {
        if (!button.IsEffectivelyEnabled) return;
        _motion = MotionAllowed;
        _from = _button == button ? _level : 0;
        _button = button;
        _pointer = point;
        _over = true;
        _clock.Restart();
        Tick();
    }

    internal void Leave(Button button)
    {
        if (button != _button) return;
        _over = false;
        _from = _level;
        _clock.Restart();
        Tick();
    }

    void Tick()
    {
        double ms = _clock.Elapsed.TotalMilliseconds;
        double t = _motion ? Math.Min(1, ms / Fade) : 1;
        _level = _from + ((_over ? 1 : 0) - _from) * (1 - (1 - t) * (1 - t));
        if (!_over && t >= 1) _button = null;
        InvalidateVisual();
        if (!_motion || _pending || ms >= (_over && !Selected ? Delay + Sweep : Fade)) return;
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        _pending = true;
        top.RequestAnimationFrame(_ => { _pending = false; Tick(); });
    }

    public override void Render(DrawingContext context)
    {
        if (_button is not { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } button ||
            _level <= 0 || button.TranslatePoint(default, this) is not { } origin) return;
        var rect = new Rect(origin, button.Bounds.Size);
        if (rect.Width < 2 || rect.Height < 2) return;
        var light = ActualThemeVariant == ThemeVariant.Light;
        var ink = light ? Color.FromRgb(72,144,191) : Color.FromRgb(95,177,226);
        var shine = light ? Colors.White : Color.FromRgb(204,234,255);
        var inset = rect.Deflate(0.5);
        var radius = Math.Max(0, button.CornerRadius.TopLeft - 0.5);
        using var opacity = context.PushOpacity(_level * (Selected ? 0.5 : 1));
        using var clip = context.PushClip(new RoundedRect(inset, radius));
        context.FillRectangle(new SolidColorBrush(ink, light ? 0.06 : 0.08), rect);
        if (!_motion) return;
        var x = origin.X + _pointer.X;
        context.FillRectangle(Gradient(ink, light ? 0.045 : 0.065, x, rect.Center.Y, rect.Width * 0.65, 0), rect);
        double phase = (_clock.Elapsed.TotalMilliseconds - Delay) / Sweep;
        if (!_over || Selected || phase <= 0 || phase >= 1) return;
        double half = rect.Width * 0.28;
        double travel = half + rect.Height * 0.22;
        double center = rect.Left - travel + (rect.Width + 2 * travel) * (1 - Math.Pow(1 - phase, 1.65));
        // Keep the strongest part at the edges so the sweep doesn't wash out small version numbers.
        var mid = Color.FromArgb(light ? (byte)60 : (byte)150, 255, 255, 255);
        var mask = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Colors.White, 0),
                new GradientStop(mid, 0.29),
                new GradientStop(mid, 0.81),
                new GradientStop(Colors.White, 1)
            }
        };
        using var protection = context.PushOpacityMask(mask, rect);
        context.FillRectangle(Gradient(shine, light ? 0.36 : 0.115, center, rect.Center.Y, half, half * 0.36), rect);
    }

    static LinearGradientBrush Gradient(Color color, double opacity, double x, double y, double dx, double dy)
    {
        var clear = Color.FromArgb(0, color.R, color.G, color.B);
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(x - dx, y - dy, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(x + dx, y + dy, RelativeUnit.Absolute),
            Opacity = opacity,
            GradientStops = { new GradientStop(clear, 0), new GradientStop(color, 0.5), new GradientStop(clear, 1) }
        };
    }
}
