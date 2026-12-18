using System.Collections.ObjectModel;
using System.Threading;
using BMachine.SDK;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace BMachine.UI.ViewModels;

public sealed record ForjaRootChangedMessage(string Path);

/// <summary>Session-only working set, search-first list and single validated root from Rust main.rs.
/// The existing file Explorer remains available to independent windows; this VM owns the sidebar.</summary>
public partial class ForjaRegulerViewModel : ObservableObject
{
    private readonly IDatabase _database;
    private readonly BatchViewModel? _batch;
    private readonly IForjaRegulerScanner _scanner;
    private readonly Func<string> _outputRoot;
    private CancellationTokenSource? _scanCancellation;
    private int _scanVersion;
    private Dictionary<string, long> _monthMetadata = [];
    private List<ForjaSchoolRow> _inventory = [];
    private Dictionary<string, ForjaSchoolRow> _inventoryByPath = new(StringComparer.OrdinalIgnoreCase);
    private ForjaSchoolIndex _index = new([]);
    private bool _loadingMonth;
    private CancellationTokenSource? _searchDelay;
    public Task InitializationTask { get; }
    public ObservableCollection<ForjaSchoolRow> Rows { get; } = [];
    public ObservableCollection<string> Months { get; } = ["Semua bulan"];
    public ObservableCollection<ForjaSchoolRow> WorkingSet { get; } = [];
    public BatchViewModel? Batch => _batch;
    [ObservableProperty] private string _rootPath = "";
    [ObservableProperty] private string _rootDraft = "";
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private string _selectedMonth = "Semua bulan";
    [ObservableProperty] private ForjaSchoolRow? _selectedRow;
    [ObservableProperty] private ForjaSchoolRow? _selectedWorkingSchool;
    [ObservableProperty] private string _status = "Pilih direktori dulu";
    [ObservableProperty] private bool _isScanning;
    [ObservableProperty] private bool _isManageVisible;
    public bool IsListVisible => !IsManageVisible;
    [ObservableProperty] private string _notice = "";
    public bool IsEmpty => Rows.Count == 0;
    public ForjaRegulerViewModel(IDatabase database, BatchViewModel? batch = null, IForjaRegulerScanner? scanner = null, Func<string>? outputRoot = null)
    {
        _database = database; _batch = batch; _scanner = scanner ?? new ForjaRegulerScanner();
        _outputRoot = outputRoot ?? (() => _batch?.OutputBasePath ?? "");
        _ = OnUiAsync(LoadOutputRootAsync);
        Rows.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
        WeakReferenceMessenger.Default.Register<ForjaRootChangedMessage>(this, (r, m) =>
        {
            var vm = (ForjaRegulerViewModel)r;
            _ = OnUiAsync(() => vm.ReloadRootAsync(m.Path));
        });
        InitializationTask = OnUiAsync(InitializeAsync);
    }
    private static async Task OnUiAsync(Func<Task> action)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) await action();
        else await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(action);
    }
    private async Task InitializeAsync()
    {
        RootPath = await _database.GetAsync<string>("Batch.FolderReguler.Active") ?? "";
        RootDraft = RootPath;
        _loadingMonth = true;
        SelectedMonth = await _database.GetAsync<string>("Batch.FolderReguler.Month") is { Length: > 0 } m ? m : "Semua bulan";
        _loadingMonth = false;
        if (RootPath.Length != 0)
        {
            try
            {
                var json = await _database.GetAsync<string>("Batch.FolderReguler.Cache.CSharp");
                var cache = json == null ? null : System.Text.Json.JsonSerializer.Deserialize<ForjaRegulerCache>(json);
                if (cache?.Dir == RootPath)
                {
                    // Older builds stored session rows (blank month/marketing) in the cache: repair
                    // from the path first, and refuse to trust a cache that cannot be placed at all.
                    var (rows, complete) = ForjaRegulerCache.Migrate(RootPath, cache.Months, cache.Rows);
                    SetInventory(rows);
                    _cache = complete ? cache with { Rows = rows } : null;
                    _index = await Task.Run(() => new ForjaSchoolIndex(rows));
                    _monthMetadata = cache.Months; UpdateMonths(); Filter();
                }
            }
            catch (System.Text.Json.JsonException failure) { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "ForjaRegulerViewModel", "InitializeAsync", failure);  }
            await ScanAsync(incremental: true);
        }
    }
    private async Task ReloadRootAsync(string path)
    {
        await InitializationTask;
        _scanCancellation?.Cancel(); _cache = null; SetInventory([]); _index = new([]); _monthMetadata = [];
        RootPath = RootDraft = path;
        UpdateMonths(); Filter();
        _loadingMonth = true; SelectedMonth = "Semua bulan"; _loadingMonth = false;
        SelectedRow = null;
        await ScanAsync();
    }
    partial void OnIsManageVisibleChanged(bool value) => OnPropertyChanged(nameof(IsListVisible));
    partial void OnQueryChanged(string value)
    {
        SelectedRow = null;
        _searchDelay?.Cancel(); _searchDelay?.Dispose();
        _searchDelay = new CancellationTokenSource();
        _ = DebounceAsync(_searchDelay.Token);
    }
    private async Task DebounceAsync(CancellationToken token)
    {
        try { await Task.Delay(120, token); Filter(); }
        catch (OperationCanceledException) { }
    }
    partial void OnSelectedMonthChanged(string value)
    {
        SelectedRow = null;
        if (_loadingMonth) return;
        _ = SaveMonthAsync(value);
        Filter();
    }
    private async Task SaveMonthAsync(string value)
    {
        try { await _database.SetAsync("Batch.FolderReguler.Month", value == "Semua bulan" ? "" : value); }
        catch (Exception e) { Notice = "Bulan tidak tersimpan: " + e.Message; }
    }
    public void Filter()
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            int version = _scanVersion;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (version == _scanVersion) Filter(); });
            return;
        }
        string q = Query.Trim().ToLowerInvariant();
        var month = Months.Contains(SelectedMonth) && SelectedMonth != "Semua bulan" ? SelectedMonth : "";
        // Ala Folder Reguler master_creator: query kosong = seluruh sekolah di lingkup bulan.
        var result = q.Length == 0 ? _index.All(month) : _index.Search(q, month);
        var scopeTotal = q.Length == 0 ? result.Count : _index.Count("", month);
        // Scan pending or stale index: fall back to the session working set, but with real
        // root-relative month/marketing ancestry instead of blanking both cells.
        if (q.Length != 0)
            result = result.Concat(WorkingSet.Where(r => r.Sekolah.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Select(EnrichSession)
                .Where(r => month.Length == 0 || r.Bulan == month))
                .DistinctBy(r => ForjaRegulerInventory.SourceIdentity(RootPath,
                    _outputRoot() is { Length: > 0 } output ? output : _configuredOutputRoot, r.Path), StringComparer.OrdinalIgnoreCase).ToList();
        // Debounced filter and scan completion can race; publish atomically so a row is never
        // listed twice or half-cleared.
        lock (_rowsGate)
            if (!Rows.SequenceEqual(result)) { Rows.Clear(); foreach (var r in result) Rows.Add(r); }
        // Teks hitungan mengikuti master_creator: "Total data: N folder sekolah" saat daftar penuh,
        // "Tampil: x / y folder sekolah" saat terfilter (x = tampil, y = total lingkup bulan).
        Status = IsScanning ? "Memindai…" : RootPath.Length == 0 && Rows.Count == 0 ? "Pilih direktori dulu"
            : q.Length == 0 ? $"Total data: {scopeTotal} folder sekolah"
            : $"Tampil: {Rows.Count} / {scopeTotal} folder sekolah";
    }
    [RelayCommand]
    private async Task Refresh()
    {
        await InitializationTask;
        SelectedRow = null;
        await ScanAsync();
    }
    private readonly object _rowsGate = new();
    private ForjaRegulerCache? _cache;
    /// <summary>Publish inventory and its path lookup together: a session row can never outrank
    /// real inventory metadata, and no query path needs storage access.</summary>
    private void SetInventory(List<ForjaSchoolRow> rows)
    {
        _inventory = rows;
        var byPath = new Dictionary<string, ForjaSchoolRow>(rows.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows) if (row.Path is { Length: > 0 }) byPath[row.Path] = row;
        _inventoryByPath = byPath;
    }
    /// <summary>Session/working-set row resolved against inventory first, then root ancestry.</summary>
    private string _configuredOutputRoot = "";
    private async Task LoadOutputRootAsync()
    {
        _configuredOutputRoot = await _database.GetAsync<string>("Configs.Master.LocalOutput") ?? "";
        Filter();
    }
    private ForjaSchoolRow EnrichSession(ForjaSchoolRow row)
    {
        var source = ForjaRegulerInventory.SourceIdentity(RootPath,
            _outputRoot() is { Length: > 0 } output ? output : _configuredOutputRoot, row.Path);
        var enriched = ForjaRegulerInventory.MergeSession(row with { Path = source },
            _inventoryByPath.TryGetValue(source, out var inventory) ? inventory : null, RootPath);
        // Retain the actual shortcut target for activation; source is metadata identity only.
        return enriched with { Path = row.Path };
    }
    private void UpdateMonths()
    {
        _loadingMonth = true;
        Months.Clear(); Months.Add("Semua bulan");
        foreach (var m in _monthMetadata.Keys.OrderBy(m => m, ForjaRegulerInventory.NaturalOrder)) Months.Add(m);
        if (!Months.Contains(SelectedMonth)) SelectedMonth = "Semua bulan";
        _loadingMonth = false;
    }
    public Task BackgroundScanTask { get; private set; } = Task.CompletedTask;
    private async Task ScanAsync(bool incremental = false)
    {
        _scanCancellation?.Cancel();
        // Tanpa batas waktu total: scan penuh share SMB besar (ratusan sekolah/bulan) bisa beberapa
        // menit. Pembatalan tetap lewat _scanCancellation (ganti root / refresh / dispose).
        var cancellation = new CancellationTokenSource(); _scanCancellation = cancellation;
        int version = ++_scanVersion;
        string path = RootPath;
        bool Current() => version == _scanVersion && path == RootPath;
        if (path.Length == 0) { IsScanning = false; Filter(); cancellation.Dispose(); _scanCancellation = null; return; }
        IsScanning = true; Notice = ""; Filter();
        try
        {
            var fps = await _scanner.MonthsAsync(path, cancellation.Token);
            if (!Current()) return;
            _monthMetadata = fps; UpdateMonths();
            SetInventory(_inventory.Where(r => fps.ContainsKey(r.Bulan)).ToList());
            var retainedRows = _inventory;
            var retainedIndex = await Task.Run(() => new ForjaSchoolIndex(retainedRows), cancellation.Token);
            if (!Current()) return;
            _index = retainedIndex; Filter();
            BackgroundScanTask = ScanMonthsAsync();
            await BackgroundScanTask;

            async Task ScanMonthsAsync()
            {
                var previous = _cache?.Dir == path ? _cache : null;
                var completed = previous?.Months.Where(p => fps.ContainsKey(p.Key)).ToDictionary(p => p.Key, p => p.Value) ?? [];
                var changed = fps.Where(p => !incremental || previous == null || previous.Version < 2
                    || p.Value == 0 || !previous.Months.TryGetValue(p.Key, out var old) || old != p.Value)
                    .OrderByDescending(p => p.Key == SelectedMonth).ThenBy(p => p.Key, ForjaRegulerInventory.NaturalOrder).ToArray();
                // Invalidated-but-not-yet-scanned months must also retry after a timeout.
                foreach (var month in changed) completed[month.Key] = 0;
                foreach (var month in changed)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    try
                    {
                        var fresh = await _scanner.ScanMonthAsync(Path.Combine(path, month.Key), cancellation.Token);
                        if (!Current()) return;
                        var rowsSnapshot = _inventory.Where(r => r.Bulan != month.Key).Concat(fresh)
                            .OrderBy(r => r.Bulan, ForjaRegulerInventory.NaturalOrder)
                            .ThenBy(r => r.Sekolah, ForjaRegulerInventory.NaturalOrder).ToList();
                        var index = await Task.Run(() => new ForjaSchoolIndex(rowsSnapshot), cancellation.Token);
                        if (!Current()) return;
                        SetInventory(rowsSnapshot); _index = index;
                        completed[month.Key] = month.Value; SelectedRow = null; Filter();
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        if (!Current()) return;
                        // Never mark failed months fresh or replace their cached rows with empty results.
                        completed[month.Key] = 0; Notice = "Scan gagal (cache dipertahankan): " + e.Message;
                        if (e is TimeoutException) break;
                    }
                }
                if (!Current()) return;
                _cache = new ForjaRegulerCache(path, completed, _inventory) { Version = 2 };
                // Persist metadata even for empty months, but failed months keep fingerprint zero for retry.
                foreach (var name in fps.Keys) _cache.Months.TryAdd(name, 0);
                await _database.SetAsync("Batch.FolderReguler.Cache.CSharp", System.Text.Json.JsonSerializer.Serialize(_cache));
            }
        }
        catch (OperationCanceledException) { if (Current()) Notice = "Scan dibatalkan atau melewati batas waktu; cache dipertahankan."; }
        catch (Exception e) { if (Current()) Notice = "Scan gagal (cache dipertahankan): " + e.Message; }
        finally
        {
            if (Current()) { IsScanning = false; _loadingMonth = false; Filter(); }
            cancellation.Dispose();
            if (ReferenceEquals(_scanCancellation, cancellation)) _scanCancellation = null;
        }
    }
    public async Task<bool> ApplyRootAsync(string path)
    {
        await InitializationTask;
        Dictionary<string, long> metadata;
        try { metadata = string.IsNullOrWhiteSpace(path) ? [] : await _scanner.MonthsAsync(path, CancellationToken.None); }
        catch (Exception e) { Notice = "Root tidak diterapkan: " + e.Message; RootDraft = RootPath; return false; }
        if (metadata.Count == 0)
        {
            RootDraft = RootPath;
            Notice = "Folder ini bukan root Folder Reguler (harus berisi folder Bulan) — root lama tetap dipakai";
            return false;
        }
        _scanCancellation?.Cancel();
        ++_scanVersion;
        try
        {
            // IDatabase has no transaction: failures are reported, never silently adopted.
            await _database.SetAsync("Batch.FolderReguler", System.Text.Json.JsonSerializer.Serialize(new[] { new { path, locked = false } }));
            await _database.SetAsync("Batch.FolderReguler.Month", "");
            await _database.SetAsync("Batch.FolderReguler.Active", path);
            if (await _database.GetAsync<string>("Batch.FolderReguler.Active") != path) throw new IOException("Root read-back mismatch");
            RootPath = RootDraft = path;
            _loadingMonth = true; SelectedMonth = "Semua bulan"; _loadingMonth = false;
            _inventory = []; _index = new([]); _cache = null; _monthMetadata = metadata; UpdateMonths(); SelectedRow = null; Filter();
        }
        catch (Exception e) { RootDraft = RootPath; Notice = "Root tidak diterapkan; pengaturan mungkin tersimpan sebagian: " + e.Message; return false; }
        finally { IsScanning = false; }
        await ScanAsync();
        if (Notice.Length == 0) Notice = "Root Folder Reguler diterapkan";
        return true;
    }
    [RelayCommand] private Task<bool> SaveRoot() => ApplyRootAsync(RootDraft);
    [RelayCommand]
    private void OpenSchool(ForjaSchoolRow? row)
    {
        if (row == null || _batch == null) return;
        if (!Directory.Exists(row.Path)) { Notice = "Folder sekolah tidak ditemukan: " + row.Path; return; }
        var resolved = ForjaRegulerInventory.ResolvePilihan(row.Path, _batch.ResolveForjaShortcut) ?? row.Path;
        _activatingWorkspace = true;
        try
        {
        _batch.OpenForjaSchool(resolved, row.Sekolah);
        var entry = EnrichSession(row with { Path = resolved });
        foreach (var old in WorkingSet.Where(r => r.Path.Equals(resolved, StringComparison.OrdinalIgnoreCase)).ToArray()) WorkingSet.Remove(old);
        WorkingSet.Insert(0, entry);
        while (WorkingSet.Count > 20) WorkingSet.RemoveAt(20);
        SelectedWorkingSchool = entry;
        IsManageVisible = true; Notice = "Folder Reguler: " + row.Sekolah;
        }
        finally { _activatingWorkspace = false; }
    }
    [RelayCommand] private void Manage()
    {
        if (WorkingSet.Count == 0) { Notice = "Belum ada sekolah yang dibuka — pilih sekolah dari Daftar dulu."; return; }
        OpenSchool(WorkingSet[0]);
    }
    public void SynchronizeBatchSource(BatchFolderRoot? root)
    {
        if (_activatingWorkspace) return;
        if (root == null) { IsManageVisible = false; return; }
        var name = ForjaRegulerInventory.IsPilihanName(root.FolderName) ? new DirectoryInfo(root.SourcePath).Parent?.Name ?? root.DisplayName : root.DisplayName;
        var entry = EnrichSession(new ForjaSchoolRow("", "", name, root.SourcePath));
        foreach (var old in WorkingSet.Where(r => r.Path.Equals(root.SourcePath, StringComparison.OrdinalIgnoreCase)).ToArray()) WorkingSet.Remove(old);
        WorkingSet.Insert(0, entry);
        while (WorkingSet.Count > 20) WorkingSet.RemoveAt(20);
        SelectedWorkingSchool = entry; IsManageVisible = true;
    }
    [RelayCommand] private void PickWorkingSchool() { if (SelectedWorkingSchool is { } row) ActivateWorkingSchool(row); }
    [RelayCommand] private void RemoveWorkingSchool()
    {
        if (SelectedWorkingSchool is not { } row) return;
        WorkingSet.Remove(row); SelectedWorkingSchool = null;
        Notice = row.Sekolah + " dihapus dari daftar Kelola (file tetap ada di disk).";
        Filter();
    }
    [RelayCommand] private void BackToList()
    {
        _batch?.ClearCommand.Execute(null);
        IsManageVisible = false; Filter();
    }
}
