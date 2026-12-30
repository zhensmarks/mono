using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace BMachine.UI.Controls;

/// <summary>
/// Teks lirik dengan efek "mengisi warna" (karaoke fill) ala Aeri/Lucid.
/// Satu <see cref="FormattedText"/> saja untuk seluruh baris: huruf yang sudah dinyanyikan
/// diwarnai <see cref="Fill"/>, sisanya <see cref="BaseForeground"/>. Karena hanya ada satu
/// layout, pembungkusan (wrap) ke baris baru tetap utuh dan isi bergerak per huruf dari kiri
/// ke kanan tanpa memotong teks.
/// Panjang isi mengikuti bobot huruf: tanda jeda (—, –, …, koma, titik dua) ditahan lebih
/// lama supaya cahaya berhenti di tempat penyanyi berhenti, bukan rata per huruf.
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
    public static readonly StyledProperty<TextTrimming> TrimmingProperty =
        AvaloniaProperty.Register<IslandKaraokeText, TextTrimming>(nameof(Trimming), TextTrimming.None);
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<IslandKaraokeText, double>(nameof(Progress));

    private FormattedText? _layout;
    private string? _cachedText;
    private double _cachedWidth = double.NaN;
    private double _cachedFontSize = double.NaN;
    private FontWeight _cachedWeight;
    private FontFamily? _cachedFamily;
    private TextTrimming _cachedTrimming = TextTrimming.None;
    private double[] _weights = [];
    private string? _weightsText;
    private int _painted = -1;

    static IslandKaraokeText()
    {
        AffectsMeasure<IslandKaraokeText>(TextProperty, FontSizeProperty, FontWeightProperty, FontFamilyProperty, TrimmingProperty);
        AffectsRender<IslandKaraokeText>(TextProperty, BaseForegroundProperty, FillProperty,
            FontSizeProperty, FontWeightProperty, FontFamilyProperty, ProgressProperty, TrimmingProperty);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public IBrush? BaseForeground { get => GetValue(BaseForegroundProperty); set => SetValue(BaseForegroundProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public TextTrimming Trimming { get => GetValue(TrimmingProperty); set => SetValue(TrimmingProperty, value); }
    public double Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }

    /// <summary>Jumlah huruf yang sudah diwarnai <see cref="Fill"/> saat ini.</summary>
    public int FilledCharacters
    {
        get
        {
            var text = Text ?? string.Empty;
            if (text.Length == 0) return 0;
            var progress = double.IsFinite(Progress) ? Math.Clamp(Progress, 0, 1) : 0;
            var weights = WeightsFor(text);
            return Math.Clamp((int)Math.Floor(CharAt(weights, progress)), 0, text.Length);
        }
    }

    /// <summary>Jumlah baris hasil pembungkusan teks pada lebar tertentu.</summary>
    public int LineCount { get; private set; }

    /// <summary>
    /// Bobot tiap huruf: berapa lama "dinyanyikan", dalam satuan satu huruf biasa.
    /// Tanda jeda ditahan (cahaya berhenti sesudahnya), strip di dalam kata dianggap huruf.
    /// </summary>
    public static double[] Weights(string? text)
    {
        text ??= string.Empty;
        var weights = new double[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var spaceBefore = i > 0 && char.IsWhiteSpace(text[i - 1]);
            var spaceAfter = i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]);
            weights[i] = c switch
            {
                '—' or '–' => 6,
                '-' when spaceBefore || spaceAfter || i == 0 => 6,
                '…' or '⋯' or '‥' => 5,
                '.' when i + 1 < text.Length && text[i + 1] == '.' => 2.5,
                ',' or ';' or ':' or '，' or '、' or '。' or '：' or '；' or '·' => 3,
                '!' or '?' or '！' or '？' => 2,
                _ when char.IsWhiteSpace(c) => 0.6,
                _ => 1
            };
        }
        return weights;
    }

    /// <summary>
    /// Posisi cahaya dalam satuan huruf (boleh pecahan) saat <paramref name="progress"/> (0..1)
    /// dari waktu baris sudah lewat. Tanda jeda langsung menyala lalu ditahan.
    /// </summary>
    public static double CharAt(double[] weights, double progress)
    {
        if (weights.Length == 0) return 0;
        var total = 0.0;
        foreach (var w in weights) total += w;
        if (total <= 0) return 0;
        var target = Math.Clamp(double.IsFinite(progress) ? progress : 0, 0, 1) * total;
        var sum = 0.0;
        for (var i = 0; i < weights.Length; i++)
        {
            var w = weights[i];
            if (sum + w >= target)
            {
                if (w > 1.5) return i + 1;
                return i + (w > 0 ? (target - sum) / w : 1);
            }
            sum += w;
        }
        return weights.Length;
    }

    /// <summary>
    /// Lama cahaya menyapu satu baris, detik. Kebanyakan jarak ke baris berikutnya adalah
    /// jeda instrumental; kalau disapu sepanjang jarak itu, isi warna tertinggal jauh dari
    /// suara (terlihat seperti lirik telat). Sapuan mengikuti tempo nyanyi baris itu, lalu
    /// berhenti penuh sampai baris berikutnya tiba.
    /// </summary>
    public static double FillDuration(string? text, double gapToNext)
    {
        var weights = Weights(text);
        var total = 0.0;
        foreach (var w in weights) total += w;
        var natural = 0.3 + total * 0.075;
        var slowest = 0.3 + total * 0.17;
        if (gapToNext <= 0.3) return natural;
        return Math.Max(0.8, Math.Min(gapToNext * 0.92, slowest));
    }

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
        EnsureLayout(width);
        return _layout?.Height ?? 0;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        var height = width > 0 ? MeasureHeight(width) : FontSize * 1.4;
        return new Size(width, height);
    }

    /// <summary>
    /// Gambar seluruh baris sekali. Hanya dua span warna yang diubah per langkah —
    /// tidak ada shaping/layout ulang tiap huruf, jadi tidak ada biaya per tick yang
    /// menahan UI thread (penyebab lirik tertinggal dari lagu).
    /// </summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var width = Bounds.Width;
        if (width <= 0) return;
        EnsureLayout(width);
        if (_layout is null) return;

        var text = Text ?? string.Empty;
        var progress = double.IsFinite(Progress) ? Math.Clamp(Progress, 0, 1) : 0;
        var painted = Math.Clamp((int)Math.Floor(CharAt(WeightsFor(text), progress)), 0, text.Length);
        var visibleLength = text.Length;
        painted = Math.Min(painted, visibleLength);

        if (painted != _painted || _painted < 0)
        {
            _painted = painted;
            var baseBrush = BaseForeground ?? Brushes.Gray;
            var fillBrush = Fill ?? Brushes.White;
            // Isi dulu, lalu sisanya: dua span, satu layout. Span kosong aman (count 0).
            _layout.SetForegroundBrush(fillBrush, 0, painted);
            _layout.SetForegroundBrush(baseBrush, painted, visibleLength - painted);
        }
        context.DrawText(_layout, new Point(0, 0));
    }

    private double[] WeightsFor(string text)
    {
        if (_weightsText == text) return _weights;
        _weightsText = text;
        _weights = Weights(text);
        return _weights;
    }

    private void EnsureLayout(double width)
    {
        var text = Text ?? string.Empty;
        var family = FontFamily ?? Avalonia.Media.FontFamily.Default;
        if (Math.Abs(width - _cachedWidth) <= 0.5 && _cachedText == text
            && Math.Abs(FontSize - _cachedFontSize) <= 0.01 && _cachedWeight == FontWeight
            && Equals(_cachedFamily, family) && _cachedTrimming == Trimming)
            return;

        _cachedText = text;
        _cachedWidth = width;
        _cachedFontSize = FontSize;
        _cachedWeight = FontWeight;
        _cachedFamily = family;
        _cachedTrimming = Trimming;
        _painted = -1;
        _layout = text.Length == 0 ? null : new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyle.Normal, FontWeight), FontSize, Brushes.Transparent)
        {
            MaxTextWidth = width,
            MaxTextHeight = Trimming == TextTrimming.None ? double.PositiveInfinity : FontSize * 1.5,
            Trimming = Trimming
        };
        LineCount = _layout is null ? 0 : Math.Max(1, (int)Math.Round(_layout.Height / Math.Max(1, FontSize * 1.32)));
    }
}
