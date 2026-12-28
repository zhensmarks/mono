using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class DashboardNavigationInteractionTests
{
    [AvaloniaTheory]
    [InlineData(640)] [InlineData(880)] [InlineData(1200)]
    public void EdgeClicksSelectTabsOpenProfileAndToggleSidePanelWithoutWindowDrag(int width)
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new(); vm.BatchVM = new BatchViewModel(null, null);
        vm.IsBatchVisible = true; vm.IsFolderLockerVisible = true;
        var view = new DragProbe { DataContext = vm };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Width = width, Height = 700, Content = view };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var profile = view.FindControl<Button>("Part_ProfileNavButton")!;
            Assert.Null(view.FindControl<Button>("Part_QuickThemeButton"));
            // theme toggle lives inside the user flyout, not as a dashboard nav chip
            var flyoutTheme = view.FindControl<Button>("ProfileFlyoutThemeToggle")!;
            Assert.NotNull(flyoutTheme);
            Assert.NotNull(view.FindControl<Button>("ProfileFlyoutIslandToggle"));
            Assert.Null(view.FindControl<TextBlock>("QuickThemeModeLabel"));
            var band = view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("navBand"));
            var tabs = view.GetLogicalDescendants().OfType<RadioButton>()
                .Where(t => t.GroupName == "NavTabs" && t.IsVisible).ToArray();
            Assert.Equal(3, tabs.Length);
            Assert.False(profile.GetVisualAncestors().Contains(band));
            var profileInView = profile.TranslatePoint(default, view)!.Value;
            var bandInView = band.TranslatePoint(default, view)!.Value;
            Assert.True(profileInView.X + profile.Bounds.Width < bandInView.X - 4, "profile must be separated left of the nav group");
            Assert.True(profile.Bounds.Width >= 32 && profile.Bounds.Height >= 32);
            foreach (var tab in tabs)
            {
                // Exercise the padded edge, not merely the text center.
                var point = tab.TranslatePoint(new Point(tab.Bounds.Width - 2, tab.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, Avalonia.Input.MouseButton.Left);
                window.MouseUp(point, Avalonia.Input.MouseButton.Left);
                SettingsSidebarResizeTests.Flush(window);
                Assert.True(tab.IsChecked);
                Assert.Single(tabs, t => t.IsChecked == true);
            }
            var edge = profile.TranslatePoint(new Point(2, profile.Bounds.Height / 2), window)!.Value;
            window.MouseDown(edge, Avalonia.Input.MouseButton.Left); window.MouseUp(edge, Avalonia.Input.MouseButton.Left);
            SettingsSidebarResizeTests.Flush(window);
            var overlay = view.FindControl<Grid>("ProfileDropdownOverlay")!;
            Assert.True(overlay.IsVisible, "avatar click must open the in-window profile dropdown");
            Assert.Null(profile.Flyout);
            var surface = (Control)view.FindControl<Border>("ProfileDropdownSurface")!;
            var labels = surface.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.DoesNotContain("Terminal", labels);
            Assert.NotNull(surface.FindControl<Avalonia.Controls.Primitives.ToggleButton>("ProfileFlyoutSidePanelToggle"));
            // Theme and side-panel actions are located by stable names, not localized labels.
            Assert.NotNull(surface.FindControl<Button>("ProfileFlyoutThemeToggle"));
            var toggle = surface.FindControl<Avalonia.Controls.Primitives.ToggleButton>("ProfileFlyoutSidePanelToggle")!;
            // Production uses a Click handler rather than a command binding.
            toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(vm.IsLogPanelOpen);
            toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.False(vm.IsLogPanelOpen);
            Assert.Equal(0, view.DragRequests);
        }
        finally { window.Close(); }
    }

    private sealed class DragProbe : DashboardView
    {
        public int DragRequests { get; private set; }
        protected override void BeginDashboardWindowDrag(Window window, Avalonia.Input.PointerPressedEventArgs e) => DragRequests++;
    }
}