using System.Xml.Linq;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class TrelloCardUxTests
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string RepoPath(string relative)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "WORKSPACES.md")))
                return Path.Combine(current.FullName, relative);
            current = current.Parent;
        }
        throw new DirectoryNotFoundException("mono repo root not found");
    }

    private static string? Attr(XElement e, string name) => e.Attribute(name == "x:Name" ? Xaml + "Name" : XName.Get(name))?.Value;

    [Fact]
    public void DetailPanelHasStickyHeaderAndInCardSearchOutsideScroll()
    {
        var doc = XDocument.Load(RepoPath("apps/bmachine/src/BMachine.UI/Views/CardDetailPanelHost.axaml"));
        var scroll = doc.Descendants(Avalonia + "ScrollViewer").Single(s => Attr(s, "x:Name") == "Part_DetailScrollViewer");
        var searchBox = doc.Descendants(Avalonia + "TextBox").Single(t => Attr(t, "x:Name") == "Part_CardSearchBox");
        Assert.DoesNotContain(searchBox, scroll.Descendants());
        var title = doc.Descendants(Avalonia + "TextBlock").First(t => Attr(t, "Text") == "{Binding SelectedCard.Name}");
        Assert.DoesNotContain(title, scroll.Descendants());
        Assert.Contains(doc.Descendants(), b => Attr(b, "Command")?.Contains("ToggleCardSearchCommand") == true);
    }

    [Fact]
    public void CardListsWireContextMenuShiftClickAndRustStyleGhostDrag()
    {
        foreach (var view in new[] { "EditingCardListView", "RevisionCardListView", "LateCardListView" })
        {
            var code = File.ReadAllText(RepoPath($"apps/bmachine/src/BMachine.UI/Views/{view}.axaml.cs"));
            Assert.Contains("CardContextMenuHelper.OpenForCard", code);
            Assert.Contains("SelectionChangedCommand", code);
            Assert.Contains("KeyModifiers.Shift", code);
            Assert.Contains("Part_DragGhost.Begin()", code);
            Assert.Contains("Part_DragGhost.Track(pointer)", code);
            Assert.Contains("RestoreDragOrder", code);
            Assert.Contains("CommitDragPosition", code);
            var xaml = File.ReadAllText(RepoPath($"apps/bmachine/src/BMachine.UI/Views/{view}.axaml"));
            Assert.Contains("Click=\"OnCardButtonClick\"", xaml);
            Assert.Contains("<Setter Property=\"Opacity\" Value=\"0\"/>", xaml);
        }
        var helper = File.ReadAllText(RepoPath("apps/bmachine/src/BMachine.UI/Views/CardContextMenuHelper.cs"));
        Assert.Contains("trellomsg.ctx.openDetail", helper);
        Assert.Contains("trellomsg.ctx.duplicateChecklist", helper);
        Assert.Contains("trellomsg.ctx.openIdInSheet", helper);
        Assert.Contains("trellomsg.ctx.moveBatch", helper);
    }
}
