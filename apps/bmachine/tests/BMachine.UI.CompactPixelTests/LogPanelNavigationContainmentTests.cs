using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.RegressionTests;
using BMachine.UI.Views;
using SkiaSharp;
using Xunit;

namespace BMachine.UI.CompactPixelTests;

/// <summary>Compiled production sidebar, real shared template and Skia glyph geometry.
/// No Dashboard services, files, Photoshop, native input, or Trello connection.
/// Visibility is driven directly through the same production column policy.</summary>
public class LogPanelNavigationContainmentTests
{
    private static void Flush(Window window) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }

    [AvaloniaTheory]
    [InlineData("Default", false)][InlineData("Default", true)]
    [InlineData("Ink", false)][InlineData("Ink", true)]
    [InlineData("Sakuga", false)][InlineData("Sakuga", true)]
    public async Task ProductionSidebarKeepsAllGlyphInkInsideEveryVisibleTab(string style, bool light)
    {
        var app = Application.Current!;
        var previousFont = app.Resources["FontPrimary"];
        // SkiaTestApp normally uses Noto for older pixel probes. This fixture must
        // measure the embedded production Inter face, including italic overhang.
        app.Resources["FontPrimary"] = new FontFamily("avares://BMachine.UI/Assets/Fonts#Inter");
        var navigation = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/TrelloNavigation.axaml") };
        var registration = new StyleInclude(new Uri("avares://BMachine.UI/")) { Source = new Uri("avares://BMachine.UI/Styles/SakugaControls.axaml") };
        app.Styles.Add(navigation); app.Styles.Add(registration);
        var theme = await TestLicensedSakuga.CreateThemeAsync();
        await theme.SetApplicationStyleAsync(style, false);
        theme.SetTheme(light ? BMachine.SDK.ThemeVariantType.Light : BMachine.SDK.ThemeVariantType.Dark);
        app.Resources["SakugaReducedMotion"] = true;
        var sidebar = new LogPanelSidebar();
        var grid = sidebar.FindControl<Grid>("PanelTabsGrid")!;
        var tabs = grid.Children.OfType<RadioButton>().OrderBy(Grid.GetColumn).ToArray();
        Assert.Equal(5, tabs.Length);
        var window = new Window { Content = sidebar, Width = 290, Height = 120 };
        var measurements = new List<object>();
        try
        {
            window.Show(); Flush(window);
            // Avoid transition timing affecting differential rasters; production selectors remain active.
            foreach (var control in sidebar.GetVisualDescendants().OfType<Control>()) control.Transitions = new Avalonia.Animation.Transitions();
            foreach (var density in new[] { "", "NavSm", "NavXs" })
            {
                sidebar.Classes.Remove("NavSm"); sidebar.Classes.Remove("NavXs");
                if (density.Length > 0) sidebar.Classes.Add(density);
                for (int flags = 0; flags < 16; flags++)
                {
                    bool explorer = (flags & 1) != 0, master = (flags & 2) != 0, doc = (flags & 4) != 0, tone = (flags & 8) != 0;
                    var visible = new[] { explorer, true, master, doc, tone };
                    for (int i = 0; i < tabs.Length; i++) tabs[i].IsVisible = visible[i];
                    sidebar.FindControl<Border>("ExplorerLogSeparator")!.IsVisible = explorer;
                    var widths = PanelNavigationLayout.GetColumnWidths(explorer, doc, master, tone);
                    for (int i = 0; i < widths.Length; i++) grid.ColumnDefinitions[i].Width = widths[i];
                    // Growing then shrinking the SAME compiled view catches stale desired-size caches.
                    foreach (var width in new[] { 180, 220, 240, 290, 420, 600, 180 })
                    {
                        window.Width = width; Flush(window);
                        foreach (var tab in tabs.Where(t => t.IsVisible))
                        {
                            var center = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), window)!.Value;
                            window.MouseMove(new Point(0, 0)); Flush(window); Check(tab, "idle");
                            window.MouseMove(center); Flush(window); Assert.True(tab.IsPointerOver); Check(tab, "hover");
                            window.MouseDown(center, MouseButton.Left); Flush(window); Assert.True(tab.IsPressed); Check(tab, "pressed");
                            window.MouseUp(center, MouseButton.Left); Flush(window); Assert.True(tab.IsChecked); Check(tab, "checked");
                        }
                        if (flags == 14 && width == 290 || flags == 15 && width is 180 or 220 or 420)
                        {
                            var directory = Environment.GetEnvironmentVariable("BMACHINE_LOG_NAV_SHOTS");
                            if (!string.IsNullOrEmpty(directory))
                            {
                                Directory.CreateDirectory(directory);
                                using var bitmap = new RenderTargetBitmap(new PixelSize(width, 120));
                                bitmap.Render(window);
                                bitmap.Save(Path.Combine(directory, $"log-nav-{style}-{(light ? "light" : "dark")}-{density}-{flags}-{width}.png"));
                            }
                        }
                    }
                }
            }
            var evidence = Environment.GetEnvironmentVariable("BMACHINE_LOG_NAV_SHOTS");
            if (!string.IsNullOrEmpty(evidence)) File.WriteAllText(Path.Combine(evidence, $"bounds-{style}-{light}.json"), System.Text.Json.JsonSerializer.Serialize(measurements));
        }
        finally
        {
            window.Close(); app.Styles.Remove(registration); app.Styles.Remove(navigation);
            await theme.SetApplicationStyleAsync("Default", false);
            app.Resources["SakugaReducedMotion"] = false;
            app.Resources["FontPrimary"] = previousFont;
        }

        SKBitmap Raster()
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, 120));
            bitmap.Render(window);
            using var stream = new MemoryStream(); bitmap.Save(stream); stream.Position = 0;
            return SKBitmap.Decode(stream);
        }

        void Check(RadioButton tab, string state)
        {
            var owner = new Rect(tab.Bounds.Size);
            Assert.True(new Rect(grid.Bounds.Size).Inflate(.5).Contains(new Rect(tab.TranslatePoint(default, grid)!.Value, tab.Bounds.Size)), $"Tab {tab.Content}/{state} {tab.Bounds} translated {tab.TranslatePoint(default, grid)} escapes grid {grid.Bounds}, sidebar {window.Width}/{sidebar.Classes}.");
            var root = tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Root");
            Assert.True(owner.Inflate(.1).Contains(new Rect(root.TranslatePoint(default, tab)!.Value, root.Bounds.Size)));
            foreach (var text in tab.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("navLabel")))
            {
                Assert.True(double.IsPositiveInfinity(tab.MaxWidth), "Sidebar must use its available slot, not dashboard's 44/48/52 DIP cap.");
                Assert.Equal(Avalonia.Media.TextWrapping.NoWrap, text.TextWrapping);
                Assert.True(text.Bounds.Height + .1 >= text.TextLayout.Height, "Full typographic line must be measured before DownOnly scaling.");
                var box = Assert.IsType<Viewbox>(tab.Content);
                Assert.Equal(Avalonia.Media.StretchDirection.DownOnly, box.StretchDirection);
                var matrix = text.TransformToVisual(tab)!.Value;
                Assert.InRange(matrix.M11, .98, 1.001);
                Assert.InRange(matrix.M22, .98, 1.001);
                var formatted = new FormattedText(text.Text!, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), text.FontSize, Brushes.Black);
                // Include italic overhang, outline/chromatic side ink, not just TextBlock bounds.
                var ink = formatted.BuildGeometry(default)!.Bounds.Inflate(2).TransformToAABB(matrix);
                var safe = owner.Deflate(2);
                Assert.True(safe.Inflate(.5).Contains(ink), $"{style}/{light}/{sidebar.Classes}/{window.Width}/{text.Text}/{state}: ink {ink}, safe {safe}");
                measurements.Add(new { style, light, density = sidebar.Classes.ToString(), width = window.Width, label = text.Text, state, scale = matrix.M11, ink = ink.ToString(), owner = owner.ToString() });
                if (window.Width is 180 or 220 && tabs.All(t => t.IsVisible))
                {
                    // Real Skia differential: hidden label removes only its own ink,
                    // including hover/pressed paint. No glyph pixels may cross the face.
                    using var before = Raster();
                    text.Opacity = 0;
                    using var after = Raster();
                    text.ClearValue(Visual.OpacityProperty);
                    var origin = tab.TranslatePoint(default, window)!.Value;
                    var paintSafe = new Rect(origin, tab.Bounds.Size).Deflate(1).Inflate(.5);
                    int changed = 0;
                    for (int y = 0; y < before.Height; y++)
                    for (int x = 0; x < before.Width; x++)
                        if (before.GetPixel(x, y) != after.GetPixel(x, y))
                        {
                            changed++;
                            Assert.True(paintSafe.Contains(new Point(x + .5, y + .5)), $"Rendered {text.Text}/{state} ink escaped at {x},{y} ({paintSafe}).");
                        }
                    Assert.True(changed > 4, $"{text.Text}/{state} must actually paint, not pass through invisible text.");
                    var directory = Environment.GetEnvironmentVariable("BMACHINE_LOG_NAV_SHOTS");
                    if (!string.IsNullOrEmpty(directory) && text.Text == "MASTER")
                    {
                        using var image = SKImage.FromBitmap(before);
                        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                        File.WriteAllBytes(Path.Combine(directory, $"raster-{style}-{light}-{sidebar.Classes}-{window.Width}-{state}.png"), data.ToArray());
                    }
                }
            }
        }
    }
}
