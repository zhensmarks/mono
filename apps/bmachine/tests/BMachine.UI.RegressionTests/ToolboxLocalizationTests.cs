using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class ToolboxLocalizationTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task ModuleCopyRefreshesOnLocaleChangeAndKeepsBrandNameSeparate()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        LocalizationRuntime.SetCurrent(service);
        var module = new ToolboxModule { Name = "MANTRA BUCIN", TargetTab = ToolboxTab.PsdBucin };
        var notifications = new List<string?>();
        module.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);

        Assert.Equal("PSD Master", module.LauncherCategory);
        Assert.Equal("Photo folder → PSD", module.LauncherCaption);
        Assert.Equal("Automatically generate master PSDs from a photo folder.", module.Description);
        Assert.Equal("MANTRA BUCIN", module.Name);

        await service.SetLanguageAsync("id-ID");
        module.RefreshLocalization();

        Assert.Equal("Master PSD", module.LauncherCategory);
        Assert.Equal("Folder foto → PSD", module.LauncherCaption);
        Assert.Equal("Buat master PSD otomatis dari folder foto.", module.Description);
        Assert.Equal("MANTRA BUCIN", module.Name);
        Assert.Contains(nameof(ToolboxModule.Description), notifications);
    }

    [AvaloniaFact]
    public async Task NewDocumentTabsUseActiveLocaleAndSavedTitlesStayAsUserData()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        LocalizationRuntime.SetCurrent(service);
        var englishBatch = new BatchViewModel(new FakeDatabase(), null, new FakePlatformService());
        Assert.Equal("Editorial", englishBatch.DocTabs[0].Title);
        englishBatch.AddDocTabCommand.Execute(null);
        Assert.Equal("Editorial 2", englishBatch.DocTabs[1].Title);
        englishBatch.DocTabs[0].Title = "My custom title";

        await service.SetLanguageAsync("id-ID");
        var indonesianBatch = new BatchViewModel(new FakeDatabase(), null, new FakePlatformService());
        Assert.Equal("Redaksi", indonesianBatch.DocTabs[0].Title);
        indonesianBatch.AddDocTabCommand.Execute(null);
        Assert.Equal("Redaksi 2", indonesianBatch.DocTabs[1].Title);
        Assert.Equal("My custom title", englishBatch.DocTabs[0].Title);
    }

    [AvaloniaFact]
    public async Task ToneTooltipFormatsCountsAndRefreshesWithLocale()
    {
        var service = new LanguageService(new FakeDatabase());
        await service.SetLanguageAsync("en-US");
        LocalizationRuntime.SetCurrent(service);
        var tone = new BatchViewModel.ToneTabItem { Title = "Retouch", Number = 2 };
        var tooltipNotified = false;
        tone.PropertyChanged += (_, e) => tooltipNotified |= e.PropertyName == nameof(BatchViewModel.ToneTabItem.TabTooltip);
        tone.Layers.Add(new BatchViewModel.ToneLayerItem { Name = "Curves" });

        Assert.Equal("Tone 2: Retouch\n1 adjustment layer\nCurves", tone.TabTooltip);

        await service.SetLanguageAsync("id-ID");
        Assert.Equal("Tone 2: Retouch\n1 layer penyesuaian\nCurves", tone.TabTooltip);
        Assert.True(tooltipNotified);
    }
}
