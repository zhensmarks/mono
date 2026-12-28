using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BMachine.UI.Controls;

/// <summary>Compact native adaptation of progress/progress.js: ink capsule, fill glints,
/// lead cloud and ground chips. No demo loop, fake completion, layout expansion or idle timer.
/// The parent ProgressBar retains its native range and automation peer.</summary>
public sealed class SakugaProgressFace : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<SakugaProgressFace, double>(nameof(Value));
    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<SakugaProgressFace, double>(nameof(Minimum));
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<SakugaProgressFace, double>(nameof(Maximum), 100);
    public static readonly StyledProperty<bool> IsIndeterminateProperty = AvaloniaProperty.Register<SakugaProgressFace, bool>(nameof(IsIndeterminate));
    public static readonly StyledProperty<Orientation> OrientationProperty = AvaloniaProperty.Register<SakugaProgressFace, Orientation>(nameof(Orientation));
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<SakugaProgressFace, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> PaperProperty = AvaloniaProperty.Register<SakugaProgressFace, IBrush?>(nameof(Paper));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<SakugaProgressFace, IBrush?>(nameof(Fill));
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public bool IsIndeterminate { get => GetValue(IsIndeterminateProperty); set => SetValue(IsIndeterminateProperty, value); }
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush? Paper { get => GetValue(PaperProperty); set => SetValue(PaperProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    static SakugaProgressFace() => AffectsRender<SakugaProgressFace>(ValueProperty, MinimumProperty, MaximumProperty, IsIndeterminateProperty, OrientationProperty, InkProperty, PaperProperty, FillProperty);
    public SakugaProgressFace() { IsHitTestVisible = false; ClipToBounds = true; }

    public override void Render(DrawingContext dc)
    {
        bool vertical = Orientation == Orientation.Vertical;
        double w = vertical ? Bounds.Height : Bounds.Width, h = vertical ? Bounds.Width : Bounds.Height;
        if (w < 2 || h < 2) return;
        using var transform = dc.PushTransform(vertical ? Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(0, Bounds.Height) : Matrix.Identity);
        var ink = Ink ?? Brushes.Black; var paper = Paper ?? Brushes.White; var fill = Fill ?? ink;
        double stroke = Math.Min(2, h / 4), inset = stroke / 2;
        var box = new Rect(inset, inset, w - stroke, h - stroke);
        double radius = h / 2;
        dc.DrawRectangle(paper, new Pen(ink, stroke), box, radius, radius);
        using var clip = dc.PushGeometryClip(new RectangleGeometry(box, radius, radius));
        if (IsIndeterminate)
        {
            // Unknown duration: static speed hatching, never a percentage or check.
            for (int i = 0; i < Math.Min(128, (int)(w / 8) + 1); i++)
                dc.DrawLine(new Pen(fill, Math.Max(1, h / 4)), new Point(i * 8, h), new Point(i * 8 + h, 0));
            return;
        }
        double p = Maximum > Minimum ? Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1) : 0;
        double lead = inset + (w - stroke) * p;
        if (p <= 0) return;
        dc.DrawRectangle(fill, null, new Rect(inset, inset, Math.Max(0, lead - inset), h - stroke));
        if (h >= 6)
        {
            dc.DrawLine(new Pen(paper, Math.Max(1, h / 6)), new Point(Math.Max(2, lead - 17), h * .25), new Point(Math.Max(2, lead - 13), h * .25));
            if (p < 1) for (int i = 0; i < 4; i++)
                dc.DrawEllipse(paper, new Pen(ink, Math.Min(1, stroke)), new Point(lead - i * h * .17, h * (.45 + (i % 2) * .16)), h * (.27 - i * .025), h * .28);
            for (int i = 1; i <= 5; i++) if (w * i / 6 < lead)
                dc.DrawLine(new Pen(ink, 1), new Point(w * i / 6, h - 2), new Point(w * i / 6 + 2, h - 4));
        }
    }
}
