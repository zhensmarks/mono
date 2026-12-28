using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BMachine.UI.Services;

namespace BMachine.UI.Controls;

/// <summary>Static manga ink, clipped by the widget's rounded template border.
/// No bitmaps, frame callbacks or timers per widget.</summary>
public sealed class SakugaWidgetBackdrop : Control
{
    public static readonly StyledProperty<IBrush> InkProperty =
        AvaloniaProperty.Register<SakugaWidgetBackdrop, IBrush>(nameof(Ink), Brushes.Black);
    public static readonly StyledProperty<IBrush> AccentProperty =
        AvaloniaProperty.Register<SakugaWidgetBackdrop, IBrush>(nameof(Accent), Brushes.MediumPurple);
    public static readonly StyledProperty<string> ArtworkProperty =
        AvaloniaProperty.Register<SakugaWidgetBackdrop, string>(nameof(Artwork), SakugaWidgetArtwork.Original);
    public IBrush Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public string Artwork { get => GetValue(ArtworkProperty); set => SetValue(ArtworkProperty, value); }
    static SakugaWidgetBackdrop() => AffectsRender<SakugaWidgetBackdrop>(InkProperty, AccentProperty, ArtworkProperty);

    // Shared vector paths in a right-aligned 140-DIP composition. No asset work on non-Katakana selections.
    private static readonly Lazy<Geometry> Fuwa = new(() => SakugaFxHost.Word("fuwa"));
    private static readonly Lazy<Geometry> SpeedStrokes = new(() => Geometry.Parse(
        "M142 29 L76 67 L145 35 Z M146 43 L53 94 L150 50 Z M146 59 L97 83 L148 63 Z " +
        "M145 70 L44 116 L149 77 Z M146 86 L86 110 L148 92 Z M144 100 L74 131 L147 105 Z " +
        "M143 117 L110 129 L145 122 Z M125 66 L107 75 L123 64 Z M82 91 L65 103 L81 94 Z"));
    private static readonly Lazy<Geometry> PanelPaper = new(() => Geometry.Parse(
        "M101 29 L141 18 L141 70 L85 81 Z M83 88 L141 77 L141 141 L67 141 Z"));
    private static readonly Lazy<Geometry> PanelRules = new(() => Geometry.Parse(
        "M101 29 L141 18 M85 81 L101 29 M85 81 L141 70 M67 141 L83 88 L141 77 M93 116 L131 108"));

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 4 || h < 4) return;
        if (Artwork == SakugaWidgetArtwork.Minimal) return;
        using var clip = context.PushClip(new Rect(Bounds.Size));
        switch (Artwork)
        {
            case SakugaWidgetArtwork.Katakana:
            case SakugaWidgetArtwork.SpeedLines:
            case SakugaWidgetArtwork.Halftone:
            case SakugaWidgetArtwork.Panels:
                // Uniform scale and a right anchor preserve the motif on compact cards;
                // the outer template continues to own rounded clipping and native text layout.
                var scale = Math.Min(Math.Min(w * .86, h * .86), 220) / 140;
                using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(w - 140 * scale, h - 140 * scale)))
                    DrawIllustration(context);
                break;
            default:
                DrawOriginal(context, w, h);
                break;
        }
    }

    private void DrawIllustration(DrawingContext context)
    {
        switch (Artwork)
        {
            case SakugaWidgetArtwork.Katakana:
                // フワッ: a soft float/whiff, used as ambient lettering, never as status feedback.
                var word = Fuwa.Value;
                var bounds = word.Bounds;
                var scale = 104 / bounds.Width;
                using (context.PushOpacity(.24))
                using (context.PushTransform(Matrix.CreateTranslation(-bounds.X, -bounds.Y) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(32, 68)))
                    context.DrawGeometry(Accent, null, word);
                break;
            case SakugaWidgetArtwork.SpeedLines:
                using (context.PushOpacity(.23)) context.DrawGeometry(Accent, null, SpeedStrokes.Value);
                break;
            case SakugaWidgetArtwork.Halftone:
                using (context.PushOpacity(.22))
                    for (int col = 0; col < 10; col++)
                    for (int row = 0; row < 10 - col; row++)
                    {
                        var radius = 1 + (9 - col - row) * .32;
                        context.DrawEllipse(Accent, null, new Point(136 - col * 8 - (row % 2) * 4, 38 + row * 9), radius, radius);
                    }
                break;
            case SakugaWidgetArtwork.Panels:
                using (context.PushOpacity(.12)) context.DrawGeometry(Accent, null, PanelPaper.Value);
                using (context.PushOpacity(.17)) context.DrawGeometry(null, new Pen(Ink, 1.3), PanelRules.Value);
                break;
        }
    }

    private void DrawOriginal(DrawingContext context, double w, double h)
    {
        // Corner-anchored seigaiha rings retain round geometry on narrow cards.
        var scale = Math.Min(w, h) / 140;
        using (context.PushOpacity(.18))
        {
            var pen = new Pen(Accent, 1.5 * scale);
            for (int i = 1; i <= 5; i++)
            {
                var r = i * 17 * scale;
                context.DrawEllipse(null, pen, new Point(w, h), r, r);
            }
            for (int i = 1; i <= 3; i++)
            {
                var r = i * 13 * scale;
                context.DrawEllipse(null, pen, default, r, r);
            }
        }
        // Bounded screentone wedge: soft enough to keep native text readable.
        using (context.PushOpacity(.10))
            for (int row = 0; row < 6; row++)
                for (int col = 0; col < 8 - row; col++)
                    context.DrawEllipse(Ink, null,
                        new Point(w - (col + .5) * 8 * scale, (row + .5) * 8 * scale),
                        .8 * scale, .8 * scale);
    }
}
