using System.Diagnostics;
using Avalonia.Headless.XUnit;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Membuka Settings tidak boleh langsung memindai folder Scripts atau memanggil jaringan Trello.
/// Data Script Manager dan Trello baru dimuat saat tab masing-masing dibuka.
/// </summary>
public class SettingsLazyLoadTests
{
    [AvaloniaFact]
    public async Task ScriptsAreLoadedOnlyWhenScriptManagerTabOpens()
    {
        var vm = new SettingsViewModel(new FakeDatabase(), () => { }, allowExternalIntegrations: true);
        await vm.InitializationTask;

        Assert.False(vm.IsScriptsDataLoaded);
        Assert.Empty(vm.MasterScripts);
        Assert.Empty(vm.ActionScripts);

        vm.SelectedMenuIndex = 4;
        var sw = Stopwatch.StartNew();
        while (!vm.IsScriptsDataLoaded && sw.ElapsedMilliseconds < 5000) await Task.Delay(25);

        Assert.True(vm.IsScriptsDataLoaded, "Tab Script Manager harus mulai memuat data script.");
    }

    [AvaloniaFact]
    public async Task StartupPreheatsSettingsViewModelAndViewSoFirstOpenIsInstant()
    {
        var vm = new BMachine.App.ViewModels.MainWindowViewModel(BMachine.Core.Database.DatabaseService.Shared);
        var settingsVm = vm.EnsureSettingsViewModel();
        await settingsVm.InitializationTask;
        vm.CurrentView = settingsVm;

        var window = new BMachine.App.Views.MainWindow { DataContext = vm, Width = 1100, Height = 800 };
        window.Show();
        window.PreheatSettingsView();
        try
        {
            var field = typeof(BMachine.App.Views.MainWindow).GetField("_viewCache", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var cache = (System.Collections.IDictionary)field.GetValue(window)!;
            Assert.True(cache.Contains(settingsVm), "SettingsView harus sudah dibuat di cache sebelum user mengklik Settings.");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task TrelloDataIsNotLoadedUntilAccountTabOpens()
    {
        var vm = new SettingsViewModel(new FakeDatabase(), () => { }, allowExternalIntegrations: true);
        await vm.InitializationTask;
        Assert.False(vm.IsTrelloDataLoaded);
        Assert.Empty(vm.MockBoards);

        // Not connected: tab Account tidak boleh memicu request Trello.
        vm.SelectedMenuIndex = 2;
        await Task.Delay(100);
        Assert.False(vm.IsTrelloDataLoaded);
    }
}
