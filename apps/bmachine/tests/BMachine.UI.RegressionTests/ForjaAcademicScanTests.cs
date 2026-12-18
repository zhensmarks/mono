using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace BMachine.UI.RegressionTests;

public sealed class ForjaAcademicScanTests(ITestOutputHelper output)
{
    private static readonly string[] AcademicMonths = ["01 JULI 2026", "02 AGUSTUS 2026", "03 SEPTEMBER 2026", "04 OKTOBER 2026", "05 NOVEMBER 2026", "06 DESEMBER 2026", "07 JANUARI 2027", "08 FEBRUARI 2027", "09 MARET 2027", "10 APRIL 2027", "11 MEI 2027"];
    [Fact]
    public void AllElevenAcademicMonthsNestedMarketingAndNotePrecedence()
    {
        var root = Path.Combine(Environment.GetEnvironmentVariable("TMPDIR")!, "academic-" + Guid.NewGuid());
        try
        {
            foreach (var month in AcademicMonths)
            {
                var school = Path.Combine(root, month, "RUDI", "SD WISUDA", "DOC");
                Directory.CreateDirectory(school);
                File.WriteAllText(Path.Combine(Directory.GetParent(school)!.FullName, "NOTE.txt"), "Marketing: NUNUY\nWSD 3");
            }
            Directory.CreateDirectory(Path.Combine(root, "12 JUNI 2027"));
            Assert.Equal(AcademicMonths.Append("12 JUNI 2027"), ForjaRegulerCache.Fingerprints(root).Keys);
            var rows = ForjaRegulerInventory.Scan(root);
            Assert.Equal(11, rows.Count);
            Assert.Equal(AcademicMonths, rows.Select(r => r.Bulan));
            Assert.All(rows, r => { Assert.Equal("SD WISUDA", r.Sekolah); Assert.Equal("NUNUY", r.Marketing); Assert.Equal("WSD 3", r.NoteCodes); });
            var cache = new ForjaRegulerCache("wrong-root", [], [new("01 JULI 2026", "", "STALE", "STALE")]);
            Assert.DoesNotContain(cache.Refresh(root, ForjaRegulerCache.Fingerprints(root)), r => r.Sekolah == "STALE");
            Assert.Throws<DirectoryNotFoundException>(() => ForjaRegulerCache.Fingerprints(Path.Combine(root, "missing")));
        }
        finally { Directory.Delete(root, true); }
    }
    private sealed class Scanner : IForjaRegulerScanner
    {
        public int Calls;
        public bool Fail;
        public bool FailMetadata;
        public TaskCompletionSource<List<ForjaSchoolRow>>? Slow;
        public Task<Dictionary<string, long>> MonthsAsync(string root, CancellationToken token)
        { Calls++; if (FailMetadata) throw new IOException("metadata failure"); return Task.FromResult(AcademicMonths.ToDictionary(m => m, _ => 1L)); }
        public Task<List<ForjaSchoolRow>> ScanMonthAsync(string path, CancellationToken token)
        {
            Calls++;
            if (Fail) throw new IOException("fixture failure");
            if (Slow != null) return Slow.Task; // deliberately ignores cancellation to test version protection
            return Task.FromResult(new List<ForjaSchoolRow> { new(Path.GetFileName(path), "RUDI", Path.GetDirectoryName(path)!.EndsWith("new") ? "NEW SCHOOL" : "SD WISUDA", path) });
        }
    }
    [AvaloniaFact]
    public async Task MetadataAppearsBeforeSlowScanSearchDoesNotReadAndRootSwitchRejectsStaleResult()
    {
        var db = new FakeDatabase(); var scanner = new Scanner();
        var vm = new ForjaRegulerViewModel(db, scanner: scanner); await vm.InitializationTask;
        scanner.Slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var old = vm.ApplyRootAsync("old");
        for (int i = 0; i < 100 && vm.Months.Count != 12; i++) await Task.Delay(5);
        Assert.Equal(12, vm.Months.Count); Assert.True(vm.IsScanning); Assert.False(old.IsCompleted);
        int calls = scanner.Calls;
        vm.Query = "sd"; vm.Filter(); Assert.Equal(calls, scanner.Calls);
        var slow = scanner.Slow; scanner.Slow = null;
        Assert.True(await vm.ApplyRootAsync("new"));
        slow.SetResult([new("01 JULI 2026", "", "STALE", "old")]);
        await old;
        vm.Query = "school"; vm.Filter(); Assert.Equal(11, vm.Rows.Count); Assert.All(vm.Rows, r => Assert.Equal("NEW SCHOOL", r.Sekolah));
        scanner.Fail = true; await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(11, vm.Rows.Count); Assert.False(vm.IsScanning); Assert.Contains("fixture failure", vm.Notice);
        var cache = System.Text.Json.JsonSerializer.Deserialize<ForjaRegulerCache>((await db.GetAsync<string>("Batch.FolderReguler.Cache.CSharp"))!)!;
        Assert.All(cache.Months, m => Assert.Equal(0, m.Value));
        Assert.Equal(11, cache.Rows.Count);
    }
    [AvaloniaFact]
    public async Task CachedRowsRemainAvailableOnMetadataFailureAndUnchangedCacheAvoidsMonthScans()
    {
        var db = new FakeDatabase(); var scanner = new Scanner();
        await db.SetAsync("Batch.FolderReguler.Active", "cached");
        var cache = new ForjaRegulerCache("cached", AcademicMonths.ToDictionary(m => m, _ => 1L), [new("01 JULI 2026", "RUDI", "SD CACHE", "cached-school")]) { Version = 2 };
        await db.SetAsync("Batch.FolderReguler.Cache.CSharp", System.Text.Json.JsonSerializer.Serialize(cache));
        var vm = new ForjaRegulerViewModel(db, scanner: scanner); await vm.InitializationTask;
        Assert.Equal(1, scanner.Calls); Assert.Equal(12, vm.Months.Count);
        vm.Query = "cache"; vm.Filter(); Assert.Single(vm.Rows);
        scanner.FailMetadata = true;
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Single(vm.Rows); Assert.Equal(12, vm.Months.Count); Assert.False(vm.IsScanning);
        Assert.Contains("metadata failure", vm.Notice);
        Assert.Equal(1, System.Text.Json.JsonSerializer.Deserialize<ForjaRegulerCache>((await db.GetAsync<string>("Batch.FolderReguler.Cache.CSharp"))!)!.Rows.Count);
    }
    [Fact]
    public void LargeIndexBenchmarkHasNoStorageDependencyAndCapsBroadResults()
    {
        var rows = Enumerable.Range(0, 100000).Select(i => new ForjaSchoolRow(AcademicMonths[i % 11], "RUDI", $"SD SEKOLAH {i:D6}", "not-a-real-path", "WISUDA", "WSD 3")).ToArray();
        var build = Stopwatch.StartNew(); var index = new ForjaSchoolIndex(rows); build.Stop();
        Assert.Single(index.Search("099999")); Assert.Equal(200, index.Search("sd").Count);
        var samples = new List<double>();
        for (int i = 0; i < 1000; i++) { var sw = Stopwatch.StartNew(); var result = index.Search($"{i * 97:D6}"); sw.Stop(); Assert.Single(result); samples.Add(sw.Elapsed.TotalMilliseconds); }
        samples.Sort(); output.WriteLine($"rows=100000 build_ms={build.Elapsed.TotalMilliseconds:F3} queries=1000 median_ms={samples[500]:F4} p95_ms={samples[950]:F4} max_ms={samples[^1]:F4}");
    }
    [AvaloniaTheory]
    [InlineData(640, 480)] [InlineData(1200, 800)]
    public void FooterVisibleInitiallyNoSchoolAndControlsDoNotOverlap(int width, int height)
    {
        var view = new DashboardView(); var workspace = view.FindControl<Grid>("BatchWorkspace")!;
        // Measure actual BATCH subtree without unrelated navigation font/theme dependencies.
        ((Grid)workspace.Parent!).Children.Remove(workspace);
        workspace.IsVisible = true;
        var window = new Window { Width = width, Height = height, Content = workspace };
        try
        {
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var footer = view.FindControl<Border>("BatchFooter")!;
            var picker = view.FindControl<ComboBox>("BatchSchoolPicker")!;
            var scripts = view.FindControl<Grid>("BatchScriptRow")!;
            var school = view.FindControl<Grid>("BatchSchoolRow")!;
            var refresh = view.FindControl<Button>("BatchSchoolRefresh")!;
            var remove = view.FindControl<Button>("BatchSchoolRemove")!;
            Assert.True(footer.IsVisible); Assert.True(footer.Bounds.Height > 0);
            Assert.Empty(picker.Items); Assert.True(picker.Bounds.Width > 200);
            Assert.Same(scripts, school.Parent);
            Assert.True(scripts.RowDefinitions.Count <= 1);
            Assert.Equal(0, Grid.GetRow(school));
            Assert.Equal(1, Grid.GetColumn(school));
            var scriptScroll = view.FindControl<ScrollViewer>("BatchScriptsScroll")!;
            var scriptEdge = scriptScroll.TranslatePoint(new Avalonia.Point(scriptScroll.Bounds.Width, 0), scripts)!.Value;
            Assert.True(scriptEdge.X <= school.Bounds.Left);
            Assert.True(picker.Bounds.Right <= refresh.Bounds.Left); Assert.True(refresh.Bounds.Right <= remove.Bounds.Left);
            Assert.True(footer.Bounds.Bottom <= workspace.Bounds.Height + 1);
            Assert.Equal(new[] { new Avalonia.Controls.GridLength(1, GridUnitType.Star), new Avalonia.Controls.GridLength(1, GridUnitType.Star) }, view.FindControl<Grid>("BatchTrees")!.ColumnDefinitions.Select(c => c.Width));
        }
        finally { window.Close(); }
    }
}
