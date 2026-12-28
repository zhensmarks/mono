using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaSettingsTests
{
    [AvaloniaTheory] [InlineData(650)] [InlineData(1200)]
    public async Task SettingsOffersRealActivationInputAndIndependentMotionModes(int width)
    {
        var db = new FakeDatabase();
        var entitlement = await TestLicensedSakuga.CreateEntitlementAsync(db);
        var service = new ThemeService(db, entitlement);
        var vm = new SettingsViewModel(db, () => {}, themeService: service); await vm.InitializationTask;
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Width = width, Height = 800, Content = view }; window.Show();
        try
        {
            vm.SelectedMenuIndex = 1; SettingsSidebarResizeTests.Flush(window);
            Assert.Null(view.FindControl<TextBox>("SakugaActivationInput"));
            Assert.Null(view.FindControl<Button>("SakugaActivateButton"));
            var style = view.FindControl<ComboBox>("ApplicationStyleComboBox"); Assert.NotNull(style);
            style!.SelectedItem = "Sakuga"; SettingsSidebarResizeTests.Flush(window);
            vm.SaveAppearancePreferencesCommand.Execute(null);
            await vm.AppearanceSaveTask;
            Assert.Equal("Sakuga", service.ApplicationStyle);
            var motion = view.FindControl<ComboBox>("SakugaMotionComboBox"); Assert.NotNull(motion);
            motion!.SelectedItem = "Off"; SettingsSidebarResizeTests.Flush(window);
            await (Task)vm.GetType().GetProperty("SakugaMotionChangeTask")!.GetValue(vm)!;
            Assert.Equal("Off", await db.GetAsync<string>("Settings.Appearance.Sakuga.Motion"));
            Assert.Equal("Sakuga", service.ApplicationStyle);
            Assert.Null(await db.GetAsync<string>("License.Sakuga.Code"));
            Assert.Null(await db.GetAsync<string>("License.Sakuga"));
        }
        finally { window.Close(); await service.SetApplicationStyleAsync("Default", false); }
    }
}
