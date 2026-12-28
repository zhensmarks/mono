using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using System.Text.Json;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public class SettingsIconCatalogTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public void EntireCatalogHasRenderableRegisteredGeometryAndPreservesLegacyKeys()
    {
        Assert.Equal(76, IconService.Catalog.Names.Count);
        Assert.Equal(new[] { "hairline", "lucide", "tabler", "phosphor", "heroicons", "feather", "material" }, IconService.Catalog.Packs.Select(p => p.Id));
        Assert.Equal(532, IconService.Catalog.Icons.Count);
        Assert.Equal(45, IconService.Catalog.Icons.Count(i => i.IsFallback));
        Assert.All(IconService.Catalog.Icons, icon =>
        {
            Assert.True(Application.Current!.TryGetResource(icon.Key, null, out var value), icon.Key);
            var geometry = Assert.IsType<StreamGeometry>(value);
            Assert.True(geometry.Bounds.Width > 0 && geometry.Bounds.Height > 0, icon.Key);
            Assert.NotNull(IconService.Resolve(icon.Key));
        });
        Assert.NotNull(IconService.Resolve("IconHome2"));
        Assert.NotNull(IconService.Resolve("IconKeyboard"));
        Assert.NotNull(IconService.Resolve("keyboard"));
        Assert.Null(IconService.Resolve("missing-icon"));
        Assert.Equal(IconService.Catalog.Icons.Count, IconService.Catalog.Icons.Select(i => i.Key).Distinct().Count());
    }

    [AvaloniaFact]
    public void PickerSearchAndPackFilterReachEveryIconWithoutChangingSelection()
    {
        var vm = new IconPickerViewModel("IconHome2");
        foreach (var icon in IconService.Catalog.Icons)
        {
            vm.SelectedPack = vm.Packs.Single(p => p.Id == icon.Pack);
            vm.SearchText = icon.Name;
            Assert.Contains(vm.FilteredIcons, i => i.Key == icon.Key);
        }
        vm.SelectedPack = vm.Packs[0];
        vm.SearchText = "  KEYBOARD  ";
        Assert.Equal(7, vm.FilteredIcons.Count(i => i.Name == "keyboard"));
        vm.SearchText = "no-such-catalog-icon";
        Assert.Empty(vm.FilteredIcons);
        Assert.True(vm.IsEmpty);
        Assert.Equal("IconHome2", vm.SelectedKey);
        vm.SearchText = "";
        Assert.True(vm.FilteredIcons.Single(i => i.Key == "IconHome2").IsSelected);
        Assert.Null(vm.Cancel());
        var other = new IconPickerViewModel("RustIcon:hairline:home");
        Assert.False(other.FilteredIcons.Single(i => i.Key == "IconHome2").IsSelected);
        Assert.True(vm.FilteredIcons.Single(i => i.Key == "IconHome2").IsSelected);
    }

    [AvaloniaFact]
    public async Task ReplaceClearCancelAndSaveKeepTheExistingScriptMetadataContract()
    {
        var key = IconService.Catalog.Icons.Last().Key;
        var item = new ScriptItem { Name = "Script", IconKey = "IconHome2" };
        item.ToggleEditCommand.Execute(null);
        item.PickIconFunc = () => Task.FromResult<string?>(key);
        await item.PickIconCommand.ExecuteAsync(null);
        Assert.Equal(key, item.EditIconKey);
        Assert.NotNull(item.EditIconGeometry);
        Assert.Equal("IconHome2", item.IconKey);
        item.PickIconFunc = () => Task.FromResult<string?>(null);
        await item.PickIconCommand.ExecuteAsync(null);
        Assert.Equal(key, item.EditIconKey);
        string? saved = null;
        item.OnSaveRequested += (_, _, icon) => saved = icon;
        item.SaveRenameCommand.Execute(null);
        Assert.Equal(key, saved);
        var roundtrip = JsonSerializer.Deserialize<ScriptConfig>(JsonSerializer.Serialize(new ScriptConfig { IconKey = saved! }));
        Assert.Equal(key, roundtrip!.IconKey);
        item.PickIconFunc = () => Task.FromResult<string?>("");
        await item.PickIconCommand.ExecuteAsync(null);
        Assert.Equal("", item.EditIconKey);
        Assert.Null(item.EditIconGeometry);
        string? initial = null;
        item.EditIconKey = key;
        item.PickSelectedIconFunc = selected => { initial = selected; return Task.FromResult<string?>(null); };
        await item.PickIconCommand.ExecuteAsync(null);
        Assert.Equal(key, initial);
        Assert.Equal(key, item.EditIconKey);
        var vm = new IconPickerViewModel(key);
        Assert.Equal(key, vm.Select(key));
        Assert.Null(vm.Select("not-an-icon"));
        Assert.Equal("", vm.Clear());
        Assert.Null(vm.Cancel());
    }

    [AvaloniaFact]
    public void GroupedNavigationStillMapsAllSevenExistingPanels()
    {
        var vm = new SettingsViewModel();
        var view = new SettingsView { DataContext = vm };
        var host = new Window { Width = 1100, Height = 700, Content = view };
        host.Show(); // Avalonia.Headless only: no desktop window.
        host.UpdateLayout();
        view.Measure(new Size(1100, 700));
        view.Arrange(new Rect(0, 0, 1100, 700));
        var menu = view.FindControl<ListBox>("SettingsSectionList")!;
        Assert.Equal(9, menu.Items.Count);
        Assert.Equal(new[] { "APPLICATION", "PROFILE & CONNECTION", "WORKFLOW", "INFO", "SHORTCUTS" }, menu.Items.OfType<ListBoxItem>().Select(i => i.Tag).OfType<string>());
        foreach (var item in menu.Items.OfType<ListBoxItem>()) item.ApplyTemplate();
        var headers = menu.Items.OfType<ListBoxItem>().SelectMany(item => item.GetVisualDescendants()).OfType<StackPanel>().Where(p => p.Name == "CategoryHeader" && p.IsVisible).ToArray();
        Assert.Equal(5, headers.Length);
        Assert.All(headers, header => Assert.False(header.IsHitTestVisible));
        Assert.Equal(0, view.FindControl<Border>("Part_Sidebar")!.BorderThickness.Left);
        for (var index = 0; index < 9; index++)
        {
            menu.SelectedIndex = index;
            Assert.Equal(index, vm.SelectedMenuIndex);
            Assert.Equal(index, Array.FindIndex(new[] { vm.IsGeneralSelected, vm.IsAppearanceSelected, vm.IsAccountSelected, vm.IsNotificationsSelected, vm.IsScriptsManagerSelected, vm.IsPathsSelected, vm.IsAboutSelected, vm.IsShortcutsSelected, vm.IsDynamicIslandSelected }, selected => selected));
        }
        var picker = new IconPickerWindow("IconHome2");
        Assert.NotNull(picker.FindControl<TextBox>("IconSearch"));
        Assert.NotNull(picker.FindControl<ComboBox>("IconPack"));
    }
}
