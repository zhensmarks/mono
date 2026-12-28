using Avalonia.Controls;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SettingsIconStrokeTests
{
    [AvaloniaTheory]
    [InlineData("hairline")]
    [InlineData("lucide")]
    public void SettingsSidebarRendersPackGeometryWithoutRestroking(string pack)
    {
        var model = new SettingsViewModel { SelectedMenuIndex = 0 };
        model.SelectedIconPackOption = model.IconPackOptions.Single(option => option.Id == pack);
        var view = new SettingsView { DataContext = model };
        var window = new Window { Width = 850, Height = 620, Content = view };
        try
        {
            window.Show();
            SettingsSidebarResizeTests.Flush(window);
            foreach (var name in new[] { "SettingsItemGeneral", "SettingsItemAppearance", "SettingsItemAccount" })
            {
                var icon = view.FindControl<ListBoxItem>(name)!.GetVisualDescendants().OfType<PathIcon>().Single();
                var path = icon.GetVisualDescendants().OfType<Path>().Single();
                Assert.NotNull(icon.Data);
                Assert.Same(icon.Data, path.Data);
                Assert.Same(icon.Foreground, path.Fill);
                Assert.Null(path.Stroke);
                Assert.Equal(16, icon.Width);
            }
        }
        finally { window.Close(); }
    }
}
