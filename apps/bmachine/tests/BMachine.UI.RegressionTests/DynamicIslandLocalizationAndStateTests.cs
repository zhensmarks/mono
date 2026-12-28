using System;
using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection("Localization runtime")]
public sealed class DynamicIslandLocalizationAndStateTests : LocalizationRuntimeTestBase
{
    [AvaloniaFact]
    public async Task LanguageSwitchRefreshesRuntimeIslandLabels()
    {
        var language = new LanguageService(new FakeDatabase());
        await language.SetLanguageAsync("id-ID");
        var vm = new DynamicIslandViewModel();
        Assert.Equal("Matikan", vm.AutoHideActionLabel);
        Assert.Equal("SIAP", vm.StatusBadge);
        Assert.StartsWith("Fokus", vm.Tools.FocusPhase);

        await language.SetLanguageAsync("en-US");
        Assert.Equal("Turn off", vm.AutoHideActionLabel);
        Assert.Equal("READY", vm.StatusBadge);
        Assert.StartsWith("Focus", vm.Tools.FocusPhase);
    }

    [Fact]
    public void CustomFocusIntervalSurvivesBreakCycle()
    {
        var now = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
        var tools = new DynamicIslandTools();
        tools.SetFocusMinutes(50);
        tools.ToggleFocus(now);
        tools.Refresh(now.AddMinutes(51));
        Assert.False(tools.FocusRunning);
        Assert.Equal("05:00", tools.FocusTime);

        tools.ToggleFocus(now.AddMinutes(51));
        tools.Refresh(now.AddMinutes(58));
        Assert.False(tools.FocusRunning);
        Assert.Equal("50:00", tools.FocusTime);
    }

    [Fact]
    public void ClickModeHoverDoesNotWidenPill()
    {
        var vm = new DynamicIslandViewModel { InteractionMode = DynamicIslandAppearance.InteractionClick };
        var collapsed = vm.SurfaceWidth;
        vm.PointerEntered(DateTime.Now);
        Assert.False(vm.IsPointerInside);
        Assert.Equal(collapsed, vm.SurfaceWidth);
        Assert.False(vm.IsExpanded);
    }
}
