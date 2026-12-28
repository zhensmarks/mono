using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BMachine.UI.Controls;

public sealed class WidgetDecoration : Control
{
    public static readonly StyledProperty<string> PatternProperty = AvaloniaProperty.Register<WidgetDecoration,string>(nameof(Pattern), "Doodle");
    public static readonly StyledProperty<string> SurfaceProperty = AvaloniaProperty.Register<WidgetDecoration,string>(nameof(Surface), "Outline");
    public static readonly StyledProperty<string> ValueProperty = AvaloniaProperty.Register<WidgetDecoration,string>(nameof(Value), "0");
    public static readonly StyledProperty<IBrush> AccentProperty = AvaloniaProperty.Register<WidgetDecoration,IBrush>(nameof(Accent), Brushes.SteelBlue);
    public static readonly StyledProperty<double> GaugeRatioProperty = AvaloniaProperty.Register<WidgetDecoration,double>(nameof(GaugeRatio), 0);
    public double GaugeRatio { get => GetValue(GaugeRatioProperty); set => SetValue(GaugeRatioProperty,value); }
    public string Pattern { get => GetValue(PatternProperty); set => SetValue(PatternProperty,value); }
    public string Surface { get => GetValue(SurfaceProperty); set => SetValue(SurfaceProperty,value); }
    public string Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty,value); }
    public IBrush Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty,value); }
    static WidgetDecoration() => AffectsRender<WidgetDecoration>(PatternProperty,SurfaceProperty,AccentProperty,ValueProperty,GaugeRatioProperty);
    private static readonly double[] Wave = {0,.3,.6,.9,.5,.1,.4,.8,1,.6,.2,.5,.85,.35};
    private readonly record struct DoodleMark(double X, double Y, double Scale, double Tilt,
        int Kind, double Weight, double Opacity);
    // Eight primary gestures establish an asymmetric rhythm; optional secondary marks
    // occupy selected gaps on larger cards. Order is editorial, not a glyph cycle.
    private static readonly DoodleMark[] DoodleComposition =
    {
        new(.075, .42, 1.28, -22, 0, 2.2, .55),
        new(.205, .87, .68, 18, 1, 1.6, .42),
        new(.335, .12, 1.45, -14, 2, 2.4, .55),
        new(.485, .63, .92, 32, 3, 1.8, .42),
        new(.605, .34, .70, -25, 4, 1.6, .28),
        new(.735, .91, 1.18, 15, 0, 2.2, .55),
        new(.845, .10, .62, -31, 1, 1.8, .42),
        new(.935, .55, .85, 24, 3, 2.4, .55),
        new(.145, .18, .52, 38, 2, 1.6, .28),
        new(.385, .82, .58, -12, 4, 1.8, .28),
        new(.555, .15, .55, 27, 0, 1.6, .42),
        new(.805, .47, .58, -37, 2, 1.8, .28),
        new(.265, .48, .62, 41, 3, 1.6, .28),
        new(.665, .58, .50, -8, 1, 1.8, .42),
        new(.435, .36, .48, 12, 0, 1.6, .28),
        new(.895, .85, .52, -19, 4, 1.6, .28)
    };
    private static readonly (double X, double Y, double Radius)[] DoodleHalftone =
    {
        (-.72, .18, .14), (-.28, .09, .19), (.21, .23, .15),
        (.63, .11, .10), (-.48, .58, .11), (.02, .69, .16), (.46, .57, .12)
    };

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 4 || h < 4) return;
        // The containing StatWidget rounded Border is the sole clip owner.
        // No internal rectangle, header lane or value band may cut the artwork.
        var rect = new Rect(0,0,w,h);
        using var opacity = context.PushOpacity(Surface == "Gauge" ? .22 : 1); // local ink weights below
        // Only an explicit persisted/selected surface paints. The default Outline
        // keeps the user's transparent, shadow-free HOME chrome.
        if (Surface == "Solid" || Surface == "Glass")
        {
            var key = Surface == "Glass" ? "SurfaceElevatedBrush" : "CardBackgroundBrush";
            var brush = this.FindResource(key) is IBrush resource ? resource : new SolidColorBrush(Color.Parse("#18202C"));
            context.DrawRectangle(brush, null, rect);
        }
        else if (Surface == "Gradient")
        {
            var color = Accent is ISolidColorBrush solid ? solid.Color : Colors.SteelBlue;
            var gradient = new LinearGradientBrush { StartPoint = new RelativePoint(0,0,RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, .65, RelativeUnit.Relative) };
            gradient.GradientStops.Add(new GradientStop(Color.FromArgb(56,color.R,color.G,color.B),0));
            gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0,color.R,color.G,color.B),1));
            context.DrawRectangle(gradient,null,rect);
        }
        void Dot(double x,double y,double r) => context.DrawEllipse(Accent,null,new Point(x,y),r,r);
        if (Surface == "Gauge")
        {
            // Rust viewbox 100x42: upper semiellipse, never a needle or a circle.
            var rx = (w - 8) / 2;
            var baseline = h - Math.Min(h * .4, 100) - 8;
            var ry = Math.Max(2, (baseline - 48) * 28 / 40);
            Point At(double ratio) => new(w / 2 - rx * Math.Cos(Math.PI * ratio),
                baseline - ry * Math.Sin(Math.PI * ratio));
            StreamGeometry Arc(double ratio)
            {
                var geometry = new StreamGeometry();
                using var path = geometry.Open();
                path.BeginFigure(At(0), false);
                for (int step = 1; step <= 64; step++) path.LineTo(At(ratio * step / 64));
                path.EndFigure(false);
                return geometry;
            }
            context.DrawGeometry(null, new Pen(Accent, 3), Arc(1));
            if (GaugeRatio > .001)
                context.DrawGeometry(null, new Pen(Accent, 4), Arc(Math.Clamp(GaugeRatio, 0, 1)));
            return;
        }
        if (Pattern == "Seigaiha")
        {
            // Preserve design.slint:2409-2414 proportions at reference 240x180.
            // One shared scalar keeps circles round and scales their strokes too.
            // Actual corners remain the anchors; only the outer Border clips.
            var scale = Math.Min(w, h) / 180;
            var pen = new Pen(Accent, 1.5 * scale);
            void Ring(Point center, double radius, double alpha)
            {
                using var ink = context.PushOpacity(alpha);
                context.DrawEllipse(null, pen, center, radius * scale, radius * scale);
            }
            var bottomRight = new Point(w, h);
            Ring(bottomRight, 28, .22);
            Ring(bottomRight, 52, .20);
            Ring(bottomRight, 76, .18);
            Ring(new Point(0, 0), 20, .18);
            Ring(new Point(0, 0), 40, .15);
            return; // Source alphas must not acquire the blanket .22 motif multiplier.
        }
        // Motifs sit behind native foreground text. Low continuous ink replaces
        // hard geometric text exclusions; explicit surface fills above keep their strength.
        using var backgroundInk = context.PushOpacity(.22);
        switch (Pattern)
        {
            case "Doodle":
            {
                // Art-directed normalized full-card anchors, never cells/tiles.
                var left = 0d;
                var top = 0d;
                var span = w;
                var band = h;
                var count = span >= 600 && band >= 90 ? 16 : span >= 300 && band >= 38 ? 12 : 8;
                for (var i = 0; i < count; i++)
                {
                    var mark = DoodleComposition[i];
                    var cx = left + mark.X * span;
                    var cy = top + mark.Y * band;
                    // Scale the gestures, not a reserved internal drawing lane.
                    // Natural off-edge strokes are clipped only by the outer widget.
                    var r = Math.Min(18, Math.Min(span * .026, band * .07)) * mark.Scale;
                    var ink = new Pen(Accent, mark.Weight);
                    using var localInk = context.PushOpacity(mark.Opacity);
                    var angle = mark.Tilt * Math.PI / 180;
                    Point P(double x, double y) => new(cx + r * (x * Math.Cos(angle) - y * Math.Sin(angle)),
                        cy + r * (x * Math.Sin(angle) + y * Math.Cos(angle)));
                    var geometry = new StreamGeometry();
                    using (var path = geometry.Open())
                    {
                        void Move(double x, double y) => path.BeginFigure(P(x, y), false);
                        void Line(double x, double y) => path.LineTo(P(x, y));
                        void Curve(double x1, double y1, double x2, double y2, double x, double y)
                            => path.CubicBezierTo(P(x1, y1), P(x2, y2), P(x, y));
                        switch (mark.Kind)
                        {
                            case 0: // loose asymmetric loop, with an open trailing curl
                                Move(.8, -.45);
                                Curve(.25, -1.15, -1.2, -.55, -.85, .25);
                                Curve(-.5, 1.05, .9, .8, .9, -.05);
                                Curve(.85, -.6, -.2, -.7, -.35, -.15);
                                path.EndFigure(false);
                                break;
                            case 1: // off-axis manga starburst, unequal pointed arms
                                Move(-.12, -.28); Line(.12, -1.25); Line(.32, -.26);
                                Line(1.1, -.48); Line(.38, .1); Line(.68, .85);
                                Line(.04, .36); Line(-.65, 1.05); Line(-.36, .13);
                                Line(-1.15, -.2); Line(-.12, -.28);
                                path.EndFigure(false);
                                break;
                            case 2: // long bowed motion streak and shorter echo
                                Move(-1.4, .48); Curve(-.65, -.6, .45, -.7, 1.4, -.18);
                                path.EndFigure(false);
                                Move(-.8, .65); Curve(-.2, .05, .55, -.1, 1, .16);
                                path.EndFigure(false);
                                break;
                            case 3: // irregular flowing S / scribble, not a sine-wave tile
                                Move(-1.2, .32); Curve(-1.05, -.9, -.2, -.8, -.18, -.08);
                                Curve(-.15, .78, .68, .85, .55, -.08);
                                Curve(.48, -.72, 1.2, -.4, 1.3, .17);
                                path.EndFigure(false);
                                break;
                            default: // three uneven brush ticks beside a small halftone patch
                                Move(-.9, -.3); Line(-.65, -.65); path.EndFigure(false);
                                Move(-.35, -.45); Line(-.12, -.9); path.EndFigure(false);
                                Move(.22, -.28); Line(.4, -.58); path.EndFigure(false);
                                break;
                        }
                    }
                    context.DrawGeometry(null, ink, geometry);
                    if (mark.Kind == 4)
                    {
                        // Seven irregular samples, NOT a repeated full-band dot texture.
                        foreach (var sample in DoodleHalftone)
                        {
                            var p = P(sample.X, sample.Y);
                            Dot(p.X, p.Y, Math.Max(.35, Math.Min(1.3, r * sample.Radius)));
                        }
                    }
                }
                break;
            }
            case "Rust Doodle":
            {
                var top = h * .08;
                var bottom = h * .94;
                using var ink = context.PushOpacity(.22);
                var pen = new Pen(Accent,1.5);
                void Cross(double x, double y, double r)
                {
                    context.DrawLine(pen,new Point(x-r,y),new Point(x+r,y));
                    context.DrawLine(pen,new Point(x,y-r),new Point(x,y+r));
                }
                Cross(w*.08,top,Math.Min(7,h*.06)); Cross(w*.18,bottom,Math.Min(6,h*.05));
                var radius = Math.Min(28,Math.Min(w,h)*.17);
                context.DrawEllipse(null,pen,new Point(w*.84,h*.24),radius,radius);
                context.DrawEllipse(null,pen,new Point(w*.92,h*.88),Math.Min(12,w*.05),Math.Min(12,h*.08));
                Dot(w*.48,top+6,2); Dot(w*.36,bottom-10,2); Dot(w*.7,bottom-4,1.5);
                break;
            }
            case "Dots":
            case "Impulse":
            {
                var left = 0d;
                var right = w;
                var top = 0d;
                var bottom = h;
                var span = right - left;

                using var motifOpacity = context.PushOpacity(.38);
                if (Pattern == "Dots")
                {
                    // Twelve dots at each outer edge across the complete width.
                    for (int row = 0; row < 2; row++)
                        for (int col = 0; col < 12; col++)
                            Dot(left + (col + .5) * span / 12,
                                row == 0 ? top + 3 : bottom - 3, 1.5);
                }
                else if (Pattern == "Impulse")
                {
                    for (int i = 0; i < Wave.Length; i++)
                        Dot(left + 2 + i * (span - 4) / (Wave.Length - 1),
                            bottom - 4 - Wave[i] * (bottom - top - 8), 2);
                }
                break;
            }
        }
    }
}
