using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SettingsLayoutSmokeTests
{

    [AvaloniaFact]
    public void SettingsAtScreenshotSizeFillsContentPane()
    {
        var vm = new SettingsViewModel { SelectedMenuIndex = 0 };
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view, Width = 817, Height = 345 };
        try
        {
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var content = view.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "Part_ContentWrapper");
            var sidebar = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Part_Sidebar");
            var scroll = content.GetVisualDescendants().OfType<ScrollViewer>().Where(sc => sc.IsVisible).Select(sc => sc.Bounds.Width).DefaultIfEmpty(0).Max();
            Assert.True(sidebar.IsVisible && sidebar.Bounds.Width > 250 && content.Bounds.Width > 400 && scroll > 400,
                $"content w={content.Bounds.Width} sidebar w={sidebar.Bounds.Width} visible={sidebar.IsVisible} scrollW={scroll}");
        }
        finally { window.Close(); }
    }


    [AvaloniaFact]
    public void CompactPageContentScrollViewerFillsPane()
    {
        var vm = new SettingsViewModel { SelectedMenuIndex = 0 };
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view, Width = 653, Height = 345 };
        try
        {
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            vm.IsMobileContentOpen = true; window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var content = view.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "Part_ContentWrapper");
            var scrolls = content.GetVisualDescendants().OfType<ScrollViewer>().Where(sc => sc.IsVisible).Select(sc => sc.Bounds.Width).ToArray();
            var all = content.GetVisualDescendants().OfType<ScrollViewer>().Select(sc => $"{sc.Bounds.Width}:{sc.IsVisible}").ToArray();
            Assert.True(scrolls.Length>0 && scrolls.Max() > 500, $"wrapper={content.Bounds.Width} visibleScrolls={string.Join(',',scrolls)} allScrolls={string.Join(',',all)} children={content.Children.Count} contentVis={content.IsVisible} mobile={vm.IsMobileView} open={vm.IsMobileContentOpen}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CompactSettingsContentFillsNarrowWindow()
    {
        var vm = new SettingsViewModel { SelectedMenuIndex = 1 };
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view, Width = 1200, Height = 700 };
        try
        {
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            window.Width = 545; window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var content = view.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "Part_ContentWrapper");
            var bounds = content.TranslatePoint(new Point(0, 0), window);
            Assert.NotNull(bounds);
            var visibleScrolls = content.GetVisualDescendants().OfType<ScrollViewer>().Where(sc => sc.IsVisible).Select(sc => sc.Bounds.Width).ToArray();
            Assert.True(content.Bounds.Width > 450, $"compact content width={content.Bounds.Width} x={bounds.Value.X} scrolls={string.Join(',', visibleScrolls)}");
            Assert.True(bounds.Value.X < 60, $"compact content x={bounds.Value.X}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DesktopSettingsKeepsSidebarAndFullWidthContentPane()
    {
        var vm = new SettingsViewModel { SelectedMenuIndex = 0 };
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view, Width = 1200, Height = 700 };
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var sidebar = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Part_Sidebar");
            var content = view.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "Part_ContentWrapper");
            var sidebarRight = sidebar.TranslatePoint(new Point(sidebar.Bounds.Width, 0), window)!.Value.X;
            var contentLeft = content.TranslatePoint(new Point(0, 0), window)!.Value.X;
            Assert.True(sidebar.Bounds.Width >= 250, $"sidebar width={sidebar.Bounds.Width}");
            Assert.True(contentLeft >= sidebarRight - 1, $"contentLeft={contentLeft} sidebarRight={sidebarRight}");
            Assert.True(content.Bounds.Width > 500, $"content width={content.Bounds.Width}");
        }
        finally { window.Close(); }
    }
}
