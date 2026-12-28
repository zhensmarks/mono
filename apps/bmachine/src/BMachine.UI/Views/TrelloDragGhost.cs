using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BMachine.UI.Controls;

namespace BMachine.UI.Views;

/// <summary>Visual-only lift and velocity tilt adapted from Sakuga VFX sortable/sortable.js.</summary>
public sealed class TrelloDragGhost : Border
{
    private readonly Stopwatch _clock = new();
    private readonly ScaleTransform _scale = new();
    private readonly RotateTransform _tilt = new();
    private readonly TranslateTransform _lift = new();
    private readonly TranslateTransform _track = new();
    private Point? _pointer;
    private Point? _framePointer;
    private bool _running;
    private double _impulse;
    private double _impulseAt;
    private double _lastFrame;

    internal void Begin()
    {
        _pointer = _framePointer = null;
        _impulse = _impulseAt = _lastFrame = 0;
        SetPose(1, 0, 0);
        // The old XAML parking margin is unnecessary: End hides the ghost.
        Margin = default;
        RenderTransform = new TransformGroup { Children = { _scale, _tilt, _lift, _track } };
        IsVisible = true;
        ResourcesChanged += OnResourcesChanged;
        _clock.Restart();
        RefreshMotion();
    }

    internal void Track(Point pointer)
    {
        if (RenderTransform == null) return;
        var grab = RenderTransformOrigin.ToPixels(new Size(Width, Height));
        _track.X = pointer.X - grab.X;
        _track.Y = pointer.Y - grab.Y;
        _framePointer ??= pointer;
        if (_pointer != pointer && TrelloSakugaBeat.Motion) StartFrames();
        _pointer = pointer;
    }

    private void StartFrames()
    {
        if (_running) return;
        _running = true;
        _lastFrame = _clock.Elapsed.TotalMilliseconds;
        _impulseAt = _lastFrame;
        SakugaScheduler.Add(Frame);
    }

    private void StopFrames()
    {
        _running = false;
        _impulse = 0;
        SakugaScheduler.Remove(Frame);
    }

    private void OnResourcesChanged(object? sender, EventArgs e) => RefreshMotion();

    private void RefreshMotion()
    {
        if (TrelloSakugaBeat.Motion) StartFrames();
        else
        {
            StopFrames();
            _framePointer = _pointer;
            SetPose(1, TrelloSakugaBeat.Active ? 0 : 3, 0);
        }
    }

    private void Frame() => Advance(_clock.Elapsed.TotalMilliseconds);

    internal void Advance(double elapsed)
    {
        if (!TrelloSakugaBeat.Motion || !IsEffectivelyVisible ||
            TopLevel.GetTopLevel(this) is null or Window { WindowState: WindowState.Minimized })
        {
            StopFrames();
            SetPose(1, TrelloSakugaBeat.Active ? 0 : 3, 0);
            return;
        }
        // Lift over a few frames; directional tilt relaxes after the pointer stops.
        double interval = elapsed - _lastFrame;
        if (interval <= 0) return;
        // Sample displacement once per frame, not once per pointer notification.
        if (_framePointer is { } last && _pointer is { } current && last != current)
        {
            _impulse = Math.Clamp((current.Y - last.Y) / Math.Max(1, interval) * 4.5, -5.3, 8.7);
            _impulseAt = elapsed;
        }
        _framePointer = _pointer;
        double delta = Math.Min(interval, 50);
        _lastFrame = elapsed;
        double ease = 1 - Math.Exp(-delta / 55);
        double tilt = -4.2 + _impulse * Math.Exp(-Math.Max(0, elapsed - _impulseAt) / 80);
        if (elapsed - _impulseAt >= 450)
        {
            SetPose(1.03, -4.2, -8);
            StopFrames();
            return;
        }
        SetPose(_scale.ScaleX + (1.03 - _scale.ScaleX) * ease,
                _tilt.Angle + (tilt - _tilt.Angle) * ease, _lift.Y + (-8 - _lift.Y) * ease);
    }

    private void SetPose(double scale, double tilt, double lift)
    {
        _scale.ScaleX = _scale.ScaleY = scale;
        _tilt.Angle = tilt;
        _lift.Y = lift;
    }

    internal void End()
    {
        ResourcesChanged -= OnResourcesChanged;
        StopFrames();
        _clock.Stop();
        _pointer = _framePointer = null;
        IsVisible = false;
        RenderTransform = null;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        End();
        base.OnDetachedFromVisualTree(e);
    }
}