using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BMachine.UI.Models;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Controls;

/// <summary>Wheel-local ink, never a pointer target or an owner of the window/command.</summary>
public sealed class RadialRhythmLayer : Control
{
    private enum Beat { None, Open, Fan, Pick }
    private Beat _beat;
    private readonly Stopwatch _clock = new();
    private Window? _window;
    private RadialMenuViewModel? _vm;
    private RadialMenuItem? _owner;
    private double _angle, _radius;
    private bool _shown;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window != null) _window.PropertyChanged += WindowChanged;
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_window != null) _window.PropertyChanged -= WindowChanged;
        _window = null;
        Sync();
        base.OnDetachedFromVisualTree(e);
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == DataContextProperty) Sync();
    }

    private void Sync()
    {
        bool shown = _window?.IsVisible == true;
        var next = shown ? _window!.DataContext as RadialMenuViewModel : null;
        if (_vm != next)
        {
            if (_vm != null) { _vm.PropertyChanged -= Changed; _vm.ChoiceAccepted -= Pick; }
            _vm = next;
            _owner = null;
            Stop();
            if (_vm != null) { _vm.PropertyChanged += Changed; _vm.ChoiceAccepted += Pick; }
        }
        if (shown && !_shown) Start(Beat.Open);
        if (!shown) Stop();
        _shown = shown;
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(RadialMenuViewModel.HasOuterRing)) return;
        var owner = _vm is { HasOuterRing: true } ? _vm.SubmenuOwner : null;
        if (_owner == owner) return;
        _owner = owner;
        if (owner != null) { _angle = owner.Angle; Start(Beat.Fan); }
        else if (_beat == Beat.Fan) Stop();
    }

    private void Pick(RadialMenuItem item)
    {
        _angle = item.Angle;
        _radius = _vm!.SubmenuItems.Contains(item) ? RadialLayout.OuterRadius : RadialLayout.InnerRadius;
        Start(Beat.Pick);
    }

    private bool Allowed => _window is { IsVisible: true } && Application.Current is { } app &&
        app.Resources["SakugaEnabled"] is true && app.Resources["SakugaMotion"] is not "Off" &&
        !SakugaMotionPolicy.IsReduced(app.Resources["SakugaReducedMotion"] is true);
    private double Duration => _beat == Beat.Fan ? 180 : _beat == Beat.Open ? 155 : 115;
    private void Start(Beat beat)
    {
        if (!Allowed) return;
        _beat = beat;
        _clock.Restart();
        SakugaScheduler.Add(Tick);
        InvalidateVisual();
    }
    private void Tick()
    {
        if (!Allowed || _clock.Elapsed.TotalMilliseconds >= Duration) Stop();
        else InvalidateVisual();
    }
    private void Stop()
    {
        if (_beat == Beat.None) return;
        _beat = Beat.None;
        _clock.Reset();
        SakugaScheduler.Remove(Tick);
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        if (_beat == Beat.None || !Allowed || _clock.Elapsed.TotalMilliseconds >= Duration) return;
        double p = Math.Clamp(_clock.Elapsed.TotalMilliseconds / Duration, 0, 1);
        using var fade = dc.PushOpacity(1 - p * p);
        var ink = this.FindResource("SakugaInkBrush") as IBrush ?? Brushes.Black;
        var accent = this.FindResource("AccentColorBrush") as IBrush ?? ink;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        static Point At(Point origin, double degrees, double radius)
        {
            double a = (degrees - 90) * Math.PI / 180;
            return origin + new Vector(Math.Cos(a), Math.Sin(a)) * radius;
        }
        void Slash(Point origin, double a, double r, double length, double weight)
        {
            var start = At(origin, a, r); var tip = At(origin, a + 1.5, r + length);
            dc.DrawLine(new Pen(ink, weight + 2), start, tip);
            dc.DrawLine(new Pen(accent, weight), start, tip);
        }
        if (_beat == Beat.Open)
        {
            for (int i = 0; i < 4; i++) {
                double a = 27 + 90 * i;
                Slash(center, a, 98 + 9 * p, 12 - 4 * p, 2.6);
                Slash(center, a + 5, 101 + 9 * p, 6, 1);
            }
        }
        else if (_beat == Beat.Fan)
        {
            Slash(center, _angle - 4, 89 + 11 * p, 22, 3);
            Slash(center, _angle + 1, 97 + 9 * p, 14, 1.4);
        }
        else
        {
            var item = At(center, _angle, _radius);
            for (int i = 0; i < 3; i++) Slash(item, _angle - 38 + 38 * i, 12 + 4 * p, i == 1 ? 8 : 5, 2);
        }
    }
}
