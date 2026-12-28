using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Services;

namespace BMachine.UI.Views;

// Interaction beats only: lock is a requested position change; launch is not an HTTP receipt.
internal sealed class TrelloSakugaBeat : Control
{
    private readonly Stopwatch _clock = new();
    private Control? _target;
    private string _word = "";
    internal static bool Active => Application.Current?.Resources["SakugaEnabled"] is true;
    internal static bool Motion => Active && Application.Current?.Resources is { } r &&
        r["SakugaMotion"] is not "Off" && !SakugaMotionPolicy.IsReduced(r["SakugaReducedMotion"] is true);

    internal static void Play(Control target, string word)
    {
        if (!Motion || !target.IsEffectivelyVisible || !target.IsEffectivelyEnabled ||
            TopLevel.GetTopLevel(target) is not { } top || top is Window { WindowState: WindowState.Minimized } ||
            AdornerLayer.GetAdornerLayer(target) is not { } layer) return;
        var host = layer.Children.OfType<SakugaFxHost>().FirstOrDefault();
        if (host == null)
        {
            host = new SakugaFxHost();
            AdornerLayer.SetAdornedElement(host, top);
            layer.Children.Add(host);
        }
        var local = new Point(target.Bounds.Width / 2, target.Bounds.Height / 2);
        if (target.TranslatePoint(local, host) is not { } point || !host.TriggerWord(point, true, word)) return;
        // One bounded accent overlay alongside the shared lettering host; never retain a card at rest.
        var accent = layer.Children.OfType<TrelloSakugaBeat>().FirstOrDefault();
        if (accent == null)
        {
            accent = new TrelloSakugaBeat { IsHitTestVisible = false };
            AdornerLayer.SetAdornedElement(accent, top);
            layer.Children.Insert(layer.Children.IndexOf(host), accent);
        }
        accent._target = target;
        accent._word = word;
        accent._clock.Restart();
        SakugaScheduler.Add(accent.Frame);
        accent.InvalidateVisual();
    }

    internal void Frame()
    {
        if (_clock.ElapsedMilliseconds >= 430 || !Motion || _target?.IsEffectivelyVisible != true ||
            TopLevel.GetTopLevel(_target) is null or Window { WindowState: WindowState.Minimized })
        {
            if (this.GetVisualParent() is Panel p) p.Children.Remove(this);
            SakugaScheduler.Remove(Frame);
            _target = null;
        }
        else InvalidateVisual();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        SakugaScheduler.Remove(Frame);
        _target = null;
        base.OnDetachedFromVisualTree(e);
    }
    public override void Render(DrawingContext ctx)
    {
        if (_target is not { } target || !Motion || target.TranslatePoint(default, this) is not { } origin) return;
        var accent = this.FindResource("AccentColorBrush") as IBrush ?? Brushes.Magenta;
        var paper = this.FindResource("SakugaPaperBrush") as IBrush ?? Brushes.White;
        double t = Math.Clamp(_clock.Elapsed.TotalMilliseconds / 430, 0, 1);
        var center = origin + new Vector(target.Bounds.Width/2, target.Bounds.Height/2);
        using var opacity = ctx.PushOpacity(Math.Min(1, (1-t)*3));
        if (_word == "gachan") // opposed clamps close on the actual destination card
        {
            double inset = Math.Pow(1-Math.Min(1,t*3),2)*20;
            for (int side=-1; side<=1; side+=2) for (int end=-1; end<=1; end+=2)
            {
                var p = center + new Vector(side*(target.Bounds.Width/2-4+inset),end*(target.Bounds.Height/2-4));
                ctx.DrawLine(new Pen(accent,4),p,p+new Vector(-side*14,0));
                ctx.DrawLine(new Pen(paper,3),p,p+new Vector(0,-end*9));
            }
        }
        else if (_word == "doon") // expanding ignition ring and tapered rising jet
        {
            ctx.DrawEllipse(null,new Pen(accent,3),center,6+t*28,3+t*10);
            var tip = center + new Vector(-22*t,-110*t);
            var tail = center + new Vector(-22*t*t,-110*t*t);
            ctx.DrawLine(new Pen(accent,8*(1-t)+1),tail,tip);
            ctx.DrawLine(new Pen(paper,2),tail,tip);
        }
        else // liquid crown: droplets arc away from the neck on release
        {
            for(int i=-3;i<=3;i++)
            {
                var p=center+new Vector(i*20*t, -(1-Math.Abs(i)*.14)*Math.Sin(Math.PI*t)*34+16*t*t);
                ctx.DrawEllipse(accent,null,p,3-t,5-2*t);
            }
        }
    }
}
