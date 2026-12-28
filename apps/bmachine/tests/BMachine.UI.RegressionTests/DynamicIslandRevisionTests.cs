using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class DynamicIslandRevisionTests
{
    private static PropertyInfo RequireProperty(Type type, string name)
    {
        var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
        Assert.NotNull(property);
        return property!;
    }

    private static MethodInfo RequireMethod(Type type, string name, params Type[] parameters)
    {
        var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public, parameters);
        Assert.NotNull(method);
        return method!;
    }

    [Fact]
    public void HoverModeExpandsOnEnterWhileClickModeNeedsExplicitToggle()
    {
        var vm = new DynamicIslandViewModel();
        var type = vm.GetType();
        var mode = RequireProperty(type, "InteractionMode");
        var pointerEnter = RequireMethod(type, "PointerEntered", typeof(DateTime));
        var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);

        mode.SetValue(vm, "Hover");
        pointerEnter.Invoke(vm, new object[] { now });
        Assert.True(vm.IsExpanded);

        vm.Collapse();
        mode.SetValue(vm, "Click");
        pointerEnter.Invoke(vm, new object[] { now.AddSeconds(1) });
        Assert.False(vm.IsExpanded);
        vm.ToggleExpanded();
        Assert.True(vm.IsExpanded);
    }

    [Fact]
    public void AutoHideWaitsForConfiguredIdleDelayAndCanBeDisabled()
    {
        var vm = new DynamicIslandViewModel();
        var type = vm.GetType();
        RequireProperty(type, "InteractionMode").SetValue(vm, "Click");
        RequireProperty(type, "AutoHide").SetValue(vm, true);
        RequireProperty(type, "AutoHideDelaySeconds").SetValue(vm, 3);
        var enter = RequireMethod(type, "PointerEntered", typeof(DateTime));
        var leave = RequireMethod(type, "PointerExited", typeof(DateTime));
        var tick = RequireMethod(type, "CheckAutoHide", typeof(DateTime));
        var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);

        enter.Invoke(vm, new object[] { now });
        vm.ToggleExpanded();
        leave.Invoke(vm, new object[] { now });
        tick.Invoke(vm, new object[] { now.AddSeconds(2) });
        Assert.True(vm.IsExpanded);
        tick.Invoke(vm, new object[] { now.AddSeconds(3) });
        Assert.False(vm.IsExpanded);

        RequireProperty(type, "AutoHide").SetValue(vm, false);
        enter.Invoke(vm, new object[] { now.AddSeconds(4) });
        vm.ToggleExpanded();
        leave.Invoke(vm, new object[] { now.AddSeconds(4) });
        tick.Invoke(vm, new object[] { now.AddMinutes(1) });
        Assert.True(vm.IsExpanded);
    }

    [Fact]
    public void ExpandedPanelHasMultipleNavigableSlidesWithWraparound()
    {
        var vm = new DynamicIslandViewModel { Content = DynamicIslandAppearance.ContentFull };
        var type = vm.GetType();
        var count = RequireProperty(type, "SlideCount");
        var index = RequireProperty(type, "SlideIndex");
        var next = RequireMethod(type, "NextSlide");
        var previous = RequireMethod(type, "PreviousSlide");

        Assert.Equal(3, (int)count.GetValue(vm)!);
        Assert.Equal(276, DynamicIslandAppearance.Metrics(DynamicIslandAppearance.SizeNormal).ExpandedHeight);
        vm.Content = DynamicIslandAppearance.ContentStats;
        Assert.Equal(2, (int)count.GetValue(vm)!);
        vm.Content = DynamicIslandAppearance.ContentMinimal;
        Assert.Equal(1, (int)count.GetValue(vm)!);
        vm.Content = DynamicIslandAppearance.ContentFull;
        Assert.Equal(0, (int)index.GetValue(vm)!);
        previous.Invoke(vm, null);
        Assert.Equal((int)count.GetValue(vm)! - 1, (int)index.GetValue(vm)!);
        next.Invoke(vm, null);
        Assert.Equal(0, (int)index.GetValue(vm)!);
        next.Invoke(vm, null);
        Assert.Equal(1, (int)index.GetValue(vm)!);
    }

    [AvaloniaFact]
    public async Task SettingsExposeAndPersistHoverAndAutoHideDelayControls()
    {
        var db = new FakeDatabase();
        var vm = new SettingsViewModel(db, () => { }, allowExternalIntegrations: false);
        await vm.InitializationTask;
        vm.SelectedMenuIndex = 8;

        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view, Width = 1100, Height = 700 };
        try
        {
            window.Show();
            window.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var activation = view.FindControl<ComboBox>("DynamicIslandActivationCombo");
            Assert.NotNull(activation);
            var delay = view.FindControl<Slider>("DynamicIslandAutoHideDelaySlider");
            Assert.NotNull(delay);

            RequireProperty(vm.GetType(), "DynamicIslandActivationMode").SetValue(vm, "Click");
            RequireProperty(vm.GetType(), "DynamicIslandAutoHideDelaySeconds").SetValue(vm, 9);
            var changes = vm.GetType().GetProperty("DynamicIslandSettingsChangeTask")?.GetValue(vm) as Task;
            if (changes is not null) await changes;

            Assert.Equal("Click", await db.GetAsync<string>(DynamicIslandAppearance.InteractionModeKey));
            Assert.Equal("9", await db.GetAsync<string>(DynamicIslandAppearance.AutoHideDelayKey));

            var reopened = new SettingsViewModel(db, () => { }, allowExternalIntegrations: false);
            await reopened.InitializationTask;
            Assert.Equal("Click", RequireProperty(reopened.GetType(), "DynamicIslandActivationMode").GetValue(reopened));
            Assert.Equal(9, RequireProperty(reopened.GetType(), "DynamicIslandAutoHideDelaySeconds").GetValue(reopened));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SakugaKeepsOriginalVioletPaletteAndManualAccentOverridesStayEditable()
    {
        Assert.Contains("Violet · Original Sakuga", ApplicationAppearance.SakugaPalettes);
        Assert.Equal("Violet · Original Sakuga", ApplicationAppearance.NormalizePalette("Violet"));
        var legacy = ApplicationAppearance.SakugaTokens(false, "Violet · Original Sakuga");
        Assert.Equal(Color.Parse("#0E0E13"), ((ISolidColorBrush)legacy["AppBackgroundBrush"]).Color);
        Assert.Equal(Color.Parse("#7C3AED"), ((ISolidColorBrush)legacy["AccentColorBrush"]).Color);
        var legacyLight = ApplicationAppearance.SakugaTokens(true, "Violet · Original Sakuga");
        Assert.Equal(Color.Parse("#FDFDFB"), ((ISolidColorBrush)legacyLight["SakugaPaletteHighlightBrush"]).Color);

        var db = new FakeDatabase();
        var theme = await TestLicensedSakuga.CreateThemeAsync(db);
        try
        {
            await theme.SetApplicationStyleAsync("Sakuga");
            var sakugaAccent = ((ISolidColorBrush)Application.Current!.Resources["AccentColorBrush"]!).Color;
            theme.SetWidgetColor("Accent", "#123456");
            Assert.Equal(sakugaAccent, ((ISolidColorBrush)Application.Current.Resources["AccentColorBrush"]!).Color);

            await theme.SetApplicationStyleAsync("Default", persist: false);
            Assert.Equal(Color.Parse("#123456"), ((ISolidColorBrush)Application.Current.Resources["AccentColorBrush"]!).Color);
        }
        finally
        {
            await theme.SetApplicationStyleAsync("Default", persist: false);
            AppearancePaletteService.ClearManual();
            AppearancePaletteService.Select("classic");
        }
    }
}
