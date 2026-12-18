using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class WorkspacePolishTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ManyChipsAndAddRemainReachableAtNarrowWidth(bool tone)
    {
        UserControl view = tone ? new TonePanelView() : new DocPanelView();
        var strip = view.FindControl<ScrollViewer>("TabStripScroll");
        Assert.NotNull(strip);
        var items = strip.GetLogicalDescendants().OfType<ItemsControl>().Single();
        items.ItemTemplate = null;
        items.ItemsSource = Enumerable.Range(1, 40).Select(i => new Border { Width = 24, Height = 24 }).ToArray();
        var window = new Window { Width = 180, Height = 500, Content = view };
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True(strip.Viewport.Width <= 180);
            Assert.True(strip.Extent.Width > strip.Viewport.Width);
            Assert.Equal(ScrollBarVisibility.Auto, strip.HorizontalScrollBarVisibility);
            Assert.Equal(ScrollBarVisibility.Disabled, strip.VerticalScrollBarVisibility);
            strip.Offset = new Vector(strip.Extent.Width, 0);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var add = strip.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains(tone ? "toneAddChip" : "docAddChip"));
            var position = add.TranslatePoint(default, strip)!.Value;
            Assert.True(position.X >= 0 && position.X + add.Bounds.Width <= strip.Viewport.Width + 1,
                $"Add chip outside viewport: {position.X}, {add.Bounds.Width}, {strip.Viewport.Width}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ToneActionsScaleDownAndKeepTooltips()
    {
        var view = new TonePanelView();
        var actions = view.GetLogicalDescendants().OfType<Button>().Where(b => b.Classes.Contains("toneAction")).ToArray();
        Assert.Equal(2, actions.Length);
        foreach (var action in actions)
        {
            var content = Assert.IsType<Viewbox>(action.Content);
            Assert.Equal(Avalonia.Media.StretchDirection.DownOnly, content.StretchDirection);
            Assert.NotNull(ToolTip.GetTip(action));
        }
    }
}
