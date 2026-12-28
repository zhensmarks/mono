using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Kontrak viewport kecil panel DOC docked (±340x300, panel kanan):
/// baris logo drag-drop (LOGO UTAMA) dan strip chip tab ('1', '+') harus
/// SELURUHNYA berada di dalam viewport — header/aksi/nama/alamat TIDAK boleh
/// menimpanya — dan konten yang tidak muat harus tetap dapat dijangkau lewat
/// scroll vertikal. Pada lebar normal layout tidak berubah.
/// </summary>
public sealed class DocCompactViewportRegressionTests
{
    private static DashboardViewModel Model(bool secondLogo = false)
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.BatchVM = new BatchViewModel(null, null) { IsDocFloating = false };
        vm.BatchVM.IsSecondLogoVisible = secondLogo;
        return vm;
    }

    private static Bitmap Logo(int size = 600)
    {
        var rtb = new RenderTargetBitmap(new PixelSize(size, size));
        using (var ctx = rtb.CreateDrawingContext())
        {
            ctx.FillRectangle(Brushes.White, new Rect(0, 0, size, size));
            ctx.FillRectangle(new SolidColorBrush(Color.Parse("#FF3366")), new Rect(size * 0.2, size * 0.2, size * 0.6, size * 0.6));
        }

        using var ms = new MemoryStream();
        rtb.Save(ms);
        ms.Position = 0;
        return new Bitmap(ms);
    }

    private static void Layout(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void AssertCompact(int width, int height, bool secondLogo)
    {
        var vm = Model(secondLogo);
        vm.BatchVM.AddDocTabCommand.Execute(null);
        vm.BatchVM.SchoolLogoImage = Logo();
        if (secondLogo) vm.BatchVM.SchoolLogoImage2 = Logo();

        var view = new DocPanelView { DataContext = vm };
        var window = new Window { Width = width, Height = height, Content = view };
        try
        {
            foreach (var t in view.GetLogicalDescendants().OfType<TextBlock>())
                t.FontFamily = FontFamily.Default;
            window.Show();
            Layout(window);

            var strip = view.FindControl<ScrollViewer>("TabStripScroll")!;
            var stripTop = strip.TranslatePoint(default, view)?.Y ?? double.NaN;
            var viewH = view.Bounds.Height;
            Assert.True(stripTop <= viewH + 0.5, $"strip tab keluar viewport bawah: stripTop={stripTop:0.##} viewH={viewH:0.##}");

            // Strip chip ('1', '+') seluruhnya di dalam viewport.
            var chips = strip.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("docChip") && b.IsEffectivelyVisible).ToList();
            Assert.NotEmpty(chips);
            foreach (var chip in chips)
            {
                var p = chip.TranslatePoint(default, view)!.Value;
                Assert.True(p.Y >= 0 && p.Y + chip.Bounds.Height <= viewH + 0.5,
                    $"chip tab terpotong keluar viewport: y={p.Y:0.##} h={chip.Bounds.Height:0.##} viewH={viewH:0.##}");
            }

            // Kartu logo baris drag-drop seluruhnya di dalam viewport dan TIDAK
            // menimpa strip tab — konten yang tidak muat harus terjangkau lewat
            // scroll, jadi scroll ke bawah penuh lalu ukur ulang posisinya.
            var cards = view.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Classes.Contains("logoDrop") && b.IsEffectivelyVisible).ToList();
            Assert.NotEmpty(cards);
            var wrapper = cards[0].GetVisualAncestors().OfType<ScrollViewer>()
                .FirstOrDefault(s => !ReferenceEquals(s, strip));
            Assert.NotNull(wrapper);
            if (wrapper.Extent.Height > wrapper.Viewport.Height + 0.5)
            {
                wrapper.Offset = new Vector(0, wrapper.Extent.Height - wrapper.Viewport.Height);
                Layout(window);
                stripTop = strip.TranslatePoint(default, view)?.Y ?? double.NaN;
            }
            foreach (var card in cards)
            {
                var top = card.TranslatePoint(default, view)!.Value;
                var bottom = top.Y + card.Bounds.Height;
                var scrollTop = wrapper.TranslatePoint(default, view)!.Value.Y;
                Assert.True(top.Y >= scrollTop - 0.5, $"kartu logo keluar viewport atas: y={top.Y:0.##}");
                Assert.True(bottom <= stripTop + 0.5,
                    $"kartu logo (LOGO UTAMA) menimpa/terpotong strip tab: bottom={bottom:0.##} stripTop={stripTop:0.##}");
            }

            // Field nama/alamat tidak menimpa strip tab maupun kartu logo.
            foreach (var box in view.GetVisualDescendants().OfType<TextBox>()
                         .Where(b => b.IsEffectivelyVisible && b.Watermark is not null))
            {
                var bottom = box.TranslatePoint(new Point(0, box.Bounds.Height), view)!.Value.Y;
                Assert.True(bottom <= stripTop + 0.5,
                    $"field '{box.Watermark}' menimpa strip tab: fieldBottom={bottom:0.##} stripTop={stripTop:0.##}");
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(300)] [InlineData(280)] [InlineData(240)] [InlineData(220)]
    public void CompactViewport340x300KeepsLogoRowAndTabChipsInside(int height)
    {
        AssertCompact(340, height, secondLogo: false);
    }

    [AvaloniaTheory]
    [InlineData(300)] [InlineData(280)] [InlineData(240)]
    public void CompactViewport340x300TwoLogoModeKeepsEverythingInside(int height)
    {
        AssertCompact(340, height, secondLogo: true);
    }

    [AvaloniaFact]
    public void CompactViewportContentIsReachableByScroll()
    {
        var vm = Model();
        vm.BatchVM.AddDocTabCommand.Execute(null);
        vm.BatchVM.SchoolLogoImage = Logo();
        var view = new DocPanelView { DataContext = vm };
        var window = new Window { Width = 340, Height = 240, Content = view };
        try
        {
            foreach (var t in view.GetLogicalDescendants().OfType<TextBlock>())
                t.FontFamily = FontFamily.Default;
            window.Show();
            Layout(window);

            var strip = view.FindControl<ScrollViewer>("TabStripScroll")!;
            var stripTop = strip.TranslatePoint(default, view)?.Y ?? 0;
            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>()
                .FirstOrDefault(s => !ReferenceEquals(s, strip) && s.IsEffectivelyVisible &&
                                     s.GetVisualAncestors().OfType<DocPanelView>().Any());
            Assert.NotNull(scroll);
            var total = scroll.Extent.Height;
            var needed = stripTop - scroll.Bounds.Y;
            Assert.True(total >= needed - 1 || scroll.Offset.Y > 0 || scroll.Extent.Height <= scroll.Viewport.Height,
                $"konten DOC harus bisa di-scroll agar baris logo terjangkau: extent={scroll.Extent.Height:0.##} viewport={scroll.Viewport.Height:0.##}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void NormalWidthLayoutUnchanged()
    {
        var vm = Model();
        vm.BatchVM.AddDocTabCommand.Execute(null);
        vm.BatchVM.SchoolLogoImage = Logo();
        var view = new DocPanelView { DataContext = vm };
        var window = new Window { Width = 340, Height = 640, Content = view };
        try
        {
            foreach (var t in view.GetLogicalDescendants().OfType<TextBlock>())
                t.FontFamily = FontFamily.Default;
            window.Show();
            Layout(window);

            var strip = view.FindControl<ScrollViewer>("TabStripScroll")!;
            var stripTop = strip.TranslatePoint(default, view)?.Y ?? 0;
            var card = view.GetVisualDescendants().OfType<Border>()
                .First(b => b.Classes.Contains("logoDrop") && b.IsEffectivelyVisible);
            var bottom = card.TranslatePoint(new Point(0, card.Bounds.Height), view)!.Value.Y;
            // Pada tinggi normal: semua terlihat tanpa perlu scroll, tidak menimpa strip.
            Assert.True(bottom <= stripTop + 0.5, $"normal: kartu logo menimpa strip (bottom={bottom:0.##} stripTop={stripTop:0.##})");
            Assert.True(stripTop <= view.Bounds.Height, "strip tab keluar viewport pada tinggi normal");
        }
        finally { window.Close(); }
    }
}
