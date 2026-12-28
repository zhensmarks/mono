using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SkiaSharp;
using Xunit;

namespace BMachine.UI.NavigationPixelTests;

internal static class TabRailPixels
{
    internal static Rect Bounds(Control tab, Visual root) => new(tab.TranslatePoint(default, root)!.Value, tab.Bounds.Size);

    internal static void Check(Window window, Control rail, Control selected, params Control[] row) =>
        Check(window, rail, selected, row, compositor: false);

    internal static void Check(Window window, Control rail, Control selected, Control[] row, bool compositor)
    {
        using var image = compositor ? CompositorRaster(window) : Raster(window);
        var owner = Bounds(rail, window);
        var tabs = row.Select(t => Bounds(t, window)).OrderBy(t => t.Left).ToArray();
        var active = Bounds(selected, window);
        var ink = Resource("SakugaInkBrush");
        var paper = Resource("SakugaPaperBrush");
        double center = active.Center.X;
        double top = tabs.Min(t => t.Top);
        var baseline = Math.Min(tabs.Max(t => t.Bottom), owner.Bottom - 1.25);

        // The paper flap interrupts the shared top stroke and rises above idle tabs.
        Assert.True(InkIn(center - 5, center + 5, top, top + 2) >= 6, $"Raised flap missing at {active}, rail {owner}.");
        Assert.Equal(0, InkIn(center - 4, center + 4, top + 4, top + 6));
        foreach (var idle in tabs.Where(b => b != active))
        {
            Assert.Equal(0, InkIn(idle.Center.X - 3, idle.Center.X + 3, top, top + 2));
            Assert.True(InkIn(idle.Center.X - 4, idle.Center.X + 4, top + 4, top + 7) >= 5,
                $"Idle tab must share the outline at rail height: {idle}.");
            Assert.True(InkIn(idle.Center.X - 7, idle.Center.X + 7, baseline - 1, baseline + 1) >= 10,
                $"Idle tab has no common baseline: {idle}.");
        }
        Assert.True(InkIn(center - 7, center + 7, baseline - 1, baseline + 1) >= 10,
            $"Selected tab must stay joined to the bottom rail: {active}.");
        if (rail.Classes.Contains("roundedSakugaRail"))
        {
            CheckEnd(tabs[0], tabs[0].Left - 1, 1);
            CheckEnd(tabs[^1], tabs[^1].Right + 1, -1);
        }
        for (int i = 1; i < tabs.Length; i++)
        {
            if (tabs[i] == active || tabs[i - 1] == active) continue;
            var edge = (tabs[i - 1].Right + tabs[i].Left) / 2;
            int dividerPixels = 0;
            for (int y = (int)Math.Ceiling(top + 7); y < baseline - 2; y++)
                if (InkIn(edge - 1, edge + 1, y, y + 1) > 0) dividerPixels++;
            Assert.True(dividerPixels >= 5, $"Idle tabs must have one shared vertical rule at {edge}.");
        }

        void CheckEnd(Rect tab, double edge, int direction)
        {
            var ceiling = top + (tab == active ? .75 : 5.75);
            int At(double start, double end, double y1, double y2)
            {
                var x1 = edge + direction * start;
                var x2 = edge + direction * end;
                var count = 0;
                for (int x = (int)Math.Ceiling(Math.Min(x1, x2) - .5); x + .5 < Math.Max(x1, x2); x++)
                    for (int y = (int)Math.Ceiling(y1 - .5); y + .5 < y2; y++)
                        if (IsInk(image.GetPixel(x, y))) { count++; break; }
                return count;
            }
            // Check the face itself at each end: a corner must retreat at the
            // crest/baseline, then rejoin the vertical side in the middle.
            Assert.True(At(0, 2, ceiling - .5, ceiling + 1) == 0, $"Square top corner at {edge}/{ceiling}, tab {tab}.");
            Assert.True(At(8, 12, ceiling - 1, ceiling + 2) >= 2, $"Missing rounded crest at {tab}.");
            Assert.True(At(-1.25, 1.25, ceiling + 9, ceiling + 12) > 0, $"Missing outer side at {tab}.");
            Assert.True(At(0, 2, baseline - 1, baseline + .5) == 0, $"Square bottom corner at {edge}/{baseline}, tab {tab}.");
            Assert.True(At(8, 12, baseline - 1, baseline + 1) >= 2, $"Missing rounded baseline at {tab}.");
        }

        // Count columns with ink, tolerant to subpixel antialiasing of a single stroke.
        int InkIn(double l, double r, double t, double b)
        {
            int count = 0;
            for (int x = (int)Math.Ceiling(l); x < r; x++)
                for (int y = (int)Math.Floor(t); y < b; y++)
                {
                    var px = image.GetPixel(x, y);
                    if (IsInk(px)) { count++; break; }
                }
            return count;
        }
        bool IsInk(SKColor px)
        {
            int distance = Math.Abs(px.Red - ink.R) + Math.Abs(px.Green - ink.G) + Math.Abs(px.Blue - ink.B);
            int contrast = Math.Abs(paper.R - ink.R) + Math.Abs(paper.G - ink.G) + Math.Abs(paper.B - ink.B);
            return px.Alpha > 224 && distance < contrast * .62;
        }
    }

    internal static Color Resource(string name) => Assert.IsAssignableFrom<ISolidColorBrush>(Application.Current!.FindResource(name)).Color;

    internal static void CheckContinuousCrown(Window window, Control first, Control last)
    {
        using var image = CompositorRaster(window);
        var a = Bounds(first, window);
        var b = Bounds(last, window);
        var ink = Resource("SakugaInkBrush");
        var paper = Resource("SakugaPaperBrush");
        double contrast = Math.Abs(paper.R - ink.R) + Math.Abs(paper.G - ink.G) + Math.Abs(paper.B - ink.B);
        for (int x = (int)Math.Ceiling(a.Left + 9); x < b.Right - 9; x++)
        {
            bool hasStroke = false;
            for (int y = (int)Math.Floor(a.Top); y < a.Top + 8; y++)
            {
                var px = image.GetPixel(x, y);
                hasStroke |= px.Alpha > 224 && Math.Abs(px.Red - ink.R) + Math.Abs(px.Green - ink.G) + Math.Abs(px.Blue - ink.B) < contrast * .68;
            }
            Assert.True(hasStroke, $"Broken rail/cap outline at x={x} in the compositor frame.");
        }
    }

    internal static void CheckOutlined(Window window, Border band, Control selected, Control[] tabs, bool compositor = false)
    {
        using var image = compositor ? CompositorRaster(window) : Raster(window);
        Assert.IsAssignableFrom<ISolidColorBrush>(band.Background);
        var ink = Resource("SakugaInkBrush");
        var accent = Resource("AccentColorBrush");
        foreach (var tab in tabs)
        {
            var face = tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Root");
            var inner = tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Inner");
            var indicator = tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator");
            var box = Bounds(face, window);
            var line = Bounds(indicator, window);
            Assert.Equal(new Thickness(1), face.BorderThickness);
            Assert.Equal(ink, Assert.IsAssignableFrom<ISolidColorBrush>(face.BorderBrush).Color);
            Assert.Equal(0, Assert.IsAssignableFrom<ISolidColorBrush>(face.Background).Color.A);
            Assert.True(box.Deflate(2.5).Contains(Bounds(inner, window)), "Decorative inner face must sit inside the outer outline.");
            Assert.Equal(tab == selected, Assert.IsAssignableFrom<ISolidColorBrush>(inner.Background).Color.A > 0);
            AssertPixel(ink, box.Center.X, box.Top, box.Top + 1);
            AssertPixel(ink, box.Center.X, box.Bottom - 1, box.Bottom - 2);
            Assert.Equal(tab == selected ? 1 : 0, indicator.Opacity);
            if (tab == selected)
            {
                Assert.InRange(line.Width, 8, Math.Min(18, box.Width - 6));
                Assert.InRange(line.Height, 1, 3);
                Assert.True(box.Deflate(1).Contains(line));
                AssertPixel(accent, line.Center.X, line.Center.Y, line.Center.Y - 1);
            }
        }

        void AssertPixel(Color expected, double x, params double[] ys) =>
            Assert.True(ys.Any(y => Distance(image.GetPixel((int)x, (int)y), expected) <= 30),
                $"Expected {expected} at x={x}, y={string.Join('/', ys)}; actual {string.Join('/', ys.Select(y => image.GetPixel((int)x, (int)y)))}.");
    }

    private static int Distance(SKColor actual, Color expected) =>
        Math.Abs(actual.Red - expected.R) + Math.Abs(actual.Green - expected.G) + Math.Abs(actual.Blue - expected.B);

    internal static SKBitmap Raster(Window window)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
        bitmap.Render(window);
        using var stream = new MemoryStream(); bitmap.Save(stream); stream.Position = 0;
        return SKBitmap.Decode(stream);
    }

    private static SKBitmap CompositorRaster(Window window)
    {
        using var frame = Assert.IsAssignableFrom<Bitmap>(window.CaptureRenderedFrame());
        if (Environment.GetEnvironmentVariable("BMACHINE_NAV_EVIDENCE") is { Length: > 0 } dir)
            frame.Save(Path.Combine(dir, "latest-rail-compositor.png"));
        using var stream = new MemoryStream(); frame.Save(stream); stream.Position = 0;
        return SKBitmap.Decode(stream);
    }

    internal static void Shot(Window w, string name, Control? crop = null)
    {
        var root = Environment.GetEnvironmentVariable("BMACHINE_NAV_EVIDENCE");
        if (string.IsNullOrEmpty(root)) return;
        using var source = Raster(w);
        using var subset = new SKBitmap();
        var rect = crop == null ? new Rect(w.Bounds.Size) : Bounds(crop, w).Inflate(5);
        var pixels = new SKRectI(Math.Max(0, (int)rect.Left), Math.Max(0, (int)rect.Top),
            Math.Min(source.Width, (int)Math.Ceiling(rect.Right)), Math.Min(source.Height, (int)Math.Ceiling(rect.Bottom)));
        Assert.True(source.ExtractSubset(subset, pixels), $"Invalid crop: {pixels}");
        using var image = SKImage.FromBitmap(subset);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        Directory.CreateDirectory(root);
        File.WriteAllBytes(Path.Combine(root, name + ".png"), png.ToArray());
        if (crop != null)
            File.WriteAllText(Path.Combine(root, name + ".bounds.json"),
                System.Text.Json.JsonSerializer.Serialize(new[] { pixels.Left, pixels.Top, pixels.Right, pixels.Bottom }));
    }
}
