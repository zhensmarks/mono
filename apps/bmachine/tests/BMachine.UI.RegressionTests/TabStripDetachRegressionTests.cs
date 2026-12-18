using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class TabStripDetachRegressionTests
{
    private static DashboardViewModel Model()
    {
        var vm = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        vm.LogItems = new(); vm.BatchVM = new BatchViewModel(null, null);
        vm.IsBatchVisible = true; vm.IsToneTabEnabled = true; vm.IsDocTabEnabled = true;
        return vm;
    }
    private static void Layout(Window w) { w.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static void TestFonts(Control view)
    {
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>())
            text.FontFamily = Avalonia.Media.FontFamily.Default;
    }
    private static Point Center(Control c, Window w) =>
        c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
    private static void DragOut(Window owner, RadioButton tab)
    {
        var p = Center(tab, owner);
        var strip = (Panel)tab.Parent!;
        var outside = strip.TranslatePoint(new Point(strip.Bounds.Width / 2, strip.Bounds.Height + 24), owner)!.Value;
        owner.MouseDown(p, MouseButton.Left);
        owner.MouseMove(outside, RawInputModifiers.LeftMouseButton);
        owner.MouseUp(outside, MouseButton.Left);
    }

    [AvaloniaFact]
    public void BatchTabClickStillSelectsBatchWithoutDetaching()
    {
        var vm = Model(); var view = new DashboardView { DataContext = vm };
        var owner = new Window { Content = view, Width = 1000, Height = 700 };
        try
        {
            TestFonts(view); owner.Show(); Layout(owner);
            var tab = view.FindControl<RadioButton>("BatchNavTab")!;
            owner.MouseDown(Center(tab, owner), MouseButton.Left);
            owner.MouseUp(Center(tab, owner), MouseButton.Left); Layout(owner);
            Assert.Equal(1, vm.SelectedTabIndex); Assert.True(tab.IsVisible);
            Assert.Null(view.BatchFloatingWindow); Assert.False(vm.BatchVM.IsBatchFloating);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public void BatchDragCancelledInsideStripOrAfterReleaseDoesNotDetach()
    {
        var vm = Model(); var view = new DashboardView { DataContext = vm };
        var owner = new Window { Content = view, Width = 1000, Height = 700 };
        try
        {
            TestFonts(view); owner.Show(); Layout(owner);
            var tab = view.FindControl<RadioButton>("BatchNavTab")!; var p = Center(tab, owner);
            owner.MouseDown(p, MouseButton.Left);
            owner.MouseMove(p + new Vector(2, 0), RawInputModifiers.LeftMouseButton);
            owner.MouseUp(p + new Vector(2, 0), MouseButton.Left); Layout(owner);
            Assert.Null(view.BatchFloatingWindow); Assert.True(tab.IsVisible);
            // A later outside move without a new press must not arm or fire detach.
            owner.MouseMove(p + new Vector(0, 80), RawInputModifiers.LeftMouseButton); Layout(owner);
            Assert.Null(view.BatchFloatingWindow); Assert.True(tab.IsVisible);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public void ToneTabDragDetachesLiveWorkspaceAndCloseRedocks()
    {
        var vm = Model(); vm.BatchVM.SelectedActivityMode = 4;
        var view = new LogPanelSidebar { DataContext = vm };
        var owner = new Window { Content = view, Width = 600, Height = 700 };
        try
        {
            TestFonts(view); owner.Show(); Layout(owner);
            var tab = view.FindControl<RadioButton>("TonePanelTab")!;
            DragOut(owner, tab); Layout(owner);
            Assert.True(vm.BatchVM.IsToneFloating); Assert.False(tab.IsVisible);
            var floating = view.ToneFloatingWindow!; Layout(floating);
            Assert.Equal(0, vm.BatchVM.SelectedActivityMode);
            floating.Close(); Layout(owner);
            Assert.False(vm.BatchVM.IsToneFloating); Assert.Null(view.ToneFloatingWindow);
            Assert.True(tab.IsVisible); Assert.Equal(4, vm.BatchVM.SelectedActivityMode);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public void DocTabDragDetachesAndDockRedocksWithPreferenceRespected()
    {
        var vm = Model(); vm.BatchVM.SelectedActivityMode = 3;
        var view = new LogPanelSidebar { DataContext = vm };
        var owner = new Window { Content = view, Width = 600, Height = 700 };
        try
        {
            TestFonts(view); owner.Show(); Layout(owner);
            var tab = view.FindControl<RadioButton>("DocPanelTab")!;
            DragOut(owner, tab); Layout(owner);
            Assert.True(vm.BatchVM.IsDocFloating); Assert.False(tab.IsVisible);
            Assert.NotNull(view.DocFloatingWindow);
            vm.BatchVM.ToggleDocFloatingCommand.Execute(null); Layout(owner);
            Assert.False(vm.BatchVM.IsDocFloating); Assert.True(tab.IsVisible);
            vm.IsDocTabEnabled = false; Layout(owner);
            Assert.False(tab.IsVisible); // settings preference remains authoritative
        }
        finally { owner.Close(); }
    }
}
