using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using BMachine.SDK;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class ApplicationAppearanceTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InkChangesSharedTokensAndRestoresDefaultWithoutChangingCustomColors(bool light)
    {
        var app = Application.Current!;
        AppearancePaletteService.ClearManual();
        AppearancePaletteService.Select("classic");
        var service = new ThemeService(new FakeDatabase());
        service.SetTheme(light ? ThemeVariantType.Light : ThemeVariantType.Dark);
        await service.SetApplicationStyleAsync("Default", false);
        var original = ApplicationAppearance.InkTokens(light).Keys.ToDictionary(key => key,
            key => app.Resources.ContainsKey(key) ? app.Resources[key] : null);
        service.SetAccentColor("#AD536C");
        service.Receive(new BMachine.UI.Messages.ThemeSettingsChangedMessage("#182838", "#EFEADA"));
        var accent = app.Resources["AccentColorBrush"];
        var bg = app.Resources["AppBackgroundBrush"];
        try
        {
            await service.SetApplicationStyleAsync("Ink", false);
            Assert.Equal(new CornerRadius(6), app.Resources["RadiusXl"]);
            Assert.Equal(new Thickness(2), app.Resources["ApplicationCardOutline"]);
            Assert.Same(accent, app.Resources["AccentColorBrush"]);
            Assert.Same(bg, app.Resources["AppBackgroundBrush"]);
            var surface = Assert.IsType<SolidColorBrush>(app.Resources["CardBackgroundBrush"]).Color;
            var text = Assert.IsType<SolidColorBrush>(app.Resources["TextPrimaryBrush"]).Color;
            Assert.True(AppearancePaletteService.Contrast(surface, text) >= 7);
            Assert.Equal(light ? Color.Parse("#FCFAF4") : Color.Parse("#222421"), surface);
            service.SetTheme(light ? ThemeVariantType.Dark : ThemeVariantType.Light);
            Assert.NotEqual(surface, Assert.IsType<SolidColorBrush>(app.Resources["CardBackgroundBrush"]).Color);
            service.SetTheme(light ? ThemeVariantType.Light : ThemeVariantType.Dark);
            await service.SetApplicationStyleAsync("Default", false);
            foreach (var (key, value) in original.Where(pair => pair.Key != "AppBackgroundBrush" && pair.Key != "TerminalBackgroundBrush" && pair.Key != "BackgroundDarkBrush"))
                if (value is null) Assert.False(app.Resources.ContainsKey(key));
                else Assert.Equal(value, app.Resources[key]);
            Assert.Same(accent, app.Resources["AccentColorBrush"]);
        }
        finally
        {
            await service.SetApplicationStyleAsync("Default", false);
            AppearancePaletteService.ClearManual();
            AppearancePaletteService.Select("classic");
        }
    }

    [AvaloniaFact]
    public async Task QuickThemeSwitchPersistsTheChosenVariantBeforeReturning()
    {
        var db = new FakeDatabase();
        var service = new ThemeService(db);
        await service.SetThemeAsync(ThemeVariantType.Dark);
        Assert.Equal("Dark", await db.GetAsync<string>("Settings.Theme"));
        await service.SetThemeAsync(ThemeVariantType.Light);
        Assert.Equal("Light", await db.GetAsync<string>("Settings.Theme"));
        await service.SetThemeAsync(ThemeVariantType.Dark);
        Assert.Equal("Dark", await db.GetAsync<string>("Settings.Theme"));
    }

    [AvaloniaFact]
    public async Task SettingsThemeIndexWaitsForPersistenceAndNeverDefaultsToLight()
    {
        var db = new FakeDatabase();
        await db.SetAsync("Settings.Theme", "Dark");
        var theme = new ThemeService(db);
        var vm = new SettingsViewModel(db, () => { }, themeService: theme);
        await vm.InitializationTask;
        Assert.Equal(1, vm.SelectedThemeIndex);
        vm.SelectedThemeIndex = 0;
        await vm.ThemeChangeTask;
        Assert.Equal("Light", await db.GetAsync<string>("Settings.Theme"));
        vm.SelectedThemeIndex = 1;
        await vm.ThemeChangeTask;
        Assert.Equal("Dark", await db.GetAsync<string>("Settings.Theme"));
        Assert.Equal(1, vm.SelectedThemeIndex);
    }

    [AvaloniaFact]
    public async Task SettingsComboSelectionPersistsAndBootstrapServiceReloadsIndependentStyle()
    {
        var db = new FakeDatabase();
        await db.SetAsync("Settings.Theme", "Light");
        await db.SetAsync("Settings.Appearance.ProfileFlyoutStyle", "Compact");
        var service = new ThemeService(db);
        await service.InitializeAsync();
        var vm = new SettingsViewModel(db, () => {}, themeService: service);
        await vm.InitializationTask;
        Assert.Equal("Default", vm.ApplicationStyle);
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Width = 1100, Height = 800, Content = view };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        window.Show();
        try
        {
            vm.SelectedMenuIndex = 1;
            SettingsSidebarResizeTests.Flush(window);
            vm.AppearanceDraftApplicationStyle = "Ink";
            vm.SaveAppearancePreferencesCommand.Execute(null);
            await vm.AppearanceSaveTask;
            SettingsSidebarResizeTests.Flush(window);
            Assert.Equal("Ink", await db.GetAsync<string>(ApplicationAppearance.SettingKey));
            Assert.Equal("Light", await db.GetAsync<string>("Settings.Theme"));
            Assert.Equal("Compact", await db.GetAsync<string>("Settings.Appearance.ProfileFlyoutStyle"));
            await service.SetApplicationStyleAsync("Default", false);
            var fresh = new ThemeService(db);
            await fresh.InitializeAsync();
            Assert.Equal("Ink", fresh.ApplicationStyle);
            await db.SetAsync(ApplicationAppearance.SettingKey, "invalid");
            await fresh.InitializeAsync();
            Assert.Equal("Default", fresh.ApplicationStyle);
        }
        finally { window.Close(); await service.SetApplicationStyleAsync("Default", false); AppearancePaletteService.ClearManual(); }
    }
}
