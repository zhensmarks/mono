using System.Reflection;
using System.Runtime.CompilerServices;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class LogPanelPersistenceTests
{
    private static async Task<DashboardViewModel> Restore(FakeDatabase db, bool open)
    {
        var vm = (DashboardViewModel)RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(DashboardViewModel).GetField("_database", flags)!.SetValue(vm, db);
        typeof(DashboardViewModel).GetField("_isInitialLogPanelLoad", flags)!.SetValue(vm, true);
        var stored = await db.GetAsync<string>(LogPanelPreference.Key);
        // Restore assignment must not overwrite stored preference before MarkInitialLoadComplete.
        vm.IsLogPanelOpen = !open;
        Assert.Equal(stored, await db.GetAsync<string>(LogPanelPreference.Key));
        vm.IsLogPanelOpen = open;
        vm.MarkInitialLoadComplete();
        Assert.Equal(stored, await db.GetAsync<string>(LogPanelPreference.Key));
        return vm;
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    public async Task IntentionalToggleSurvivesRestartInBothDirections(bool initial, bool intentional, bool expected)
    {
        var db = new FakeDatabase();
        await LogPanelPreference.SaveAsync(db, initial);
        var first = await Restore(db, await LogPanelPreference.LoadAsync(db));
        Assert.Equal(initial, first.IsLogPanelOpen);
        first.IsLogPanelOpen = intentional; // same path as terminal toggle from Settings/opened dashboard
        await Task.Yield();
        Assert.Equal(expected, await LogPanelPreference.LoadAsync(db));
        var reopened = await Restore(db, await LogPanelPreference.LoadAsync(db));
        Assert.Equal(expected, reopened.IsLogPanelOpen);
    }

    [Fact]
    public async Task LegacyWindowKeyIsFallbackOnlyWhenCanonicalMissing()
    {
        var db = new FakeDatabase();
        await db.SetAsync("Configs.Window.LogPanel", "True");
        Assert.True(await LogPanelPreference.LoadAsync(db));
        await LogPanelPreference.SaveAsync(db, false);
        Assert.False(await LogPanelPreference.LoadAsync(db));
    }

    [Fact]
    public void ShutdownFromSettingsUsesCachedDashboardLastStateIndependentOfWindowState()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "WORKSPACES.md"))) root = root.Parent;
        Assert.NotNull(root);
        var mainVm = File.ReadAllText(Path.Combine(root!.FullName, "apps/bmachine/src/BMachine.App/ViewModels/MainWindowViewModel.cs"));
        var main = File.ReadAllText(Path.Combine(root.FullName, "apps/bmachine/src/BMachine.App/Views/MainWindow.axaml.cs"));
        var app = File.ReadAllText(Path.Combine(root.FullName, "apps/bmachine/src/BMachine.App/App.axaml.cs"));
        Assert.Contains("public bool CurrentLogPanelOpen => _cachedDashboardVM?.IsLogPanelOpen ?? InitialLogPanelOpen", mainVm);
        Assert.Contains("vm.SaveLogPanelStateAsync(isLogPanelOpen).GetAwaiter().GetResult();", main);
        Assert.True(main.IndexOf("SaveLogPanelStateAsync", StringComparison.Ordinal) < main.IndexOf("if (WindowState == WindowState.Normal)", StringComparison.Ordinal));
        Assert.Contains("var isLogPanelOpen = vm.CurrentLogPanelOpen;", main);
        Assert.Contains("SaveLogPanelStateAsync(CurrentLogPanelOpen).GetAwaiter().GetResult();", mainVm);
        Assert.Contains("mainVm.InitialLogPanelOpen = await BMachine.UI.Services.LogPanelPreference.LoadAsync(_db);", app);
        Assert.DoesNotContain("InitialLogPanelOpen = saved.Value.LogPanel", app);
        // Initial restore finishes before the dashboard becomes cache-reachable.
        var init = mainVm.IndexOf("public async Task InitializeDashboardAsync()", StringComparison.Ordinal);
        var apply = mainVm.IndexOf("_cachedDashboardVM.IsLogPanelOpen = InitialLogPanelOpen;", init, StringComparison.Ordinal);
        var mark = mainVm.IndexOf("_cachedDashboardVM.MarkInitialLoadComplete();", apply, StringComparison.Ordinal);
        Assert.True(init >= 0 && apply > init && mark > apply);
    }
}
