using Avalonia.LogicalTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SettingsWindowDragTests
{
    [AvaloniaFact]
    public void HeaderLeftPressStartsWindowDragButRightPressDoesNot()
    {
        var view = Probe();
        var window = new Window { Content = view, Width = 1200, Height = 760 };
        try
        {
            foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>())
                text.FontFamily = Avalonia.Media.FontFamily.Default;
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var header = view.FindControl<Grid>("DashboardWindowDragArea")!;
            Assert.NotNull(header);
            Assert.True(header.IsEffectivelyVisible);
            Assert.True(header.Bounds.Width > 300, $"header width {header.Bounds.Width}");
            Assert.True(header.Bounds.Height >= 36);
            Assert.Equal("Transparent", header.Background?.ToString());
            Assert.Equal("Drag to move window", ToolTip.GetTip(header));
            // The whole hidden header area drags; no visible handle icon is required.
            var point = header.TranslatePoint(new Point(header.Bounds.Width - 10, header.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
            Assert.Equal(1, view.DragRequests);
            window.MouseDown(point, MouseButton.Right); window.MouseUp(point, MouseButton.Right);
            Assert.Equal(1, view.DragRequests);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HeaderDoesNotConsumeButtonsTextInputsOrNavigationItems()
    {
        var view = Probe();
        var window = new Window { Content = view, Width = 1200, Height = 760 };
        try
        {
            foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>())
                text.FontFamily = Avalonia.Media.FontFamily.Default;
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var header = view.FindControl<Grid>("DashboardWindowDragArea")!;
            var button = new Button { Content = "Nav" };
            header.Height = 80; // Give real input templates room within the synthetic header fixture.
            header.Width = 420;
            var input = new TextBox { Width = 120 };
            var list = new ListBox { Width = 160, Items = { new ListBoxItem { Content = "General" } } };
            header.Children.Clear();
            header.Children.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { button, input, list } });
            SettingsSidebarResizeTests.Flush(window);
            var clicked = 0;
            button.Click += (_, _) => clicked++;
            SettingsSidebarResizeTests.Click(window, button);
            SettingsSidebarResizeTests.Click(window, input);
            Assert.True(input.IsFocused);
            SettingsSidebarResizeTests.Click(window, (ListBoxItem)list.Items[0]!);
            Assert.Equal(1, clicked);
            Assert.Equal(0, list.SelectedIndex);
            Assert.Equal(0, view.DragRequests);
        }
        finally { window.Close(); }
    }

    private static DragProbeDashboardView Probe()
    {
        var vm = (BMachine.UI.ViewModels.DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(BMachine.UI.ViewModels.DashboardViewModel));
        vm.LogItems = new();
        vm.BatchVM = new BMachine.UI.ViewModels.BatchViewModel(null, null);
        return new DragProbeDashboardView { DataContext = vm };
    }

    private sealed class DragProbeDashboardView : DashboardView
    {
        public int DragRequests { get; private set; }
        protected override void BeginDashboardWindowDrag(Window window, PointerPressedEventArgs e) => DragRequests++;
    }
}
