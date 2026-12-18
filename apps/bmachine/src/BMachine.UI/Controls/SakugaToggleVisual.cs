using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BMachine.UI.Controls;
/// <summary>Painted original atlas over the native track; native label/input/automation remain intact.</summary>
public sealed class SakugaToggleVisual : Control
{
    private static Bitmap? _small, _large;
    private readonly Stopwatch _clock = new();
    private ToggleSwitch? _toggle;
    private int _from, _target;
    public int Frame { get; private set; }
    public bool IsScheduled { get; private set; }
    public SakugaToggleVisual() { IsHitTestVisible=false; }
    internal void Bind(ToggleSwitch toggle)
    {
        _toggle=toggle; Frame=toggle.IsChecked==true?42:0; _target=Frame;
        toggle.PropertyChanged+=Changed;
    }
    private void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if(e.Property!=ToggleButton.IsCheckedProperty) return;
        _from=Frame; _target=_toggle?.IsChecked==true?42:0;
        if(Application.Current?.Resources["SakugaMotion"] is "Off" || BMachine.UI.Services.SakugaMotionPolicy.IsReduced(Application.Current?.Resources["SakugaReducedMotion"] is true))
        {Frame=_target;Stop();InvalidateVisual();return;}
        _clock.Restart(); IsScheduled=true; SakugaScheduler.Add(Tick);
    }
    private void Stop() {IsScheduled=false; SakugaScheduler.Remove(Tick);}
    private void Tick()
    {
        if(Application.Current?.Resources["SakugaEnabled"] is not true || !IsVisible || VisualRoot is null || Application.Current?.Resources["SakugaMotion"] is "Off" || BMachine.UI.Services.SakugaMotionPolicy.IsReduced(Application.Current?.Resources["SakugaReducedMotion"] is true) || TopLevel.GetTopLevel(this) is Window {WindowState:WindowState.Minimized}) {Frame=_target;Stop();InvalidateVisual();return;}
        double duration=Application.Current?.Resources["SakugaMotion"] is "Full"?1400:230;
        double t=Math.Clamp(_clock.Elapsed.TotalMilliseconds/duration,0,1);
        Frame=(int)Math.Round(_from+(_target-_from)*t); InvalidateVisual(); if(t>=1) Stop();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {if(_toggle is not null)_toggle.PropertyChanged-=Changed;Stop();base.OnDetachedFromVisualTree(e);}
    public override void Render(DrawingContext context)
    {
        if(_toggle is null || Application.Current?.Resources["SakugaEnabled"] is not true)return;
        bool large=(TopLevel.GetTopLevel(this)?.RenderScaling??1)>2;
        Bitmap atlas;
        if(large) {if(_large is null){using var s=AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Sakuga/toggle/frames-original.webp"));_large=new Bitmap(s);}atlas=_large;}
        else {if(_small is null){using var s=AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Sakuga/toggle/frames-150px.webp"));_small=new Bitmap(s);}atlas=_small;}
        var track=_toggle.GetVisualDescendants().OfType<Control>().FirstOrDefault(c=>c.Name=="PART_SwitchKnob")?.GetVisualParent() as Control;
        var target=track?.Bounds.Size??new Size(48,28);
        var origin=track?.TranslatePoint(default,this)??new Point(Math.Max(0,Bounds.Width-48),Math.Max(0,(Bounds.Height-28)/2));
        double cell=large?300:150, h=large?325:162.5;
        var paper=this.FindResource("CardBackgroundBrush") as IBrush??Brushes.Transparent;
        context.DrawRectangle(paper,null,new Rect(origin,target));
        context.DrawImage(atlas,new Rect((Frame%8)*cell,(Frame/8)*h,cell,h),new Rect(origin.X-3,origin.Y-10,54,58.5));
    }
    public static readonly AttachedProperty<bool> EnabledProperty=AvaloniaProperty.RegisterAttached<SakugaToggleVisual,ToggleSwitch,bool>("Enabled");
    public static bool GetEnabled(ToggleSwitch target)=>target.GetValue(EnabledProperty);
    public static void SetEnabled(ToggleSwitch target,bool value)=>target.SetValue(EnabledProperty,value);
    static SakugaToggleVisual()
    {
        EnabledProperty.Changed.AddClassHandler<ToggleSwitch>((toggle,_)=>
        {
            if(GetEnabled(toggle)) {toggle.AttachedToVisualTree+=Attach;Dispatcher.UIThread.Post(()=>Install(toggle));}
            else {toggle.AttachedToVisualTree-=Attach;var l=AdornerLayer.GetAdornerLayer(toggle);if(l is not null) foreach(var c in l.Children.OfType<SakugaToggleVisual>().Where(v=>v._toggle==toggle).ToArray())l.Children.Remove(c);}
        });
    }
    private static void Attach(object? sender,VisualTreeAttachmentEventArgs e){if(sender is ToggleSwitch t)Install(t);}
    private static void Install(ToggleSwitch toggle)
    {
        if(!GetEnabled(toggle))return;var layer=AdornerLayer.GetAdornerLayer(toggle);if(layer is null || layer.Children.OfType<SakugaToggleVisual>().Any(v=>v._toggle==toggle))return;
        var visual=new SakugaToggleVisual();visual.Bind(toggle);AdornerLayer.SetAdornedElement(visual,toggle);layer.Children.Add(visual);
    }
}
