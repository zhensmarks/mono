using Avalonia;
using Avalonia.Media;
namespace BMachine.UI.Controls;
/// <summary>Small bounded cel-shaded mesh/trail port of Sakuga VFX core.js (MIT).
/// CPU projection into native vector commands; never allocates a 3D scene or GPU texture.</summary>
internal static class SakugaDebrisFx
{
    private static readonly (double X,double Y,double Z)[] Cube = {(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)};
    private static readonly int[][] Faces = {new[]{0,1,2,3},new[]{4,7,6,5},new[]{0,4,5,1},new[]{2,6,7,3},new[]{0,3,7,4},new[]{1,5,6,2}};
    internal static void Draw(DrawingContext context,Point center,double age,string word,IBrush ink,IBrush paper,IBrush shade,IBrush accent)
    {
        if(age>=1)return;
        using var fade=context.PushOpacity(1-Math.Clamp((age-.55)/.45,0,1));
        if(word is "dogon" or "zudon" or "zubaan" or "dododo" or "gogo")
        {
            int count=word=="gogo"?3:5;
            for(int n=0;n<count;n++)
            {
                double angle=(n+.1)*Math.PI*2/count;
                double distance=word=="gogo"?24:18+age*55;
                var origin=center+new Vector(Math.Cos(angle)*distance,Math.Sin(angle)*distance*.6-age*(1-age)*36);
                DrawCube(context,origin,4+n%3,age*3+n*.8,ink,paper,shade);
            }
        }
        if(word is "hyun" or "shubaba" or "byun" or "buon")
        {
            for(int n=0;n<2;n++)
            {
                var path=new StreamGeometry();
                using(var g=path.Open())
                {
                    g.BeginFigure(center+new Vector(-52,15+n*8),false);
                    for(int i=1;i<=12;i++)g.LineTo(center+new Vector(-52+i*8,Math.Sin(i*.7+age*5+n)*9+n*5));
                    g.EndFigure(false);
                }
                context.DrawGeometry(null,new Pen(n==0?paper:accent,n==0?4:1.5),path);
            }
        }
        if(word is "basha" or "pachin" or "bon")
        {
            double r=8+age*36;
            context.DrawEllipse(null,new Pen(paper,3),center,r,r*.45);
            context.DrawEllipse(null,new Pen(ink,1),center,r+2,r*.45+2);
        }
        if(word is "bachi" or "ka" or "buon")
        {
            for(int n=0;n<3;n++)
            {
                var bolt=new StreamGeometry();
                double a=n*Math.PI*2/3;
                using(var g=bolt.Open())
                {
                    g.BeginFigure(center,false);
                    for(int i=1;i<5;i++)g.LineTo(center+new Vector(Math.Cos(a)*i*8+Math.Sin(a)*(i%2==0?4:-4),Math.Sin(a)*i*8));
                    g.EndFigure(false);
                }
                context.DrawGeometry(null,new Pen(accent,2),bolt);
            }
        }
    }
    internal static void DrawCube(DrawingContext context,Point origin,double radius,double angle,IBrush ink,IBrush paper,IBrush shade)
    {
        Span<Point> points=stackalloc Point[8];
        Span<double> z=stackalloc double[8];
        double c=Math.Cos(angle),s=Math.Sin(angle),cx=Math.Cos(angle*.7),sx=Math.Sin(angle*.7);
        for(int i=0;i<8;i++)
        {
            var v=Cube[i];double x=v.X*c+v.Z*s,zz=-v.X*s+v.Z*c,y=v.Y*cx-zz*sx;zz=v.Y*sx+zz*cx;
            double perspective=80/Math.Max(46,80-zz*radius);
            points[i]=origin+new Vector(x*radius*perspective,y*radius*perspective);z[i]=zz;
        }
        foreach(var f in Faces)
        {
            var p0=points[f[0]];var p1=points[f[1]];var p2=points[f[2]];
            if((p1.X-p0.X)*(p2.Y-p0.Y)-(p1.Y-p0.Y)*(p2.X-p0.X)<=0)continue;
            var face=new StreamGeometry();using(var g=face.Open()){g.BeginFigure(p0,true);for(int i=1;i<f.Length;i++)g.LineTo(points[f[i]]);g.EndFigure(true);}
            context.DrawGeometry(z[f[0]]>0?paper:shade,new Pen(ink,1),face);
        }
    }
}
