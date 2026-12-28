using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Launcher ToolboxWindow (§29): kartu mengisi viewport saat muat, dan
/// tetap bisa digulir bila isi melampaui tinggi viewport.
/// </summary>
[Collection(RadialTestAppData.CollectionName)]
public sealed class ToolboxLauncherLayoutTests
{
    private static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static List<Button> Cards(Window window) =>
        window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("moduleCard")).ToList();

    private static LauncherTilePanel TilePanel(Window window) =>
        Assert.IsType<LauncherTilePanel>(
            window.FindControl<ItemsControl>("LauncherModules")!.ItemsPanelRoot);

    private static ToolboxWindow Open(double width, double height)
    {
        var window = new ToolboxWindow { Width = width, Height = height };
        window.Show();
        Pump(window);
        return window;
    }

    private static List<List<Button>> Rows(Window window, List<Button> cards)
    {
        var root = window.FindControl<Control>("LauncherModules")!;
        return cards.Select(c => (card: c, top: c.TranslatePoint(default, root)!.Value.Y))
            .GroupBy(p => Math.Round(p.top, 1))
            .OrderBy(g => g.Key)
            .Select(g => g.Select(p => p.card).OrderBy(b => b.Bounds.X).ToList())
            .ToList();
    }

    [AvaloniaFact]
    public void FourModulesFillViewportInTwoRows()
    {
        using var appData = RadialTestAppData.Create();
        var window = Open(1024, 730);
        try
        {
            var title = window.FindControl<TextBlock>("LauncherTitle")!;
            var header = Assert.IsType<Grid>(title.Parent!.Parent);
            Assert.DoesNotContain(header.GetVisualDescendants().OfType<TextBlock>(), t => t.Text is "SIAP" or "AKTIF");
            Assert.Single(header.Children.OfType<Button>(), b => b.Classes.Contains("WindowClose"));

            var cards = Cards(window);
            Assert.Equal(4, cards.Count);
            var rows = Rows(window, cards);
            Assert.Equal(2, rows.Count);

            // Rata atas: kartu pertama menempel dekat atas area launcher, tanpa gap ratusan px.
            var scroll = Assert.IsAssignableFrom<Control>(window.FindControl<Control>("LauncherScroll"));
            var cardTopInScroll = cards.Min(c => c.TranslatePoint(default, scroll)!.Value.Y);
            Assert.True(cardTopInScroll <= 8, $"gap atas launcher {cardTopInScroll}px, harus <= 8");

            var bottom = cards.Max(c => c.TranslatePoint(default, scroll)!.Value.Y + c.Bounds.Height);
            Assert.InRange(scroll.Bounds.Height - bottom, 0, 8);
            var firstRowBottom = rows[0][0].TranslatePoint(default, scroll)!.Value.Y + rows[0][0].Bounds.Height;
            var gap = rows[1][0].TranslatePoint(default, scroll)!.Value.Y - firstRowBottom;
            Assert.InRange(gap, 4, 12);

            // Bounds kartu dalam satu baris sama tinggi (termasuk kartu MAINTENANCE/locked).
            foreach (var row in rows)
            {
                var heights = row.Select(b => b.Bounds.Height).ToList();
                Assert.All(heights, h => Assert.Equal(heights[0], h, 1));
            }

            Assert.Equal(2, TilePanel(window).Columns);
            Assert.All(cards, card =>
            {
                Assert.Equal(cards[0].Bounds.Height, card.Bounds.Height, 1);
                Assert.Equal(cards[0].Bounds.Width, card.Bounds.Width, 1);
                var plate = Assert.Single(card.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("moduleArtwork"));
                Assert.True(plate.Bounds.Height >= card.Bounds.Height * .75);
            });
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void FifthModulePacksIntoNewRowAndSingleCardRowFillsWidth()
    {
        using var appData = RadialTestAppData.Create();
        var window = Open(1024, 730);
        try
        {
            var vm = Assert.IsType<ToolboxViewModel>(window.DataContext);
            vm.Modules.Add(new ToolboxModule
            {
                Name = "MODUL UJI",
                TargetTab = ToolboxTab.PsdBucin, Icon = "layers", Tint = "blue"
            });
            Pump(window);

            var cards = Cards(window);
            Assert.Equal(5, cards.Count);
            var rows = Rows(window, cards);
            var dump = string.Join(" | ", cards.Select(c =>
                $"{(c.DataContext is ToolboxModule m ? m.Name : "?")}:b={c.Bounds.X.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)},{c.Bounds.Y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)},{c.Bounds.Width.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}x{c.Bounds.Height.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)};anc=" +
                string.Join("/", c.GetVisualAncestors().Take(4).Select(a => a.GetType().Name + "(" + a.Bounds.X.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "," + a.Bounds.Y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "," + a.Bounds.Width.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x" + a.Bounds.Height.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ")"))));
            Assert.True(rows.Count == 3, $"rows={rows.Count} :: {dump}");
            Assert.True(rows[0].Count == 2, $"row0={rows[0].Count} :: {dump}");
            Assert.True(rows[1].Count == 2, $"row1={rows[1].Count} :: {dump}");
            Assert.True(rows[2].Count == 1, $"row2={rows[2].Count} :: {dump}");

            // Baris terakhir cuma satu kartu: span selebar konten (tanpa slot dummy).
            var single = rows[2][0];
            var pairCard = rows[0][0];
            Assert.True(single.Bounds.Width > pairCard.Bounds.Width * 1.5,
                $"kartu tunggal {single.Bounds.Width}px vs pasangan {pairCard.Bounds.Width}px");

            var scroll = window.FindControl<ScrollViewer>("LauncherScroll")!;
            var bottom = single.TranslatePoint(default, scroll)!.Value.Y + single.Bounds.Height;
            Assert.InRange(scroll.Bounds.Height - bottom, 0, 8);

            var added = vm.Modules[^1];
            vm.Modules.Move(vm.Modules.Count - 1, 0);
            Pump(window);
            Assert.Same(added, Rows(window, Cards(window))[0][0].CommandParameter);
            vm.Modules.Remove(added);
            Pump(window);
            Assert.Equal(2, Rows(window, Cards(window)).Count);
            Assert.Equal(4, Cards(window).Count);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void NarrowViewportSwitchesToSingleColumn()
    {
        using var appData = RadialTestAppData.Create();
        var window = Open(700, 600);
        try
        {
            var panel = TilePanel(window);
            Assert.Equal(1, panel.Columns);

            var cards = Cards(window);
            Assert.Equal(4, cards.Count);
            // Satu kolom: semua kartu sejajar X dan selebar konten.
            var lefts = cards.Select(c => c.Bounds.X).Distinct().Count();
            Assert.Equal(1, lefts);
            Assert.All(cards, c => Assert.True(c.Bounds.Width >= 600, $"lebar {c.Bounds.Width}px"));
            var scroll = Assert.IsAssignableFrom<Control>(window.FindControl<Control>("LauncherScroll"));
            var cardTopInScroll = cards.Min(c => c.TranslatePoint(default, scroll)!.Value.Y);
            Assert.True(cardTopInScroll <= 8, $"gap atas {cardTopInScroll}px");
            var viewer = Assert.IsType<ScrollViewer>(scroll);
            Assert.True(viewer.Extent.Height > viewer.Viewport.Height);
            viewer.Offset = new Vector(0, viewer.Extent.Height - viewer.Viewport.Height);
            Pump(window);
            Assert.True(viewer.Offset.Y > 0);
            var bottom = cards.Max(c => c.TranslatePoint(default, scroll)!.Value.Y + c.Bounds.Height);
            Assert.InRange(scroll.Bounds.Height - bottom, 0, 8);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void MantraNamaUsesResponsiveUniformGridAndFillsViewport()
    {
        using var appData = RadialTestAppData.Create();
        var window = Open(1024, 730);
        try
        {
            var vm = Assert.IsType<ToolboxViewModel>(window.DataContext);
            vm.OpenModule(vm.Modules.Single(m => m.TargetTab == ToolboxTab.MantraNama));
            Pump(window);

            var grid = window.FindControl<Grid>("NamaNormalGrid")!;
            var preview = window.FindControl<Border>("NamaPreviewCard")!;
            var config = window.FindControl<Border>("NamaConfigCard")!;
            Assert.Equal(2, grid.ColumnDefinitions.Count);
            Assert.Equal(1, grid.RowDefinitions.Count);
            Assert.True(preview.Bounds.Width > 0 && config.Bounds.Width > 0);
            Assert.Equal(preview.Bounds.Y, config.Bounds.Y, 1);
            Assert.True(Math.Abs(preview.Bounds.Right - config.Bounds.Left) < 20,
                $"wide layout gap should be small: preview={preview.Bounds}, config={config.Bounds}");
            Assert.InRange(grid.Bounds.Height - Math.Max(preview.Bounds.Bottom, config.Bounds.Bottom), 0, 2);

            window.Width = 700;
            Pump(window);
            Assert.Equal(1, grid.ColumnDefinitions.Count);
            Assert.Equal(2, grid.RowDefinitions.Count);
            Assert.Equal(preview.Bounds.X, config.Bounds.X, 1);
            Assert.True(config.Bounds.Y >= preview.Bounds.Bottom,
                $"narrow layout should stack: preview={preview.Bounds}, config={config.Bounds}");
            Assert.InRange(grid.Bounds.Height - config.Bounds.Bottom, 0, 2);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void MantraBucinDropCardsReflowAndFillUniformGrid()
    {
        using var appData = RadialTestAppData.Create();
        var window = Open(1024, 730);
        try
        {
            var vm = Assert.IsType<ToolboxViewModel>(window.DataContext);
            vm.OpenModule(vm.Modules.Single(m => m.TargetTab == ToolboxTab.PsdBucin));
            Pump(window);

            var grid = window.FindControl<Grid>("BucinSetupCards")!;
            var master = window.FindControl<Border>("MasterDropZone")!;
            var photos = window.FindControl<Border>("PhotoDropZone")!;
            Assert.Equal(2, grid.ColumnDefinitions.Count);
            Assert.Equal(1, grid.RowDefinitions.Count);
            Assert.Equal(master.Bounds.Y, photos.Bounds.Y, 1);
            Assert.InRange(grid.Bounds.Height - Math.Max(master.Bounds.Bottom, photos.Bounds.Bottom), 0, 2);

            window.Width = 700;
            Pump(window);
            Assert.Equal(1, grid.ColumnDefinitions.Count);
            Assert.Equal(2, grid.RowDefinitions.Count);
            Assert.Equal(master.Bounds.X, photos.Bounds.X, 1);
            Assert.True(photos.Bounds.Y >= master.Bounds.Bottom,
                $"narrow layout should stack: master={master.Bounds}, photos={photos.Bounds}");
            Assert.InRange(grid.Bounds.Height - photos.Bounds.Bottom, 0, 2);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void LauncherRenderDoesNotThrow()
    {
        // PNG artefak screenshot dirender oleh tools/LauncherShot (Skia headless) —
        // harness xunit default ini headless-drawing tanpa Skia, jadi CaptureRenderedFrame
        // tidak tersedia di sini; cukup pastikan window launcher ter-render tanpa exception.
        using var appData = RadialTestAppData.Create();
        var window = Open(1024, 730);
        try
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize(256, 256));
            bitmap.Render(window);
        }
        finally { window.Close(); }
    }
}
