using System.Diagnostics;
using System.Reactive.Subjects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BMachine.UI.Controls;

/// <summary>Draws the paper behind existing radio tabs; it does not own input or selection.</summary>
public sealed class SakugaTabRail : Border
{
    private readonly TabRailPaint _paint;
    public SakugaTabRail() => _paint = new(this);
    protected override Type StyleKeyOverride => typeof(Border);

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        if (SakugaTabChrome.GetEnabled(this)) _paint.Arrange(size, Child);
        return size;
    }

}

/// <summary>Horizontal items host for native selectors, retaining their item containers and keyboard routing.</summary>
public sealed class SakugaTabStack : StackPanel
{
    private readonly TabRailPaint _paint;
    public SakugaTabStack() => _paint = new(this);
    protected override Type StyleKeyOverride => typeof(StackPanel);

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        if (SakugaTabChrome.GetEnabled(this)) _paint.Arrange(size, this);
        return size;
    }

}

public enum SakugaTabCue { None, Hover, Press, Focus }

public sealed class SakugaTabChrome : AvaloniaObject
{
    public static readonly AttachedProperty<bool> EnabledProperty = AvaloniaProperty.RegisterAttached<SakugaTabChrome, Control, bool>("Enabled");
    public static readonly AttachedProperty<IBrush?> PaperProperty = AvaloniaProperty.RegisterAttached<SakugaTabChrome, Control, IBrush?>("Paper");
    public static readonly AttachedProperty<IBrush?> InkProperty = AvaloniaProperty.RegisterAttached<SakugaTabChrome, Control, IBrush?>("Ink");
    public static readonly AttachedProperty<IBrush?> ShadowProperty = AvaloniaProperty.RegisterAttached<SakugaTabChrome, Control, IBrush?>("Shadow");
    public static readonly AttachedProperty<IBrush?> AccentProperty = AvaloniaProperty.RegisterAttached<SakugaTabChrome, Control, IBrush?>("Accent");
    public static readonly AttachedProperty<SakugaTabCue> CueProperty = AvaloniaProperty.RegisterAttached<SakugaTabChrome, Control, SakugaTabCue>("Cue");
    public static bool GetEnabled(Control control) => control.GetValue(EnabledProperty);
    public static void SetEnabled(Control control, bool value) => control.SetValue(EnabledProperty, value);
    public static IBrush? GetPaper(Control control) => control.GetValue(PaperProperty);
    public static void SetPaper(Control control, IBrush? value) => control.SetValue(PaperProperty, value);
    public static IBrush? GetInk(Control control) => control.GetValue(InkProperty);
    public static void SetInk(Control control, IBrush? value) => control.SetValue(InkProperty, value);
    public static IBrush? GetShadow(Control control) => control.GetValue(ShadowProperty);
    public static void SetShadow(Control control, IBrush? value) => control.SetValue(ShadowProperty, value);
    public static IBrush? GetAccent(Control control) => control.GetValue(AccentProperty);
    public static void SetAccent(Control control, IBrush? value) => control.SetValue(AccentProperty, value);
    public static SakugaTabCue GetCue(Control control) => control.GetValue(CueProperty);
    public static void SetCue(Control control, SakugaTabCue value) => control.SetValue(CueProperty, value);
}

/// <summary>Paints behind native headers without owning their layout, input, or selection.</summary>
internal sealed class TabRailPaint
{
    private const double DurationMs = 220;
    private const double Lift = 5;
    private readonly Control _owner;
    private readonly List<Tab> _tabs = new(), _next = new();
    private readonly List<Row> _rows = new();
    private readonly BehaviorSubject<IBrush?> _brush = new(Brushes.Transparent);
    private IDisposable? _background, _outline, _sizing;
    private Size _size;
    private int _picked = -1;
    private Rect _from;
    private long _start;
    private bool _queued;
    private bool RoundedEnds => _owner.Classes.Contains("roundedSakugaRail");

    private record struct Tab(Control Control, Rect Bounds, int Row, double Left, double Right);
    private record struct Row(Rect Rail, int First, int End);

    internal TabRailPaint(Control owner)
    {
        _owner = owner;
        owner.PropertyChanged += OwnerChanged;
        owner.AttachedToVisualTree += (_, _) => Mount();
        owner.DetachedFromVisualTree += (_, _) => Unmount();
        owner.ResourcesChanged += (_, _) =>
        {
            if (_start == 0 || SakugaControlBeat.Allowed(_owner)) return;
            Stop(); Publish();
        };
    }

    internal void Arrange(Size size, Control? content)
    {
        _next.Clear();
        if (content != null) Collect(content, size);
        // Header layouts are in logical order, which may be reversed on screen in RTL.
        _next.Sort(static (a, b) =>
        {
            int row = Math.Round(a.Bounds.Top).CompareTo(Math.Round(b.Bounds.Top));
            return row != 0 ? row : a.Bounds.Left.CompareTo(b.Bounds.Left);
        });
        // Stable geometry does not restart or cancel a running transition.
        if (_size == size && _tabs.Count == _next.Count && SameSlots())
        {
            _next.Clear();
            return;
        }

        Reset();
        _tabs.AddRange(_next);
        _next.Clear();
        _size = size;
        for (int first = 0; first < _tabs.Count;)
        {
            var top = _tabs[first].Bounds.Top;
            int end = first + 1;
            while (end < _tabs.Count && _tabs[end].Bounds.Top - top < 2) end++;
            bool roundedEnds = RoundedEnds;
            double left = roundedEnds ? Math.Max(1, _tabs[first].Bounds.Left - 1)
                : _owner is Border ? 1 : Math.Max(.75, _tabs[first].Bounds.Left + .75);
            double right = Math.Min(size.Width - 1, roundedEnds ? _tabs[end - 1].Bounds.Right + 1
                : _owner is Border ? size.Width - 1 : _tabs[end - 1].Bounds.Right);
            double bottom = 0;
            for (int i = first; i < end; i++) bottom = Math.Max(bottom, _tabs[i].Bounds.Bottom);
            bottom = Math.Min(size.Height - 1.25, bottom);
            double raised = Math.Max(.75, top + .75);
            double railTop = raised + Lift;
            if (right - left >= 4 && bottom - railTop >= 6)
            {
                var rail = new Rect(left, railTop, right - left, bottom - railTop);
                for (int i = first; i < end; i++)
                {
                    double next = i + 1 == end ? right : (_tabs[i].Bounds.Right + _tabs[i + 1].Bounds.Left) / 2;
                    next = Math.Clamp(next, left, right);
                    _tabs[i] = _tabs[i] with { Row = _rows.Count, Left = left, Right = next };
                    left = next;
                }
                _rows.Add(new(rail, first, end));
            }
            first = end;
        }
        foreach (var tab in _tabs) tab.Control.PropertyChanged += TabChanged;
        _picked = FindPicked();
        Publish();
    }

    private bool SameSlots()
    {
        for (int i = 0; i < _tabs.Count; i++)
            if (_tabs[i].Control != _next[i].Control || _tabs[i].Bounds != _next[i].Bounds) return false;
        return true;
    }

    private void Mount()
    {
        if (_background != null || !SakugaTabChrome.GetEnabled(_owner) || _owner.GetVisualRoot() == null) return;
        if (_owner is Border border)
        {
            // Suppress only native border paint, not its permanent layout inset or the original resources.
            _outline = border.SetValue(Border.BorderBrushProperty, Brushes.Transparent, BindingPriority.Animation);
            _sizing = border.SetValue(Border.BackgroundSizingProperty, BackgroundSizing.OuterBorderEdge, BindingPriority.Animation);
        }
        var property = _owner is Border ? Border.BackgroundProperty : Panel.BackgroundProperty;
        _background = _owner.Bind(property, _brush, BindingPriority.Animation);
        _owner.InvalidateArrange();
    }

    private void Unmount()
    {
        Reset(); _size = default;
        var background = _background; var outline = _outline; var sizing = _sizing;
        _background = _outline = _sizing = null;
        background?.Dispose(); outline?.Dispose(); sizing?.Dispose();
        _brush.OnNext(Brushes.Transparent);
    }

    private void Collect(Control control, Size size)
    {
        if (!control.IsVisible) return;
        if (control is RadioButton or TabItem or TabStripItem or ListBoxItem)
        {
            if (control.TranslatePoint(default, _owner) is { } point)
            {
                var rect = new Rect(point, control.Bounds.Size);
                if (rect.Intersects(new Rect(size)) && rect.Width > 1 && rect.Height > 1)
                    _next.Add(new(control, rect, -1, 0, 0));
            }
        }
        else if (control is Panel panel)
            foreach (var child in panel.Children) Collect(child, size);
    }

    private void OwnerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == SakugaTabChrome.EnabledProperty)
        {
            if (SakugaTabChrome.GetEnabled(_owner)) Mount(); else Unmount();
        }
        else if (e.Property == SakugaTabChrome.PaperProperty || e.Property == SakugaTabChrome.InkProperty ||
                 e.Property == SakugaTabChrome.ShadowProperty || e.Property == SakugaTabChrome.AccentProperty)
            Publish();
        else if (e.Property == Visual.IsVisibleProperty && !_owner.IsVisible)
        {
            Stop();
        }
    }

    private void TabChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == SakugaTabChrome.CueProperty) Publish();
        if ((e.Property != ToggleButton.IsCheckedProperty && e.Property != SelectingItemsControl.IsSelectedProperty) || _queued) return;
        // The native selector can clear the old item before setting the new one.
        _queued = true;
        Dispatcher.UIThread.Post(UpdateSelection);
    }

    private int FindPicked() => _tabs.FindIndex(t => t.Row >= 0 && (t.Control is RadioButton r
        ? r.IsChecked == true : SelectingItemsControl.GetIsSelected(t.Control)));

    private void UpdateSelection()
    {
        _queued = false;
        var picked = FindPicked();
        if (picked == _picked) return;
        var now = Stopwatch.GetTimestamp();
        if (picked >= 0 && _picked >= 0 && _tabs[picked].Row == _tabs[_picked].Row && SakugaControlBeat.Allowed(_owner))
        {
            _from = Pose(now, out _);
            _start = now;
            SakugaScheduler.Add(Tick);
        }
        else Stop(); // A wrapped selection snaps between rails; never fly across the row gap.
        _picked = picked;
        Publish();
    }

    private Rect Target(int index)
    {
        var tab = _tabs[index]; var rail = _rows[tab.Row].Rail;
        var inset = RoundedEnds ? 0 : .75;
        var left = Math.Max(rail.Left + inset, tab.Left);
        var right = Math.Min(rail.Right - inset, tab.Right);
        return new Rect(left, rail.Top - Lift, Math.Max(0, right - left), rail.Height + Lift - .65);
    }

    private Rect Pose(long now, out double progress)
    {
        var dest = Target(_picked);
        if (_start == 0) { progress = 1; return dest; }
        progress = Math.Clamp(Stopwatch.GetElapsedTime(_start, now).TotalMilliseconds / DurationMs, 0, 1);
        double t = 1 - Math.Pow(1 - progress, 3);
        var rail = _rows[_tabs[_picked].Row].Rail;
        double stretch = Math.Sin(progress * Math.PI) * Math.Min(9, Math.Abs(dest.X - _from.X) * .16);
        double x = _from.Left + (dest.Left - _from.Left) * t;
        double right = _from.Right + (dest.Right - _from.Right) * t;
        if (_from.Left < dest.Left) x -= stretch; else right += stretch;
        var inset = RoundedEnds ? 0 : .75;
        x = Math.Max(rail.Left + inset, x); right = Math.Min(rail.Right - inset, right);
        return new Rect(x, dest.Y, Math.Max(0, right - x), dest.Height);
    }

    private void Tick()
    {
        if (!SakugaControlBeat.Allowed(_owner) || Stopwatch.GetElapsedTime(_start).TotalMilliseconds >= DurationMs) Stop();
        Publish();
    }

    private void Stop()
    {
        if (_start == 0) return;
        _start = 0;
        SakugaScheduler.Remove(Tick);
    }

    private void Reset()
    {
        Stop();
        foreach (var tab in _tabs) tab.Control.PropertyChanged -= TabChanged;
        _tabs.Clear(); _rows.Clear(); _picked = -1;
    }

    private void Publish()
    {
        if (_background == null || _size.Width < 1 || _size.Height < 1) return;
        var drawing = new DrawingGroup();
        using (var context = drawing.Open()) Draw(context);
        // Avalonia's compositor caches a scene brush on first use. Publish a fresh,
        // complete drawing each time rather than mutating a referenced brush.
        _brush.OnNext(new DrawingBrush(drawing)
        {
            Stretch = Stretch.Fill, TileMode = TileMode.None,
            SourceRect = new RelativeRect(new Rect(_size), RelativeUnit.Absolute),
            DestinationRect = RelativeRect.Fill
        });
    }

    private void Draw(DrawingContext context)
    {
        if (_owner.GetValue(SakugaTabChrome.InkProperty) is not { } ink ||
            _owner.GetValue(SakugaTabChrome.PaperProperty) is not { } paper) return;
        var shadow = SakugaTabChrome.GetShadow(_owner);
        var accent = SakugaTabChrome.GetAccent(_owner) ?? ink;
        var pen = new Pen(ink, 1.5);
        var divider = new Pen(ink, 1);
        var now = Stopwatch.GetTimestamp();
        for (int ri = 0; ri < _rows.Count; ri++)
        {
            var (rail, first, end) = _rows[ri];
            var hasFlap = _picked >= first && _picked < end;
            double progress = 1;
            var flap = hasFlap ? Pose(now, out progress) : default;
            var radius = Math.Min(RoundedEnds ? 8 : 5, rail.Height / 2);
            if (RoundedEnds && hasFlap && flap.Width >= 3)
            {
                var outline = JoinedRail(rail, flap, radius);
                if (shadow != null)
                {
                    using var offset = context.PushTransform(Matrix.CreateTranslation(.6, 1.15));
                    context.DrawGeometry(shadow, null, outline);
                }
                context.DrawGeometry(paper, pen, outline);
            }
            else
            {
                if (shadow != null) context.DrawRectangle(shadow, null, rail.Translate(new Vector(.6, 1.15)), radius, radius);
                context.DrawRectangle(paper, pen, rail, radius, radius);
            }
            for (int i = first + 1; i < end; i++)
            {
                var x = _tabs[i].Left;
                if (RoundedEnds && hasFlap && x > flap.Left + .1 && x < flap.Right - .1) continue;
                if (x > rail.Left + 1 && x < rail.Right - 1)
                    context.DrawLine(divider, new Point(x, RoundedEnds && hasFlap &&
                        (Math.Abs(x - flap.Left) < .1 || Math.Abs(x - flap.Right) < .1)
                        ? rail.Top - Lift / 2 : rail.Top + .5), new Point(x, rail.Bottom - .5));
            }

            if (hasFlap)
            {
                if (!RoundedEnds) DrawFlap(context, flap, paper, pen);
                // During travel: a short speed stroke behind the paper, inside this same rail.
                if (progress is > 0 and < .75)
                {
                    bool forward = _from.Left < _tabs[_picked].Left;
                    var edge = forward ? flap.Left : flap.Right;
                    var tail = Math.Clamp(edge + (forward ? -8 : 8), rail.Left + 2, rail.Right - 2);
                    if (Math.Abs(edge - tail) > 2)
                        context.DrawLine(new Pen(accent, 1), new Point(tail, rail.Bottom - 3), new Point(edge, rail.Bottom - 3));
                }
            }

            for (int i = first; i < end; i++)
            {
                var cue = SakugaTabChrome.GetCue(_tabs[i].Control);
                if (cue == SakugaTabCue.None) continue;
                double left = _tabs[i].Left + 3, right = _tabs[i].Right - 3;
                if (right - left < 6) continue;
                if (cue == SakugaTabCue.Focus)
                {
                    var ring = new Rect(left, rail.Top + 2.5, right - left, rail.Height - 5);
                    context.DrawRectangle(null, new Pen(accent, 1.25), ring, 3, 3);
                }
                else
                {
                    var x = (left + right) / 2;
                    var halfWidth = Math.Min((right - left) / 2, cue == SakugaTabCue.Press ? 6 : 4);
                    context.DrawLine(new Pen(accent, 1.25), new Point(x - halfWidth, rail.Bottom - 3), new Point(x + halfWidth, rail.Bottom - 3));
                }
            }
        }
    }

    private static StreamGeometry JoinedRail(Rect rail, Rect flap, double radius)
    {
        // Stroke the silhouette once: overlapping two outlines leaves a sliver at
        // the ends even after motion settles. Blend each shoulder into that end.
        (double Arc, double Y, double Start, double End) Shoulder(double gap)
        {
            var blend = Math.Clamp(gap / radius, 0, 1);
            var arc = Math.Min(radius, Math.Max(radius - gap, gap / 2));
            var start = Math.Max(arc, gap - 4);
            return (arc, flap.Top + Lift * blend, start, Math.Max(start, gap + Math.Min(4, flap.Width / 3) * blend));
        }

        var l = Shoulder(flap.Left - rail.Left);
        var r = Shoulder(rail.Right - flap.Right);
        var left = rail.Left;
        var right = rail.Right;
        var bottom = rail.Bottom;
        var path = new StreamGeometry();
        using (var g = path.Open())
        {
            g.BeginFigure(new Point(left + radius, bottom), true);
            g.QuadraticBezierTo(rail.BottomLeft, new Point(left, bottom - radius));
            g.LineTo(new Point(left, l.Y + l.Arc));
            g.QuadraticBezierTo(new Point(left, l.Y), new Point(left + l.Arc, l.Y));
            g.LineTo(new Point(left + l.Start, l.Y));
            g.CubicBezierTo(new Point(left + (l.Start + l.End) / 2, l.Y),
                new Point(left + (l.Start + l.End) / 2, flap.Top), new Point(left + l.End, flap.Top));
            g.LineTo(new Point(right - r.End, flap.Top));
            g.CubicBezierTo(new Point(right - (r.Start + r.End) / 2, flap.Top),
                new Point(right - (r.Start + r.End) / 2, r.Y), new Point(right - r.Start, r.Y));
            g.LineTo(new Point(right - r.Arc, r.Y));
            g.QuadraticBezierTo(new Point(right, r.Y), new Point(right, r.Y + r.Arc));
            g.LineTo(new Point(right, bottom - radius));
            g.QuadraticBezierTo(rail.BottomRight, new Point(right - radius, bottom));
            g.EndFigure(true);
        }
        return path;
    }

    private static void DrawFlap(DrawingContext context, Rect rect, IBrush paper, Pen ink)
    {
        if (rect.Width < 3) return;
        double r = Math.Min(5, rect.Width / 3);
        var path = new StreamGeometry();
        using (var g = path.Open())
        {
            g.BeginFigure(rect.BottomLeft, true);
            g.LineTo(new Point(rect.Left, rect.Top + r));
            g.QuadraticBezierTo(rect.TopLeft, new Point(rect.Left + r, rect.Top));
            g.LineTo(new Point(rect.Right - r, rect.Top));
            g.QuadraticBezierTo(rect.TopRight, new Point(rect.Right, rect.Top + r));
            g.LineTo(rect.BottomRight);
            g.EndFigure(false); // Fill is implicitly closed, the only un-stroked side is the shared baseline.
        }
        context.DrawGeometry(paper, ink, path);
    }
}
