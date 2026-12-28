// Native adaptations of sakuga-vfx slider, tabs, segmented and popover (MIT).
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace BMachine.UI.Controls;

/// <summary>One transient non-input painting per layer. No native selection, bounds,
/// transform, popup lifetime or range value is ever animated.</summary>
public sealed class SakugaTravel : Control
{
    public static readonly AttachedProperty<bool> EnabledProperty = AvaloniaProperty.RegisterAttached<SakugaTravel, Control, bool>("Enabled");
    public static readonly AttachedProperty<string> UnitProperty = AvaloniaProperty.RegisterAttached<SakugaTravel, Slider, string>("Unit", "");
    public static string GetUnit(Slider s) => s.GetValue(UnitProperty);
    public static void SetUnit(Slider s, string value) => s.SetValue(UnitProperty,value);
    public static readonly AttachedProperty<bool> SelectedProperty = AvaloniaProperty.RegisterAttached<SakugaTravel, Control, bool>("Selected");
    public static bool GetEnabled(Control c) => c.GetValue(EnabledProperty);
    public static void SetEnabled(Control c, bool v) => c.SetValue(EnabledProperty, v);
    public static bool GetSelected(Control c) => c.GetValue(SelectedProperty);
    public static void SetSelected(Control c, bool v) => c.SetValue(SelectedProperty, v);

    private sealed class Selection { internal WeakReference<Control>? Previous; }
    private static readonly ConditionalWeakTable<Visual, Selection> Selections = new();
    static SakugaTravel()
    {
        EnabledProperty.Changed.AddClassHandler<Control>((c, _) =>
        {
            c.Loaded -= OpenMenu;
            c.RemoveHandler(PointerPressedEvent, Press);
            if (!GetEnabled(c)) { Current(c)?.End(); return; }
            if (c is Slider) c.AddHandler(PointerPressedEvent, Press, RoutingStrategies.Tunnel, true);
            else { c.Loaded += OpenMenu; if (c.IsLoaded) OpenMenu(c, null); }
        });
        SelectedProperty.Changed.AddClassHandler<Control>((c, _) =>
        {
            c.Loaded -= Select;
            if (GetSelected(c)) { c.Loaded += Select; if (c.IsLoaded) Select(c, null); }
            else Current(c)?.End();
        });
    }
    private static void Select(object? sender, RoutedEventArgs? e)
    {
        if (sender is not Control c || !c.IsEffectivelyVisible) return;
        var group = c is RadioButton ? c.GetVisualParent() : c.FindAncestorOfType<ItemsControl>();
        if (group == null) return;
        var selection = Selections.GetOrCreateValue(group);
        Control? old = null; selection.Previous?.TryGetTarget(out old);
        selection.Previous = new(c);
        if (old == null || old == c || !old.IsEffectivelyVisible || old.Bounds.Width <= 0 || c.Bounds.Width <= 0 ||
            (old is RadioButton a && c is RadioButton b && a.GroupName != b.GroupName) || old.TranslatePoint(default, c) is not { } origin) return;
        if (Begin(c, c is RadioButton ? Kind.Segment : Kind.Tab) is { } fx) fx._from = new Rect(origin, old.Bounds.Size);
    }
    private static void OpenMenu(object? sender, RoutedEventArgs? e) { if (sender is Control c) Begin(c, Kind.Roll); }
    private static void Press(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Slider { Orientation: Orientation.Horizontal } s || !e.GetCurrentPoint(s).Properties.IsLeftButtonPressed ||
            s.GetVisualDescendants().OfType<Thumb>().FirstOrDefault() is not { } thumb || thumb.Bounds.Width <= 0 ||
            thumb.TranslatePoint(new Rect(thumb.Bounds.Size).Center, s) is not { } center || Begin(s, Kind.Range) is not { } fx) return;
        fx._thumb = thumb; fx._x = center.X; fx._pointer = e.Pointer;
        // Opacity does not participate in hit testing. Disposing this priority binding
        // restores any underlying style/local value, even if it changed mid-gesture.
        fx._hide = thumb.Bind(OpacityProperty, new Binding { Source = 0d, Priority = BindingPriority.Animation });
        s.AddHandler(PointerReleasedEvent, fx.Release, RoutingStrategies.Tunnel, true);
        s.AddHandler(PointerCaptureLostEvent, fx.CaptureLost, RoutingStrategies.Bubble, true);
        s.PropertyChanged += fx.RangeChanged;
    }
    private enum Kind { Range, Tab, Segment, Roll }
    private static SakugaTravel? Current(Control c) => AdornerLayer.GetAdornerLayer(c)?.Children.OfType<SakugaTravel>().FirstOrDefault(x => x._target == c);
    private static SakugaTravel? Begin(Control c, Kind kind)
    {
        if (!SakugaControlBeat.Allowed(c) || AdornerLayer.GetAdornerLayer(c) is not { } layer) return null;
        layer.Children.OfType<SakugaTravel>().FirstOrDefault()?.End();
        var fx = new SakugaTravel { IsHitTestVisible = false, _target = c, _kind = kind, _layer = layer };
        AdornerLayer.SetAdornedElement(fx, TopLevel.GetTopLevel(c)!); AdornerLayer.SetIsClipEnabled(fx, false); layer.Children.Add(fx);
        c.DetachedFromVisualTree += fx.Detached; c.ResourcesChanged += fx.ResourceChange;
        fx.Wake(); return fx;
    }
    private Control? _target;
    private AdornerLayer? _layer;
    private Thumb? _thumb;
    private IPointer? _pointer;
    private IDisposable? _hide;
    private Kind _kind;
    private Rect _from;
    private static readonly IBrush[] Cels = { new SolidColorBrush(Color.Parse("#e3e0ff")).ToImmutable(),
        new SolidColorBrush(Color.Parse("#c5c0ff")).ToImmutable(), new SolidColorBrush(Color.Parse("#9892f7")).ToImmutable() };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _x, _v, _last, _age;
    private bool _braked, _awake;
    private void Wake() { if (_awake) return; _awake = true; _last = _clock.Elapsed.TotalSeconds; SakugaScheduler.Add(Tick); }
    private void Rest() { _awake = false; SakugaScheduler.Remove(Tick); }
    private void Release(object? sender, PointerReleasedEventArgs e) { if (e.Pointer == _pointer) End(); }
    private void CaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (e.Pointer == _pointer && e.Pointer.Captured != _target &&
            !(e.Pointer.Captured is Visual v && v.GetVisualAncestors().Contains(_target))) End();
    }
    private void RangeChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_target == null) return;
        if (!SakugaControlBeat.Allowed(_target)) { End(); return; }
        if (e.Property == Slider.ValueProperty || e.Property == BoundsProperty) Wake();
    }
    private void Detached(object? sender, VisualTreeAttachmentEventArgs e) => End();
    private void ResourceChange(object? sender, EventArgs e) { if (_target != null && !SakugaControlBeat.Allowed(_target)) End(); }
    private void End() { Cleanup(); _layer?.Children.Remove(this); _layer = null; }
    private void Cleanup()
    {
        Rest();
        var hide = _hide; _hide = null;
        if (_target is { } c) { c.DetachedFromVisualTree -= Detached; c.ResourcesChanged -= ResourceChange;
            c.RemoveHandler(PointerReleasedEvent, Release); c.RemoveHandler(PointerCaptureLostEvent, CaptureLost); c.PropertyChanged -= RangeChanged; }
        _target = null; _thumb = null; _pointer = null;
        // Binding disposal can synchronously notify observers. Clear state and
        // unsubscribe first so reentrant cleanup cannot dispose the binding again.
        hide?.Dispose();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { Cleanup(); base.OnDetachedFromVisualTree(e); }
    internal void Tick() => Advance(_clock.Elapsed.TotalSeconds);
    internal void Advance(double elapsed)
    {
        if (_target == null || !SakugaControlBeat.Allowed(_target)) { End(); return; }
        _age = elapsed;
        if (_kind == Kind.Range && _thumb != null && _thumb.TranslatePoint(new Rect(_thumb.Bounds.Size).Center, _target) is { } dest)
        {
            double dt = Math.Clamp(_age - _last, 0, .08);
            for (int i = 0, n = (int)Math.Ceiling(dt / .008); i < n; i++)
            { var h = dt / n; _v += (420 * (dest.X - _x) - 30 * _v) * h; _x += _v * h; }
            if (Math.Abs(_x - dest.X) < .1 && Math.Abs(_v) < 1) { _x = dest.X; _v = 0; Rest(); }
        }
        else if (_age >= .40) { End(); return; }
        else if (_kind == Kind.Segment && !_braked && _age >= .172) { _braked = true; SakugaControlBeat.Word(_target, "kyu"); }
        _last = _age; InvalidateVisual();
    }
    public override void Render(DrawingContext dc)
    {
        if (_target == null || !SakugaControlBeat.Allowed(_target)) return;
        if (_target.TranslatePoint(default, this) is not { } origin) return;
        using var placement = dc.PushTransform(Matrix.CreateTranslation(origin.X, origin.Y));
        var size = _target.Bounds.Size;
        IBrush Brush(string key, IBrush fallback) => _target.FindResource(key) as IBrush ?? fallback;
        var ink = Brush("SakugaInkBrush", Brushes.Black); var paper = Brush("SakugaPaperBrush", Brushes.White);
        var accent = Brush("AccentColorBrush", ink); var pen = new Pen(ink, 1.5);
        if (_kind == Kind.Range && _target is Slider s && _thumb != null)
        {
            var cy = _thumb.TranslatePoint(new Rect(_thumb.Bounds.Size).Center, s)?.Y ?? size.Height / 2;
            var radius = Math.Max(3, Math.Min(_thumb.Bounds.Width, _thumb.Bounds.Height) / 2);
            var stretch = 1 + Math.Min(.7, Math.Abs(_v) / 700);
            dc.DrawEllipse(paper, pen, new Point(_x, cy), radius * stretch, radius / Math.Sqrt(stretch));
            var text = new FormattedText(s.Value.ToString("0.##", CultureInfo.CurrentCulture) + GetUnit(s), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI", weight: FontWeight.Bold), 12, ink);
            var tag = new Rect(_x - text.Width / 2 - 5, cy - radius - text.Height - 9, text.Width + 10, text.Height + 4);
            using var tilt = dc.PushTransform(Matrix.CreateTranslation(-_x, -cy) * Matrix.CreateRotation(Math.Clamp(-_v / 3000, -.24, .24)) * Matrix.CreateTranslation(_x, cy));
            dc.DrawLine(pen, new Point(_x, tag.Bottom), new Point(_x, tag.Bottom + 4)); dc.DrawRectangle(paper, pen, tag, 4, 4);
            dc.DrawText(text, tag.TopLeft + new Vector(5, 2)); return;
        }
        if (_kind == Kind.Roll)
        {
            double p = Math.Clamp(_age / .34, 0, 1), y = size.Height * p * p * (3 - 2 * p);
            using var fade = dc.PushOpacity(1 - p);
            var roller = new Rect(2, y, Math.Max(0, size.Width - 4), 5 + 3 * (1 - p));
            dc.DrawRectangle(paper, pen, roller, 3, 3); dc.DrawLine(new Pen(accent, 1), new(5, y + 2), new(Math.Max(5, size.Width - 5), y + 2)); return;
        }
        // Outline the travelling face; leave native labels visible and stationary.
        double phase = Math.Clamp(_age / .24, 0, 1), travel = 1 - Math.Exp(-5 * phase) * Math.Cos(5 * phase);
        var dest = new Rect(size);
        Rect Face(double t, double lift = 0) => new(_from.X * (1 - t) + 1,
            _from.Y * (1 - t) + 1 - lift, Math.Max(2, _from.Width * (1 - t) + dest.Width * t - 2),
            Math.Max(2, _from.Height * (1 - t) + dest.Height * t - 2));
        if (_kind == Kind.Segment && _age is >= .072 and < .172)
        {
            for (int i = 0; i < 3; i++)
            {
                var cel = Face(i / 2d).Deflate(2);
                using var alpha = dc.PushOpacity(.39 + i * .10);
                dc.DrawRectangle(Cels[i], pen, cel, cel.Height / 2, cel.Height / 2);
            }
            return;
        }
        var face = Face(travel, _kind == Kind.Tab ? 3 + 2 * Math.Sin(phase * Math.PI) : 0);
        double angle = _kind == Kind.Segment && _age >= .172 ? Math.Sign(_from.X) * .28 * Math.Exp(-18 * (_age - .172)) : 0;
        using var fadeOut = dc.PushOpacity(Math.Clamp((.4 - _age) / .1, 0, 1));
        using var heel = dc.PushTransform(Matrix.CreateTranslation(-face.Center.X,-face.Bottom) * Matrix.CreateRotation(angle) * Matrix.CreateTranslation(face.Center.X,face.Bottom));
        double corner = _kind == Kind.Tab ? 5 : face.Height / 2;
        dc.DrawRectangle(null, pen, face, corner, corner);
        dc.DrawLine(new Pen(accent, 2.5), new(face.X + corner,face.Bottom), new(Math.Max(face.X + corner,face.Right - corner),face.Bottom));
    }
}