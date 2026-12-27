using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using BMachine.UI.Controls;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class DynamicIslandPageNavigationTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public void ToolbarUsesPinnedOrderAndAllFeaturesKeepsUnpinnedPagesReachable()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true };
        vm.ApplyPinnedPages(null);
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            Assert.Equal(10, vm.PinnedPages.Count);
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var tabs = surface.FindControl<StackPanel>("Part_DailyTabs")!;
            Assert.Equal(10, tabs.Children.Count);
            Assert.Equal("home,desk,water,files,transfer,media,calendar,conversation,notifs,settings",
                string.Join(',', tabs.Children.Cast<ToggleButton>().Select(tab => tab.Tag)));

            vm.PageChoices.Single(page => page.Id == "files").IsPinned = false;
            window.UpdateLayout();

            Assert.Equal(9, tabs.Children.Count);
            Assert.DoesNotContain(tabs.Children.Cast<ToggleButton>(), tab => Equals(tab.Tag, "files"));
            Assert.Contains(vm.AvailablePages, page => page.Id == "files");
            Assert.True(surface.FindControl<Button>("Part_AllFeatures")!.IsEffectivelyVisible);

            vm.DailyPage = "media";
            window.UpdateLayout();
            Assert.Contains(tabs.Children.Cast<ToggleButton>(), tab => Equals(tab.Tag, "media") && tab.IsChecked == true);

            vm.PageChoices.Single(page => page.Id == "media").IsPinned = false;
            window.UpdateLayout();
            Assert.Equal("", vm.DailyPage);
            Assert.Contains(tabs.Children.Cast<ToggleButton>(), tab => Equals(tab.Tag, "home") && tab.IsChecked == true);
            Assert.Contains(vm.AvailablePages, page => page.Id == "media");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SettingsPageExposesEveryPinChoiceAndResetAction()
    {
        await new LanguageService(new FakeDatabase()).SetLanguageAsync("id-ID");
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true, DailyPage = "settings" };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var labels = surface.GetVisualDescendants().OfType<TextBlock>()
                .Select(text => text.Text)
                .ToHashSet(StringComparer.Ordinal);
            Assert.Contains("TAB YANG DIPIN", labels);
            Assert.All(IslandPageCatalog.DefaultPinned, id =>
            {
                var definition = IslandPageCatalog.Find(id)!;
                Assert.Contains(LocalizationRuntime.Current!.GetString(definition.Label), labels);
            });
            Assert.Contains(surface.GetVisualDescendants().OfType<Button>(), button => Avalonia.Automation.AutomationProperties.GetName(button) == "Pulihkan tab bawaan");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ToolbarReflectsSavedCustomOrder()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true };
        vm.ApplyPinnedPages("media,calendar,home");
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var tabs = surface.FindControl<StackPanel>("Part_DailyTabs")!;
            Assert.Equal("media,calendar,home", string.Join(',', tabs.Children.Cast<ToggleButton>().Select(tab => tab.Tag)));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void AllFeaturesMenuContainsUnpinnedTabAndCanOpenIt()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true };
        vm.ApplyPinnedPages("home,media");
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var launcher = surface.FindControl<Button>("Part_AllFeatures")!;
            launcher.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var menu = Assert.IsType<ContextMenu>(launcher.ContextMenu);
            var files = Assert.Single(menu.Items.OfType<MenuItem>(), item => Equals(item.Tag, "files"));
            files.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal("files", vm.DailyPage);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void WheelNavigationCyclesOnlyThroughPinnedPages()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = true, ShowDailyTools = true };
        vm.ApplyPinnedPages("media,home,calendar");
        vm.DailyPage = "";
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface, Width = vm.ExpandedWidth, Height = vm.ExpandedHeight };
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var tabs = surface.FindControl<StackPanel>("Part_DailyTabs")!;
            var point = tabs.TranslatePoint(new Point(20, 10), window)!.Value;
            window.MouseWheel(point, new Vector(0, -1));
            Assert.Contains(vm.PinnedPages, page => page.Route == vm.DailyPage);
            Assert.Equal("media,home,calendar", string.Join(',', vm.PinnedPages.Select(page => page.Id)));
        }
        finally { window.Close(); }
    }
}
