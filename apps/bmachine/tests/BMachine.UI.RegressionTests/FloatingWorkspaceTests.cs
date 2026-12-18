using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class FloatingWorkspaceTests
{
    // No dashboard constructor: it starts connectivity/network timers. This fixture
    // supplies only the state used by the real views under test.
    private static DashboardViewModel Model()
    {
        var vm = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new(); vm.BatchVM = new BatchViewModel(null, null);
        vm.IsBatchVisible = true; vm.IsToneTabEnabled = true; vm.IsDocTabEnabled = true;
        return vm;
    }
    private static void TestFonts(Control view)
    {
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>())
            text.FontFamily = Avalonia.Media.FontFamily.Default;
    }
    private static void Layout(Window window) { window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }

    [AvaloniaFact]
    public void BatchMovesLiveTreesFooterAndSharedStateThenReturnsSelectedTab()
    {
        var vm = Model(); vm.SelectedTabIndex = 1;
        var view = new DashboardView { DataContext = vm };
        var workspace = view.FindControl<Grid>("BatchWorkspace")!;
        var tree = view.FindControl<TreeView>("SourceTreeView")!;
        var output = view.FindControl<TreeView>("OutputTreeView")!;
        var footer = view.FindControl<Border>("BatchFooter")!;
        var home = (Panel)workspace.Parent!;
        var owner = new Window { Content = view, Width = 1000, Height = 700 };
        try
        {
            TestFonts(view); owner.Show(); Layout(owner);
            var tab = view.FindControl<RadioButton>("BatchNavTab")!;
            var point = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), owner)!.Value;
            owner.MouseDown(point, MouseButton.Left);
            owner.MouseMove(point + new Vector(0, 60), RawInputModifiers.LeftMouseButton);
            owner.MouseUp(point + new Vector(0, 60), MouseButton.Left);
            Assert.False(tab.IsVisible);
            var floating = view.BatchFloatingWindow!; Layout(floating);
            Assert.True(vm.BatchVM.IsBatchFloating); Assert.Equal(0, vm.SelectedTabIndex);
            Assert.DoesNotContain(workspace, home.Children); Assert.Same(vm, workspace.DataContext);
            Assert.Same(tree, workspace.GetLogicalDescendants().OfType<TreeView>().Single(t => t.Name == "SourceTreeView"));
            Assert.Same(output, workspace.GetLogicalDescendants().OfType<TreeView>().Single(t => t.Name == "OutputTreeView"));
            Assert.Same(vm.BatchVM.SourceTreeItems, tree.ItemsSource);
            Assert.Same(vm.BatchVM.OutputTreeItems, output.ItemsSource);
            Assert.Single(workspace.GetLogicalDescendants().OfType<Border>(), b => b.Name == "BatchFooter");
            Assert.True(workspace.IsVisible); Assert.True(footer.IsVisible);
            view.DetachBatch(); Assert.Same(floating, view.BatchFloatingWindow);
            vm.SelectedTabIndex = 1; Assert.Equal(0, vm.SelectedTabIndex); Assert.Same(floating, view.BatchFloatingWindow);
            floating.FindControl<Button>("DockButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Null(view.BatchFloatingWindow); Assert.False(vm.BatchVM.IsBatchFloating);
            Assert.Contains(workspace, home.Children); Assert.Equal(1, vm.SelectedTabIndex);
            Assert.Null(floating.FindControl<ContentControl>("PanelContent")!.Content);
            view.DetachBatch(); Assert.NotSame(floating, view.BatchFloatingWindow);
            owner.Close(); Assert.Null(view.BatchFloatingWindow); Assert.False(vm.BatchVM.IsBatchFloating);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public void ToneSingletonRetainsChipsRecordedLayersAndCollapsesNavWithPreferences()
    {
        var vm = Model(); vm.BatchVM.SelectedActivityMode = 4;
        vm.BatchVM.AddToneTabCommand.Execute(null);
        var tab = vm.BatchVM.ActiveToneTab!;
        tab.Layers.Add(new BatchViewModel.ToneLayerItem { Name = "Recorded text" });
        var view = new LogPanelSidebar { DataContext = vm };
        var workspace = view.FindControl<TonePanelView>("ToneWorkspace")!;
        var home = (Panel)workspace.Parent!;
        var owner = new Window { Content = view, Width = 600, Height = 700 };
        try
        {
            TestFonts(view); owner.Show(); Layout(owner);
            view.DetachTone(); var floating = view.ToneFloatingWindow!; Layout(floating);
            Assert.True(vm.BatchVM.IsToneFloating); Assert.False(vm.BatchVM.IsToneVisible);
            Assert.Equal(0, vm.BatchVM.SelectedActivityMode); Assert.Same(vm, workspace.DataContext);
            Assert.False(view.FindControl<RadioButton>("TonePanelTab")!.IsVisible);
            Assert.Equal(0, view.FindControl<Grid>("PanelTabsGrid")!.ColumnDefinitions[5].Width.Value);
            view.DetachTone(); Assert.Same(floating, view.ToneFloatingWindow);
            Assert.Same(tab, vm.BatchVM.ActiveToneTab); Assert.Equal(2, vm.BatchVM.ToneTabs.Count); Assert.Single(tab.Layers);
            vm.IsToneTabEnabled = false;
            floating.Close(); Assert.Contains(workspace, home.Children); Assert.Equal(0, vm.BatchVM.SelectedActivityMode);
            Assert.False(vm.BatchVM.IsToneFloating); Assert.Single(tab.Layers);
            vm.IsToneTabEnabled = true; view.DetachTone(); view.ToneFloatingWindow!.Close();
            Assert.Equal(4, vm.BatchVM.SelectedActivityMode); Assert.True(vm.BatchVM.IsToneVisible);
            view.DetachTone(); owner.Close(); Assert.Null(view.ToneFloatingWindow); Assert.False(vm.BatchVM.IsToneFloating);
            Assert.Same(tab, vm.BatchVM.ActiveToneTab); Assert.Single(tab.Layers);
        }
        finally { owner.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false,false,false)] [InlineData(false,true,true)] [InlineData(true,false,true)] [InlineData(true,true,false)]
    public void FloatingColumnsRespectBothDocAndTonePreferences(bool docFloating, bool toneFloating, bool enabled)
    {
        var vm = Model(); vm.IsDocTabEnabled = enabled; vm.IsToneTabEnabled = enabled;
        vm.BatchVM.IsDocFloating = docFloating; vm.BatchVM.IsToneFloating = toneFloating;
        var view = new LogPanelSidebar { DataContext = vm };
        var grid = view.FindControl<Grid>("PanelTabsGrid")!;
        Assert.Equal(enabled && !docFloating, grid.ColumnDefinitions[4].Width.IsStar);
        Assert.Equal(enabled && !toneFloating, grid.ColumnDefinitions[5].Width.IsStar);
    }

    [AvaloniaFact]
    public void ContextReplacementClosesOldFloatingRootAndRebindsOriginalWorkspace()
    {
        var first = Model(); var second = Model();
        var view = new LogPanelSidebar { DataContext = first };
        var owner = new Window { Content = view, Width = 600, Height = 600 };
        try
        {
            TestFonts(view); owner.Show();
            view.DetachTone(); var old = view.ToneFloatingWindow!;
            view.DataContext = second;
            Assert.Null(view.ToneFloatingWindow); Assert.False(first.BatchVM.IsToneFloating);
            Assert.Null(old.FindControl<ContentControl>("PanelContent")!.Content);
            Assert.Same(second, view.FindControl<TonePanelView>("ToneWorkspace")!.DataContext);
            view.DetachTone(); Assert.True(second.BatchVM.IsToneFloating);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public void LiveFooterWheelAndCuesStillWorkInDetachedWindow()
    {
        var view = new DashboardView(); var workspace = view.FindControl<Grid>("BatchWorkspace")!;
        var home = (Panel)workspace.Parent!;
        var scroll = view.FindControl<ScrollViewer>("BatchScriptsScroll")!;
        scroll.Content = new Border { Width = 1500, Height = 32 };
        using var host = new FloatingPanelHost(home,workspace,"BATCH", _ => {}, () => {},view.Resources);
        var owner = new Window { Content = new Border() }; owner.Show();
        try
        {
            host.Detach(owner,null); var floating = host.Window!; Layout(floating);
            var point = scroll.TranslatePoint(new Point(20,15),floating)!.Value;
            floating.MouseWheel(point,new Vector(0,-1)); Layout(floating);
            Assert.True(scroll.Offset.X > 0);
            Assert.True(view.FindControl<Border>("BatchScriptsLeftCue")!.IsVisible);
            Assert.True(view.FindControl<Border>("BatchScriptsRightCue")!.IsVisible);
        }
        finally { owner.Close(); }
    }
}
