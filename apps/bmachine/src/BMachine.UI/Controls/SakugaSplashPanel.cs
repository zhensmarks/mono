using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
namespace BMachine.UI.Controls;
/// <summary>Static manga focus lines: no animation clock, bitmap, or input surface.</summary>
public sealed class SakugaSplashPanel : Control
{
    public SakugaSplashPanel() => IsHitTestVisible=false;
    public override void Render(DrawingContext context)
    {
        var ink=this.FindResource("SakugaInkBrush") as IBrush ?? Brushes.Black;
        var accent=this.FindResource("AccentColorBrush") as IBrush ?? ink;
        var center=new Point(Bounds.Width/2,Bounds.Height*.43);
        using var clip=context.PushClip(new Rect(Bounds.Size));
        using var opacity=context.PushOpacity(.18);
        for(int i=0;i<32;i++)
        {
            double a=i*Math.PI/16;
            var v=new Vector(Math.Cos(a),Math.Sin(a));
            context.DrawLine(new Pen(i%4==0?accent:ink,i%3==0?2:1),center+v*(85+i%4*9),center+v*500);
        }
    }
}