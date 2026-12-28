using Avalonia.Headless.XUnit;
using BMachine.UI.ViewModels;
using Xunit;
namespace BMachine.UI.RegressionTests;
public class SakugaActivationUiTests
{
    [AvaloniaFact]
    public async Task LockedSettingsDoNotOfferSakugaOrEmptyActivation()
    {
        var vm=new SettingsViewModel(new FakeDatabase(), () => { }, allowExternalIntegrations:false);
        await vm.InitializationTask;
        Assert.DoesNotContain("Sakuga",vm.ApplicationStyles);
        Assert.False(vm.IsSakugaLicensed);
        Assert.False(vm.ActivateSakugaCommand.CanExecute(null));
        vm.SakugaActivationCode="bad-code";
        Assert.True(vm.ActivateSakugaCommand.CanExecute(null));
        await vm.ActivateSakugaCommand.ExecuteAsync(null);
        Assert.False(vm.IsSakugaLicensed);
        Assert.DoesNotContain("Sakuga",vm.ApplicationStyles);
        vm.ApplicationStyle="Sakuga";
        await vm.ApplicationStyleChangeTask;
        Assert.Equal("Default",vm.ApplicationStyle);
    }
    [AvaloniaFact]
    public async Task LicensedSettingsOfferSakugaAndShowActualStyle()
    {
        var db=new FakeDatabase();
        var service=await TestLicensedSakuga.CreateThemeAsync(db);
        var vm=new SettingsViewModel(db, () => { }, themeService:service,allowExternalIntegrations:false);
        await vm.InitializationTask;
        Assert.Contains("Sakuga",vm.ApplicationStyles);
        Assert.True(vm.IsSakugaLicensed);
    }
}
