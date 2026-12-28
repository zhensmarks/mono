using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;

namespace BMachine.UI.Controls;

/// <summary>Compact rounded progress lane for the Dynamic Island timer pages.</summary>
public sealed class IslandProgressTrack : Control
{
    public static readonly StyledProperty<double> LevelProperty =
        AvaloniaProperty.Register<IslandProgressTrack, double>(nameof(Level));
    public static readonly StyledProperty<IBrush?> InkProperty =
        AvaloniaProperty.Register<IslandProgressTrack, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> TrackProperty =
        AvaloniaProperty.Register<IslandProgressTrack, IBrush?>(nameof(Track));

    static IslandProgressTrack() => AffectsRender<IslandProgressTrack>(LevelProperty, InkProperty, TrackProperty);

    public IslandProgressTrack()
    {
        if (Application.Current?.Resources["SakugaReducedMotion"] is not true)
            Transitions = [new DoubleTransition { Property = LevelProperty, Duration = TimeSpan.FromMilliseconds(260) }];
    }

    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0) return;
        var radius = height / 2;
        var track = Track ?? Brushes.DimGray;
        var ink = Ink ?? Brushes.White;
        context.DrawRectangle(track, null, new Rect(0, 0, width, height), radius, radius);
        var level = double.IsFinite(Level) ? Math.Clamp(Level, 0, 1) : 0;
        var fillWidth = width * level;
        if (fillWidth <= 0) return;
        context.DrawRectangle(ink, null, new Rect(0, 0, fillWidth, height), Math.Min(radius, fillWidth / 2), radius);
    }
}
