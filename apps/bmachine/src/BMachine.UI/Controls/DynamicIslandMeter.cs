using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;

namespace BMachine.UI.Controls;

/// <summary>One lightweight, data-driven paint pass for the focus ring or the reminder reservoir.</summary>
public sealed class DynamicIslandMeter : Control
{
    public static readonly StyledProperty<double> LevelProperty = AvaloniaProperty.Register<DynamicIslandMeter, double>(nameof(Level));
    public static readonly StyledProperty<bool> IsWaterProperty = AvaloniaProperty.Register<DynamicIslandMeter, bool>(nameof(IsWater));
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<DynamicIslandMeter, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<DynamicIslandMeter, IBrush?>(nameof(Track));

    static DynamicIslandMeter() => AffectsRender<DynamicIslandMeter>(LevelProperty, IsWaterProperty, InkProperty, TrackProperty);

    public DynamicIslandMeter()
    {
        if (Application.Current?.Resources["SakugaReducedMotion"] is not true)
            Transitions = [new DoubleTransition { Property = LevelProperty, Duration = TimeSpan.FromMilliseconds(300) }];
    }

    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public bool IsWater { get => GetValue(IsWaterProperty); set => SetValue(IsWaterProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Bounds.Width < 12 || Bounds.Height < 12 || Ink is not { } ink || Track is not { } track) return;
        var level = double.IsFinite(Level) ? Math.Clamp(Level, 0, 1) : 0;
        if (IsWater) DrawWater(context, level, ink, track);
        else DrawFocus(context, level, ink, track);
    }

    private void DrawFocus(DrawingContext context, double level, IBrush ink, IBrush track)
    {
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = Math.Min(Bounds.Width, Bounds.Height) / 2 - 7;
        context.DrawEllipse(null, new Pen(track, 6), center, radius, radius);
        var pen = new Pen(ink, 6, lineCap: PenLineCap.Round);
        if (level >= .999) context.DrawEllipse(null, pen, center, radius, radius);
        else if (level > 0)
        {
            var angle = 2 * Math.PI * level - Math.PI / 2;
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(new Point(center.X, center.Y - radius), false);
                g.ArcTo(new Point(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle)),
                    new Size(radius, radius), 0, level > .5, SweepDirection.Clockwise);
                g.EndFigure(false);
            }
            context.DrawGeometry(null, pen, arc);
        }
    }

    private void DrawWater(DrawingContext context, double level, IBrush ink, IBrush track)
    {
        var tank = new Rect(3, 3, Bounds.Width - 6, Bounds.Height - 6);
        var rim = new RoundedRect(tank, 17);
        using (context.PushClip(rim))
        {
            context.FillRectangle(track, tank);
            if (level > 0)
            {
                var y = tank.Bottom - tank.Height * level;
                var wave = Math.Min(6, tank.Height * Math.Min(level, 1 - level));
                var fill = new StreamGeometry();
                using (var g = fill.Open())
                {
                    g.BeginFigure(new Point(tank.X, y), true);
                    g.CubicBezierTo(new Point(tank.X + tank.Width / 3, y - wave * 2),
                        new Point(tank.X + tank.Width * 2 / 3, y + wave * 2), new Point(tank.Right, y));
                    g.LineTo(tank.BottomRight);
                    g.LineTo(tank.BottomLeft);
                    g.EndFigure(true);
                }
                using (context.PushOpacity(.56)) context.DrawGeometry(ink, null, fill);
            }
            for (var tick = 1; tick <= 3; tick++)
            {
                var y = tank.Y + tank.Height * tick / 4;
                context.DrawLine(new Pen(ink, 1), new Point(tank.X + 6, y), new Point(tank.X + 12, y));
            }
        }
    }
}
