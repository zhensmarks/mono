using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Kontrak navigasi panel DOC: chip nomor (1,2,3,+) harus punya jarak bersih
/// dari kolom logo, tidak memilih tab sendiri, dan chip tab aktif tetap
/// ter-highlight walau hanya ada satu tab.
/// </summary>
public sealed class DocTabNavigationRegressionTests
{
    private static DashboardViewModel Model()
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.BatchVM = new BatchViewModel(null, null);
        return vm;
    }

    private static void Layout(Window window) { window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }

    private static void Fonts(Control view)
    {
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>())
            text.FontFamily = Avalonia.Media.FontFamily.Default;
    }

    /// <summary>Chip luar saja (template chip memakai Border bersarang).</summary>
    private static List<Border> Chips(Control view) => view.GetVisualDescendants()
        .OfType<Border>()
        .Where(b => b.Classes.Contains("docChip"))
        .Where(b => !b.Classes.Contains("docAddChip"))
        .Where(b => b.DataContext is BatchViewModel.DocTabItem)
        .Where(b => b.IsEffectivelyVisible)
        .Where(b => !b.GetVisualAncestors().OfType<Border>().Any(a => a.Classes.Contains("docChip")))
        .ToList();

    private static void EnsureTabCount(BatchViewModel batch, int count)
    {
        var guard = 0;
        while (batch.DocTabs.Count > count && guard++ < 12)
            batch.CloseDocTabCommand.Execute(batch.DocTabs[^1]);
        guard = 0;
        while (batch.DocTabs.Count < count && guard++ < 12)
            batch.AddDocTabCommand.Execute(null);
    }

    [AvaloniaFact]
    public void SingleTabChipIsHighlightedAsActive()
    {
        var vm = Model();
        EnsureTabCount(vm.BatchVM, 1);
        var view = new DocPanelView { DataContext = vm };
        var window = new Window { Width = 320, Height = 480, Content = view };
        try
        {
            Fonts(view);
            window.Show();
            Layout(window);

            var chips = Chips(view);
            Assert.Single(chips);
            Assert.Contains("docTabActive", chips[0].Classes);
            Assert.Same(vm.BatchVM.DocTabs[0], chips[0].DataContext);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ChipStripKeepsClearOfLogoColumn()
    {
        var vm = Model();
        vm.BatchVM.AddDocTabCommand.Execute(null);
        var view = new DocPanelView { DataContext = vm };
        var window = new Window { Width = 320, Height = 480, Content = view };
        try
        {
            Fonts(view);
            window.Show();
            Layout(window);

            var logos = view.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Classes.Contains("logoDrop"))
                .ToList();
            Assert.NotEmpty(logos);

            var strip = view.FindControl<ScrollViewer>("TabStripScroll")!;
            var stripTop = strip.TranslatePoint(default, view)!.Value.Y;
            var logoBottom = logos.Max(l => l.TranslatePoint(new Point(0, l.Bounds.Height), view)!.Value.Y);

            Assert.True(stripTop - logoBottom >= 8,
                $"chip strip menempel logo: gap={stripTop - logoBottom:0.##}px");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RemovingOtherTabKeepsCurrentSelection()
    {
        var vm = Model();
        var batch = vm.BatchVM;
        EnsureTabCount(batch, 3);

        var first = batch.DocTabs[0];
        batch.SetActiveDocTabCommand.Execute(first);
        Assert.Same(first, batch.ActiveDocTab);

        batch.CloseDocTabCommand.Execute(batch.DocTabs[^1]);

        Assert.Same(first, batch.ActiveDocTab);
        Assert.Equal(2, batch.DocTabs.Count);
        Assert.Equal(new[] { 1, 2 }, batch.DocTabs.Select(t => t.Number).ToArray());
        Assert.True(first.IsActive);
        Assert.False(batch.DocTabs[1].IsActive);
    }

    [AvaloniaFact]
    public void ClickingActiveChipDoesNotSwitchAway()
    {
        var vm = Model();
        var batch = vm.BatchVM;
        EnsureTabCount(batch, 3);

        var second = batch.DocTabs[1];
        batch.SetActiveDocTabCommand.Execute(second);
        batch.SchoolName = "SEKOLAH UJI";
        batch.SetActiveDocTabCommand.Execute(second);

        Assert.Same(second, batch.ActiveDocTab);
        Assert.Same(second, batch.DocTabs.Single(t => t.IsActive));
        Assert.Equal("SEKOLAH UJI", batch.SchoolName);
        Assert.Equal("SEKOLAH UJI", second.Name);
    }

    [AvaloniaFact]
    public void ChipNumbersStayContiguousAfterClose()
    {
        var vm = Model();
        var view = new DocPanelView { DataContext = vm };
        var window = new Window { Width = 320, Height = 480, Content = view };
        try
        {
            Fonts(view);
            window.Show();
            EnsureTabCount(vm.BatchVM, 3);
            Layout(window);
            vm.BatchVM.CloseDocTabCommand.Execute(vm.BatchVM.DocTabs[0]);
            Layout(window);

            var texts = Chips(view)
                .Select(c => c.GetVisualDescendants().OfType<TextBlock>().First().Text)
                .ToArray();
            Assert.Equal(new[] { "1", "2" }, texts);
        }
        finally { window.Close(); }
    }
}
