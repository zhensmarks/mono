using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Services;

namespace BMachine.UI.Controls;

/// <summary>Original component beats, observed after native state changes. Only one
/// short-lived decoration per layer; no popup ownership, synthetic clicks or text reads.</summary>
public sealed class SakugaControlBeat : Control
{
    public static readonly AttachedProperty<bool> EnabledProperty = AvaloniaProperty.RegisterAttached<SakugaControlBeat, Control, bool>("Enabled");
    public static bool GetEnabled(Control c) => c.GetValue(EnabledProperty);
    public static void SetEnabled(Control c,bool value) => c.SetValue(EnabledProperty,value);
    static SakugaControlBeat() => EnabledProperty.Changed.AddClassHandler<Control>((c,_) => {
        c.PropertyChanged -= Changed;
        c.DetachedFromVisualTree -= Detached;
        if (GetEnabled(c)) c.DetachedFromVisualTree += Detached; else Cancel(c);
        if (c is Button b) b.Click -= Clicked;
        if (c is AutoCompleteBox ac) {
            ac.RemoveHandler(KeyDownEvent, CommitKey); ac.RemoveHandler(PointerReleasedEvent, CommitPointer);
            if (GetEnabled(ac)) {
                ac.AddHandler(KeyDownEvent,CommitKey,RoutingStrategies.Tunnel,true);
                ac.AddHandler(PointerReleasedEvent,CommitPointer,RoutingStrategies.Tunnel,true);
            }
        }
        if (GetEnabled(c)) { c.PropertyChanged += Changed; if (c is Button button) button.Click += Clicked; }
    });
    internal static bool Allowed(Control c) => Application.Current?.Resources["SakugaEnabled"] is true &&
        Application.Current.Resources["SakugaMotion"] is "Full" && !SakugaMotionPolicy.IsReduced(Application.Current.Resources["SakugaReducedMotion"] is true) &&
        c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.GetVisualRoot() != null && TopLevel.GetTopLevel(c) is not Window { WindowState:WindowState.Minimized };
    internal static void Word(Control target,string word)
    {
        if (!Allowed(target) || AdornerLayer.GetAdornerLayer(target) is not {} layer) return;
        var host = layer.Children.OfType<SakugaFxHost>().FirstOrDefault();
        if (host == null) { host = new SakugaFxHost(); AdornerLayer.SetAdornedElement(host,TopLevel.GetTopLevel(target)!); layer.Children.Add(host); }
        if (target.TranslatePoint(new Point(target.Bounds.Width/2,Math.Min(24,target.Bounds.Height/2)),host) is {} p) host.TriggerWord(p,false,word);
    }
    // Observe a native accept gesture, then confirm the popup actually closed. Escape,
    // focus loss and programmatic selection must never look like command execution.
    private static readonly AttachedProperty<bool> AcceptingProperty = AvaloniaProperty.RegisterAttached<SakugaControlBeat,AutoCompleteBox,bool>("Accepting");
    private static void CommitKey(object? sender, KeyEventArgs e) { if (sender is AutoCompleteBox ac && e.Key == Key.Enter && ac.IsDropDownOpen && ac.SelectedItem != null) Arm(ac); }
    private static void CommitPointer(object? sender, PointerReleasedEventArgs e) { if (sender is AutoCompleteBox ac && ac.IsDropDownOpen && e.InitialPressMouseButton == MouseButton.Left && e.Source is Visual v && (v is ListBoxItem || v.FindAncestorOfType<ListBoxItem>() != null)) Arm(ac); }
    private static void Arm(AutoCompleteBox ac) { ac.SetValue(AcceptingProperty,true); Dispatcher.UIThread.Post(()=>ac.ClearValue(AcceptingProperty)); }
    private static void Clicked(object? sender,RoutedEventArgs e) { if (sender is Button b && ReferenceEquals(e.Source,b)) Start(b,b.Classes.Contains("primary") || b.Classes.Contains("Action") || b.Classes.Contains("Primary") ? Beat.Invert : Beat.Ticks); }
    private enum Beat { Ticks, Dust, Cape, Pages, Invert }
    private static void Changed(object? sender,AvaloniaPropertyChangedEventArgs e)
    {
        if (sender is not Control c || Equals(e.OldValue,e.NewValue)) return;
        if (c is TextBox {IsFocused:true,IsReadOnly:false} && c.TemplatedParent is not AutoCompleteBox) {
            if (e.Property == TextBox.TextProperty) Start(c,Beat.Dust);
            else if (e.Property == IsFocusedProperty) Start(c,Beat.Ticks);
        }
        else if (c is Expander exp && e.Property == Expander.IsExpandedProperty) {
            Word(c,exp.IsExpanded ? "shu" : "pachin"); if (exp.IsExpanded) Start(c,Beat.Cape); else Cancel(c);
        } else if (c is ComboBox combo && e.Property == ComboBox.IsDropDownOpenProperty) {
            Word(c,combo.IsDropDownOpen ? "shupa" : "pachin"); if (combo.IsDropDownOpen) Start(c,Beat.Pages); else Cancel(c);
        } else if (c is AutoCompleteBox ac) {
            if (e.Property == AutoCompleteBox.IsDropDownOpenProperty && ac.IsDropDownOpen) Word(c,"bashi");
            else if (e.Property == AutoCompleteBox.IsDropDownOpenProperty && !ac.IsDropDownOpen && ac.GetValue(AcceptingProperty) && ac.SelectedItem != null) Word(c,"don");
            else if (e.Property == AutoCompleteBox.SelectedItemProperty && ac.IsDropDownOpen && !ac.GetValue(AcceptingProperty) && ac.SelectedItem != null && ac.IsKeyboardFocusWithin) Word(c,"supa"); // suggestion accepted, not a command executed
        }
    }
    private static void Detached(object? sender,VisualTreeAttachmentEventArgs e) { if (sender is Control c) Cancel(c); }
    private static void Cancel(Control c) { if (AdornerLayer.GetAdornerLayer(c)?.Children.OfType<SakugaControlBeat>().FirstOrDefault() is {} beat && beat._target == c) beat.End(); }
    private static void Start(Control c,Beat kind)
    {
        if (!Allowed(c) || AdornerLayer.GetAdornerLayer(c) is not {} layer) return;
        var beat = layer.Children.OfType<SakugaControlBeat>().FirstOrDefault();
        if (beat == null) { beat = new SakugaControlBeat { IsHitTestVisible=false }; layer.Children.Add(beat); }
        beat.ResetTarget(); beat._target=c; beat._layer=layer; beat._kind=kind;
        if (kind == Beat.Invert) c.Classes.Add("sakugaImpactFrame");
        beat._presenter=kind == Beat.Dust ? c.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() : null;
         beat._second=false; beat._clock.Restart(); AdornerLayer.SetAdornedElement(beat,c);
        beat.InvalidateVisual(); SakugaScheduler.Add(beat.Tick);
    }
    private Control? _target; private Beat _kind; private bool _second; private readonly Stopwatch _clock = new();
    private AdornerLayer? _layer;
    private TextPresenter? _presenter;
    private void ResetTarget() { if (_kind==Beat.Invert) _target?.Classes.Remove("sakugaImpactFrame"); _target=null; _presenter=null; }
    private void End() { SakugaScheduler.Remove(Tick); ResetTarget(); _layer?.Children.Remove(this); _layer=null; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { ResetTarget(); SakugaScheduler.Remove(Tick); base.OnDetachedFromVisualTree(e); }
    internal void Tick()
    {
        if (_target == null || !Allowed(_target) || !GetEnabled(_target)) { End(); return; }
        double ms=_clock.Elapsed.TotalMilliseconds;
        if (!_second && _kind is Beat.Cape or Beat.Pages && ms >= (_kind == Beat.Cape ? 105 : 140)) {
            _second=true; Word(_target,_kind == Beat.Cape ? "basa" : "patapata");
        }
        if (ms>=(_kind == Beat.Invert ? 190 : 470)) End(); else InvalidateVisual();
    }
    public override void Render(DrawingContext dc)
    {
        if (_target == null || _kind == Beat.Invert || !Allowed(_target)) return;
        var ink=_target.FindResource("SakugaInkBrush") as IBrush ?? Brushes.Black;
        var accent=_target.FindResource("AccentColorBrush") as IBrush ?? ink;
        double w=Bounds.Width,h=Bounds.Height,p=Math.Clamp(_clock.Elapsed.TotalMilliseconds/470,0,1);
        using var opacity=dc.PushOpacity(1-p);
        if (_kind == Beat.Cape) {
            if (!_second) { // Header seam cracks before the cape opens; never delay native expansion.
                var seam=new StreamGeometry(); using(var g=seam.Open()) {
                    var y=Math.Min(h-2,30); g.BeginFigure(new Point(1,y),false); g.LineTo(new Point(w*.38,y-1));
                    g.LineTo(new Point(w*.46,y+3)); g.LineTo(new Point(w*.52,y-3)); g.LineTo(new Point(w-1,y)); g.EndFigure(false);
                } dc.DrawGeometry(null,new Pen(accent,2),seam); return;
            }
            double wave=Math.Sin(Math.PI*Math.Clamp((p-.22)/.78,0,1));
            double billow=wave*Math.Min(w*.18,32);
            var fold=new StreamGeometry(); using(var g=fold.Open()) {
                g.BeginFigure(new Point(2,2),true); g.QuadraticBezierTo(new Point(billow,h*.55),new Point(3,h-2));
                g.QuadraticBezierTo(new Point(billow*1.8,h*.65),new Point(2,2)); g.EndFigure(true);
            } dc.DrawGeometry(accent,new Pen(ink,1),fold);
            var hem=new StreamGeometry(); using(var g=hem.Open()) {
                g.BeginFigure(new Point(3,h-3),false); g.QuadraticBezierTo(new Point(w*.28,h-3-billow*.46),new Point(w*.55,h-3-billow*.20));
                g.QuadraticBezierTo(new Point(w*.8,h-2+billow*.15),new Point(w-3,h-3-billow*.35)); g.EndFigure(false);
            } dc.DrawGeometry(null,new Pen(accent,2),hem);
            for(int side=0;side<2;side++) { var curl=new StreamGeometry(); using(var g=curl.Open()) {
                double x=side==0?3:w-3, d=side==0?1:-1, y=h-4, r=billow*.55;
                g.BeginFigure(new Point(x,y),false); g.CubicBezierTo(new Point(x+d*r*2,y-r*.1),new Point(x+d*r*1.8,y-r*1.5),new Point(x+d*r,y-r));
                g.QuadraticBezierTo(new Point(x+d*r*.5,y-r*.5),new Point(x+d*r*1.2,y-r*.55)); g.EndFigure(false);
            } dc.DrawGeometry(null,new Pen(ink,1.4),curl); }
        } else if (_kind == Beat.Ticks) {
            for(int i=0;i<3;i++) { var d=new Vector(Math.Cos(-1.5+i*.45),Math.Sin(-1.5+i*.45)); var a=new Point(w-13,12)+d*(2+p*4); dc.DrawLine(new Pen(accent,2),a,a+d*(6-p*2)); }
        } else if (_kind == Beat.Dust) {
            var caret=_presenter?.TextLayout.HitTestTextPosition(_presenter.CaretIndex).BottomLeft ?? default;
            var origin=_presenter?.TranslatePoint(caret,this) ?? new Point(8,h*.65);
            for(int i=0;i<3;i++) dc.DrawEllipse(accent,null,origin+new Vector((i-1)*(2+4*p),-p*(4+i*3)),2-p,2-p);
        } else for(int i=0;i<3;i++) dc.DrawLine(new Pen(accent,1.5),new Point(4+i*4,h-1-i*2),new Point(w*(.85-.15*i),h-1-i*2));
    }
}
