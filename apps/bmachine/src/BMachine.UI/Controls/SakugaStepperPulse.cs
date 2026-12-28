using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Services;

namespace BMachine.UI.Controls;

/// <summary>
/// Compact Kinetic Stepper: observes the native spin transaction, never input/value.
/// A class handler snapshots BEFORE NumericUpDown's instance Spin handler; Spinned
/// runs AFTER its accepted change. Binding reloads, typing and rejected bounds do
/// not launch a cap impact or lettering. One on-demand shared scheduler, no idle work.
/// </summary>
public sealed class SakugaStepperPulse : Control
{
    private static readonly ConditionalWeakTable<NumericUpDown, SakugaStepperPulse> Installed = new();
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<SakugaStepperPulse, NumericUpDown, bool>("Enabled");
    public static bool GetEnabled(NumericUpDown c) => c.GetValue(EnabledProperty);
    public static void SetEnabled(NumericUpDown c, bool value) => c.SetValue(EnabledProperty, value);
    private NumericUpDown? _owner;
    private AdornerLayer? _layer;
    private decimal? _before;
    private bool _armed;
    private readonly Stopwatch _clock = new();
    private IDisposable? _capBinding, _digitBinding;
    private readonly ScaleTransform _capScale = new(1,1);
    private readonly TranslateTransform _digitShift = new();
    private double _digitTravel;
    public int Direction { get; private set; }
    public int AcceptedSpins { get; private set; }
    public bool IsScheduled { get; private set; }
    public double Progress { get; private set; }
    public SakugaStepperPulse() { IsHitTestVisible = false; Focusable = false; }
    static SakugaStepperPulse()
    {
        EnabledProperty.Changed.AddClassHandler<NumericUpDown>((c, _) =>
        {
            c.AttachedToVisualTree -= Attach; c.DetachedFromVisualTree -= Detach;
            if (GetEnabled(c))
            {
                c.AttachedToVisualTree += Attach; c.DetachedFromVisualTree += Detach;
                if (c.GetVisualRoot() is not null) Install(c);
            }
            else Remove(c);
        });
        Spinner.SpinEvent.AddClassHandler<Spinner>((spinner, _) =>
        {
            if (spinner.FindAncestorOfType<NumericUpDown>() is { } owner && Installed.TryGetValue(owner, out var pulse))
            { pulse._before = owner.Value; pulse._armed = true; }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }
    private static void Attach(object? s, VisualTreeAttachmentEventArgs e) { if (s is NumericUpDown c) Install(c); }
    private static void Detach(object? s, VisualTreeAttachmentEventArgs e) { if (s is NumericUpDown c) Remove(c); }
    private static void Install(NumericUpDown c)
    {
        if (Installed.TryGetValue(c, out _) || AdornerLayer.GetAdornerLayer(c) is not { } layer) return;
        var pulse = new SakugaStepperPulse { _owner = c, _layer = layer };
        Installed.Add(c, pulse);
        AdornerLayer.SetAdornedElement(pulse, c); layer.Children.Add(pulse);
        c.Spinned += pulse.Spinned;
        c.ResourcesChanged += pulse.ResourcesChanged;
        c.PropertyChanged += pulse.OwnerChanged;
    }
    private static void Remove(NumericUpDown c)
    {
        if (!Installed.TryGetValue(c, out var pulse)) return;
        Installed.Remove(c); c.Spinned -= pulse.Spinned;
        c.ResourcesChanged -= pulse.ResourcesChanged; c.PropertyChanged -= pulse.OwnerChanged;
        pulse.Stop(); var layer = pulse._layer; pulse._layer = null; pulse._owner = null;
        layer?.Children.Remove(pulse);
    }
    private bool MotionAllowed => _owner is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }
        && TopLevel.GetTopLevel(_owner) is not Window { WindowState: WindowState.Minimized }
        && Application.Current?.Resources["SakugaEnabled"] is true
        && Application.Current.Resources["SakugaMotion"] is not "Off"
        && !SakugaMotionPolicy.IsReduced(Application.Current.Resources["SakugaReducedMotion"] is true);
    private void Spinned(object? s, SpinEventArgs e)
    {
        var armed = _armed; _armed = false;
        if (!armed || _owner is null || _before == _owner.Value) return;
        Direction = e.Direction == SpinDirection.Increase ? 1 : -1;
        AcceptedSpins++;
        if (!MotionAllowed) { Stop(); return; }
        ResetTransforms();
        var cap = FindCap();
        var face = cap?.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "PART_ContentPresenter");
        var text = _owner.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(c => c.Name == "PART_TextBox");
        var digit = text?.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault(c => c.Name == "PART_TextPresenter");
        if (face is not null) _capBinding = Compose(face,_capScale);
        if (digit is not null && text is not null)
        {
            _digitTravel = Math.Min(2,Math.Max(0,(text.Bounds.Height-digit.Bounds.Height)/2-1));
            _digitBinding = Compose(digit,_digitShift);
        }
        Progress = 0; Pose(); _clock.Restart(); IsScheduled = true;
        SakugaScheduler.Add(Tick); InvalidateVisual();
        SakugaWebInteraction.React(_owner, "kacha", false);
    }
    private void Tick()
    {
        if (!MotionAllowed || VisualRoot is null) { Stop(); return; }
        Progress = Math.Clamp(_clock.Elapsed.TotalSeconds / .24, 0, 1);
        if (Progress >= 1) Stop(); else { Pose(); InvalidateVisual(); }
    }
    private RepeatButton? FindCap() => _owner?.GetVisualDescendants().OfType<RepeatButton>().FirstOrDefault(b =>
        b.Name == (Direction > 0 ? "PART_IncreaseButton" : "PART_DecreaseButton"));
    private static IDisposable Compose(Control target, Transform motion)
    {
        var group = new TransformGroup();
        if (target.RenderTransform is { } existing) group.Children.Add(existing as Transform ?? new MatrixTransform(existing.Value));
        group.Children.Add(motion);
        return target.Bind(Visual.RenderTransformProperty,new Binding { Source=group, Priority=BindingPriority.Animation });
    }
    private void Pose()
    {
        var kick = Math.Exp(-Progress*5)*Math.Cos(Progress*9)*(1-Progress);
        _capScale.ScaleX = 1-.08*Math.Abs(kick); _capScale.ScaleY = 1-.18*Math.Abs(kick);
        _digitShift.Y = -Direction*_digitTravel*kick;
    }
    private void ResetTransforms()
    {
        // Null before disposing: resource callbacks can synchronously re-enter Stop.
        var cap=_capBinding; var digit=_digitBinding; _capBinding=null; _digitBinding=null;
        cap?.Dispose(); digit?.Dispose();
        _capScale.ScaleX=_capScale.ScaleY=1; _digitShift.Y=0;
    }
    private void ResourcesChanged(object? s, EventArgs e) { if(!MotionAllowed) Stop(); }
    private void OwnerChanged(object? s, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == IsEnabledProperty || e.Property == NumericUpDown.IsReadOnlyProperty)
            if (!MotionAllowed || _owner?.IsReadOnly == true) Stop();
    }
    private void Stop() { IsScheduled = false; _clock.Stop(); _armed = false; SakugaScheduler.Remove(Tick); ResetTransforms(); InvalidateVisual(); }
    public override void Render(DrawingContext context)
    {
        if (!IsScheduled || !MotionAllowed || _owner is null) return;
        var cap = _owner.GetVisualDescendants().OfType<RepeatButton>().FirstOrDefault(b =>
            b.Name == (Direction > 0 ? "PART_IncreaseButton" : "PART_DecreaseButton"));
        if (cap is null || cap.TranslatePoint(default, this) is not { } p || !_owner.TryFindResource("AccentColorBrush", out var resource) || resource is not IBrush accent) return;
        // Adapt the gallery's upward + / downward - wedges to the cap's own reserved
        // interior. Never displace the editable digits or spill over adjacent labels.
        var x = p.X + cap.Bounds.Width / 2; var y = p.Y + cap.Bounds.Height / 2;
        var reach = Math.Min(7, Math.Max(2, cap.Bounds.Height / 2 - 2));
        using var opacity = context.PushOpacity((1 - Progress) * .8);
        var pen = new Pen(accent, 1.4, lineCap: PenLineCap.Round);
        for (int side = -1; side <= 1; side += 2)
        {
            var sx = x + side * 7;
            context.DrawLine(pen, new Point(sx, y + Direction * 2), new Point(sx, y - Direction * reach));
            context.DrawLine(pen, new Point(sx, y - Direction * reach), new Point(sx - side * 2, y - Direction * (reach - 2)));
        }
    }
}
