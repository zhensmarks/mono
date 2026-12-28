using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class ForjaRegulerLocalizationTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task AllMonthsSelectionAndStatusRefreshWithLanguageWithoutChangingFilterMeaning()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        LocalizationRuntime.SetCurrent(service);
        var vm = new ForjaRegulerViewModel(new FakeDatabase());
        await vm.InitializationTask;

        Assert.Equal("All months", vm.Months[0]);
        Assert.Equal("All months", vm.SelectedMonth);
        Assert.Equal("Choose a directory first", vm.Status);
        Assert.True(vm.IsAllMonthsSelection(vm.SelectedMonth));

        await service.SetLanguageAsync("id-ID");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.Equal("Semua bulan", vm.Months[0]);
        Assert.Equal("Semua bulan", vm.SelectedMonth);
        Assert.True(vm.IsAllMonthsSelection(vm.SelectedMonth));
    }
}
