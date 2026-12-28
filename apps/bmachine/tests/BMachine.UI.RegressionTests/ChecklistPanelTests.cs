using System.Xml.Linq;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class ChecklistPanelTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument ReadAxaml(string relativePath)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "WORKSPACES.md")))
                return XDocument.Parse(File.ReadAllText(Path.Combine(current.FullName, relativePath)));
            current = current.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the mono repository root from the test output directory.");
    }

    [Fact]
    public void ChecklistPanelHasTrelloLikeAddItemRowAndCopyDeleteActions()
    {
        var doc = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/CardDetailPanelHost.axaml");
        var panel = doc.Descendants().Single(e => e.Attribute(Xaml + "Name")?.Value == "Part_ChecklistPanel");
        var text = panel.ToString();
        Assert.Contains("AddCheckItemCommand", text);
        Assert.Contains("DuplicateChecklistQuickCommand", text);
        Assert.Contains("NewItemText", text);
        Assert.Contains("trello.views.addChecklistItemWatermark", text);
        Assert.Contains("OnChecklistItemTextBoxKeyDown", text);
        Assert.Contains("ToggleCheckItemCommand", text);
        Assert.Contains("IconCopy", text);
    }

    [Fact]
    public void ChecklistModelStoresDraftTextForNewItem()
    {
        var checklist = new BMachine.UI.Models.TrelloChecklist();
        checklist.NewItemText = "item baru";
        Assert.Equal("item baru", checklist.NewItemText);
    }
}
