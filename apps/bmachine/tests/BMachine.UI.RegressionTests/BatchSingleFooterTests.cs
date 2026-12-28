
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class BatchSingleFooterTests
{
    [AvaloniaFact]
    public void SchoolPickerUsesOldUtilitySlotWithNoSecondFooterRow()
    {
        var view = new DashboardView();
        var footer = view.FindControl<Border>("BatchFooter")!;
        var layout = Assert.IsType<Grid>(footer.Child);
        Assert.True(layout.RowDefinitions.Count <= 1, "Footer still has stacked rows");
        var row = view.FindControl<Grid>("BatchSchoolRow")!;
        Assert.Equal(0, Grid.GetRow(row));
        Assert.Equal(1, Grid.GetColumn(row));
        Assert.Same(layout, row.Parent);
        Assert.True(row.RowDefinitions.Count <= 1);
        Assert.Empty(row.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("caption")));
        Assert.Equal(2, row.Children.OfType<Button>().Count());
        row.DataContext = new { BatchVM = new { Regular = new { WorkspaceNotice = "0 sekolah output" } } };
        Assert.Equal("0 sekolah output", ToolTip.GetTip(view.FindControl<ComboBox>("BatchSchoolPicker")!));
        row.DataContext = null; // Geometry below exercises the initially empty picker.
        Assert.DoesNotContain(footer.GetLogicalDescendants().OfType<Button>(), b =>
            ToolTip.GetTip(b)?.ToString() is "Refresh Source & Output" or "Clear All");
        // Exercise the real footer subtree without loading the full dashboard's service graph.
        ((Panel)footer.Parent!).Children.Remove(footer);
        Grid.SetRow(footer, 0);
        var host = new Window { Width = 380, Height = 100, Content = footer };
        try
        {
            host.Show(); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var picker = view.FindControl<ComboBox>("BatchSchoolPicker") ?? row.Children.OfType<ComboBox>().Single();
            Assert.True(picker.IsEffectivelyVisible);
            var p = picker.TranslatePoint(default, host)!.Value;
            Assert.True(p.X >= 0 && p.X + picker.Bounds.Width <= host.Bounds.Width);
            Assert.True(p.Y >= 0 && p.Y + picker.Bounds.Height <= host.Bounds.Height);
            Assert.True(picker.Bounds.Width >= 80);
        }
        finally { host.Close(); }
    }
}
