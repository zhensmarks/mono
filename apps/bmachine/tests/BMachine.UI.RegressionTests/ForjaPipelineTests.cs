using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class ForjaPipelineTests
{
    const string Root = @"\\delapanmataair\Editor 5\2. REGULER\#PROJECT SEKOLAH\2026-2027\";
    const string School = Root + @"06 DESEMBER 2026\BEKASI (HALED)\9_TKIT INSAN MULIA";
    sealed class WaitingScanner : IForjaRegulerScanner
    {
        public TaskCompletionSource<Dictionary<string,long>> Months = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<Dictionary<string,long>> MonthsAsync(string root, CancellationToken token) => Months.Task;
        public Task<List<ForjaSchoolRow>> ScanMonthAsync(string path, CancellationToken token) => Task.FromResult(new List<ForjaSchoolRow>());
    }
    [AvaloniaFact]
    public async Task LocalOutputShortcutUsesSchoolIdentityAndBindsLabelsWhileScanPending()
    {
        var db = new FakeDatabase();
        await db.SetAsync("Batch.FolderReguler.Active", Root);
        await db.SetAsync("Batch.FolderReguler.Cache.CSharp", System.Text.Json.JsonSerializer.Serialize(new ForjaRegulerCache(Root,
            new() { ["06 DESEMBER 2026"] = 0 }, [new("06 DESEMBER 2026", "BEKASI (HALED)", "INSAN LAIN", Root + @"06 DESEMBER 2026\BEKASI (HALED)\INSAN LAIN")]) { Version = 2 }));
        await db.SetAsync("Configs.Master.LocalOutput", @"E:\#GAWENA-SSD");
        var scanner = new WaitingScanner();
        var vm = new ForjaRegulerViewModel(db, scanner: scanner);
        for (int i=0; i<100 && !vm.IsScanning; i++) await Task.Delay(5);
        vm.WorkingSet.Add(new("", "", "9_TKIT INSAN MULIA", @"E:\#GAWENA-SSD\06 DESEMBER 2026\BEKASI (HALED)\9_TKIT INSAN MULIA"));
        vm.Query = "insan"; vm.Filter();
        var view = new ForjaRegulerView { DataContext = vm };
        var host = new Window { Width = 600, Height = 300, Content = view };
        try
        {
            host.Show(); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(x=>x.Text).ToArray();
            Assert.Contains("9_TKIT INSAN MULIA", texts);
            Assert.Contains(view.GetVisualDescendants().OfType<Border>(), row =>
                ToolTip.GetTip(row) is string tip && tip == "DESEMBER 2026 / BEKASI (HALED) / 9_TKIT INSAN MULIA");
            Assert.DoesNotContain("BEKASI (HALED)", texts);
            // Even after the scan clears the incomplete cached inventory, local output identity remains usable.
            scanner.Months.SetResult(new() { ["06 DESEMBER 2026"] = 1 });
            await vm.InitializationTask;
            vm.Filter(); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.Equal("DESEMBER 2026", Assert.Single(vm.Rows).BulanLabel);
            Assert.Equal("BEKASI (HALED)", Assert.Single(vm.Rows).MarketingLabel);
        }
        finally { host.Close(); }
    }
    [AvaloniaFact]
    public async Task WorkerFilterPublishesOnlyOnDispatcherAndDiscardsStaleQueuedRoot()
    {
        var vm = new ForjaRegulerViewModel(new FakeDatabase(), scanner: new WaitingScanner());
        await vm.InitializationTask;
        vm.WorkingSet.Add(new("", "", "insan", @"C:\outside\insan"));
        vm.Query="insan";
        bool offThread=false;
        vm.Rows.CollectionChanged += (_,_) => offThread |= !Dispatcher.UIThread.CheckAccess();
        var worker=Task.Run(vm.Filter);
        while (!worker.IsCompleted) Thread.Sleep(1);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(vm.Rows); Assert.False(offThread);
        var queued=Task.Run(vm.Filter);
        while (!queued.IsCompleted) Thread.Sleep(1);
        vm.Query="absent";
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(vm.Rows); Assert.False(offThread);
    }

    [Fact]
    public void OutputIdentityRequiresMatchingBoundaryAndMonthAndPreservesPilihan()
    {
        const string output = @"E:\#GAWENA-SSD";
        var mirrored = output + @"\06 DESEMBER 2026\BEKASI (HALED)\9_TKIT INSAN MULIA\PILIHAN";
        Assert.Equal(School + @"\PILIHAN", ForjaRegulerInventory.SourceIdentity(Root, output, mirrored));
        var sibling = mirrored.Replace("#GAWENA-SSD", "#GAWENA-SSD-OLD");
        Assert.Equal(sibling, ForjaRegulerInventory.SourceIdentity(Root, output, sibling));
        var unknown = output + @"\9_TKIT INSAN MULIA";
        Assert.Equal(unknown, ForjaRegulerInventory.SourceIdentity(Root, output, unknown));
        Assert.Equal(School, ForjaRegulerInventory.SourceIdentity(Root, output, School));
    }

    [AvaloniaFact]
    public async Task DiagnosticSnapshotProductionKeysAndRealOutputShortcutBindDuringAsyncScan()
    {
        var snapshot = Environment.GetEnvironmentVariable("FORJA_DIAGNOSTIC_DB");
        if (string.IsNullOrEmpty(snapshot)) return; // Explicit opt-in; regular CI never touches daily storage.
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = snapshot, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly }.ToString());
        connection.Open();
        var db = new FakeDatabase();
        foreach (var key in new[] { "Batch.FolderReguler.Active", "Batch.FolderReguler.Month", "Batch.FolderReguler.Cache.CSharp", "Configs.Master.LocalOutput" })
        {
            using var cmd = connection.CreateCommand(); cmd.CommandText = "SELECT Value FROM KeyValueStore WHERE Key=$key"; cmd.Parameters.AddWithValue("$key",key);
            if (cmd.ExecuteScalar() is string json) await db.SetAsync(key, System.Text.Json.JsonSerializer.Deserialize<string>(json)!);
        }
        var settings = new PathSettingsViewModel(db, null!);
        Assert.Equal(Root, settings.PathFolderReguler);
        var batch = new BatchViewModel(db, null, new FakePlatformService());
        var output = await db.GetAsync<string>("Configs.Master.LocalOutput");
        Assert.NotNull(output);
        var shortcuts = ForjaRegulerViewModel.ReadOutputShortcuts(output!, batch.ResolveForjaShortcut);
        var shortcut = Assert.Single(shortcuts, r => r.Sekolah == "9_TKIT INSAN MULIA");
        Assert.Equal(@"E:\#GAWENA-SSD\06 DESEMBER 2026\BEKASI (HALED)\9_TKIT INSAN MULIA", shortcut.Path);
        var source = ForjaRegulerInventory.ResolvePilihan(shortcut.Path, batch.ResolveForjaShortcut);
        Assert.Equal(School + @"\PILIHAN", source);
        var scanner = new WaitingScanner();
        var vm = new ForjaRegulerViewModel(db, scanner: scanner);
        for (int i=0;i<100 && !vm.IsScanning;i++) await Task.Delay(5);
        vm.WorkingSet.Add(shortcut);
        vm.Query="insan"; vm.Filter();
        var view = new ForjaRegulerView { DataContext=vm };
        var host = new Window { Width=600, Height=300, Content=view };
        try
        {
            host.Show(); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text).ToArray();
            Assert.Contains("DESEMBER 2026",texts); Assert.Contains("BEKASI (HALED)",texts);
            Assert.True(vm.IsScanning);
            scanner.Months.SetResult(new() { ["06 DESEMBER 2026"]=1 });
            await vm.InitializationTask;
            await batch.Regular.InitializationTask;
        }
        finally { host.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(180)] [InlineData(280)] [InlineData(600)]
    public void SearchMonthRefreshStayOneRow(double width)
    {
        var view = new ForjaRegulerView();
        var host = new Window { Width = width, Height = 200, Content = view };
        try
        {
            host.Show(); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var search = view.FindControl<TextBox>("SchoolSearch")!;
            var month = view.FindControl<ComboBox>("MonthFilter")!;
            var a = search.TranslatePoint(default, host)!.Value;
            var b = month.TranslatePoint(default, host)!.Value;
            Assert.Equal(a.Y,b.Y);
            Assert.True(a.X + search.Bounds.Width <= b.X);
            Assert.True(b.X + month.Bounds.Width <= width);
            Assert.True(search.Bounds.Width >= 40);
        }
        finally { host.Close(); }
    }
}
