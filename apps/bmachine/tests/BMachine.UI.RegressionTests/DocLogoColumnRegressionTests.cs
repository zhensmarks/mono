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
/// Kontrak kolom logo pada panel DOC (layout sidebar, bukan floating):
/// kartu logo adalah baris ringkas (thumbnail persegi + label), tingginya
/// tidak ikut melar mengikuti tinggi panel sehingga tidak pernah jadi balok
/// kosong, thumbnail selalu persegi, dan strip chip selalu punya jarak bersih
/// di bawah kartu.
/// </summary>
public sealed class DocLogoColumnRegressionTests
{
    private const double CardMax = 90;
    private const double CardMin = 46;
    private const double Thumb = 46;

    private static DashboardViewModel Model()
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.BatchVM = new BatchViewModel(null, null);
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

    private static void Measure(int width, int height, Action<BatchViewModel>? seed,
        Action<DocPanelView, List<Border>, double> assert)
    {
        var vm = Model();
        vm.BatchVM.AddDocTabCommand.Execute(null);
        seed?.Invoke(vm.BatchVM);

        var view = new DocPanelView { DataContext = vm };
        var window = new Window { Width = width, Height = height, Content = view };
        try
        {
            foreach (var t in view.GetLogicalDescendants().OfType<TextBlock>())
                t.FontFamily = FontFamily.Default;
            window.Show();
            Layout(window);

            var cards = view.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Classes.Contains("logoDrop") && b.IsEffectivelyVisible)
                .ToList();

            var strip = view.FindControl<ScrollViewer>("TabStripScroll")!;
            var stripTop = strip.TranslatePoint(default, view)?.Y ?? double.NaN;
            var lowest = cards.Count == 0
                ? stripTop
                : cards.Max(c => c.TranslatePoint(new Point(0, c.Bounds.Height), view)?.Y ?? 0);
            assert(view, cards, stripTop - lowest);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void LogoCardStaysCompactOnTallPanel()
    {
        Measure(300, 780, b => b.SchoolLogoImage = Logo(), (view, cards, gap) =>
        {
            Assert.Single(cards);
            var h = cards[0].Bounds.Height;
            Assert.True(h <= CardMax + 0.5, $"kartu logo melar jadi balok kosong: {h:0.##}px");
            Assert.True(h >= CardMin, $"kartu logo terlalu gepeng: {h:0.##}px");
            Assert.True(gap >= 8, $"strip chip menempel kartu logo: gap={gap:0.##}px");
            Assert.True(view.GetVisualDescendants().OfType<Image>()
                .Any(i => i.Bounds.Width > 0 && Math.Abs(i.Bounds.Width - i.Bounds.Height) <= 1.5),
                "thumbnail logo tidak persegi");
        });
    }

    [AvaloniaFact]
    public void LogoCardStaysProportionalOnMediumPanel()
    {
        Measure(300, 385, b => b.SchoolLogoImage = Logo(), (_, cards, gap) =>
        {
            Assert.Single(cards);
            var h = cards[0].Bounds.Height;
            Assert.True(h >= CardMin && h <= CardMax + 0.5, $"kartu logo tidak proporsional: {h:0.##}px");
            Assert.True(gap >= 8, $"strip chip menempel kartu logo: gap={gap:0.##}px");
        });
    }

    [AvaloniaFact]
    public void LogoCardNeverSqueezedBelowMinimumOnSmallPanel()
    {
        Measure(300, 260, b => b.SchoolLogoImage = Logo(), (_, cards, gap) =>
        {
            Assert.Single(cards);
            Assert.True(cards[0].Bounds.Height >= CardMin - 0.5,
                $"kartu logo terjepit di panel kecil: {cards[0].Bounds.Height:0.##}px");
            Assert.True(gap >= 0, $"kartu logo menabrak strip chip: gap={gap:0.##}px");
        });
    }

    [AvaloniaFact]
    public void LogoCardSpansColumnWidth()
    {
        Measure(300, 520, b => b.SchoolLogoImage = Logo(), (view, cards, _) =>
        {
            Assert.Single(cards);
            Assert.True(cards[0].Bounds.Width >= view.Bounds.Width - 40,
                $"kartu logo tidak mengisi kolom: card={cards[0].Bounds.Width:0.##} panel={view.Bounds.Width:0.##}");
        });
    }

    [AvaloniaFact]
    public void TwoLogoModeKeepsBothCardsCompactAndEqual()
    {
        Measure(300, 520, b =>
        {
            b.SchoolLogoImage = Logo();
            b.IsSecondLogoVisible = true;
            b.SchoolLogoImage2 = Logo();
        }, (_, cards, gap) =>
        {
            Assert.Equal(2, cards.Count);
            var heights = cards.Take(2).Select(c => c.Bounds.Height).ToArray();
            Assert.True(heights.Max() <= CardMax + 0.5, $"kartu dua-logo melar: {heights.Max():0.##}px");
            Assert.True(heights.Min() >= CardMin - 0.5, $"kartu dua-logo terjepit: {heights.Min():0.##}px");
            Assert.True(Math.Abs(heights[0] - heights[1]) <= 1.5,
                $"tinggi kartu dua-logo tidak sama: {heights[0]:0.##} vs {heights[1]:0.##}");
            Assert.True(gap >= 8, $"strip chip menempel kartu dua-logo: gap={gap:0.##}px");
        });
    }
}
