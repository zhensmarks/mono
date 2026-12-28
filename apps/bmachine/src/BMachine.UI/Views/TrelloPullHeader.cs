using System.Diagnostics;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace BMachine.UI.Views;

// Dedicated liquid grip: never intercept the list's scrolling, sorting or tab input.
// Pull-refresh upstream's connected waist is adapted to this compact header, not the feed.
public sealed class TrelloPullHeader : Control
{
    public static readonly StyledProperty<ICommand?> CommandProperty = AvaloniaProperty.Register<TrelloPullHeader, ICommand?>(nameof(Command));
    public static readonly StyledProperty<bool> IsRefreshingProperty = AvaloniaProperty.Register<TrelloPullHeader, bool>(nameof(IsRefreshing));
    public ICommand? Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public bool IsRefreshing { get => GetValue(IsRefreshingProperty); set => SetValue(IsRefreshingProperty, value); }
    private static string PullText(string key, string fallback) =>
        LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;
    public string PullHint => IsRefreshing
        ? PullText("trello.pull.refreshing", "Refreshing…")
        : _pull >= Threshold
            ? PullText("trello.pull.release", "Release to refresh")
            : _pull > 0
                ? PullText("trello.pull.keepPulling", "Keep pulling ↓")
                : PullText("trello.pull.pullToRefresh", "Pull to refresh ↓");
    private IPointer? _pointer;
    private double _start, _pull;
    private const double Threshold = 52;
    private readonly Stopwatch _clock = new();
    private double _phase, _settle;
    public bool IsScheduled { get; private set; }
    public TrelloPullHeader()
    {
        Height = 18; Focusable = true; UpdateHint();
        ResourcesChanged += (_, _) =>
        {
            if (!TrelloSakugaBeat.Motion && _pointer is not null) Reset();
            SyncMotion();
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CommandProperty || change.Property == IsRefreshingProperty ||
            (change.Property == IsVisibleProperty && !IsVisible) ||
            (change.Property == IsEnabledProperty && !IsEnabled)) Reset();
        if (change.Property == IsRefreshingProperty)
        {
            _settle = IsRefreshing ? 0 : 1;
            _clock.Restart(); UpdateHint();
        }
        if (change.Property == IsRefreshingProperty || change.Property == IsVisibleProperty || change.Property == IsEnabledProperty)
            SyncMotion();
    }
    private void SyncMotion()
    {
        // Busy controls are intentionally disabled, so enabled is not an animation gate.
        if (VisualRoot is null || !IsEffectivelyVisible || !TrelloSakugaBeat.Motion)
        {
            StopMotion(); return;
        }
        if (!IsRefreshing && _settle <= 0) { StopMotion(); return; }
        if (IsScheduled) return;
        IsScheduled = true; _clock.Restart(); SakugaScheduler.Add(Frame);
    }
    private void StopMotion()
    {
        IsScheduled = false; _phase = 0; _settle = 0;
        _clock.Stop(); SakugaScheduler.Remove(Frame); InvalidateVisual();
    }
    private void Frame()
    {
        if (VisualRoot is null || !IsEffectivelyVisible || !TrelloSakugaBeat.Motion ||
            TopLevel.GetTopLevel(this) is Window { WindowState: WindowState.Minimized })
        { StopMotion(); return; }
        _phase = _clock.Elapsed.TotalSeconds * 6;
        if (!IsRefreshing)
        {
            _settle = Math.Max(0, 1 - _clock.Elapsed.TotalSeconds / .24);
            if (_settle <= 0) { StopMotion(); return; }
        }
        InvalidateVisual();
    }
    private void UpdateHint()
    {
        AutomationProperties.SetName(this, PullHint);
        ToolTip.SetTip(this, PullHint + PullText("trello.pull.refreshHintSuffix", " · or use the Refresh button"));
        InvalidateVisual();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && _pointer != null) { Reset(); e.Handled = true; }
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_pointer != null || !TrelloSakugaBeat.Active || IsRefreshing || !IsEffectivelyEnabled ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Command?.CanExecute(null) != true) return;
        Focus();
        _pointer = e.Pointer; _start = e.GetPosition(TopLevel.GetTopLevel(this)).Y;
        e.Pointer.Capture(this); e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_pointer != e.Pointer) return;
        if (!TrelloSakugaBeat.Active || IsRefreshing || !IsEffectivelyEnabled) { Reset(); return; }
        var dy = Math.Clamp(e.GetPosition(TopLevel.GetTopLevel(this)).Y - _start, 0, 118);
        // Upstream resistance: increasingly thin waist, then restrained over-pull.
        _pull = dy < 72 ? dy : 72 + (dy - 72) * .48;
        Height = TrelloSakugaBeat.Motion ? 18 + Math.Min(18, _pull * .28) : 18;
        UpdateHint(); e.Handled = true;
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_pointer != e.Pointer) return;
        bool armed = e.GetPosition(TopLevel.GetTopLevel(this)).Y - _start >= Threshold;
        Reset(); e.Handled = true;
        if (armed && !IsRefreshing && IsEffectivelyVisible && IsEffectivelyEnabled && TrelloSakugaBeat.Active && Command?.CanExecute(null) == true)
        {
            // The shared IsRefreshing binding drives the visual; never simulate completion.
            Command.Execute(null);
        }
    }
    private void Reset()
    {
        var pointer = _pointer; _pointer = null; _pull = 0; Height = 18; UpdateHint();
        if (pointer?.Captured == this) pointer.Capture(null);
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { Reset(); base.OnPointerCaptureLost(e); }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); SyncMotion(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { Reset(); StopMotion(); base.OnDetachedFromVisualTree(e); }

    public override void Render(DrawingContext ctx)
    {
        if (!TrelloSakugaBeat.Active) return;
        ctx.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var ink = this.FindResource("SakugaInkBrush") as IBrush ?? this.FindResource("TextPrimaryBrush") as IBrush ?? Brushes.Navy;
        var paper = this.FindResource("SakugaPaperBrush") as IBrush ?? Brushes.White;
        var shade = this.FindResource("SakugaShadowBrush") as IBrush ?? Brushes.Lavender;
        var x = Bounds.Width / 2;
        var busy = IsRefreshing || _settle > 0;
        if (_pull == 0 && !busy)
        {
            // A small handle, no permanent droop or duplicate status text.
            using var opacity = ctx.PushOpacity(.48);
            ctx.DrawLine(new Pen(ink, 2, lineCap: PenLineCap.Round), new Point(x - 12, 9), new Point(x + 12, 9));
            return;
        }
        // Reserve the whole animation in the existing grip; button/auto refresh never
        // expands the list, and droplets cannot overlap the first card at narrow widths.
        double scale = Math.Min(1, Math.Max(0, (Bounds.Width - 8) / 56));
        using var fit = ctx.PushTransform(Matrix.CreateTranslation(-x, 0) * Matrix.CreateScale(scale, 1) * Matrix.CreateTranslation(x, 0));
        var amplitude = TrelloSakugaBeat.Motion ? (IsRefreshing ? 1 : _settle) : 0;
        var wave = Math.Sin(_phase) * amplitude;
        var bottom = Math.Max(9, Bounds.Height - 8);
        var mid = (6 + bottom) / 2;
        var progress = Math.Clamp(_pull / 84, 0, 1);
        var neck = busy ? 5 + wave * 2 : 10 - 7 * Math.Pow(progress, 1.18);
        // One uninterrupted contour, navy outline, offset shadow and cel crescent.
        // No interior dividing stroke at either connection to the liquid waist.
        var skin = new StreamGeometry();
        using (var g = skin.Open())
        {
            g.BeginFigure(new Point(x - 17, 3), true);
            g.QuadraticBezierTo(new Point(x, 2 - wave), new Point(x + 17, 3));
            g.QuadraticBezierTo(new Point(x + 21, 3), new Point(x + 18, 6));
            g.CubicBezierTo(new Point(x + 12, 6), new Point(x + neck, mid - 2), new Point(x + neck, mid));
            g.CubicBezierTo(new Point(x + neck, mid + 2), new Point(x + 12, bottom), new Point(x + 18, bottom));
            g.QuadraticBezierTo(new Point(x + 21, bottom + 3), new Point(x + 17, bottom + 3));
            g.QuadraticBezierTo(new Point(x, bottom + 4 + wave), new Point(x - 17, bottom + 3));
            g.QuadraticBezierTo(new Point(x - 21, bottom + 3), new Point(x - 18, bottom));
            g.CubicBezierTo(new Point(x - 12, bottom), new Point(x - neck, mid + 2), new Point(x - neck, mid));
            g.CubicBezierTo(new Point(x - neck, mid - 2), new Point(x - 12, 6), new Point(x - 18, 6));
            g.QuadraticBezierTo(new Point(x - 21, 3), new Point(x - 17, 3));
            g.EndFigure(true);
        }
        using (ctx.PushTransform(Matrix.CreateTranslation(2, 2))) ctx.DrawGeometry(shade, null, skin);
        ctx.DrawGeometry(shade, null, skin);
        using (ctx.PushGeometryClip(skin))
        using (ctx.PushTransform(Matrix.CreateTranslation(-3, -1))) ctx.DrawGeometry(paper, null, skin);
        ctx.DrawGeometry(null, new Pen(ink, 1.5), skin);
        if (busy)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var y = 8 + Math.Sin(_phase + side * 1.6) * 3 * amplitude;
                ctx.DrawEllipse(paper, new Pen(ink, 1), new Point(x + side * 25, y), 1.5, 2);
            }
            return;
        }
        // Reduced motion retains threshold feedback, but neither expands nor schedules frames.
        var pen = new Pen(_pull >= Threshold ? shade : ink, 1.6);
        ctx.DrawLine(pen, new Point(x - 4, bottom - 1), new Point(x, bottom + 1));
        ctx.DrawLine(pen, new Point(x, bottom + 1), new Point(x + 4, bottom - 1));
    }
}
