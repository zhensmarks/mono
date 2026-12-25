using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BMachine.UI.Controls;
using Xunit;

namespace BMachine.UI.AvatarPixelTests;

/// <summary>
/// Bukti piksel untuk lirik pill: saat separuh baris sudah "dinyanyikan", huruf yang belum
/// dinyanyikan harus tetap terlihat (bukan menghilang) dengan warna redup non-putih, dan
/// huruf yang sudah dinyanyikan memakai warna kontras. Ini mengunci persyaratan pengguna:
/// teks tidak tampil tapi ter-fill, serta warna isi harus dibalik.
/// </summary>
public class IslandKaraokePixelTests
{
    private static readonly IBrush Base = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));
    private static readonly IBrush Fill = new SolidColorBrush(Color.FromArgb(0xFF, 0xF2, 0xF3, 0xF5));
    private static readonly Color Background = Color.FromRgb(0x1A, 0x1C, 0x20);

    private static (double SungMax, double SungMin, int SungPixels, double UnsungMax, int UnsungPixels) Measure(
        string text, double progress, int width = 320, int height = 60)
    {
        var karaoke = new IslandKaraokeText
        {
            Text = text,
            Progress = progress,
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            BaseForeground = Base,
            Fill = Fill
        };
        var window = new Window
        {
            Width = width,
            Height = height,
            Background = new SolidColorBrush(Background),
            Content = karaoke
        };
        window.Show();
        try
        {
            window.UpdateLayout();
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
            bitmap.Render(window);
            var size = bitmap.PixelSize;
            var buffer = new byte[size.Width * size.Height * 4];
            unsafe
            {
                fixed (byte* p = buffer)
                {
                    bitmap.CopyPixels(new PixelRect(0, 0, size.Width, size.Height), (nint)p, buffer.Length, size.Width * 4);
                }
            }

            // Bagi kolom jadi dua: kiri (sudah tersapu) dan kanan (belum tersapu).
            var cut = (int)(size.Width * 0.45);
            double sungMax = 0, unsungMax = 0;
            int sungPixels = 0, unsungPixels = 0;
            double sungMin = 999;
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < size.Width; x++)
                {
                    var i = (y * size.Width + x) * 4;
                    var lum = (buffer[i + 2] * 0.299 + buffer[i + 1] * 0.587 + buffer[i] * 0.114) / 255.0;
                    if (lum < 0.18) continue; // latar/antialias gelap: bukan tinta
                    if (x < cut)
                    {
                        sungPixels++;
                        sungMax = Math.Max(sungMax, lum);
                        sungMin = Math.Min(sungMin, lum);
                    }
                    else
                    {
                        unsungPixels++;
                        unsungMax = Math.Max(unsungMax, lum);
                    }
                }
            }
            return (sungMax, sungMin, sungPixels, unsungMax, unsungPixels);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void UnsungTextStaysVisibleAndIsDimmerThanSungText()
    {
        var (sungMax, _, sungPixels, unsungMax, unsungPixels) = Measure("Baris lirik sedang dinyanyikan", 0.5);
        Assert.True(sungPixels > 200, $"tinta tersapu terlalu sedikit: {sungPixels}");
        Assert.True(unsungPixels > 200, $"tinta belum tersapu tidak tampil: {unsungPixels}");
        Assert.True(sungMax > 0.75, $"isi tersapu harus kontras: {sungMax:0.00}");
        Assert.True(unsungMax > 0.25, $"sisa teks harus tetap terbaca: {unsungMax:0.00}");
        Assert.True(unsungMax < sungMax - 0.15, $"sisa teks harus lebih redup: sung {sungMax:0.00} vs unsung {unsungMax:0.00}");
    }

    [AvaloniaFact]
    public void NothingIsHiddenAtZeroProgress()
    {
        var (_, _, _, unsungMax, unsungPixels) = Measure("Baris lirik sedang dinyanyikan", 0);
        Assert.True(unsungPixels > 400, $"saat progress 0 seluruh baris harus tampil: {unsungPixels}");
        Assert.True(unsungMax > 0.25, $"saat progress 0 teks harus terbaca: {unsungMax:0.00}");
    }

    [AvaloniaFact]
    public void FillSweepFollowsSungTempoNotInstrumentalGap()
    {
        // Jarak ke baris berikutnya 12 detik: sapuan tidak boleh ikut 12 detik.
        var sweep = IslandKaraokeText.FillDuration("Gonna get away for the summer", 12);
        Assert.InRange(sweep, 1.5, 8.0);
        // Baris pendek cepat: tidak lebih lama dari jarak yang tersedia.
        Assert.True(IslandKaraokeText.FillDuration("Ya", 1.0) <= 1.0);
        // Tanda jeda menahan cahaya lebih lama daripada huruf biasa.
        var weights = IslandKaraokeText.Weights("Aku — pergi");
        var dash = Array.IndexOf("Aku — pergi".ToCharArray(), '—');
        Assert.True(weights[dash] > weights[0] * 3);
    }
}
