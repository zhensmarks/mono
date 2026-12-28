using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using BMachine.SDK;
using BMachine.UI.Models;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class AppearancePreferencesTransactionTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task AppearanceDraftCanBeCancelledOrCommittedAsOnePreferenceChange()
    {
        var db = new FakeDatabase();
        await db.SetAsync("Settings.Theme", "Dark");
        await db.SetAsync(AppearancePaletteService.SettingKey, "classic");
        await db.SetAsync("Settings.Accent", "#3B82F6");
        await db.SetAsync("Settings.Language", "en-US");
        var theme = await TestLicensedSakuga.CreateThemeAsync(db);
        await theme.InitializeAsync();
        var language = new LanguageService(db);
        await language.InitializeAsync();
        var vm = new SettingsViewModel(db, () => { }, languageService: language,
            themeService: theme, allowExternalIntegrations: false);
        await vm.InitializationTask;
        vm.SelectedMenuIndex = 1;
        vm.BeginAppearanceDraft();
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view, Width = 1100, Height = 820 };
        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.NotNull(view.FindControl<Button>("Part_AppearanceThemeLight"));
            Assert.NotNull(view.FindControl<Button>("Part_AppearanceCancel"));
            Assert.NotNull(view.FindControl<Button>("Part_AppearanceSave"));
            Assert.Same(vm.SelectAppearanceThemeCommand, view.FindControl<Button>("Part_AppearanceThemeLight")!.Command);
            Assert.Same(vm.CancelAppearancePreferencesCommand, view.FindControl<Button>("Part_AppearanceCancel")!.Command);
            Assert.Same(vm.SaveAppearancePreferencesCommand, view.FindControl<Button>("Part_AppearanceSave")!.Command);
            Assert.Same(vm.ResetAppearancePreferencesCommand, view.FindControl<Button>("Part_AppearanceReset")!.Command);
            Assert.Contains(view.GetVisualDescendants().OfType<Button>(),
                button => Equals(button.Tag, "#ef4444"));

            var light = view.FindControl<Button>("Part_AppearanceThemeLight")!;
            var cancel = view.FindControl<Button>("Part_AppearanceCancel")!;
            var save = view.FindControl<Button>("Part_AppearanceSave")!;
            var accent = view.GetVisualDescendants().OfType<Button>()
                .Single(button => Equals(button.Tag, "#ef4444"));
            Assert.Equal("#3b82f6", vm.AppearanceDraftAccentHex);
            vm.ResetAppearancePreferencesCommand.Execute(null);
            Assert.Equal(1, vm.AppearanceDraftThemeIndex);
            Assert.Equal(0, vm.AppearanceDraftLanguageIndex);
            Assert.Equal("classic", vm.AppearanceDraftPalette.Id);
            Assert.False(vm.IsAppearanceDraftDirty);
            Assert.Equal("Dark", await db.GetAsync<string>("Settings.Theme"));

            vm.SelectAppearanceThemeCommand.Execute("0");
            vm.SelectAppearanceAccentCommand.Execute("#ef4444");
            vm.AppearanceDraftPalette = AppearancePalette.Find("spider");
            vm.AppearanceDraftLanguageIndex = 1;
            Assert.Equal(0, vm.AppearanceDraftThemeIndex);
            Assert.Equal("#ef4444", vm.AppearanceDraftAccentHex);
            Assert.Equal("en-US", language.CurrentLanguage.Name);
            Assert.Equal("Dark", await db.GetAsync<string>("Settings.Theme"));
            Assert.Equal("#3B82F6", await db.GetAsync<string>("Settings.Accent"));
            Assert.Equal("classic", await db.GetAsync<string>(AppearancePaletteService.SettingKey));
            Assert.Equal("classic", AppearancePaletteService.Current.Id);
            Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);

            Assert.Same(vm.CancelAppearancePreferencesCommand, cancel.Command);
            vm.CancelAppearancePreferencesCommand.Execute(null);
            Assert.Equal(1, vm.AppearanceDraftThemeIndex);
            Assert.Equal("#3b82f6", vm.AppearanceDraftAccentHex);
            Assert.Equal("Dark", await db.GetAsync<string>("Settings.Theme"));
            Assert.Equal("#3B82F6", await db.GetAsync<string>("Settings.Accent"));
            Assert.Equal("#3b82f6", vm.AppearanceDraftAccentHex);
            Assert.Equal("classic", await db.GetAsync<string>(AppearancePaletteService.SettingKey));

            vm.SelectAppearanceThemeCommand.Execute("0");
            vm.SelectAppearanceAccentCommand.Execute("#ef4444");
            vm.AppearanceDraftPalette = AppearancePalette.Find("spider");
            vm.AppearanceDraftLanguageIndex = 1;
            vm.SaveAppearancePreferencesCommand.Execute(null);
            await vm.AppearanceSaveTask;

            Assert.Equal("Light", await db.GetAsync<string>("Settings.Theme"));
            Assert.Equal("#ef4444", await db.GetAsync<string>("Settings.Accent"));
            Assert.Equal("spider", await db.GetAsync<string>(AppearancePaletteService.SettingKey));
            Assert.Equal("spider", AppearancePaletteService.Current.Id);
            Assert.Equal("id-ID", await db.GetAsync<string>("Settings.Language"));
            Assert.Equal("id-ID", language.CurrentLanguage.Name);
            Assert.Equal(ThemeVariant.Light, Application.Current.RequestedThemeVariant);
            Assert.False(vm.IsAppearanceDraftDirty);
        }
        finally { window.Close(); }
    }
}
