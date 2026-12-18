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
        var entitlement = new SakugaEntitlementService(db, () => "AAAAAAAA-1111-2222-3333-444444444444", "test-secret-jangan-dipakai-rilis");
        var service = new ThemeService(db, entitlement);
        var vm = new SettingsViewModel(db, () => {}, themeService: service); await vm.InitializationTask;
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Width = width, Height = 800, Content = view }; window.Show();
        try
        {
            vm.SelectedMenuIndex = 1; SettingsSidebarResizeTests.Flush(window);
            var input = view.FindControl<TextBox>("SakugaActivationInput"); Assert.NotNull(input);
            input!.Text = "SAKUGA-9QPJ-ZZTG-Z9EG"; SettingsSidebarResizeTests.Flush(window);
            var submit = view.FindControl<Button>("SakugaActivateButton"); Assert.NotNull(submit);
            var command = Assert.IsAssignableFrom<CommunityToolkit.Mvvm.Input.IAsyncRelayCommand>(submit!.Command);
            await command.ExecuteAsync(null); Assert.True(entitlement.IsLicensed); Assert.Equal("Sakuga", service.ApplicationStyle);
            var motion = view.FindControl<ComboBox>("SakugaMotionComboBox"); Assert.NotNull(motion);
            motion!.SelectedItem = "Off"; SettingsSidebarResizeTests.Flush(window);
            await (Task)vm.GetType().GetProperty("SakugaMotionChangeTask")!.GetValue(vm)!;
            Assert.Equal("Off", await db.GetAsync<string>("Settings.Appearance.Sakuga.Motion"));
            Assert.Equal("Sakuga", service.ApplicationStyle);
            Assert.Equal("", input.Text);
        }
        finally { window.Close(); await service.SetApplicationStyleAsync("Default", false); }
    }
}
