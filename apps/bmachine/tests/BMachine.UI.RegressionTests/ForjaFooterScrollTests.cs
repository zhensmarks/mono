using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using BMachine.UI.Views;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class ForjaFooterScrollTests
{
    [AvaloniaFact]
    public void OrdinaryWheelMovesScriptsAndCuesTrackRemainingOverflow()
    {
        var view = new DashboardView();
        var footer = view.FindControl<Border>("BatchFooter")!;
        var scroll = footer.GetLogicalDescendants().OfType<ScrollViewer>().Single();
        ((Panel)footer.Parent!).Children.Remove(footer); Grid.SetRow(footer,0);
        scroll.Content = new Border { Width=1000, Height=32 };
        var host = new Window { Width=600, Height=100, Content=footer };
        try
        {
            host.Show(); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var left = footer.GetLogicalDescendants().OfType<Border>().FirstOrDefault(b=>b.Name=="BatchScriptsLeftCue");
            var right = footer.GetLogicalDescendants().OfType<Border>().FirstOrDefault(b=>b.Name=="BatchScriptsRightCue");
            Assert.NotNull(left); Assert.NotNull(right);
            Assert.False(left!.IsVisible); Assert.True(right!.IsVisible);
            Assert.False(left.IsHitTestVisible); Assert.False(right.IsHitTestVisible);
            var p = scroll.TranslatePoint(new Point(20,15),host)!.Value;
            host.MouseWheel(p,new Vector(0,-1)); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.True(scroll.Offset.X>0); Assert.True(left.IsVisible); Assert.True(right.IsVisible);
            scroll.Offset=new Vector(10000,0); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.True(left.IsVisible); Assert.False(right.IsVisible);
            scroll.Content=new Border { Width=20, Height=32 }; host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.False(left.IsVisible); Assert.False(right.IsVisible);
        }
        finally { host.Close(); }
    }
}
