using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace BMachine.UI.Controls;

/// <summary>
/// Teks lirik dengan efek "mengisi warna" (karaoke fill) ala Aeri/Lucid:
/// teks penuh digambar dengan warna dasar <see cref="BaseForeground"/>, lalu prefiks
/// teks sepanjang <see cref="Progress"/> (0..1) digambar ulang dengan warna <see cref="Fill"/>
/// di posisi yang sama — jadi isi bergerak per huruf dari kiri ke kanan.
/// Teks panjang dibungkus ke baris baru (wrap), tidak dipotong/ellipsis.
/// </summary>
public sealed class IslandKaraokeText : Control
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<IslandKaraokeText, string?>(nameof(Text));
    public static readonly StyledProperty<IBrush?> BaseForegroundProperty =
        AvaloniaProperty.Register<IslandKaraokeText, IBrush?>(nameof(BaseForeground));
    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<IslandKaraokeText, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<double> FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner<IslandKaraokeText>();
    public static readonly StyledProperty<FontWeight> FontWeightProperty =
        TextElement.FontWeightProperty.AddOwner<IslandKaraokeText>();
    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner<IslandKaraokeText>();
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<IslandKaraokeText, double>(nameof(Progress));

    private FormattedText? _full;
    private FormattedText? _prefix;
    private int _prefixLength = -1;
    private string? _measuredText;
    private double _measuredWidth = double.NaN;
    private double _measuredFontSize = double.NaN;
    private FontWeight _measuredWeight;

    static IslandKaraokeText()
    {
        AffectsMeasure<IslandKaraokeText>(TextProperty, FontSizeProperty, FontWeightProperty, FontFamilyProperty);
        AffectsRender<IslandKaraokeText>(TextProperty, BaseForegroundProperty, FillProperty,
            FontSizeProperty, FontWeightProperty, FontFamilyProperty, ProgressProperty);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public IBrush? BaseForeground { get => GetValue(BaseForegroundProperty); set => SetValue(BaseForegroundProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }

    /// <summary>Jumlah prefiks huruf yang diwarnai <see cref="Fill"/> saat ini (0 bila Progress 0).</summary>
    public int FilledCharacters
    {
        get
        {
            var text = Text ?? string.Empty;
            if (text.Length == 0) return 0;
            var progress = double.IsFinite(Progress) ? Math.Clamp(Progress, 0, 1) : 0;
            return (int)Math.Round(progress * text.Length);
        }
    }

    /// <summary>Jumlah baris hasil pembungkusan teks pada lebar tertentu.</summary>
    public int LineCount { get; private set; }

    /// <summary>Hitung jumlah baris teks ter-wrap tanpa perlu kontrol (dipakai VM untuk tinggi pill).</summary>
    public static int CountLines(string? text, double fontSize, FontWeight weight, double width)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        if (width <= 0) return 1;
        try
        {
            var layout = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, weight), fontSize, Brushes.Transparent)
            {
                MaxTextWidth = width
            };
            return Math.Max(1, (int)Math.Round(layout.Height / Math.Max(1, fontSize * 1.32)));
        }
        catch (Exception)
        {
            // Tanpa platform Avalonia (unit test VM) font manager tidak tersedia: perkiraan lebar rata-rata 0,55 em.
            var perLine = Math.Max(1, (int)Math.Floor(width / Math.Max(1, fontSize * 0.55)));
            var lines = 0;
            foreach (var part in text.Split('\n'))
                lines += Math.Max(1, (int)Math.Ceiling(part.Length / (double)perLine));
            return Math.Max(1, lines);
        }
    }

    /// <summary>Tinggi teks penuh pada lebar yang diberikan (untuk ukur layout).</summary>
    public double MeasureHeight(double width)
    {
        EnsureText(width);
        return _full?.Height ?? 0;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        var height = width > 0 ? MeasureHeight(width) : FontSize * 1.4;
        return new Size(width, height);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var width = Bounds.Width;
        if (width <= 0) return;
        EnsureText(width);
        if (_full is null) return;
        var origin = new Point(0, 0);

        var text = Text ?? string.Empty;
        var progress = double.IsFinite(Progress) ? Math.Clamp(Progress, 0, 1) : 0;
        var chars = (int)Math.Round(progress * text.Length);

        if (chars <= 0)
        {
            _full.SetForegroundBrush(BaseForeground ?? Brushes.Gray);
            context.DrawText(_full, origin);
            return;
        }
        if (chars >= text.Length)
        {
            _full.SetForegroundBrush(Fill ?? BaseForeground ?? Brushes.White);
            context.DrawText(_full, origin);
            return;
        }
        // Teks penuh dengan warna dasar dulu, lalu prefiks terisi digambar di atasnya.
        _full.SetForegroundBrush(BaseForeground ?? Brushes.Gray);
        context.DrawText(_full, origin);
        if (_prefix is null || _prefixLength != chars)
        {
            _prefixLength = chars;
            _prefix = new FormattedText(text[..chars], CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily, FontStyle.Normal, FontWeight), FontSize, Brushes.Transparent)
            {
                MaxTextWidth = width
            };
        }
        _prefix.SetForegroundBrush(Fill ?? Brushes.White);
        context.DrawText(_prefix, origin);
    }

    private void EnsureText(double width)
    {
        var text = Text ?? string.Empty;
        var family = FontFamily ?? Avalonia.Media.FontFamily.Default;
        if (Math.Abs(width - _measuredWidth) > 0.5 || _measuredText != text
            || Math.Abs(FontSize - _measuredFontSize) > 0.01 || _measuredWeight != FontWeight)
        {
            _measuredText = text;
            _measuredWidth = width;
            _measuredFontSize = FontSize;
            _measuredWeight = FontWeight;
            _prefix = null;
            _prefixLength = -1;
            _full = text.Length == 0 ? null : new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(family, FontStyle.Normal, FontWeight), FontSize, Brushes.Transparent)
            {
                MaxTextWidth = width
            };
            LineCount = _full is null ? 0 : Math.Max(1, (int)Math.Round(_full.Height / Math.Max(1, FontSize * 1.32)));
        }
    }
}
