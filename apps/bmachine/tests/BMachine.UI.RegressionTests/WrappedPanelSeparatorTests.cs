using System.Xml.Linq;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class WrappedPanelSeparatorTests
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";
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

    private static string? Attr(XElement element, string name) => element.Attribute(name == "x:Name" ? Xaml + "Name" : XName.Get(name))?.Value;

    [Fact]
    public void DashboardUsesTwoRoundedCardsSeparatedByTransparentGap()
    {
        var doc = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/DashboardView.axaml");
        var root = doc.Descendants(Avalonia + "Grid").First(g => Attr(g, "ColumnDefinitions") == "*, Auto, Auto");
        var children = root.Elements().ToList();
        var mainCard = children.First(c => c.Name == Avalonia + "Border" && (Attr(c, "Grid.Column") ?? "0") == "0");
        var handle = children.Single(c => Attr(c, "x:Name") == "LogPanelResizeHandle");
        var logCard = children.First(c => c.Name == Avalonia + "Border" && Attr(c, "Grid.Column") == "2");

        Assert.Contains("RadiusLg", Attr(mainCard, "CornerRadius"));
        Assert.Contains("RadiusLg", Attr(logCard, "CornerRadius"));
        Assert.Contains("SeparatorBrush", Attr(logCard, "BorderBrush"));
        Assert.Equal("8", Attr(handle, "Width"));
        Assert.DoesNotContain(handle.Descendants(Avalonia + "Border"), b => Attr(b, "Width") == "2");
    }

    [Fact]
    public void DetailPanelIsRoundedCardAndSubPanelsUseHeaderSeparators()
    {
        var unified = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/UnifiedTrelloView.axaml");
        var panel = unified.Descendants(Avalonia + "Border").Single(b => Attr(b, "x:Name") == "Part_MainPanelBorder");
        Assert.Equal("1", Attr(panel, "BorderThickness"));
        Assert.Contains("RadiusLg", Attr(panel, "CornerRadius"));
        Assert.Contains("CardBackgroundBrush", Attr(panel, "Background"));

        var detail = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/CardDetailPanelHost.axaml");
        foreach (var name in new[] { "Part_CommentPanel", "Part_MovePanel", "Part_AttachmentPanel" })
        {
            var host = detail.Descendants(Avalonia + "Border").Single(b => Attr(b, "x:Name") == name);
            Assert.Contains(host.Descendants(Avalonia + "Border"), b => Attr(b, "Height") == "1" && (Attr(b, "Background") ?? "").Contains("SeparatorBrush"));
        }

        var logPanel = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/LogPanelSidebar.axaml");
        Assert.Contains(logPanel.Descendants(Avalonia + "Border"), b => Attr(b, "Height") == "1" && (Attr(b, "Background") ?? "").Contains("SeparatorBrush"));
    }
}
