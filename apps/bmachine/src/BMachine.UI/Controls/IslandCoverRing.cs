using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;

namespace BMachine.UI.Controls;

/// <summary>
/// Cincin progres 2 px mengelilingi sampul bulat — pola pill Aeri/ytm-rs: busur aksen
/// mulai jam 12 berputar searah jarum jam sepanjang progres lagu.
/// </summary>
public sealed class IslandCoverRing : Control
{
    public static readonly StyledProperty<double> FractionProperty =
        AvaloniaProperty.Register<IslandCoverRing, double>(nameof(Fraction));
    public static readonly StyledProperty<IBrush?> InkProperty =
        AvaloniaProperty.Register<IslandCoverRing, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> TrackProperty =
        AvaloniaProperty.Register<IslandCoverRing, IBrush?>(nameof(Track));
    public static readonly StyledProperty<double> StrokeProperty =
        AvaloniaProperty.Register<IslandCoverRing, double>(nameof(Stroke), 2d);

    static IslandCoverRing() =>
        AffectsRender<IslandCoverRing>(FractionProperty, InkProperty, TrackProperty, StrokeProperty);

    public IslandCoverRing()
    {
        if (Application.Current?.Resources["SakugaReducedMotion"] is not true)
            Transitions = [new DoubleTransition { Property = FractionProperty, Duration = TimeSpan.FromMilliseconds(260) }];
    }

    public double Fraction { get => GetValue(FractionProperty); set => SetValue(FractionProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public double Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1 || height <= 1) return;
        var stroke = Math.Max(0.5, Stroke);
        var radius = Math.Min(width, height) / 2 - stroke / 2;
        if (radius <= 0) return;
        var center = new Point(width / 2, height / 2);
        var track = Track ?? Brushes.DimGray;
        var ink = Ink ?? Brushes.White;
        context.DrawEllipse(null, new Pen(track, stroke), center, radius, radius);
        var fraction = double.IsFinite(Fraction) ? Math.Clamp(Fraction, 0, 1) : 0;
        if (fraction <= 0) return;
        if (fraction >= 0.999)
        {
            context.DrawEllipse(null, new Pen(ink, stroke), center, radius, radius);
            return;
        }
        var startAngle = -Math.PI / 2;
        var sweep = fraction * Math.PI * 2;
        var start = new Point(center.X + radius * Math.Cos(startAngle), center.Y + radius * Math.Sin(startAngle));
        var end = new Point(center.X + radius * Math.Cos(startAngle + sweep), center.Y + radius * Math.Sin(startAngle + sweep));
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(start, false);
            ctx.ArcTo(end, new Size(radius, radius), 0, fraction > 0.5, SweepDirection.Clockwise);
        }
        context.DrawGeometry(null, new Pen(ink, stroke, lineCap: PenLineCap.Round), geometry);
    }
}
