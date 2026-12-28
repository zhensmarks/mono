using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection(RadialTestAppData.CollectionName)]
public sealed class ToolboxStandaloneWindowTests
{
    private static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void StandaloneWindowShowsOnlyModuleContentWithoutLauncherOrPopupChrome()
    {
        using var appData = RadialTestAppData.Create();
        var window = new ToolboxWindow(ToolboxTab.MantraGanda);
        try
        {
            Assert.True(window.IsStandalone);
            Assert.Equal(ToolboxTab.MantraGanda, window.StandaloneModule);

            window.Show();
            Pump(window);

            var vm = Assert.IsType<ToolboxViewModel>(window.DataContext);
            Assert.True(vm.IsStandaloneMode);
            Assert.Equal(ToolboxTab.MantraGanda, vm.CurrentTab);
            Assert.True(vm.IsOverlayOpen);
            Assert.False(vm.IsLauncherVisible);
            Assert.False(vm.IsStandaloneChromeVisible);
            Assert.True(vm.IsModuleSurfaceVisible);
            Assert.False(vm.IsMiniMode);
            Assert.Contains("MANTRA GANDA", window.Title);

            Assert.False(window.FindControl<Grid>("LauncherRoot")!.IsVisible);
            Assert.False(window.FindControl<Border>("OverlayScrim")!.IsVisible);
            var header = window.FindControl<Grid>("ModuleOverlayHeader")!;
            var breadcrumb = header.Children.OfType<Button>().First(b => b.Classes.Contains("breadcrumb"));
            Assert.False(breadcrumb.IsVisible);
            var closeButton = header.Children.OfType<Button>().First(b => b.Classes.Contains("popupClose"));
            Assert.True(closeButton.IsVisible);
            Assert.True(window.FindControl<Grid>("ModuleContentGrid")!.IsVisible);

            var moduleCards = window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("moduleCard")).ToList();
            Assert.All(moduleCards, card => Assert.False(card.IsEffectivelyVisible));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void NormalToolboxWindowStillStartsAsLauncher()
    {
        using var appData = RadialTestAppData.Create();
        var window = new ToolboxWindow();
        try
        {
            window.Show();
            Pump(window);

            var vm = Assert.IsType<ToolboxViewModel>(window.DataContext);
            Assert.False(window.IsStandalone);
            Assert.False(vm.IsStandaloneMode);
            Assert.True(vm.IsLauncherVisible);
            Assert.True(vm.IsHomeVisible);
            Assert.True(window.FindControl<Grid>("LauncherRoot")!.IsVisible);
            Assert.True(window.FindControl<Grid>("ModuleOverlayHeader")!.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ClosingRunningStandaloneModuleCollapsesToMiniAndRestoreReturns()
    {
        using var appData = RadialTestAppData.Create();
        var window = new ToolboxWindow(ToolboxTab.MantraGanda);
        try
        {
            window.Show();
            Pump(window);
            var vm = Assert.IsType<ToolboxViewModel>(window.DataContext);
            var fullWidth = window.Width;

            vm.MantraGandaVM.IsProcessing = true;
            vm.MantraGandaVM.ProgressMaximum = 10;
            vm.MantraGandaVM.ProgressValue = 4;
            Pump(window);

            window.Close();
            Pump(window);

            Assert.True(window.IsVisible);
            Assert.True(vm.IsMiniMode);
            Assert.True(vm.IsStandaloneModuleBusy);
            Assert.True(vm.MantraGandaVM.IsProcessing);
            Assert.False(vm.IsModuleSurfaceVisible);
            Assert.True(window.FindControl<Grid>("MiniView")!.IsVisible);
            Assert.True(window.Width <= 400, $"mini width {window.Width}");
            Assert.Equal(4, vm.StandaloneProgressValue);
            Assert.Equal(10, vm.StandaloneProgressMaximum);
            Assert.True(vm.StandaloneHasProgress);

            window.RestoreFromMini();
            Pump(window);

            Assert.False(vm.IsMiniMode);
            Assert.True(vm.IsModuleSurfaceVisible);
            Assert.Equal(fullWidth, window.Width);
            var header = window.FindControl<Grid>("ModuleOverlayHeader")!;
            Assert.True(header.Children.OfType<Button>().First(b => b.Classes.Contains("popupClose")).IsVisible);
            Assert.False(window.FindControl<Grid>("MiniView")!.IsVisible);

            vm.MantraGandaVM.IsProcessing = false;
            window.Close();
            Pump(window);
            Assert.False(window.IsVisible);
        }
        finally { if (window.IsVisible) window.Close(); }
    }

    [AvaloniaFact]
    public void StopCloseFromMiniCancelsModuleAndClosesWindow()
    {
        using var appData = RadialTestAppData.Create();
        var window = new ToolboxWindow(ToolboxTab.MantraGanda);
        try
        {
            window.Show();
            Pump(window);
            var vm = Assert.IsType<ToolboxViewModel>(window.DataContext);
            vm.MantraGandaVM.IsProcessing = true;
            var statusBefore = vm.MantraGandaVM.StatusText;

            window.Close();
            Pump(window);
            Assert.True(vm.IsMiniMode);

            var stopButton = window.FindControl<Button>("MiniStopCloseButton")!;
            stopButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(window);

            Assert.NotEqual(statusBefore, vm.MantraGandaVM.StatusText);
            Assert.False(window.IsVisible);
        }
        finally { if (window.IsVisible) window.Close(); }
    }

    [AvaloniaFact]
    public void IdleStandaloneWindowClosesNormally()
    {
        using var appData = RadialTestAppData.Create();
        var window = new ToolboxWindow(ToolboxTab.MantraNama);
        window.Show();
        Pump(window);
        var vm = Assert.IsType<ToolboxViewModel>(window.DataContext);
        Assert.False(vm.IsStandaloneModuleBusy);

        window.Close();
        Pump(window);

        Assert.False(window.IsVisible);
        Assert.False(vm.IsMiniMode);
    }
}
