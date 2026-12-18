using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Avalonia.Media;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class SettingsRailPersistenceTests
{
    private static SettingsView Settings(SettingsViewModel vm)
    {
        var view = new SettingsView { DataContext = vm };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        return view;
    }
    private static SettingsViewModel Model(BMachine.SDK.IDatabase db)
    {
        var vm = new SettingsViewModel();
        typeof(SettingsViewModel).GetField("_database", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, db);
        return vm;
    }

    [AvaloniaFact]
    public async Task DragWidthSurvivesViewRecreationAndFreshViewModelWithoutProfileLeakage()
    {
        var db = new FakeDatabase();
        var vm = Model(db);
        var view = Settings(vm);
        var window = new Window { Width = 1200, Height = 760, Content = view };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            SettingsSidebarResizeTests.Drag(window, view.FindControl<Border>("SettingsSidebarDivider")!, -1000);
            await vm.SidebarWidthSaveTask;
            Assert.Equal("64", await db.GetAsync<string>(SettingsViewModel.SidebarWidthKey));
            var dashboard = new DashboardView();
            foreach (var text in dashboard.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
            window.Content = dashboard; // actual navigation away
            SettingsSidebarResizeTests.Flush(window);
            var reopened = Settings(vm);
            window.Content = reopened; SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(64, reopened.FindControl<Border>("Part_Sidebar")!.Bounds.Width);
            var fresh = Model(db); await fresh.LoadSidebarWidthAsync();
            var restarted = Settings(fresh);
            window.Content = restarted; SettingsSidebarResizeTests.Flush(window);
            Assert.Equal(64, restarted.FindControl<Border>("Part_Sidebar")!.Bounds.Width);
            var other = Model(new FakeDatabase()); await other.LoadSidebarWidthAsync();
            Assert.Equal(SettingsViewModel.DefaultSidebarWidth, other.SidebarWidth);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CompactGearSearchKeepFootprintsAndSearchExpandsWithoutClearingQuery()
    {
        var vm = new SettingsViewModel();
        var view = Settings(vm);
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Width = 1200, Height = 760, Content = view };
        try
        {
            window.Show(); SettingsSidebarResizeTests.Flush(window);
            var heading = view.FindControl<TextBlock>("SettingsSidebarHeading")!;
            var search = view.FindControl<Border>("SettingsSidebarSearch")!;
            var headingHeight = heading.Bounds.Height; var searchHeight = search.Bounds.Height;
            SettingsSidebarResizeTests.Drag(window, view.FindControl<Border>("SettingsSidebarDivider")!, -1000);
            Assert.Null(view.FindControl<Border>("SettingsWindowDragArea"));
            Assert.Single(view.FindControl<Grid>("Part_RootGrid")!.RowDefinitions);
            var divider = view.FindControl<Border>("SettingsSidebarDivider")!;
            Assert.Null(divider.Child); Assert.True(divider.IsHitTestVisible);
            Assert.Equal("SizeWestEast", divider.Cursor!.ToString());
            var compactProfile = view.FindControl<Control>("SettingsSidebarGear")!;
            Assert.True(compactProfile.IsEffectivelyVisible);
            Assert.Contains(compactProfile.GetVisualDescendants().OfType<Image>(), image => !image.IsVisible);
            var button = view.FindControl<Button>("SettingsSidebarSearchButton")!;
            Assert.True(button.IsEffectivelyVisible);
            Assert.Equal(headingHeight, heading.Bounds.Height); Assert.Equal(searchHeight, search.Bounds.Height);
            vm.SettingsSearchQuery = "general";
            SettingsSidebarResizeTests.Click(window, button);
            Assert.Equal("general", vm.SettingsSearchQuery);
            Assert.True(view.FindControl<TextBox>("SettingsSidebarSearchInput")!.IsFocused);
            Assert.False(button.IsVisible);
            Assert.Equal(SettingsViewModel.DefaultSidebarWidth, vm.SidebarWidth);
            Assert.Equal(headingHeight, heading.Bounds.Height); Assert.Equal(searchHeight, search.Bounds.Height);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task WidthRoundTripsThroughRealSqliteDatabaseAcrossRestart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bm-t66-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "settings.db");
            var first = Model(new BMachine.Core.Database.DatabaseService(path));
            first.SidebarWidth = 137; await first.SaveSidebarWidthAsync();
            var reopened = Model(new BMachine.Core.Database.DatabaseService(path));
            await reopened.LoadSidebarWidthAsync();
            Assert.Equal(137, reopened.SidebarWidth);
            await ((BMachine.SDK.IDatabase)typeof(SettingsViewModel).GetField("_database", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(reopened)!)
                .SetAsync(SettingsViewModel.SidebarWidthKey, "broken");
            var broken = Model(new BMachine.Core.Database.DatabaseService(path));
            await broken.LoadSidebarWidthAsync();
            Assert.Equal(SettingsViewModel.DefaultSidebarWidth, broken.SidebarWidth);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaTheory]
    [InlineData(null)] [InlineData("NaN")] [InlineData("Infinity")] [InlineData("garbage")]
    [InlineData("63")] [InlineData("421")]
    public async Task InvalidStoredWidthUsesDefault(string? value)
    {
        var db = new FakeDatabase();
        if (value != null) await db.SetAsync(SettingsViewModel.SidebarWidthKey, value);
        var vm = Model(db); await vm.LoadSidebarWidthAsync();
        Assert.Equal(SettingsViewModel.DefaultSidebarWidth, vm.SidebarWidth);
    }
}
