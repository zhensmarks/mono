using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.VisualTree;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class MenuHoverTests
{
    [AvaloniaFact]
    public void MarkerFollowsPointerBetweenRows()
    {
        var first = new MenuItem { Header = "Buka Detail" };
        var second = new MenuItem { Header = "Duplicate Checklist" };
        var rows = new StackPanel { Children = { first, second } };
        var window = new Window { Width = 240, Height = 150, Content = rows };
        var dictionary = new ResourceInclude(new Uri("avares://BMachine.UI/"))
        {
            Source = new Uri("avares://BMachine.UI/Styles/MenuItemTheme.axaml")
        };
        window.Resources.MergedDictionaries.Add(dictionary);
        Assert.True(dictionary.TryGetResource("BMachineMenuItemTheme", null, out var theme));
        first.Theme = second.Theme = (Avalonia.Styling.ControlTheme)theme!;
        window.Show();
        window.UpdateLayout();
        try
        {
            var markers = rows.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Name == "HoverMarker").ToArray();
            Assert.True(markers.Length == 2, string.Join(",", rows.GetVisualDescendants().OfType<Control>().Select(c => c.GetType().Name + "#" + c.Name)));
            var surfaces = rows.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Name == "PART_LayoutRoot").ToArray();
            Assert.Equal(2, surfaces.Length);
            var normal = first.Background;
            Assert.Equal(normal, second.Background);
            foreach (var row in new[] { first, second })
            {
                window.MouseMove(row.TranslatePoint(new Point(8, 8), window)!.Value);
                Assert.Equal(row == first, markers[0].IsVisible);
                Assert.Equal(row == second, markers[1].IsVisible);
                Assert.NotEqual(surfaces[0].Background, surfaces[1].Background);
                Assert.Same(normal, row == first ? second.Background : first.Background);
            }
            window.MouseMove(new Point(8, 140));
            Assert.All(markers, marker => Assert.False(marker.IsVisible));
        }
        finally { window.Close(); }
    }
}
