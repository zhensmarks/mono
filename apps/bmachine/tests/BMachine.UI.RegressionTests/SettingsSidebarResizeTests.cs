using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SettingsSidebarResizeTests
{
    [AvaloniaFact]
    public void DividerDragCollapsesIconsAndRestoresLabelsWithoutLosingNavigation()
    {
        var vm = new SettingsViewModel { SelectedMenuIndex = 0 };
        var view = new SettingsView { DataContext = vm };
        // The headless font manager does not load the production ExtraBold face.
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Content = view, Width = 1200, Height = 760 };
        try
        {
            window.Show(); Flush(window);
            var divider = view.FindControl<Control>("SettingsSidebarDivider");
            Assert.NotNull(divider);
            var sidebar = view.FindControl<Border>("Part_Sidebar")!;
            var content = view.FindControl<Grid>("Part_ContentWrapper")!;
            var expandedContentWidth = content.Bounds.Width;
            Assert.True(sidebar.Bounds.Width >= 250);
            var expandedIcons = IconCenters(view);
            var headingHeight = view.FindControl<TextBlock>("SettingsSidebarHeading")!.Bounds.Height;
            var searchHeight = view.FindControl<Border>("SettingsSidebarSearch")!.Bounds.Height;
            Drag(window, divider!, -240);
            AssertIconCenters(expandedIcons, IconCenters(view));
            Assert.Equal(headingHeight, view.FindControl<TextBlock>("SettingsSidebarHeading")!.Bounds.Height);
            Assert.Equal(searchHeight, view.FindControl<Border>("SettingsSidebarSearch")!.Bounds.Height);
            Assert.InRange(sidebar.Bounds.Width, 55, 80);
            Assert.True(content.Bounds.Width > expandedContentWidth + 180);
            Assert.Equal(0, view.FindControl<TextBlock>("SettingsSidebarHeading")!.Opacity);
            Assert.Equal(0, view.FindControl<Border>("SettingsSidebarSearch")!.Opacity);
            Assert.False(view.FindControl<Border>("SettingsSidebarSearch")!.IsHitTestVisible);
            Assert.False(view.FindControl<Border>("SettingsSidebarSearch")!.IsEnabled);
            Assert.Equal(searchHeight, view.FindControl<Border>("SettingsSidebarSearch")!.Bounds.Height);
            Assert.False(view.FindControl<TextBlock>("SettingsSidebarHeading")!.IsHitTestVisible);
            foreach (var item in view.FindControl<ListBox>("SettingsSectionList")!.Items.OfType<ListBoxItem>())
            {
                var icon = item.GetVisualDescendants().OfType<PathIcon>().Single();
                var label = ((StackPanel)item.Content!).Children.OfType<TextBlock>().Single();
                Assert.Equal(0, label.Opacity);
                Assert.True(icon.IsEffectivelyVisible);
                Assert.False(string.IsNullOrWhiteSpace(ToolTip.GetTip(item)?.ToString()));
                Assert.InRange(icon.TranslatePoint(new Point(0, 0), item)!.Value.X, 11, 13);
                Assert.All(item.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Name == "CategoryHeader" && p.IsVisible),
                    p =>
                    {
                        Assert.Equal(1, p.Opacity);
                        Assert.True(p.Children.OfType<Separator>().Single().Bounds.Width > 0);
                        Assert.Equal(0, p.Children.OfType<TextBlock>().Single().Opacity);
                    });
            }
            Click(window, view.FindControl<ListBoxItem>("SettingsItemAbout")!);
            AssertIconCenters(expandedIcons, IconCenters(view));
            Assert.Equal(6, vm.SelectedMenuIndex);
            Assert.True(vm.IsAboutSelected);
            Assert.True(content.IsEffectivelyVisible);
            Assert.True(view.FindControl<ListBoxItem>("SettingsItemAbout")!.IsSelected);
            Drag(window, divider!, 240);
            Assert.True(sidebar.Bounds.Width >= 250);
            AssertIconCenters(expandedIcons, IconCenters(view));
            Assert.Equal(6, vm.SelectedMenuIndex);
            Assert.Equal(1, view.FindControl<TextBlock>("SettingsSidebarHeading")!.Opacity);
            Assert.True(view.FindControl<Border>("SettingsSidebarSearch")!.IsEnabled);
            Assert.True(view.FindControl<TextBlock>("SettingsSidebarHeading")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<Border>("SettingsSidebarSearch")!.IsEffectivelyVisible);
            Assert.All(view.FindControl<ListBox>("SettingsSectionList")!.Items.OfType<ListBoxItem>(), item =>
                Assert.True(((StackPanel)item.Content!).Children.OfType<TextBlock>().Single().IsEffectivelyVisible));
            Click(window, view.FindControl<ListBoxItem>("SettingsItemGeneral")!);
            AssertIconCenters(expandedIcons, IconCenters(view));
            Assert.Equal(0, vm.SelectedMenuIndex);
            Assert.True(vm.IsGeneralSelected);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RailWidthSurvivesWindowResizeAndMobileRoundTrip()
    {
        var vm = new SettingsViewModel { SelectedMenuIndex = 0 };
        var view = new SettingsView { DataContext = vm };
        // The headless font manager does not load the production ExtraBold face.
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Content = view, Width = 1200, Height = 760 };
        try
        {
            window.Show(); Flush(window);
            var divider = view.FindControl<Control>("SettingsSidebarDivider")!;
            var sidebar = view.FindControl<Border>("Part_Sidebar")!;
            var content = view.FindControl<Grid>("Part_ContentWrapper")!;
            Drag(window, divider, -1000);
            Assert.Equal(64, sidebar.Bounds.Width);
            window.Width = 960; Flush(window);
            Assert.Equal(64, sidebar.Bounds.Width);
            var names = new[] { "General", "Appearance", "Account", "Extensions", "ScriptManager", "Paths", "About" };
            // Dynamic Island = index 8; dibuka lewat tab terpisah di bawah.
            for (var index = 0; index < names.Length; index++)
            {
                Click(window, view.FindControl<ListBoxItem>("SettingsItem" + names[index])!);
                Assert.Equal(index, vm.SelectedMenuIndex);
                Assert.True(content.IsEffectivelyVisible);
                Assert.True(view.FindControl<ListBoxItem>("SettingsItem" + names[index])!.IsSelected);
            }
            window.Width = 600; Flush(window);
            Assert.True(vm.IsMobileView);
            Assert.False(divider.IsEffectivelyVisible);
            Assert.True(content.Bounds.Width > 500);
            window.Width = 1200; Flush(window);
            Assert.False(vm.IsMobileView);
            Assert.True(divider.IsEffectivelyVisible);
            Assert.Equal(64, sidebar.Bounds.Width);
            Assert.Equal(6, vm.SelectedMenuIndex);
            Assert.Equal(0, ((StackPanel)view.FindControl<ListBoxItem>("SettingsItemAbout")!.Content!).Children.OfType<TextBlock>().Single().Opacity);
            Drag(window, divider, 1000);
            Assert.InRange(sidebar.Bounds.Width, 400, 420);
            window.Width = 860; Flush(window);
            Assert.True(content.Bounds.Width >= 350);
            var surface = view.FindControl<Border>("SettingsContentSurface")!;
            Assert.InRange(surface.Bounds.Width - content.Bounds.Width, 1, 3);
            Assert.Equal(6, vm.SelectedMenuIndex);
        }
        finally { window.Close(); }
    }

    private static Dictionary<string, Point> IconCenters(SettingsView view) =>
        view.FindControl<ListBox>("SettingsSectionList")!.Items.OfType<ListBoxItem>().ToDictionary(
            item => item.Name!, item =>
            {
                var icon = item.GetVisualDescendants().OfType<PathIcon>().Single();
                return icon.TranslatePoint(new Point(icon.Bounds.Width / 2, icon.Bounds.Height / 2), view)!.Value;
            });

    private static void AssertIconCenters(Dictionary<string, Point> expected, Dictionary<string, Point> actual)
    {
        Assert.Equal(9, actual.Count);
        foreach (var (name, point) in expected)
        {
            Assert.True(Math.Abs(actual[name].X - point.X) <= .5, $"{name}: expected icon center {point}, actual {actual[name]}");
            Assert.InRange(actual[name].Y, point.Y - 0.5, point.Y + 0.5);
        }
    }

    internal static void Flush(Window window)
    {
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
    }

    internal static void Drag(Window window, Control divider, double delta)
    {
        var start = divider.TranslatePoint(new Point(divider.Bounds.Width / 2, 50), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(new Point(start.X + delta, start.Y));
        window.MouseUp(new Point(start.X + delta, start.Y), MouseButton.Left);
        Flush(window);
    }

    internal static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left); Flush(window);
    }
}
