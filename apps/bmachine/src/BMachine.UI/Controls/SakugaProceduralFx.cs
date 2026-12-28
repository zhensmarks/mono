using Avalonia;
using Avalonia.Media;
namespace BMachine.UI.Controls;
/// <summary>Bounded procedural overlay primitives adapted from Sakuga VFX core.js (MIT).
/// No textures, background loops, or input handling. The host owns timing and lifetime.</summary>
internal static class SakugaProceduralFx
{
    internal static void Draw(DrawingContext context, Point center, double age, string word, IBrush ink, IBrush paper, IBrush shade, IBrush accent)
    {
        if(age>=1)return;
        double expand=1-Math.Pow(1-Math.Clamp(age*3,0,1),3);
        double fade=1-Math.Clamp((age-.5)/.5,0,1);
        using var opacity=context.PushOpacity(fade);
        var pen=new Pen(ink,1.2);
        bool impact=word is "don" or "doon" or "dogon" or "zudon" or "zubaan" or "dododo";
        bool slash=word is "shu" or "shun" or "supa" or "shupa" or "shubaba" or "shakin" or "hyun";
        double radius=(impact?38:22)*expand;
        if(impact)
        {
            var star=new StreamGeometry();
            using(var g=star.Open())
            {
                for(int i=0;i<26;i++)
                {
                    double a=i*Math.PI/13, r=radius*(i%2==0?1:.43);
                    var point=center+new Vector(Math.Cos(a)*r,Math.Sin(a)*r);
                    if(i==0)g.BeginFigure(point,true);else g.LineTo(point);
                }
                g.EndFigure(true);
            }
            using(context.PushTransform(Matrix.CreateTranslation(3,3)))context.DrawGeometry(shade,null,star);
            context.DrawGeometry(paper,pen,star);
        }
        if(slash)
        {
            var arc=new StreamGeometry();
            using(var g=arc.Open())
            {
                g.BeginFigure(center+new Vector(-radius,-radius*.4),true);
                g.QuadraticBezierTo(center+new Vector(radius*1.3,-radius*1.1),center+new Vector(radius,radius*.5));
                g.QuadraticBezierTo(center+new Vector(radius*.6,-radius*.45),center+new Vector(-radius,-radius*.4));
                g.EndFigure(true);
            }
            context.DrawGeometry(paper,pen,arc);
        }
        int count=impact?6:3;
        for(int i=0;i<count;i++)
        {
            double a=(i+.25)*Math.PI*2/count;
            var p=center+new Vector(Math.Cos(a)*(radius+age*17),Math.Sin(a)*(radius*.65+age*12));
            double r=(4+i%3)*Math.Sin(Math.PI*Math.Clamp(age,0,1));
            if(r<=0)continue;
            context.DrawEllipse(shade,null,p+new Vector(2,2),r*1.25,r);
            context.DrawEllipse(paper,pen,p,r*1.25,r);
        }
        if(word is "kira" or "kiraan" or "kasha" or "kachi")
        {
            for(int i=0;i<4;i++)
            {
                var p=center+new Vector((i%2==0?-1:1)*(radius+8),(i<2?-1:1)*radius*.6);
                context.DrawLine(new Pen(accent,2),p+new Vector(-4,0),p+new Vector(4,0));
                context.DrawLine(new Pen(accent,2),p+new Vector(0,-6),p+new Vector(0,6));
            }
        }
    }
}
