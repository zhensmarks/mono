using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BMachine.UI.Views;

/// <summary>Static task illustrations for the Toolbox launcher; no image decoding or animation.</summary>
public sealed class LauncherModuleArtwork : Control
{
    public static readonly StyledProperty<string> MotifProperty =
        AvaloniaProperty.Register<LauncherModuleArtwork, string>(nameof(Motif), "");
    public static readonly StyledProperty<IBrush?> InkProperty =
        AvaloniaProperty.Register<LauncherModuleArtwork, IBrush?>(nameof(Ink));

    public string Motif { get => GetValue(MotifProperty); set => SetValue(MotifProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }

    private static readonly Geometry Frames = Geometry.Parse("M76 17H207V100 M60 32H191V116 M41 48H176V134H41Z M52 59H165V122H52Z M53 120L82 87L110 109L129 94L164 120 M199 115H227 M213 101V129");
    private static readonly Geometry Labels = Geometry.Parse("M21 27H164V64H21Z M83 89H225V126H83Z M58 71V107H78 M70 100L78 107L70 114 M35 39H51V52H35Z M97 101H112V114H97Z M61 46H149 M123 107H211");
    private static readonly Geometry Copies = Geometry.Parse("M35 24H112 M35 24V115 M70 36H145 M70 36V127 M107 48H204V141H107Z M121 61H190V105H121Z M121 118H189 M121 129H162 M214 72H238 M226 60V84");
    private static readonly Geometry Sheet = Geometry.Parse("M24 33H226V126H24Z M24 56H226 M24 79H226 M24 102H226 M74 56V126 M149 56V126 M84 69H130 M161 92H205 M36 114H62");
    private static readonly Geometry Module = Geometry.Parse("M62 44L125 18L188 44V115L125 141L62 115Z M62 44L125 70L188 44 M125 70V141 M94 31L157 57");

    static LauncherModuleArtwork() => AffectsRender<LauncherModuleArtwork>(InkProperty, MotifProperty);

    public override void Render(DrawingContext context)
    {
        if (Ink is not { } ink || Bounds.Width < 1 || Bounds.Height < 1) return;
        var scale = Math.Min(Bounds.Width / 274, Bounds.Height / 174);
        var offset = new Vector((Bounds.Width - 250 * scale) / 2, (Bounds.Height - 160 * scale) / 2);
        using var transform = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset));
        var outline = Motif switch { "layers" => Frames, "type" => Labels, "copy" => Copies, "db" => Sheet, _ => Module };
        context.DrawGeometry(null, new Pen(ink, 3.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), outline);
        if (Motif == "layers") context.DrawEllipse(ink, null, new Point(141, 75), 8, 8);
    }
}
