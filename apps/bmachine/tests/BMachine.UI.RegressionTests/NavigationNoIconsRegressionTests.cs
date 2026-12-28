using System.Xml.Linq;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class NavigationNoIconsRegressionTests
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string ReadRepoFile(string relativePath)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "WORKSPACES.md")))
                return File.ReadAllText(Path.Combine(current.FullName, relativePath));
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the mono repository root from the test output directory.");
    }

    private static XDocument ReadAxaml(string relativePath) => XDocument.Parse(ReadRepoFile(relativePath));

    private static string? Attribute(XElement element, string name) =>
        element.Attribute(name == "Name" ? Xaml + name : XName.Get(name))?.Value;

    private static bool IsIconElement(XElement element) => element.Name.LocalName is
        "PathIcon" or "Image" or "Icon" or "FontIcon" or "GeometryIcon" or "SymbolIcon" or "BitmapIcon";

    private static bool ContainsVisualIcon(XElement control) =>
        control.DescendantsAndSelf().Any(IsIconElement);

    private static bool ContainsNavigationGlyph(XElement control) =>
        control.DescendantsAndSelf()
            .Where(element => element.Name == Avalonia + "TextBlock")
            .Select(element => Attribute(element, "Text") ?? string.Empty)
            .Any(text => text.Any(character => character is '\u2190' or '\u2192' or '\u2630' or '\u25A6' or '\u2728'));

    private static string[] TextLabels(XElement control) => control.DescendantsAndSelf()
        .Where(element => element.Name == Avalonia + "TextBlock")
        .Select(element => Attribute(element, "Text") ?? string.Empty)
        .ToArray();

    private static XElement FindNamed(XDocument document, string name) =>
        document.Descendants().Single(element => Attribute(element, "Name") == name);

    [Fact]
    public void LogPanelTabsAreTextOnlyAndKeepEqualCompactSlotsAndStateStyles()
    {
        var document = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/LogPanelSidebar.axaml");
        var tabs = document.Descendants(Avalonia + "RadioButton")
            .Where(tab => Attribute(tab, "GroupName") == "LogPanelTabs" && Attribute(tab, "IsVisible") != "False")
            .ToArray();

        Assert.Equal(new[]
        {
            "{loc:Loc Key=logpanel.tab.explorerShort}",
            "{loc:Loc Key=logpanel.tab.log}",
            "{loc:Loc Key=logpanel.tab.master}",
            "{loc:Loc Key=logpanel.tab.documentShort}",
            "{loc:Loc Key=logpanel.tab.toneShort}"
        }, tabs.Where(tab => TextLabels(tab).Any()).Select(tab => Assert.Single(TextLabels(tab))));
        Assert.Empty(tabs.Where(tab => !TextLabels(tab).Any()));
        foreach (var tab in tabs)
        {
            Assert.Equal("LogPanelTab", Attribute(tab, "Classes")?.Split(' ').Last());
            if (TextLabels(tab).Any())
            {
                Assert.False(ContainsVisualIcon(tab));
                Assert.Equal("NoWrap", Attribute(tab.Descendants(Avalonia + "TextBlock").Single(), "TextWrapping"));
            }
        }

        Assert.Equal("Auto,Auto,*,*,*,*", Attribute(FindNamed(document, "PanelTabsGrid"), "ColumnDefinitions"));
        Assert.Equal(4, PanelNavigationLayout.GetColumnWidths(explorerVisible: true, docVisible: true).Count(width => width.IsStar));

        var styles = ReadRepoFile("apps/bmachine/src/BMachine.UI/Styles/TrelloNavigation.axaml");
        Assert.Contains("<Setter Property=\"MinHeight\" Value=\"26\" />", styles);
        Assert.Contains("<Setter Property=\"MinWidth\" Value=\"0\" />", styles);
        Assert.Contains("RadioButton.LogPanelTab:checked", styles);
        Assert.Contains("RadioButton.LogPanelTab:pointerover", styles);
        Assert.Contains("RadioButton.LogPanelTab:focus", styles);
        Assert.Contains("RadioButton.LogPanelTab:pressed", styles);
    }

    [Fact]
    public void SettingsSectionNavigationKeepsTextOrderSeparatorsAndInteractionStatesWithoutIcons()
    {
        var document = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml");
        var expected = new (string Name, string Label, string? Classes, string Icon)[]
        {
            ("SettingsItemGeneral", "{Binding Language[Nav.General]}", "category", "SidebarIconGeneral"),
            ("SettingsItemAppearance", "{Binding Language[Nav.Appearance]}", null, "SidebarIconAppearance"),
            ("SettingsItemAccount", "{Binding Language[Nav.Account]}", "sep category", "SidebarIconAccount"),
            ("SettingsItemExtensions", "{Binding Language[Nav.Extensions]}", null, "SidebarIconExtensions"),
            ("SettingsItemScriptManager", "{loc:Loc Key=settingsshell.nav.automation}", "sep category", "SidebarIconScriptManager"),
            ("SettingsItemPaths", "{loc:Loc Key=settingshell.nav.paths}", null, "SidebarIconPaths"),
            ("SettingsItemAbout", "{loc:Loc Key=settingshell.nav.about}", "sep category", "SidebarIconAbout"),
            ("SettingsItemShortcuts", "{loc:Loc Key=settingshell.nav.shortcuts}", "sep category", "SidebarIconShortcuts"),
            ("SettingsItemDynamicIsland", "{loc:Loc Key=settingshell.nav.dynamic_island}", null, "SidebarIconDynamicIsland")
        };

        var items = document.Descendants(Avalonia + "ListBoxItem")
            .Where(item => Attribute(item, "Name")?.StartsWith("SettingsItem", StringComparison.Ordinal) == true)
            .ToArray();
        Assert.Equal(expected.Length, items.Length);

        foreach (var (item, entry) in items.Zip(expected))
        {
            Assert.Equal(entry.Name, Attribute(item, "Name"));
            Assert.Equal(entry.Classes, Attribute(item, "Classes"));
            Assert.True(ContainsVisualIcon(item));
            var icon = Assert.Single(item.Descendants(Avalonia + "PathIcon"));
            Assert.Equal($"{{Binding {entry.Icon}}}", Attribute(icon, "Data"));
            Assert.Equal("16", Attribute(icon, "Width"));
            Assert.Equal("16", Attribute(icon, "Height"));
            Assert.False(ContainsNavigationGlyph(item));
            var text = Assert.Single(item.Descendants(Avalonia + "TextBlock"));
            var actualLabel = Attribute(text, "Text") ?? string.Empty;
            if (entry.Label.StartsWith("{loc:", StringComparison.Ordinal))
                Assert.StartsWith("{loc:Loc Key=", actualLabel, StringComparison.Ordinal);
            else
                Assert.Equal(entry.Label, actualLabel);
            Assert.Equal("12", Attribute(text, "FontSize"));
            Assert.Equal("10", Attribute(item.Descendants(Avalonia + "StackPanel").Single(), "Spacing"));
        }

        var source = ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml");
        Assert.Contains("ListBoxItem:pointerover", source);
        Assert.Contains("ListBoxItem:selected", source);
        Assert.Contains("ListBoxItem:focus", source);
        // Active marker is the same 3x14 accent bar used by every other list in the app.
        Assert.Contains("Height\" Value=\"14\"", source);
        Assert.Contains("ListBoxItem:selected /template/ Border#PART_Root", source);

        // Tombol back compact sengaja dihapus (klik kanan sudah kembali ke menu, 8a75f6c) —
        // jangan ada lagi Button Click=OnMobileBackClick di SettingsView.
        Assert.DoesNotContain(document.Descendants(Avalonia + "Button"),
            button => Attribute(button, "Click") == "OnMobileBackClick");

        var english = ReadRepoFile("apps/bmachine/src/BMachine.UI/Assets/i18n/en-US/settings.json");
        var indonesian = ReadRepoFile("apps/bmachine/src/BMachine.UI/Assets/i18n/id-ID/settings.json");
        Assert.Contains("\"Nav.Back\": \"Back\"", english);
        Assert.Contains("\"Nav.Back\": \"Kembali\"", indonesian);
    }

    [Fact]
    public void SettingsShellPortsRustSidebarSearchAndRoundedContentPanel()
    {
        var document = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml");
        var sidebar = document.Descendants().Single(e => Attribute(e, "Name") == "Part_Sidebar");
        var title = sidebar.Descendants(Avalonia + "TextBlock").First(t => Attribute(t, "Text") == "{loc:Loc Key=settingsui.sidebar.settings}");
        Assert.Equal("20", Attribute(title, "FontSize"));

        var search = sidebar.Descendants(Avalonia + "TextBox")
            .Single(t => (Attribute(t, "Text") ?? "").Contains("SettingsSearchQuery"));
        Assert.Contains("TwoWay", Attribute(search, "Text"));
        Assert.Equal("{loc:Loc Key=settingsui.search.watermark}", Attribute(search, "Watermark"));

        var panel = document.Descendants(Avalonia + "Border")
            .First(b => (Attribute(b, "CornerRadius") ?? "").Contains("RadiusLg")
                        && (Attribute(b, "Background") ?? "").Contains("CardBackgroundBrush"));
        Assert.Contains("ClipToBounds", panel.Attributes().Select(a => a.Name.LocalName));
        Assert.Contains("IconPackOptions", document.ToString());
        Assert.Contains("SelectedIconPackOption", document.ToString());
        Assert.Contains("PreviewIconHome", document.ToString());
        Assert.Contains("TextWrapping", ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/SettingsView.axaml"));
    }

    [Fact]
    public void MantraGandaKeepsNavigationAndActionsPinnedWhenTheToolboxIsSmall()
    {
        var toolbox = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/ToolboxWindow.axaml");

        Assert.NotNull(FindNamed(toolbox, "GandaScrollableBody"));
        Assert.NotNull(FindNamed(toolbox, "GandaActionFooter"));
        Assert.NotNull(FindNamed(toolbox, "GandaConfigurationFields"));
        Assert.Contains("UpdateGandaResponsiveLayout", ReadRepoFile("apps/bmachine/src/BMachine.UI/Views/ToolboxWindow.axaml.cs"));
    }

    [Fact]
    public void ToolboxModuleHeaderLeavesModuleSwitchingToTheLauncher()
    {
        var toolbox = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/ToolboxWindow.axaml");
        var header = FindNamed(toolbox, "ModuleOverlayHeader");
        Assert.Empty(header.Descendants(Avalonia + "RadioButton"));
        var buttons = header.Elements(Avalonia + "Button").ToArray();
        Assert.Equal(2, buttons.Length);
        Assert.All(buttons, button => Assert.Equal("{Binding CloseOverlayCommand}", Attribute(button, "Command")));
    }

    [Fact]
    public void MantraGandaExposesSourceFileFormatSelector()
    {
        var toolbox = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/ToolboxWindow.axaml");
        var combo = toolbox.Descendants(Avalonia + "ComboBox")
            .Single(element => (Attribute(element, "ItemsSource") ?? string.Empty).Contains("DataFileFormatItems", StringComparison.Ordinal));

        Assert.Equal("{Binding MantraGandaVM.DataFileFormat}", Attribute(combo, "SelectedIndex"));
    }

    [Fact]
    public void DashboardAndAdvancedModeNavigationKeepTextTabsAndUserIconProfile()
    {
        var dashboard = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/DashboardView.axaml");
        var dashboardTabs = dashboard.Descendants(Avalonia + "RadioButton")
            .Where(tab => Attribute(tab, "GroupName") == "NavTabs")
            .ToArray();
        Assert.Equal(new[]
        {
            "{loc:Loc Key=dashboardui.home}",
            "{loc:Loc Key=dashboardui.batch}",
            "{loc:Loc Key=dashboardui.locker}"
        }, dashboardTabs.Select(tab => Assert.Single(TextLabels(tab))));
        Assert.All(dashboardTabs, tab =>
        {
            Assert.False(ContainsVisualIcon(tab));
            Assert.False(ContainsNavigationGlyph(tab));
        });

        // Profil sengaja ikon saja (user minta ikon user, bukan teks nama).
        var profile = FindNamed(dashboard, "Part_ProfileNavButton");
        Assert.True(ContainsVisualIcon(profile));
        // Only inspect the trigger, not the richer flyout's action/header icons.
        var triggerIcons = profile.Descendants(Avalonia + "PathIcon")
            .Where(icon => !icon.Ancestors(Avalonia + "Flyout").Any()).ToArray();
        Assert.Equal("IconUserCircle", Attribute(Assert.Single(triggerIcons), "Data")?.Trim('{', '}', ' ').Replace("StaticResource ", string.Empty));
        var settingsEntry = dashboard.Descendants(Avalonia + "Button").Single(button => Attribute(button, "Click") == "OnSettingsClick");
        Assert.Equal("{loc:Loc Key=dashboardui.settings}", Assert.Single(TextLabels(settingsEntry)));
        Assert.True(ContainsVisualIcon(settingsEntry));
        Assert.Single(settingsEntry.Descendants(Avalonia + "PathIcon"));

        var toolbox = ReadAxaml("apps/bmachine/src/BMachine.UI/Views/ToolboxWindow.axaml");
        var back = toolbox.Descendants(Avalonia + "Button")
            .Single(button => (Attribute(button, "Command") ?? string.Empty).Contains("ExitAdvancedModeCommand", StringComparison.Ordinal));
        Assert.Equal("{loc:Loc Key=toolbox.backButton}", Assert.Single(TextLabels(back)));
        Assert.False(ContainsVisualIcon(back));
        Assert.False(ContainsNavigationGlyph(back));
        Assert.Equal("8", Attribute(back.Descendants(Avalonia + "StackPanel").Single(), "Spacing"));

        var advancedEntry = toolbox.Descendants(Avalonia + "Button")
            .Single(button => (Attribute(button, "Command") ?? string.Empty).Contains("ToggleAdvancedModeCommand", StringComparison.Ordinal));
        Assert.Equal("{loc:Loc Key=toolbox.advancedButton}", Attribute(advancedEntry, "Content"));
        Assert.False(ContainsVisualIcon(advancedEntry));
        Assert.False(ContainsNavigationGlyph(advancedEntry));
    }
}
