using Avalonia.Headless.XUnit;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>Regression for the blank BULAN/MARKETING cells: the month and marketing of a school
/// come from its root-relative path, inventory beats session rows, and no query touches storage.</summary>
public sealed class ForjaMonthAncestryTests
{
    // Exact literal path from the report — never created on disk, so every assertion below also
    // proves the extraction is pure string work (no filesystem/NAS access).
    private const string UncRoot = @"\\delapanmataair\Editor 5\2. REGULER\#PROJECT SEKOLAH\2026-2027";
    private const string UncSchool = @"\\delapanmataair\Editor 5\2. REGULER\#PROJECT SEKOLAH\2026-2027\06 DESEMBER 2026\BEKASI (HALED)\9_TKIT INSAN MULIA";
    private static readonly string[] Monitors = ["01 JULI 2026", "06 DESEMBER 2026", "07 JANUARI 2027"];

    [Fact]
    public void ExactUncPathYieldsMonthMarketingSchoolWithoutTouchingStorage()
    {
        var ancestry = ForjaRegulerInventory.Ancestry(UncRoot, UncSchool);
        Assert.NotNull(ancestry);
        Assert.Equal("06 DESEMBER 2026", ancestry!.Value.Bulan);
        Assert.Equal("BEKASI (HALED)", ancestry.Value.Marketing);
        Assert.Equal("9_TKIT INSAN MULIA", ancestry.Value.Sekolah);

        var row = new ForjaSchoolRow(ancestry.Value.Bulan, ancestry.Value.Marketing, ancestry.Value.Sekolah, UncSchool);
        Assert.Equal("DESEMBER 2026", row.BulanLabel);      // display drops the academic ordinal only
        Assert.Equal("06 DESEMBER 2026", row.Bulan);        // identity keeps the full folder name
        Assert.Equal("BEKASI (HALED)", row.MarketingLabel);

        // Windows/UNC case handling, forward slashes, trailing separator, mixed separators.
        var slashed = UncRoot.Replace(@"\", "/").ToUpperInvariant() + "/06 desember 2026/Bekasi (Haled)/9_tkit insan mulia/";
        var same = ForjaRegulerInventory.Ancestry(UncRoot.ToLowerInvariant(), slashed);
        Assert.Equal(new ForjaAncestry("06 desember 2026", "Bekasi (Haled)", "9_tkit insan mulia"), same);
        Assert.Equal(ancestry, ForjaRegulerInventory.Ancestry(UncRoot + @"\", UncSchool + @"\"));

        // Month label rules: only a two-digit ordinal separator is stripped.
        Assert.Equal("DESEMBER 2026", ForjaSchoolRow.MonthLabel("06 DESEMBER 2026"));
        Assert.Equal("6 DESEMBER 2026", ForjaSchoolRow.MonthLabel("6 DESEMBER 2026"));
        Assert.Equal("DESEMBER 2026", ForjaSchoolRow.MonthLabel("09 DESEMBER 2026"));
        var plain = new ForjaSchoolRow("Semua bulan", "", "", "");
        Assert.Equal("Semua bulan", plain.BulanLabel);
        Assert.Equal("", new ForjaSchoolRow("", "", "", "").BulanLabel);
    }

    [Fact]
    public void ChosenPilihanOrSchoolInternalChildNormalizesToItsSchoolAndOutsideRootNeverFabricates()
    {
        // School internals: DOC / MENTAHAN / PILIHAN and the PILIHIN typo all map to the school.
        foreach (var child in new[] { "DOC", "MENTAHAN", "PILIHAN", "PILIHIN", "PLIHIN" })
            Assert.Equal(new ForjaAncestry("06 DESEMBER 2026", "BEKASI (HALED)", "9_TKIT INSAN MULIA"),
                ForjaRegulerInventory.Ancestry(UncRoot, UncSchool + @"\" + child));
        // Two-level layout (month → school) has no marketing folder.
        Assert.Equal(new ForjaAncestry("06 DESEMBER 2026", "", "9_TKIT INSAN MULIA"),
            ForjaRegulerInventory.Ancestry(UncRoot, UncRoot + @"\06 DESEMBER 2026\9_TKIT INSAN MULIA"));

        // Outside the root, at the root itself, or a sibling whose name merely shares the prefix.
        Assert.Null(ForjaRegulerInventory.Ancestry(UncRoot, UncRoot));
        Assert.Null(ForjaRegulerInventory.Ancestry(UncRoot, UncRoot + @"\06 DESEMBER 2026"));
        Assert.Null(ForjaRegulerInventory.Ancestry(UncRoot + "-LAMA", UncSchool));
        Assert.Null(ForjaRegulerInventory.Ancestry(UncRoot, @"\\server2\Editor 5\06 DESEMBER 2026\X\Y"));
        Assert.Null(ForjaRegulerInventory.Ancestry("", UncSchool));
        Assert.Null(ForjaRegulerInventory.Ancestry(UncRoot, UncRoot + @"\bukan bulan\BEKASI\9_TKIT INSAN MULIA"));
        // A trailing DOC under an unknown root is still not a school.
        Assert.Null(ForjaRegulerInventory.Ancestry(UncRoot, UncRoot + @"\06 DESEMBER 2026\DOC"));
    }

    [Fact]
    public void MergePrefersInventoryMetadataAndOnlyFillsMissingFieldsFromPath()
    {
        var inventory = new ForjaSchoolRow("06 DESEMBER 2026", "BEKASI (HALED)", "9_TKIT INSAN MULIA", UncSchool, "WISUDA", "WSD 3");
        var session = new ForjaSchoolRow("", "", "9_TKIT INSAN MULIA", UncSchool);
        Assert.Same(inventory, ForjaRegulerInventory.MergeSession(session, inventory, UncRoot));

        var derived = ForjaRegulerInventory.MergeSession(session, null, UncRoot);
        Assert.Equal("06 DESEMBER 2026", derived.Bulan);
        Assert.Equal("BEKASI (HALED)", derived.Marketing);

        // NOTE-derived marketing (non-empty authoritative) survives; an empty one is filled from the path.
        Assert.Equal("NUNUY", ForjaRegulerInventory.MergeSession(session with { Marketing = "NUNUY" }, null, UncRoot).Marketing);
        // Outside the root nothing is invented.
        var outside = ForjaRegulerInventory.MergeSession(new ForjaSchoolRow("", "", "X", @"C:\lain\X"), null, UncRoot);
        Assert.Equal("", outside.Bulan);
        Assert.Equal("", outside.Marketing);
    }

    [Fact]
    public void LocalFixtureScanFillsMarketingFromParentFolderWithNonEmptyNoteOverrideOnly()
    {
        var root = Path.Combine(Environment.GetEnvironmentVariable("TMPDIR") ?? Path.GetTempPath(), "forja-ancestry-" + Guid.NewGuid());
        var school = Path.Combine(root, "06 DESEMBER 2026", "BEKASI (HALED)", "9_TKIT INSAN MULIA");
        try
        {
            Directory.CreateDirectory(Path.Combine(school, "DOC"));
            var rows = ForjaRegulerInventory.Scan(root);
            var row = Assert.Single(rows);
            Assert.Equal("06 DESEMBER 2026", row.Bulan);
            Assert.Equal("BEKASI (HALED)", row.Marketing);
            Assert.Equal("9_TKIT INSAN MULIA", row.Sekolah);
            Assert.Equal("DESEMBER 2026", row.BulanLabel);
            Assert.Equal(new ForjaAncestry(row.Bulan, row.Marketing, row.Sekolah), ForjaRegulerInventory.Ancestry(root, row.Path));

            File.WriteAllText(Path.Combine(school, "NOTE.txt"), "Marketing:\nTIPE 3\n");
            Assert.Equal("BEKASI (HALED)", Assert.Single(ForjaRegulerInventory.Scan(root)).Marketing);
            File.WriteAllText(Path.Combine(school, "NOTE.txt"), "MARKETING: NUNUY\nTIPE 3\n");
            Assert.Equal("NUNUY", Assert.Single(ForjaRegulerInventory.Scan(root)).Marketing);
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class PendingScanner : IForjaRegulerScanner
    {
        public int Calls;
        public string School = "9_TKIT INSAN MULIA";
        public string SlowMonth = "06 DESEMBER 2026";
        public TaskCompletionSource<List<ForjaSchoolRow>>? Slow;
        public Task<Dictionary<string, long>> MonthsAsync(string root, CancellationToken token)
            => Task.FromResult(Monitors.ToDictionary(m => m, _ => 1L));
        public Task<List<ForjaSchoolRow>> ScanMonthAsync(string path, CancellationToken token)
        {
            Calls++;
            if (Slow != null && Path.GetFileName(path) == SlowMonth) return Slow.Task;
            return Task.FromResult(new List<ForjaSchoolRow>
            {
                new(Path.GetFileName(path), "BEKASI (HALED)", School, Path.Combine(path, "BEKASI (HALED)", School)),
            });
        }
    }

    [AvaloniaFact]
    public async Task SessionWorkingRowShowsMonthAndMarketingWhileScanStillPending()
    {
        var db = new FakeDatabase();
        var scanner = new PendingScanner { Slow = new(TaskCreationOptions.RunContinuationsAsynchronously), School = "SEKOLAH LAIN" };
        var vm = new ForjaRegulerViewModel(db, scanner: scanner);
        await vm.InitializationTask;
        var apply = vm.ApplyRootAsync(UncRoot);
        for (int i = 0; i < 200 && !vm.IsScanning; i++) await Task.Delay(5);
        Assert.True(vm.IsScanning);
        // Session row as produced by a shortcut/AddFolders: no month, no marketing.
        vm.WorkingSet.Add(new ForjaSchoolRow("", "", "9_TKIT INSAN MULIA", UncSchool));

        vm.Query = "insan";
        await Task.Delay(200); // let the 120 ms debounce pass so only deterministic filters remain
        vm.Filter();
        var row = Assert.Single(vm.Rows);
        Assert.Equal("06 DESEMBER 2026", row.Bulan);
        Assert.Equal("BEKASI (HALED)", row.Marketing);
        Assert.Equal("DESEMBER 2026", row.BulanLabel);

        // Month filter uses the derived month too, on the literal (non-existent) UNC path.
        vm.SelectedMonth = "06 DESEMBER 2026"; vm.Filter();
        Assert.Single(vm.Rows);
        vm.SelectedMonth = "01 JULI 2026"; vm.Filter();
        Assert.Empty(vm.Rows);
        vm.SelectedMonth = "Semua bulan";

        // Completed scan: the real inventory row wins over the session row.
        scanner.Slow.SetResult([new("06 DESEMBER 2026", "BEKASI (HALED)", "9_TKIT INSAN MULIA", UncSchool)]);
        await apply;
        vm.SelectedMonth = "06 DESEMBER 2026"; vm.Filter();
        var fromInventory = Assert.Single(vm.Rows);
        Assert.Equal("06 DESEMBER 2026", fromInventory.Bulan);
        Assert.Equal("BEKASI (HALED)", fromInventory.Marketing);
        Assert.Equal(UncSchool, fromInventory.Path); // inventory row, not the session row
        Assert.False(vm.IsScanning);
    }

    [AvaloniaFact]
    public async Task StaleCacheRowsWithBlankMonthAndMarketingAreRepairedFromPathAndSearchStaysOffStorage()
    {
        var db = new FakeDatabase(); var scanner = new PendingScanner();
        await db.SetAsync("Batch.FolderReguler.Active", UncRoot);
        var cache = new ForjaRegulerCache(UncRoot, Monitors.ToDictionary(m => m, _ => 1L),
            [new("", "", "9_TKIT INSAN MULIA", UncSchool)]) { Version = 2 };
        await db.SetAsync("Batch.FolderReguler.Cache.CSharp", System.Text.Json.JsonSerializer.Serialize(cache));
        var vm = new ForjaRegulerViewModel(db, scanner: scanner);
        await vm.InitializationTask;
        int calls = scanner.Calls;

        vm.Query = "insan"; vm.Filter();
        Assert.Equal(calls, scanner.Calls); // unchanged, unchanged-cache months are never rescanned
        var row = Assert.Single(vm.Rows);
        Assert.Equal("06 DESEMBER 2026", row.Bulan);
        Assert.Equal("BEKASI (HALED)", row.Marketing);
        Assert.Equal("DESEMBER 2026", row.BulanLabel);
    }

    [AvaloniaFact]
    public async Task RootSwitchKeepsPathOutsideNewRootUnknownInsteadOfInventingMonth()
    {
        var db = new FakeDatabase();
        var vm = new ForjaRegulerViewModel(db, scanner: new PendingScanner { School = "SEKOLAH LAIN" });
        await vm.InitializationTask;
        Assert.True(await vm.ApplyRootAsync(@"\\delapanmataair\Editor 5\2. REGULER\#PROJECT SEKOLAH\2027-2028"));
        vm.WorkingSet.Add(new ForjaSchoolRow("", "", "9_TKIT INSAN MULIA", UncSchool));

        vm.Query = "insan"; vm.Filter();
        var row = Assert.Single(vm.Rows);        // still listed, honestly unknown
        Assert.Equal("", row.Bulan);
        Assert.Equal("", row.Marketing);
        Assert.Equal("", row.BulanLabel);
    }

    [AvaloniaFact]
    public async Task UnplaceableCacheRowIsDroppedAndForcesFullRescan()
    {
        var db = new FakeDatabase(); var scanner = new PendingScanner();
        await db.SetAsync("Batch.FolderReguler.Active", UncRoot);
        var cache = new ForjaRegulerCache(UncRoot, Monitors.ToDictionary(m => m, _ => 1L),
            [new("", "", "9_TKIT INSAN MULIA", UncSchool), new("", "", "STALE", @"C:\luar\STALE")]) { Version = 2 };
        await db.SetAsync("Batch.FolderReguler.Cache.CSharp", System.Text.Json.JsonSerializer.Serialize(cache));
        var vm = new ForjaRegulerViewModel(db, scanner: scanner);
        await vm.InitializationTask;
        Assert.True(scanner.Calls > 1); // incomplete cache is never trusted as fresh
        vm.Query = "stale"; vm.Filter();
        Assert.Empty(vm.Rows);
        var saved = System.Text.Json.JsonSerializer.Deserialize<ForjaRegulerCache>((await db.GetAsync<string>("Batch.FolderReguler.Cache.CSharp"))!)!;
        Assert.DoesNotContain(saved.Rows, r => r.Sekolah == "STALE");
        Assert.All(saved.Rows, r => Assert.Contains(r.Bulan, Monitors));
    }
}
