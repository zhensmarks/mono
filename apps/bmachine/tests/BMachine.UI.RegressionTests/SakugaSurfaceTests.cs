using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Avalonia.Media;
using Avalonia.LogicalTree;
using BMachine.UI.Controls;
using BMachine.UI.Views.Dialogs;
using BMachine.UI.Views.Dialogs.MantraData;
using BMachine.App.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection(RadialTestAppData.CollectionName)]
public class SakugaSurfaceTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompactProductionDialogsHaveNonInteractiveSurface(bool reduced)
    {
        var res = Application.Current!.Resources;
        res["SakugaEnabled"] = true; res["SakugaMotion"] = "Full"; res["SakugaReducedMotion"] = reduced;
        var owner = new MainWindow { Width = 520, Height = 240 };
        try
        {
            owner.Show(); SettingsSidebarResizeTests.Flush(owner);
            AssertSurface(owner, reduced);
            foreach (var dialog in new Window[]{new UpdateDialogWindow(), new MantraConfirmDialog()})
            {
                var task = dialog.ShowDialog<bool>(owner);
                try
                {
                    SettingsSidebarResizeTests.Flush(dialog); AssertSurface(dialog, reduced); Assert.False(task.IsCompleted);
                    var face=Assert.IsType<Border>(dialog.Content);
                    Assert.Equal(!reduced, SakugaSurfaceArt.IsAnimating(face));
                    await Task.Delay(165); SakugaSurfaceArt.PumpActiveFrame(face); SettingsSidebarResizeTests.Flush(dialog);
                    var lettering=Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(face)?.Children.OfType<SakugaFxHost>().SingleOrDefault();
                    if (reduced) Assert.Null(lettering); else Assert.Equal("zudon",lettering?.LastWord);
                }
                finally { dialog.Close(false); }
                Assert.False(await task);
            }
        }
        finally { owner.Close(); res["SakugaEnabled"] = false; res["SakugaReducedMotion"] = false; }
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProductionToolboxDropsHaveCraterAndKeepData(bool reduced)
    {
        using var fixture = RadialTestAppData.Create();
        var res = Application.Current!.Resources;
        res["SakugaEnabled"] = true; res["SakugaMotion"] = "Full"; res["SakugaReducedMotion"] = reduced;
        var window = new BMachine.UI.Views.ToolboxWindow { Width=520, Height=340 };
        try
        {
            var vm=(BMachine.UI.ViewModels.ToolboxViewModel)window.DataContext!;
            foreach (var text in window.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily=FontFamily.Default;
            vm.OpenModuleByTab(BMachine.UI.ViewModels.ToolboxTab.PsdBucin);
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var zone = window.FindControl<Border>("MasterDropZone")!;
            Assert.True(zone.IsEffectivelyVisible); Assert.True(Avalonia.Input.DragDrop.GetAllowDrop(zone));
            Assert.Equal("Crater",SakugaSurfaceArt.GetKind(zone)); Assert.IsType<DrawingBrush>(zone.Background);
            using var data = new Avalonia.Input.DataTransfer();
            var enter=new Avalonia.Input.DragEventArgs(Avalonia.Input.DragDrop.DragEnterEvent,data,zone,default,0);
            zone.RaiseEvent(enter);
            Assert.False(enter.Handled); Assert.Same(data,enter.DataTransfer);
            Assert.Equal(!reduced, SakugaSurfaceArt.IsAnimating(zone));
            res["SakugaEnabled"]=false; SettingsSidebarResizeTests.Flush(window);
            Assert.Null(SakugaSurfaceArt.GetKind(zone)); Assert.IsNotType<DrawingBrush>(zone.Background);
        }
        finally { window.Close(); res["SakugaEnabled"]=false; res["SakugaReducedMotion"]=false; }
    }

    private sealed class TestFlyout : Flyout
    {
        internal Control? Face;
        protected override Control CreatePresenter() => Face = base.CreatePresenter();
    }
    [AvaloniaFact]
    public void ActualFlyoutUsesSurfaceWithoutOptInAndCanDismiss()
    {
        var res=Application.Current!.Resources;
        res["SakugaEnabled"]=true; res["SakugaReducedMotion"]=true;
        var anchor=new Button(); var w=new Window {Width=300,Height=160,Content=anchor};
        var flyout=new TestFlyout {Content=new TextBlock {Text="Action"}};
        try
        {
            w.Show(); flyout.ShowAt(anchor); SettingsSidebarResizeTests.Flush(w);
            var face=Assert.IsType<FlyoutPresenter>(flyout.Face);
            Assert.True(flyout.IsOpen); Assert.IsType<DrawingBrush>(face.Background);
            Assert.False(SakugaSurfaceArt.IsAnimating(face)); flyout.Hide(); Assert.False(flyout.IsOpen);
        }
        finally { flyout.Hide(); w.Close(); res["SakugaEnabled"]=false; res["SakugaReducedMotion"]=false; }
    }
    private static void AssertSurface(Window window, bool reduced)
    {
        var surface = Assert.Single(window.GetVisualDescendants().OfType<Border>(), c => (SakugaSurfaceArt.GetKind(c) is "Dialog" or "Overlay") && c.IsEffectivelyVisible);
        var drawing = Assert.IsType<DrawingBrush>(surface.Background);
        Assert.NotEmpty(Assert.IsType<DrawingGroup>(drawing.Drawing).Children);
        Assert.InRange(surface.Bounds.Width, 1, window.Bounds.Width);
        if(reduced) Assert.False(SakugaSurfaceArt.IsAnimating(surface));
    }
}
