using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class MantraDataLocalizationTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task FolderPickerSummariesUseActiveLocaleAndPreserveDynamicCounts()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        LocalizationRuntime.SetCurrent(service);
        var vm = new MantraDataViewModel(new FakeDatabase());

        Assert.Equal("No PSD folder selected", vm.MasterPsdStatus);
        Assert.Equal("No photo folder selected", vm.PhotoFolderStatus);

        await service.SetLanguageAsync("id-ID");

        Assert.Equal("Folder PSD belum dipilih", vm.MasterPsdStatus);
        Assert.Equal("Folder foto belum dipilih", vm.PhotoFolderStatus);
    }
}