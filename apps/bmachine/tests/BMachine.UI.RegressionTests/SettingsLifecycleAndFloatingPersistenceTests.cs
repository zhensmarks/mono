using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SettingsLifecycleAndFloatingPersistenceTests
{
    private static DashboardViewModel Model()
    {
        var vm = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new();
        vm.BatchVM = new BatchViewModel(null, null);
        vm.IsBatchVisible = true; vm.IsToneTabEnabled = true; vm.IsDocTabEnabled = true;
        vm.IsLogPanelOpen = true; vm.LogPanelWidth = 280;
        return vm;
    }

    private static void TestFonts(Control view)
    {
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>())
            text.FontFamily = FontFamily.Default;
    }

    private static void Layout(Window w) { w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }

    private static Delegate[] EventDelegates(object source, string eventName)
    {
        for (var t = source.GetType(); t != null; t = t.BaseType)
        {
            var f = t.GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f?.GetValue(source) is Delegate d) return d.GetInvocationList();
        }
        return Array.Empty<Delegate>();
    }

    private static int SubscriberCount(object source, string eventName, object target) =>
        EventDelegates(source, eventName).Count(d => ReferenceEquals(d.Target, target));

    private static int DelegateCountOnTarget(object source, object target)
    {
        var count = 0;
        for (var t = source.GetType(); t != null; t = t.BaseType)
        {
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (!typeof(Delegate).IsAssignableFrom(f.FieldType)) continue;
                if (f.GetValue(source) is Delegate d)
                    count += d.GetInvocationList().Count(x => ReferenceEquals(x.Target, target));
            }
        }
        return count;
    }

    [AvaloniaFact]
    public void RepeatedSettingsViewRecreationDoesNotLeakVmOrWindowSubscriptions()
    {
        var vm = new SettingsViewModel();
        var window = new Window { Width = 1000, Height = 700 };
        try
        {
            window.Show(); Layout(window);
            for (var i = 0; i < 8; i++)
            {
                var view = new SettingsView { DataContext = vm };
                TestFonts(view);
                window.Content = view;
                Layout(window);

                Assert.Equal(1, SubscriberCount(vm, nameof(SettingsViewModel.PropertyChanged), view));
                Assert.Equal(1, SubscriberCount(vm, nameof(SettingsViewModel.OpenAvatarSelectionRequested), view));
                var hookField = typeof(SettingsView).GetField("_windowSizeChangedHandler", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Assert.NotNull(hookField.GetValue(view));

                // Changing VM properties while attached must still reach the live view once.
                vm.SidebarWidth = vm.SidebarWidth == 300 ? 301 : 300;
                vm.IsSlotDetailsOpen = !vm.IsSlotDetailsOpen;
                Dispatcher.UIThread.RunJobs();
                Layout(window);

                window.Content = null;
                Layout(window);

                Assert.Equal(0, SubscriberCount(vm, nameof(SettingsViewModel.PropertyChanged), view));
                Assert.Equal(0, SubscriberCount(vm, nameof(SettingsViewModel.OpenAvatarSelectionRequested), view));
                Assert.Null(hookField.GetValue(view));
                // No view handler remains on the cached VM after leaving Settings.
                Assert.DoesNotContain(EventDelegates(vm, nameof(SettingsViewModel.PropertyChanged)), d => d.Target is SettingsView);
            }
            Assert.Empty(EventDelegates(vm, nameof(SettingsViewModel.OpenAvatarSelectionRequested)));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RepeatedSettingsEnterExitThroughContentHostDoesNotDuplicateSubscriptions()
    {
        var settingsVm = new SettingsViewModel();
        var dashboardVm = Model();
        var window = new Window { Width = 1100, Height = 700 };
        try
        {
            window.Show(); Layout(window);
            for (var i = 0; i < 6; i++)
            {
                var settings = new SettingsView { DataContext = settingsVm };
                TestFonts(settings);
                window.Content = settings;
                Layout(window);
                Assert.Single(EventDelegates(settingsVm, nameof(SettingsViewModel.OpenAvatarSelectionRequested)));

                var dashboard = new DashboardView { DataContext = dashboardVm };
                TestFonts(dashboard);
                window.Content = dashboard;
                Layout(window);
                Assert.Empty(EventDelegates(settingsVm, nameof(SettingsViewModel.OpenAvatarSelectionRequested)));
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void FloatingBatchToneDocSurviveNavigationAndOnlyCloseOnUserAction()
    {
        var vm = Model();
        var view = new DashboardView { DataContext = vm };
        var sidebar = view.FindControl<LogPanelSidebar>("LogPanel")!;
        var batchWorkspace = view.FindControl<Grid>("BatchWorkspace")!;
        var batchHome = (Panel)batchWorkspace.Parent!;
        var toneWorkspace = sidebar.FindControl<TonePanelView>("ToneWorkspace")!;
        var toneHome = (Panel)toneWorkspace.Parent!;
        var owner = new Window { Content = view, Width = 1200, Height = 800 };
        try
        {
            TestFonts(view); TestFonts(sidebar);
            owner.Show(); Layout(owner);

            view.DetachBatch();
            vm.BatchVM.SelectedActivityMode = 4;
            sidebar.DetachTone();
            vm.BatchVM.SelectedActivityMode = 3;
            vm.BatchVM.ToggleDocFloatingCommand.Execute(null);
            Layout(owner);

            var batchWindow = view.BatchFloatingWindow!;
            var toneWindow = sidebar.ToneFloatingWindow!;
            var docWindow = sidebar.DocFloatingWindow!;
            Assert.True(vm.BatchVM.IsBatchFloating && vm.BatchVM.IsToneFloating && vm.BatchVM.IsDocFloating);
            Assert.NotNull(batchWindow); Assert.NotNull(toneWindow); Assert.NotNull(docWindow);
            Layout(batchWindow); Layout(toneWindow);

            // Navigate to Settings and back: active floating windows must remain open,
            // with their live content still inside, not closed or duplicated.
            for (var i = 0; i < 3; i++)
            {
                var settings = new SettingsView { DataContext = new SettingsViewModel() };
                TestFonts(settings);
                owner.Content = settings;
                Layout(owner);
                Assert.Same(batchWindow, view.BatchFloatingWindow);
                Assert.Same(toneWindow, sidebar.ToneFloatingWindow);
                Assert.Same(docWindow, sidebar.DocFloatingWindow);
                Assert.True(batchWindow.IsVisible && toneWindow.IsVisible && docWindow.IsVisible);
                Assert.Same(batchWorkspace, batchWindow.FindControl<ContentControl>("PanelContent")!.Content);
                Assert.Same(toneWorkspace, toneWindow.FindControl<ContentControl>("PanelContent")!.Content);

                owner.Content = view;
                Layout(owner);
                Assert.Same(batchWindow, view.BatchFloatingWindow);
                Assert.Same(toneWindow, sidebar.ToneFloatingWindow);
                Assert.Same(docWindow, sidebar.DocFloatingWindow);
                Assert.DoesNotContain(batchWorkspace, batchHome.Children);
                Assert.DoesNotContain(toneWorkspace, toneHome.Children);
            }

            // User closes TONE: it docks back into the cached live view.
            toneWindow.Close(); Layout(owner);
            Assert.Null(sidebar.ToneFloatingWindow);
            Assert.False(vm.BatchVM.IsToneFloating);
            Assert.Contains(toneWorkspace, toneHome.Children);

            // User closes BATCH: same.
            batchWindow.Close(); Layout(owner);
            Assert.Null(view.BatchFloatingWindow);
            Assert.False(vm.BatchVM.IsBatchFloating);
            Assert.Contains(batchWorkspace, batchHome.Children);

            // User closes DOC.
            docWindow.Close(); Layout(owner);
            Assert.False(vm.BatchVM.IsDocFloating);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public void ClosingFloatingWindowWhileNavigatedAwayDefersRestoreWithoutCrash()
    {
        var vm = Model();
        var view = new DashboardView { DataContext = vm };
        var workspace = view.FindControl<Grid>("BatchWorkspace")!;
        var home = (Panel)workspace.Parent!;
        var owner = new Window { Content = view, Width = 1100, Height = 700 };
        try
        {
            TestFonts(view);
            owner.Show(); Layout(owner);
            view.DetachBatch();
            var floating = view.BatchFloatingWindow!;
            Layout(floating);
            Assert.True(vm.BatchVM.IsBatchFloating);

            // View removed from the visual tree (e.g. Settings page shown while the
            // window stays open), then the user closes the floating window.
            owner.Content = null;
            Layout(owner);
            Assert.Same(floating, view.BatchFloatingWindow);
            floating.Close();
            Layout(owner);
            Assert.Null(view.BatchFloatingWindow);
            Assert.False(vm.BatchVM.IsBatchFloating);

            // Returning to Dashboard completes the deferred restore into the live host.
            owner.Content = view;
            Layout(owner);
            Assert.Contains(workspace, home.Children);
        }
        finally { owner.Close(); }
    }
}
