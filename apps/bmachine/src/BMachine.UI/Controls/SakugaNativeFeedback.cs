using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;

namespace BMachine.UI.Controls;

/// <summary>One bounded non-interactive landing per layer. Tabs have wedges/dust, NOT
/// lettering (tabs/tabs.js). Slider shu belongs to fast user gestures, not bound values.</summary>
public sealed class SakugaNativeFeedback : Control
{
    public static readonly AttachedProperty<bool> EnabledProperty = AvaloniaProperty.RegisterAttached<SakugaNativeFeedback, Control, bool>("Enabled");
    private static readonly AttachedProperty<double> StartValueProperty = AvaloniaProperty.RegisterAttached<SakugaNativeFeedback, Slider, double>("StartValue");
    private static readonly AttachedProperty<long> StartTimeProperty = AvaloniaProperty.RegisterAttached<SakugaNativeFeedback, Slider, long>("StartTime");
    public static bool GetEnabled(Control c) => c.GetValue(EnabledProperty);
    public static void SetEnabled(Control c, bool value) => c.SetValue(EnabledProperty, value);
    static SakugaNativeFeedback() => EnabledProperty.Changed.AddClassHandler<Control>((c, _) =>
    {
        if (c is Button oldButton) oldButton.Click -= CopyClicked;
        if (c is MenuItem) c.RemoveHandler(MenuItem.ClickEvent, CopyClicked);
        c.PropertyChanged -= Changed;
        c.DetachedFromVisualTree -= Detached;
        c.RemoveHandler(PointerPressedEvent, Pressed);
        c.RemoveHandler(PointerReleasedEvent, Released);
        if (GetEnabled(c))
        {
            c.PropertyChanged += Changed; c.DetachedFromVisualTree += Detached;
            if (c is Button button) button.Click += CopyClicked;
            // Observe native leaf activation without handling it or replacing its command.
            if (c is MenuItem) c.AddHandler(MenuItem.ClickEvent, CopyClicked, RoutingStrategies.Bubble, true);
            if (c is Slider)
            {
                c.AddHandler(PointerPressedEvent, Pressed, RoutingStrategies.Tunnel, true);
                c.AddHandler(PointerReleasedEvent, Released, RoutingStrategies.Bubble, true);
            }
        }
        else { if (c is Slider s) s.ClearValue(StartTimeProperty); Cancel(c); }
    });
    private static void CopyClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control b || b is not (Button or MenuItem) || !ReferenceEquals(e.Source, b) || !b.Classes.Contains("sakugaNativeCopy")) return;
        // ContextMenu's native popup is destroyed on activation. Anchor clipboard
        // intent on its actual owner so the bounded beat survives that native close.
        var menu = b is MenuItem ? b.GetLogicalAncestors().OfType<ContextMenu>().FirstOrDefault() : null;
        var target = menu?.PlacementTarget ?? (menu?.Parent as Popup)?.PlacementTarget ?? b;
        SakugaControlBeat.Word(target, "kasha"); // activation beat, never a clipboard success receipt
    }
    private static void Pressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Slider s || !e.GetCurrentPoint(s).Properties.IsLeftButtonPressed) return;
        s.SetValue(StartValueProperty, s.Value); s.SetValue(StartTimeProperty, Stopwatch.GetTimestamp());
    }
    private static void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is not Slider s || e.InitialPressMouseButton != MouseButton.Left) return;
        long start = s.GetValue(StartTimeProperty); s.ClearValue(StartTimeProperty);
        if (start == 0 || s.Maximum <= s.Minimum) return;
        double elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
        double distance = Math.Abs(s.Value - s.GetValue(StartValueProperty)) / (s.Maximum - s.Minimum);
        if (elapsed < .6 && distance > .15)
        {
            SakugaControlBeat.Word(s, "shu"); Start(s, true);
        }
    }
    private static void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (sender is TabControl { SelectedIndex: >= 0 } tabs && e.Property == SelectingItemsControl.SelectedIndexProperty && e.OldValue is int old && old >= 0 && !Equals(e.OldValue, e.NewValue))
        {
            // Anchor the decoration on the selected native header, not the panel body.
            var header = tabs.ContainerFromIndex(tabs.SelectedIndex) as TabItem ?? tabs.SelectedItem as TabItem;
            if (header != null) Start(header, false);
        }
    }
    private static void Detached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not Control c) return;
        if (c is Slider s) s.ClearValue(StartTimeProperty);
        Cancel(c);
    }
    private static void Cancel(Control c)
    {
        var beat = AdornerLayer.GetAdornerLayer(c)?.Children.OfType<SakugaNativeFeedback>().FirstOrDefault();
        if (beat?._target == c || c is TabControl && beat?._target is TabItem) beat?.End();
    }
    private Control? _target;
    private AdornerLayer? _layer;
    private bool _crescent;
    private readonly Stopwatch _clock = new();
    private static void Start(Control target, bool crescent)
    {
        if (!SakugaControlBeat.Allowed(target) || AdornerLayer.GetAdornerLayer(target) is not { } layer) return;
        var beat = layer.Children.OfType<SakugaNativeFeedback>().FirstOrDefault();
        if (beat == null) { beat = new SakugaNativeFeedback { IsHitTestVisible = false }; layer.Children.Add(beat); }
        beat._target = target; beat._layer = layer; beat._crescent = crescent; beat._clock.Restart();
        AdornerLayer.SetAdornedElement(beat, target); SakugaScheduler.Add(beat.Tick); beat.InvalidateVisual();
    }
    private void Tick()
    {
        if (_target == null || !SakugaControlBeat.Allowed(_target) || _clock.Elapsed.TotalMilliseconds >= 320) End(); else InvalidateVisual();
    }
    private void End() { SakugaScheduler.Remove(Tick); _target = null; _layer?.Children.Remove(this); _layer = null; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { SakugaScheduler.Remove(Tick); _target = null; _layer = null; base.OnDetachedFromVisualTree(e); }
    public override void Render(DrawingContext dc)
    {
        if (_target == null || !SakugaControlBeat.Allowed(_target)) return;
        var ink = _target.FindResource("SakugaInkBrush") as IBrush ?? Brushes.Black;
        var paper = _target.FindResource("SakugaPaperBrush") as IBrush ?? Brushes.White;
        var accent = _target.FindResource("AccentColorBrush") as IBrush ?? ink;
        double p = Math.Clamp(_clock.Elapsed.TotalMilliseconds / 320, 0, 1), x = Bounds.Width / 2;
        if (_target is Slider s) x = Math.Clamp((s.Value - s.Minimum) / Math.Max(1, s.Maximum - s.Minimum), 0, 1) * Bounds.Width;
        using var opacity = dc.PushOpacity(1 - p);
        if (_crescent)
        {
            var path = new StreamGeometry(); using (var g = path.Open())
            {
                double y = Bounds.Height / 2;
                g.BeginFigure(new Point(x - 6, y - 10), true); g.QuadraticBezierTo(new Point(x + 24 + p * 14, y), new Point(x - 6, y + 10));
                g.QuadraticBezierTo(new Point(x + 9, y), new Point(x - 6, y - 10)); g.EndFigure(true);
            }
            dc.DrawGeometry(accent, null, path);
        }
        else for (int i = 0; i < 3; i++)
        {
            var v = new Vector(Math.Cos(-2.2 + i * .55), Math.Sin(-2.2 + i * .55));
            var a = new Point(x, 6) + v * (3 + p * 5); dc.DrawLine(new Pen(accent, 2), a, a + v * 9);
        }
        for (int i = 0; i < 3; i++) dc.DrawEllipse(paper, new Pen(ink, 1), new Point(x - 12 - i * 5 - p * 6, Bounds.Height - 3 - i * 2), 3 + p * 2, 2 + p);
    }
}
