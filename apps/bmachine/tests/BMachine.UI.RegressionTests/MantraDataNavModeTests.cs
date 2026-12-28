using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class MantraDataNavModeTests
{
    [AvaloniaFact]
    public void CommandsReplaceModeSwitchesAndKeepTableVisible()
    {
        var view = new MantraDataView();
        var menuItems = view.WorkspaceCommands.Items.OfType<MenuItem>().ToArray();
        Assert.Equal(new[] { "File", "Edit", "Clean up", "Photoshop", "Help" }, menuItems.Select(item => item.Header));
        Assert.Contains(view.RapikanMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, "L/M → Gender"));
        Assert.Contains(view.RapikanMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, "Date → Indonesian format"));
        Assert.Contains(view.RapikanMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, "Apply preset…"));
        Assert.Contains(view.PhotoshopMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, "Robot simulation…"));
        foreach (var menu in new[] { view.RapikanMenu, view.PhotoshopMenu })
        {
            menu.IsSubMenuOpen = true;
            Assert.True(view.GridContainer.IsVisible);
            Assert.True(view.EditorStrip.IsVisible);
            Assert.True(view.SaveDaterButton.IsVisible);
            menu.IsSubMenuOpen = false;
        }
        Assert.Equal(view.PhotoFilterButton, view.PhotoFilterPopup.PlacementTarget);
    }
}
