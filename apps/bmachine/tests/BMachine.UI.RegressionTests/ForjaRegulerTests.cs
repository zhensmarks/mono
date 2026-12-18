using Avalonia.Headless.XUnit;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class ForjaRegulerTests
{
    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Environment.GetEnvironmentVariable("TMPDIR") ?? Path.GetTempPath(), "forja-fixture-" + Guid.NewGuid());
        public Fixture()
        {
            Directory.CreateDirectory(Path.Combine(Root, "02 AGUSTUS 2026", "RUDI", "10. SD WISUDA", "PILIHIN"));
            var a = Path.Combine(Root, "02 AGUSTUS 2026", "RUDI", "2. SD PAS FOTO");
            Directory.CreateDirectory(a);
            File.WriteAllText(Path.Combine(a, "NOTE.txt"), "MARKETING: NUNUY\nTIPE 012 WSD 3 BWL 8R 123");
            Directory.CreateDirectory(Path.Combine(Root, "10 DESEMBER 2026", "SD DOC", "DOC"));
            Directory.CreateDirectory(Path.Combine(Root, "not a month", "ignored"));
        }
        public void Dispose() => Directory.Delete(Root, true);
    }

    [Fact]
    public void InventoryUsesMonthMarketingSchoolAndNaturalOrder()
    {
        using var f = new Fixture();
        var rows = BMachine.UI.Services.ForjaRegulerInventory.Scan(f.Root);
        Assert.Equal(new[] { "2. SD PAS FOTO", "10. SD WISUDA", "SD DOC" }, rows.Select(r => r.Sekolah));
        Assert.Equal("NUNUY", rows[0].Marketing);
        Assert.Equal("RUDI", rows[1].Marketing);
        Assert.Equal("", rows[2].Marketing);
        Assert.Equal("TIPE 12, WSD 3, BWL 8R 123", rows[0].NoteCodes);
        Assert.Equal("PAS_FOTO", rows[0].Kind);
        Assert.Equal("WISUDA", rows[1].Kind);
        Assert.True(BMachine.UI.Services.ForjaRegulerInventory.IsRoot(f.Root));
        Assert.False(BMachine.UI.Services.ForjaRegulerInventory.IsRoot(Path.Combine(f.Root, "not a month")));
        Assert.True(BMachine.UI.Services.ForjaRegulerInventory.IsMonthFolder("99 Arbitrary 0000"));
        Assert.False(BMachine.UI.Services.ForjaRegulerInventory.IsMonthFolder("02 AGUS_TUS 2026"));
    }

    [AvaloniaFact]
    public async Task SearchFirstListMonthSelectionAndInvalidRootPreserveState()
    {
        using var f = new Fixture(); var db = new FakeDatabase();
        var vm = new BMachine.UI.ViewModels.ForjaRegulerViewModel(db);
        await vm.InitializationTask;
        Assert.True(await vm.ApplyRootAsync(f.Root));
        // master_creator: daftar penuh tampil sejak awal, bukan kosong menunggu query.
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("Total data: 3 folder sekolah", vm.Status);
        vm.Query = "sd"; vm.Filter(); Assert.Equal(3, vm.Rows.Count);
        vm.SelectedRow = vm.Rows[0]; vm.Query = "nunuy"; vm.Filter();
        Assert.Null(vm.SelectedRow); Assert.Single(vm.Rows);
        vm.Query = "tipe 12"; vm.Filter(); Assert.Single(vm.Rows);
        vm.Query = "pas_foto"; vm.Filter(); Assert.Single(vm.Rows);
        vm.SelectedMonth = "10 DESEMBER 2026"; vm.Filter(); Assert.Empty(vm.Rows);
        Assert.Equal("10 DESEMBER 2026", await db.GetAsync<string>("Batch.FolderReguler.Month"));
        vm.SelectedRow = new("", "", "old", "old");
        Assert.False(await vm.ApplyRootAsync(Path.Combine(f.Root, "missing")));
        Assert.Equal(f.Root, vm.RootPath); Assert.NotNull(vm.SelectedRow);
        Assert.False(await vm.ApplyRootAsync(""));
        Assert.Equal(f.Root, vm.RootDraft);
        Assert.Equal(f.Root, await db.GetAsync<string>("Batch.FolderReguler.Active"));
        Assert.True(await vm.ApplyRootAsync(f.Root));
        Assert.Null(vm.SelectedRow); Assert.Equal("Semua bulan", vm.SelectedMonth);
        vm.Query = "  "; vm.Filter(); Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("Total data: 3 folder sekolah", vm.Status);
    }

    [AvaloniaFact]
    public async Task FolderListShowsAllWithCountsAndFiltersAcrossMonthMarketingSchool()
    {
        using var f = new Fixture(); var vm = new BMachine.UI.ViewModels.ForjaRegulerViewModel(new FakeDatabase());
        await vm.InitializationTask; await vm.ApplyRootAsync(f.Root);
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("Total data: 3 folder sekolah", vm.Status);

        vm.Query = "agustus"; vm.Filter();          // cocok lewat nama bulan
        Assert.Equal(2, vm.Rows.Count);
        Assert.Equal("Tampil: 2 / 3 folder sekolah", vm.Status);

        vm.Query = "rudi"; vm.Filter();             // cocok lewat marketing
        Assert.Single(vm.Rows);

        vm.Query = "2026 rudi"; vm.Filter();        // frasa lintas kolom (bulan + marketing)
        Assert.Single(vm.Rows);

        vm.Query = ""; vm.SelectedMonth = "10 DESEMBER 2026"; vm.Filter();
        Assert.Single(vm.Rows); Assert.Equal("SD DOC", vm.Rows[0].Sekolah);
        Assert.Equal("Total data: 1 folder sekolah", vm.Status);
    }

    [AvaloniaFact]
    public async Task SharedBatchWorkspaceResolvesPilihanAndRemoveNeverDeletesFiles()
    {
        using var f = new Fixture(); var db = new FakeDatabase();
        var batch = new BMachine.UI.ViewModels.BatchViewModel(db, null, new FakePlatformService());
        var vm = batch.Regular; await vm.InitializationTask;
        batch.OutputBasePath = Path.Combine(f.Root, "output");
        Assert.True(await vm.ApplyRootAsync(f.Root));
        vm.ManageCommand.Execute(null); Assert.False(vm.IsManageVisible);
        vm.Query = "wisuda"; vm.Filter(); var row = Assert.Single(vm.Rows);
        vm.OpenSchoolCommand.Execute(row);
        Assert.True(vm.IsManageVisible);
        var root = Assert.Single(batch.SourceFolders);
        Assert.Equal(Path.Combine(row.Path, "PILIHIN"), root.SourcePath);
        Assert.Equal(row.Sekolah, root.DisplayName);
        Assert.Equal(Path.Combine(batch.OutputBasePath, "02 AGUSTUS 2026", "RUDI", row.Sekolah), root.OutputPath);
        Assert.Same(root, batch.SelectedBatchItem);
        Assert.False(db.Has("Batch.WorkingSet"));
        vm.BackToListCommand.Execute(null); Assert.Empty(batch.SourceFolders); Assert.True(vm.IsListVisible);
        vm.ManageCommand.Execute(null); Assert.True(vm.IsManageVisible);
        vm.RemoveWorkingSchoolCommand.Execute(null); Assert.Empty(vm.WorkingSet);
        Assert.True(Directory.Exists(row.Path));
        foreach (var r in batch.SourceFolders) r.Dispose();
    }

    [AvaloniaFact]
    public async Task RefreshUpdatesInventoryAndDropsStaleSelection()
    {
        using var f = new Fixture(); var vm = new BMachine.UI.ViewModels.ForjaRegulerViewModel(new FakeDatabase());
        await vm.InitializationTask; await vm.ApplyRootAsync(f.Root);
        vm.Query = "sd"; vm.Filter(); vm.SelectedRow = vm.Rows[0];
        Directory.CreateDirectory(Path.Combine(f.Root, "02 AGUSTUS 2026", "RUDI", "SD NEW", "DOC"));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Null(vm.SelectedRow); Assert.Equal(4, vm.Rows.Count);
        Directory.Delete(Path.Combine(f.Root, "10 DESEMBER 2026"), true);
        vm.SelectedMonth = "10 DESEMBER 2026";
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Semua bulan", vm.SelectedMonth); Assert.Equal(3, vm.Rows.Count);
    }

    [AvaloniaTheory]
    [InlineData(180)] [InlineData(280)] [InlineData(600)]
    public async Task PanelRendersListAndOriginalExplorerActionAtSidebarWidths(int width)
    {
        using var f = new Fixture(); var vm = new BMachine.UI.ViewModels.ForjaRegulerViewModel(new FakeDatabase());
        await vm.InitializationTask; await vm.ApplyRootAsync(f.Root); vm.Query = "sd"; vm.Filter();
        var view = new ForjaRegulerView { DataContext = vm };
        var win = new Window { Width = width, Height = 500, Content = view };
        try
        {
            win.Show(); win.UpdateLayout(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var list = view.FindControl<ListBox>("SchoolList")!;
            Assert.Same(vm.Rows, list.ItemsSource);
            Assert.True(list.Bounds.Height > 200);
            Assert.Null(view.FindControl<Button>("OriginalExplorerButton"));
            Assert.NotNull(view.GetLogicalDescendants().OfType<StackPanel>().First(x => x.ContextMenu != null).ContextMenu);
            Assert.NotNull(view.FindControl<TextBox>("SchoolSearch"));
        }
        finally { win.Close(); }
    }

    [AvaloniaFact]
    public async Task RowsAlternateBackgroundAndScanOnlyReadsRootNote()
    {
        using var f = new Fixture();
        // Catatan di subfolder dalam tidak boleh ikut dibaca: scan harus cukup cepat untuk SMB
        // (master_creator hanya membaca nama folder).
        var nested = Path.Combine(f.Root, "02 AGUSTUS 2026", "RUDI", "2. SD PAS FOTO", "SUB", "DALAM");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "NOTE.txt"), "TIPE 999\nWSD 9");

        var inventory = BMachine.UI.Services.ForjaRegulerInventory.Scan(f.Root);
        var pas = inventory.Single(r => r.Sekolah == "2. SD PAS FOTO");
        Assert.DoesNotContain("999", pas.NoteCodes);
        Assert.DoesNotContain("WSD 9", pas.NoteCodes);
        Assert.Contains("TIPE 12", pas.NoteCodes);

        var vm = new BMachine.UI.ViewModels.ForjaRegulerViewModel(new FakeDatabase());
        await vm.InitializationTask; await vm.ApplyRootAsync(f.Root);
        var view = new ForjaRegulerView { DataContext = vm };
        var win = new Window { Width = 320, Height = 500, Content = view };
        try
        {
            win.Show(); win.UpdateLayout(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var list = view.FindControl<ListBox>("SchoolList")!;
            var items = list.GetVisualDescendants().OfType<ListBoxItem>().ToArray();
            Assert.True(items.Length >= 2);
            win.UpdateLayout(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var even = items[0].Background;
            var odd = items[1].Background;
            Assert.NotSame(even, odd);
            Assert.NotNull(odd);
            var status = view.FindControl<TextBlock>("StatusCount")!;
            Assert.True(status.IsEffectivelyVisible);
            Assert.Equal("Total data: 3 folder sekolah", status.Text);
        }
        finally { win.Close(); }
    }

    [AvaloniaFact]
    public void OriginalExplorerStillCreatesIndependentFullWindow()
    {
        var explorer = new BMachine.UI.ViewModels.OutputExplorerViewModel(new FakeDatabase(), new FakeNotificationService(), new BMachine.UI.Services.FileOperationManager(), new FakePlatformService());
        var db = new FakeDatabase();
        var windowVm = new BMachine.UI.ViewModels.ExplorerWindowViewModel(db, new FakeNotificationService(), new BMachine.UI.Services.FileOperationManager(), new FakePlatformService(), explorer);
        var window = new ExplorerWindow { DataContext = windowVm };
        try
        {
            window.Init(db); window.Show(); window.UpdateLayout();
            Assert.Same(windowVm, window.DataContext);
            Assert.NotEmpty(windowVm.Tabs);
            Assert.Same(explorer, windowVm.Tabs[0].ExplorerViewModel);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void CacheRefreshDropsRemovedMonthsAndNaturallySortsChangedSchoolRows()
    {
        using var f = new Fixture();
        var old = BMachine.UI.Services.ForjaRegulerCache.Fingerprints(f.Root);
        var cache = new BMachine.UI.Services.ForjaRegulerCache(f.Root, old, BMachine.UI.Services.ForjaRegulerInventory.Scan(f.Root));
        Directory.Delete(Path.Combine(f.Root, "10 DESEMBER 2026"), true);
        var current = BMachine.UI.Services.ForjaRegulerCache.Fingerprints(f.Root);
        Assert.Equal(2, cache.Refresh(f.Root, current).Count);
        Directory.CreateDirectory(Path.Combine(f.Root, "02 AGUSTUS 2026", "RUDI", "3. SD", "DOC"));
        current["02 AGUSTUS 2026"]++;
        Assert.Equal(new[] { "2. SD PAS FOTO", "3. SD", "10. SD WISUDA" }, cache.Refresh(f.Root, current).Select(r => r.Sekolah));
    }

    [AvaloniaFact]
    public async Task SettingsRootUpdatesSharedBatchListAndRejectsInvalidDraft()
    {
        using var f = new Fixture(); var db = new FakeDatabase();
        var batch = new BMachine.UI.ViewModels.BatchViewModel(db, null, new FakePlatformService());
        await batch.Regular.InitializationTask;
        var settings = new BMachine.UI.ViewModels.PathSettingsViewModel(db, new FakeNotificationService());
        settings.PathFolderReguler = f.Root;
        await settings.SaveFolderRegulerCommand.ExecuteAsync(null);
        for (int i = 0; i < 100 && batch.Regular.RootPath != f.Root; i++) await Task.Delay(10);
        Assert.Equal(f.Root, batch.Regular.RootPath);
        settings.PathFolderReguler = Path.Combine(f.Root, "missing");
        await settings.SaveFolderRegulerCommand.ExecuteAsync(null);
        Assert.Equal(f.Root, settings.PathFolderReguler);
        Assert.Equal(f.Root, await db.GetAsync<string>("Batch.FolderReguler.Active"));
        batch.AddFolders([Path.Combine(f.Root, "10 DESEMBER 2026", "SD DOC")]);
        Assert.True(batch.Regular.IsManageVisible);
        Assert.Equal("SD DOC", batch.Regular.SelectedWorkingSchool!.Sekolah);
        Assert.Same(batch.SelectedBatchItem, batch.SourceFolders[0]);
        batch.ClearCommand.Execute(null);
        Assert.False(batch.Regular.IsManageVisible);
    }

    [AvaloniaFact]
    public void SidebarHostsRegularSchoolListInsteadOfFileExplorer()
    {
        var panel = new LogPanelSidebar();
        Assert.Contains(panel.GetLogicalDescendants(), x => x.GetType().Name == "ForjaRegulerView");
        Assert.DoesNotContain(panel.GetLogicalDescendants(), x => x is OutputExplorerView);
    }
}
