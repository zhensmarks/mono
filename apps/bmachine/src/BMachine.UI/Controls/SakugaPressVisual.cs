// Derived from Sakuga VFX by Justin Finkelman (2026), MIT; see Assets/Sakuga/web-toggle/LICENSE.txt.
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Services;

namespace BMachine.UI.Controls;

/// <summary>MIT Sakuga button squashy springs. Observes native pressed/click state; never handles input.</summary>
public sealed class SakugaPressVisual : AvaloniaObject
{
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<SakugaPressVisual, Button, bool>("Enabled");
    public static bool GetEnabled(Button button) => button.GetValue(EnabledProperty);
    public static void SetEnabled(Button button, bool value) => button.SetValue(EnabledProperty, value);
    private static readonly ConditionalWeakTable<Button, PressState> States = new();

    static SakugaPressVisual()
    {
        EnabledProperty.Changed.AddClassHandler<Button>((button, _) =>
        {
            if (GetEnabled(button)) States.GetValue(button, b => new PressState(b));
            else if (States.TryGetValue(button, out var state)) { state.Dispose(); States.Remove(button); }
        });
    }

    internal sealed class PressState : IDisposable
    {
        private readonly Button _button;
        private readonly Stopwatch _clock = new();
        private readonly Spring _s = new(1, 520, 15), _pop = new(1, 300, 12), _tilt = new(0, 260, 10);
        private readonly ScaleTransform _scale = new(1, 1);
        private readonly RotateTransform _rotate = new();
        private IDisposable? _transform;
        private double _last;
        private double? _reboundDelay;
        private bool _scheduled;
        private bool Secondary => _button.Classes.Contains("secondary") || _button.Classes.Contains("Muted");
        private bool Allowed => GetEnabled(_button) && _button.IsEffectivelyVisible && _button.IsEffectivelyEnabled
            && _button.GetVisualRoot() is not null
            && Application.Current?.Resources["SakugaEnabled"] is true
            && Application.Current.Resources["SakugaMotion"] is not "Off"
            && !SakugaMotionPolicy.IsReduced(Application.Current.Resources["SakugaReducedMotion"] is true)
            && TopLevel.GetTopLevel(_button) is not Window { WindowState: WindowState.Minimized };

        internal PressState(Button button)
        {
            _button = button;
            button.PropertyChanged += Changed;
            button.ResourcesChanged += ResourcesChanged;
            button.DetachedFromVisualTree += Detached;
            button.PointerExited += Release;
            button.LostFocus += Release;
            button.Click += Click;
        }

        private void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property != Button.IsPressedProperty && e.Property != Button.IsEnabledProperty) return;
            if (!Allowed) { Reset(); return; }
            if (_button.IsPressed) _reboundDelay = null;
            _s.To = _button.IsPressed ? Secondary ? .72 : .5 : 1;
            Start();
        }
        private void Release(object? sender, RoutedEventArgs e) { _s.To = 1; if (_transform is not null) Start(); }
        private void Click(object? sender, RoutedEventArgs e)
        {
            if (!Allowed) { Reset(); return; }
            _s.To = 1;
            _s.X = Math.Min(_s.X, Secondary ? .8 : .6);
            if (Secondary) _s.V += 4;
            else { _pop.X = 1.24; _tilt.X = -5; _reboundDelay = .2; }
            Start();
        }
        private void Start()
        {
            if (_transform is null)
            {
                // Animate the native face, not the button. A disposable priority binding composes
                // with the face's existing transform and restores bindings/styles without writing them.
                var face = _button.GetVisualDescendants().OfType<Control>()
                    .FirstOrDefault(c => c.Name == "PART_ContentPresenter")
                    ?? _button.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "PART_Border");
                if (face is null) return;
                var group = new TransformGroup();
                if (face.RenderTransform is { } existing) group.Children.Add(existing as Transform ?? new MatrixTransform(existing.Value));
                group.Children.Add(_rotate); group.Children.Add(_scale);
                _transform = face.Bind(Visual.RenderTransformProperty, new Binding { Source = group, Priority = BindingPriority.Animation });
            }
            if (_scheduled) return;
            _scheduled = true; _last = 0; _clock.Restart(); SakugaScheduler.Add(Tick);
        }
        private void Tick()
        {
            if (!Allowed) { Reset(); return; }
            double now = _clock.Elapsed.TotalSeconds;
            Step(Math.Min(.1, now - _last)); _last = now;
        }
        internal void Step(double dt)
        {
            _s.Step(dt); _pop.Step(dt); _tilt.Step(dt);
            if (_reboundDelay is { } delay)
            {
                _reboundDelay = delay - dt;
                if (_reboundDelay <= 0) { _s.X = 1.22; _reboundDelay = null; }
            }
            _scale.ScaleX = (1 + (1 - _s.X) * (Secondary ? .3 : .24)) * _pop.X;
            _scale.ScaleY = _s.X * _pop.X;
            _rotate.Angle = _tilt.X;
            if (_s.To == 1 && _s.Settled && _pop.Settled && _tilt.Settled) Reset();
            // A held press is static once settled: no idle timer. Release starts the scheduler again.
            else if (_s.Settled && _pop.Settled && _tilt.Settled) Stop();
        }
        private void Stop() { _scheduled = false; _clock.Stop(); SakugaScheduler.Remove(Tick); }
        private void Reset()
        {
            Stop(); _transform?.Dispose(); _transform = null; _reboundDelay = null;
            _s.Reset(1); _pop.Reset(1); _tilt.Reset(0);
            _scale.ScaleX = _scale.ScaleY = 1; _rotate.Angle = 0;
        }
        private void ResourcesChanged(object? sender, EventArgs e) { if (!Allowed) Reset(); }
        private void Detached(object? sender, VisualTreeAttachmentEventArgs e) => Reset();
        public void Dispose()
        {
            Reset(); _button.PropertyChanged -= Changed; _button.DetachedFromVisualTree -= Detached;
            _button.ResourcesChanged -= ResourcesChanged;
            _button.PointerExited -= Release; _button.LostFocus -= Release; _button.Click -= Click;
        }
    }

    // Same 8ms semi-implicit integration and coefficients as upstream core.js.
    private sealed class Spring(double initial, double k, double d)
    {
        internal double X = initial, V, To = initial;
        internal bool Settled => Math.Abs(X - To) < .001 && Math.Abs(V) < .01;
        internal void Reset(double value) { X = To = value; V = 0; }
        internal void Step(double dt)
        {
            if (dt <= 0) return;
            int n = (int)Math.Ceiling(dt / .008); double h = dt / n;
            for (int i = 0; i < n; i++) { V += (-k * (X - To) - d * V) * h; X += V * h; }
        }
    }
}
