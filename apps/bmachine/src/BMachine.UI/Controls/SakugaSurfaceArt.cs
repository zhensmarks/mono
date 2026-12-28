// Ground-Slam Dialog / Crater Dropzone, adapted from Sakuga VFX (MIT).
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Reactive.Subjects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Services;

namespace BMachine.UI.Controls;

/// <summary>Paint into the native background, not an overlay above sibling panels or hit targets.</summary>
public sealed class SakugaSurfaceArt : AvaloniaObject
{
    public static readonly AttachedProperty<string?> KindProperty = AvaloniaProperty.RegisterAttached<SakugaSurfaceArt, Control, string?>("Kind");
    public static string? GetKind(Control c) => c.GetValue(KindProperty);
    public static void SetKind(Control c, string? value) => c.SetValue(KindProperty, value);
    private static readonly ConditionalWeakTable<Control, Face> Faces = new();
    static SakugaSurfaceArt() => KindProperty.Changed.AddClassHandler<Control>((c, _) =>
    {
        if (Faces.TryGetValue(c, out var old)) { old.Dispose(); Faces.Remove(c); }
        if (GetKind(c) is { } kind) Faces.Add(c, new Face(c, kind));
    });
    internal static void Play(Control c, string beat) { if (Faces.TryGetValue(c, out var face)) face.Play(beat); }
    internal static void PumpActiveFrame(Control c) { if (Faces.TryGetValue(c, out var face) && face.Running) face.Tick(); }
    internal static bool IsAnimating(Control c) => Faces.TryGetValue(c, out var face) && face.Running;

    // A close never postpones dismissal. Its folded card and vortex tail live in the owner host.
    private static readonly Lazy<Geometry> Blade = new(() => Geometry.Parse("M -16,-30 L 13,-37 Q 17,-38 17,-33 L 16,-15 Q 15,-11 9,-10 Q 4,-5 0,7 Q -3,0 -11,-7 Q -16,-9 -16,-14 Z"));
    internal static void DrawExitBlade(DrawingContext d, Point center, double age, IBrush ink, IBrush paper, IBrush shade)
    {
        using var fade = d.PushOpacity(1-age);
        d.DrawEllipse(null,new Pen(shade,2),center,8+22*age,2+4*age);
        using var rise = d.PushTransform(Matrix.CreateScale(1-.8*age,1+.4*age)*Matrix.CreateTranslation(center.X,center.Y-45*age));
        using(d.PushTransform(Matrix.CreateTranslation(3,2))) d.DrawGeometry(shade,new Pen(ink,1.2),Blade.Value);
        d.DrawGeometry(paper,new Pen(ink,1.4),Blade.Value);
        d.DrawLine(new Pen(shade,2),new Point(10,-31),new Point(0,1));
    }

    private sealed class Face : IDisposable
    {
        private readonly Control _target;
        private readonly string _kind;
        private readonly BehaviorSubject<IBrush> _paint = new(Brushes.White);
        private readonly Stopwatch _clock = new();
        private readonly TranslateTransform _offset = new();
        private IDisposable? _background, _transform;
        private Control? _overlay;
        private string _beat = "";
        private bool _awaitingLanding;
        internal bool Running => _clock.IsRunning;
        internal Face(Control c, string kind)
        {
            _target = c; _kind = kind;
            c.AttachedToVisualTree += Attach; c.DetachedFromVisualTree += Detach;
            c.Loaded += Loaded;
            if (c.GetVisualRoot() != null) Mount();
        }
        private void Attach(object? s, VisualTreeAttachmentEventArgs e) => Mount();
        private void Loaded(object? s, Avalonia.Interactivity.RoutedEventArgs e)
        {
            Mount();
            if (_kind != "Crater" && _target.IsEffectivelyVisible) Open();
        }
        private void Mount()
        {
            if (_background != null) return;
            var property = _target is Border ? Border.BackgroundProperty : TemplatedControl.BackgroundProperty;
            // Publish complete paint values, not a Binding.Source DrawingBrush whose Drawing
            // is later mutated. Avalonia 11.3 caches DrawingBrush server content on its first
            // compositor reference; changing Drawing does not rebuild that cached content.
            Paint();
            _background = _target.Bind(property, _paint, BindingPriority.Animation);
            _target.SizeChanged += Size; _target.ResourcesChanged += Resources;
            if (_kind == "Overlay")
            {
                _overlay = _target.GetVisualAncestors().OfType<Control>().FirstOrDefault(c => c.Name is "LogoutDialogOverlay" or "ProfileDropdownOverlay");
                if (_overlay != null) _overlay.PropertyChanged += Visibility;
            }
            Paint();
        }
        private void Open()
        {
            if (Running && _beat == "open") return;
            // Only the in-window overlay and actual modal content own a staged landing.
            // Native flyout presenters leave their single landing reaction with the popup adapter.
            _awaitingLanding = _kind == "Overlay" || _target.Classes.Contains("sakugaDialogFace");
            Play("open");
        }
        private void Visibility(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property != Visual.IsVisibleProperty) return;
            // Effective visibility propagates after the ancestor property notification.
            if (e.NewValue is true) Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_overlay?.IsVisible == true && _target.IsEffectivelyVisible) Open(); });
            else { Stop(); if (TopLevel.GetTopLevel(_target) is Window {Content: Control anchor}) SakugaPopupInteraction.React(anchor,"shu"); }
        }
        private bool Motion => _target.GetVisualRoot() != null && _target.IsEffectivelyVisible &&
            Application.Current?.Resources["SakugaEnabled"] is true &&
            Application.Current.Resources["SakugaMotion"] is "Full" &&
            !SakugaMotionPolicy.IsReduced(Application.Current.Resources["SakugaReducedMotion"] is true) &&
            TopLevel.GetTopLevel(_target) is not Window { WindowState: WindowState.Minimized };
        internal void Play(string beat)
        {
            if (!Motion) return;
            _beat = beat; _clock.Restart();
            if (beat == "open" && _transform == null)
            {
                var group = new TransformGroup();
                if (_target.RenderTransform is Transform original) group.Children.Add(original);
                group.Children.Add(_offset);
                _transform = _target.Bind(Visual.RenderTransformProperty, new Binding {Source=group, Priority=BindingPriority.Animation});
            }
            Tick(); SakugaScheduler.Add(Tick);
        }
        internal void Tick()
        {
            if (!Motion || _clock.ElapsedMilliseconds >= 460) { Stop(); Paint(); return; }
            double t = _clock.Elapsed.TotalMilliseconds / 460;
            if (_awaitingLanding && _beat == "open" && t >= .28)
            {
                _awaitingLanding = false;
                SakugaPopupInteraction.React(_target,"zudon");
            }
            if (_beat == "open") _offset.Y = t < .28 ? -16 * Math.Pow(1-t/.28,2) : 3*Math.Sin((t-.28)*Math.PI*3)*(1-t);
            Paint();
        }
        private void Stop() { _awaitingLanding=false; _clock.Reset(); SakugaScheduler.Remove(Tick); _transform?.Dispose(); _transform=null; _offset.Y=0; }
        private void Size(object? s, SizeChangedEventArgs e) => Paint();
        private void Resources(object? s, EventArgs e) { if (Running && !Motion) Stop(); Paint(); }
        private IBrush Brush(string key, IBrush fallback) => _target.FindResource(key) as IBrush ?? fallback;
        private void Paint()
        {
            var w=_target.Bounds.Width; var h=_target.Bounds.Height;
            var ink=Brush("SakugaInkBrush",Brushes.Black); var paper=Brush("SakugaPaperBrush",Brush("CardBackgroundBrush",Brushes.White));
            // A native sheet is opaque even if a manual background brush contains alpha.
            // Normalize only this local paint; never mutate palette resources or the dimmer.
            if (paper is ISolidColorBrush solid && (solid.Color.A != 255 || solid.Opacity != 1))
                paper = new SolidColorBrush(Color.FromRgb(solid.Color.R, solid.Color.G, solid.Color.B));
            // Even before layout, the native background must have an opaque base, never
            // an empty scene brush that the compositor can retain through the first open.
            if (w<1 || h<1) { _paint.OnNext(paper); return; }
            var shade=Brush("SakugaShadowBrush",Brushes.SlateBlue); var accent=Brush("AccentColorBrush",shade);
            var drawing=new DrawingGroup();
            using (var d=drawing.Open())
            using (d.PushClip(new Rect(0,0,w,h)))
            {
                d.DrawRectangle(paper,null,new Rect(0,0,w,h));
                double t=Running?Math.Min(1,_clock.Elapsed.TotalMilliseconds/460):1;
                // Inked, offset panel rules, with screentone confined to two opposing corners.
                double edge=Math.Min(16,Math.Min(w,h)*.12);
                using(d.PushOpacity(.32))
                    for(int j=0;j<4;j++) for(int i=0;i<6-j;i++)
                    { double x=3+i*edge*.31,y=3+j*edge*.27; d.DrawEllipse(shade,null,new Point(x,y),1,1); d.DrawEllipse(shade,null,new Point(w-x,h-y),1,1); }
                // Cel bevels and clipped corner stripes mark the sheet without stealing layout space.
                if (_kind!="Crater")
                {
                    double k=Math.Min(edge*.8,12);
                    using(d.PushOpacity(.55))
                    {
                        var wedge=new StreamGeometry();
                        using(var g=wedge.Open()) { g.BeginFigure(new Point(w-3*k,0),true);g.LineTo(new Point(w,0));g.LineTo(new Point(w,k));g.EndFigure(true); }
                        d.DrawGeometry(shade,null,wedge);
                        for(int i=0;i<3;i++) d.DrawLine(new Pen(ink,1),new Point(w-(i+1)*.62*k,0),new Point(w-i*.62*k,k*.52));
                    }
                    d.DrawLine(new Pen(shade,2),new Point(w-1,h*.36),new Point(w-1,h-1));
                }
                // The profile footer already has its own divider; the short, saturated
                // corner rule looks like a broken border beside the account actions.
                if (_target.Name != "ProfileDropdownSurface")
                    d.DrawLine(new Pen(accent,2),new Point(1,h-2),new Point(Math.Min(w*.36,80),h-2));
                d.DrawLine(new Pen(ink,1),new Point(w-edge*2,2),new Point(w-2,2));
                if (_kind=="Crater")
                {
                    // Foreshortened crater at the foot of the target; never covers its prompt or file list.
                    double rx=Math.Min(w*.28,h*.6), ry=Math.Max(1,rx*.11);
                    var center=new Point(w*.5,h-ry-3);
                    double pulse=Running && _beat=="impact"?Math.Sin(Math.PI*t):0;
                    using(d.PushOpacity(.35+.28*pulse)) {
                        d.DrawEllipse(shade,new Pen(ink,1.5),center,rx*(.88+.1*pulse),ry);
                        d.DrawEllipse(paper,new Pen(ink,1),center-new Vector(0,1),rx*.68,ry*.59);
                        if(pulse>0) d.DrawEllipse(null,new Pen(accent,2*(1-t)),center,rx*(1+t*.8),ry*(1+t));
                    }
                    for(int i=0;i<6;i++) {
                        double lift=Running?Math.Sin(Math.PI*t)*(i%3+1)*(_beat=="impact"?5:2.5):0;
                        double side=i%2==0?-1:1;
                        var pos=center+new Vector(side*(rx+.06*w*(i/2)+pulse*edge),-ry-2-lift-(i/2)*2);
                        SakugaDebrisFx.DrawCube(d,pos,Math.Min(3.3,edge*.18),i+.6+lift*.07,ink,paper,shade);
                    }
                }
                else if(Running && _beat=="open" && _kind!="Menu")
                {
                    if(t<.32) {
                        var word=SakugaFxHost.Word("hyun"); double scale=Math.Min(w*.14/Math.Max(1,word.Bounds.Width),h*.22/Math.Max(1,word.Bounds.Height));
                        using(d.PushTransform(Matrix.CreateTranslation(-word.Bounds.X,-word.Bounds.Y)*Matrix.CreateScale(scale,scale)*Matrix.CreateTranslation(w*.75,h*.14*t))) d.DrawGeometry(ink,null,word);
                        for(int i=0;i<4;i++) d.DrawLine(new Pen(shade,2-i*.3),new Point(edge+i*3,0),new Point(edge+i*3,h*.32*(1-t*2)/(i+1)));
                    } else {
                        double a=(t-.32)/.68;
                        using(d.PushOpacity(1-a)) for(int i=0;i<6;i++) {
                            double side=i%2==0?-1:1; var pt=new Point(w*.5+side*w*(.17+.25*a+.04*(i/2)),h-2-Math.Sin(Math.PI*a)*(3+i));
                            d.DrawEllipse(paper,new Pen(shade,1.4),pt,3+i+5*a,2+i*.45+2*a);
                        }
                    }
                }
            }
            // Keep the full-sheet base and artwork in one native background (no hit-test
            // layer). Explicit coordinates exclude pen/animated glyph overflow from sizing.
            // A new brush per completed frame also refreshes compositor content on resize,
            // palette changes and motion, rather than reusing a stale scene snapshot.
            _paint.OnNext(new DrawingBrush(drawing) {
                Stretch = Stretch.Fill,
                SourceRect = new RelativeRect(0, 0, w, h, RelativeUnit.Absolute),
                DestinationRect = RelativeRect.Fill,
                TileMode = TileMode.None
            });
        }
        private void Detach(object? s, VisualTreeAttachmentEventArgs e) => Unmount();
        private void Unmount()
        {
            Stop(); _target.SizeChanged-=Size; _target.ResourcesChanged-=Resources;
            if (_overlay!=null) _overlay.PropertyChanged-=Visibility;
            _overlay=null; _background?.Dispose(); _background=null;
        }
        public void Dispose() { Unmount(); _target.AttachedToVisualTree-=Attach; _target.DetachedFromVisualTree-=Detach; _target.Loaded-=Loaded; _paint.Dispose(); }
    }
}