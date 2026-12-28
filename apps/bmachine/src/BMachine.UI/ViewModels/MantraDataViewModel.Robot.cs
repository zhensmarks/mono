using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BMachine.UI.Models.MantraData;
using BMachine.UI.Services.MantraData;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;

/// <summary>
/// Sisi Robot (port Dater v0.15.33) dari MantraDataViewModel — file partial terpisah;
/// MantraDataViewModel.cs dan MantraDataView.axaml(.cs) tidak disentuh.
/// Alur: pilih sheet sumber → format foto → plan pasangan (konflik wajib pilih manual)
/// → pratinjau Robot Semua/Bagi → satu batch per eksekusi → Lanjut Batch eksplisit.
/// Pengiriman ber-gerbang: default mock, live hanya setelah pemetaan ketat JSX terbukti.
/// </summary>
public partial class MantraDataViewModel
{
    private static string RobotText(string key, string fallback) => LocalizationRuntime.Current?.GetString($"workflowpresetmsg.robot.{key}", fallback) ?? fallback;
    private static string RobotFormat(string key, string fallback, params object?[] args) => LocalizationRuntime.Current?.Format($"workflowpresetmsg.robot.{key}", args) ?? string.Format(LocalizationRuntime.Current?.CurrentLanguage ?? System.Globalization.CultureInfo.GetCultureInfo("en-US"), fallback, args);

    private PairingPlan? _robotPlan;
    private RobotBatchState? _robotBatchState;
    private IRobotDispatcher _robotDispatcher = new MockRobotDispatcher();
    private readonly Dictionary<string, TableDataRow> _robotRowByIdentity = new(StringComparer.Ordinal);

    public IRobotDispatcher RobotDispatcher => _robotDispatcher;

    public sealed class RobotSheetOption
    {
        public string Name { get; }
        public int Ordinal { get; }
        public int RowCount { get; }
        public bool IsSelected { get; set; }

        public RobotSheetOption(string name, int ordinal, int rowCount, bool isSelected)
        {
            Name = name;
            Ordinal = ordinal;
            RowCount = rowCount;
            IsSelected = isSelected;
        }
    }

    public sealed class RobotConflictItem
    {
        public PairRowIdentity Identity { get; }
        public string IdentityText => Identity.ToString();
        public string Name { get; }
        public string StatusLabel { get; }
        public string ProblemsText { get; }
        public string PhotoDisplay { get; }
        public string PsdDisplay { get; }
        public bool NeedsManualPick { get; }
        public PairingRow Row { get; }

        public RobotConflictItem(PairingRow row)
        {
            Row = row;
            Identity = row.Identity;
            Name = row.RawName;
            StatusLabel = row.Status switch
            {
                PairRowStatus.DuplicateName => RobotText("statusDuplicateName", "Duplicate name"),
                PairRowStatus.AmbiguousFormat => RobotText("statusAmbiguousFormat", "Ambiguous format"),
                PairRowStatus.AmbiguousMatch => RobotText("statusAmbiguousMatch", "Ambiguous candidate"),
                PairRowStatus.MissingPhoto => RobotText("statusMissingPhoto", "Photo missing"),
                PairRowStatus.MissingPsd => RobotText("statusMissingPsd", "PSD missing"),
                PairRowStatus.NeedsManualPsd => RobotText("statusNeedsManualPsd", "Choose PSD manually"),
                PairRowStatus.Conflict => RobotText("statusConflict", "Asset conflict"),
                PairRowStatus.EmptyName => RobotText("statusEmptyName", "Name is empty"),
                _ => row.Status.ToString().ToUpperInvariant()
            };
            ProblemsText = string.Join(" • ", row.Problems);
            PhotoDisplay = row.ChosenPhoto is null ? "(belum dipilih)" : Path.GetFileName(row.ChosenPhoto);
            PsdDisplay = row.ChosenPsd is null ? "(belum dipilih)" : Path.GetFileName(row.ChosenPsd);
            NeedsManualPick = row.Status is not (PairRowStatus.Ready or PairRowStatus.EmptyName);
        }
    }

    // ---------- State observable ----------

    [ObservableProperty] private ObservableCollection<RobotSheetOption> _robotSheets = new();
    [ObservableProperty] private PairPhotoFormat _robotPhotoFormat = PairPhotoFormat.Semua;
    [ObservableProperty] private RobotMode _robotMode = RobotMode.Semua;
    [ObservableProperty] private double _robotBatchCount = 2;
    [ObservableProperty] private double _robotMaxPerBatch = 50;
    [ObservableProperty] private string _robotPsdFolder = string.Empty;
    [ObservableProperty] private string _robotPhotoFolder = string.Empty;
    [ObservableProperty] private string _robotPreviewText = RobotText("noPlan", "No plan yet.");
    [ObservableProperty] private string _robotStatusText = RobotText("initialStatus", "Robot: choose source sheets, then Build Plan.");
    [ObservableProperty] private bool _robotHasPlan = false;
    [ObservableProperty] private string _robotBatchText = "";
    [ObservableProperty] private bool _robotCanMarkDone = false;
    [ObservableProperty] private bool _robotCanAdvance = false;
    [ObservableProperty] private bool _isRobotBusy = false;
    [ObservableProperty] private string _robotReadySummary = "";

    /// <summary>Konflik yang harus diputus manual sebelum Robot boleh jalan.</summary>
    public ObservableCollection<RobotConflictItem> RobotConflicts { get; } = new();

    /// <summary>Log sesi Robot (plan, pilihan manual, kirim, Lanjut Batch).</summary>
    public ObservableCollection<string> RobotLog { get; } = new();

    /// <summary>Arm kirim live: default FALSE (fail closed). Hanya disetel setelah verifikasi JSX ketat.</summary>
    public bool RobotLiveDispatchArmed { get; private set; }

    /// <summary>Hasil verifikasi pemetaan ketat JSX + bridge (sumber kebenaran gate live).</summary>
    public bool RobotStrictMappingVerified { get; private set; }

    /// <summary>Callback view untuk memilih berkas foto/PSD manual satu baris. (identity, kind "foto"/"psd") → path atau null.</summary>
    public Func<PairRowIdentity, string, Task<string?>>? RequestRobotAssetPickFunc { get; set; }

    /// <summary>
    /// Pasang sesi Robot dari luar (dialog rebuild plan atau harness uji):
    /// plan, state batch (boleh null), dan peta identitas baris → baris data.
    /// </summary>
    public void SetRobotSession(PairingPlan plan, RobotBatchState? state, IReadOnlyDictionary<string, TableDataRow> rowMap)
    {
        _robotPlan = plan;
        _robotBatchState = null; // RenderRobotPlan mereset state batch — pasang ulang setelahnya.
        _robotRowByIdentity.Clear();
        foreach (var kv in rowMap) _robotRowByIdentity[kv.Key] = kv.Value;
        RenderRobotPlan();
        if (state is not null)
        {
            _robotBatchState = state;
            RefreshRobotBatchUi();
        }
    }

    private void RobotLogAdd(string message)
    {
        RobotLog.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
    }

    /// <summary>Segarkan daftar sheet sumber dari file yang sedang terbuka (semua sheet, checkbox bebas).</summary>
    public void RefreshRobotSheetOptions(bool selectAll = false)
    {
        var previouslySelected = RobotSheets.Where(s => s.IsSelected).Select(s => s.Ordinal).ToHashSet();
        var options = new ObservableCollection<RobotSheetOption>();
        for (int i = 0; i < _allSheets.Count; i++)
        {
            var sheet = _allSheets[i];
            var isSelected = _allSheets.Count == 1 || previouslySelected.Contains(i) || selectAll;
            options.Add(new RobotSheetOption(sheet.Name, i, sheet.Rows.Count, isSelected));
        }
        RobotSheets = options;
    }

    // ---------- Bangun plan ----------

    [RelayCommand]
    public async Task BuildRobotPlanAsync()
    {
        var psdDir = Coalesce(RobotPsdFolder, _settings.LastPsdFolder);
        var photoDir = Coalesce(RobotPhotoFolder, _settings.LastPhotoFolder);
        if (string.IsNullOrWhiteSpace(psdDir) || !Directory.Exists(psdDir) ||
            string.IsNullOrWhiteSpace(photoDir) || !Directory.Exists(photoDir))
        {
            RobotStatusText = RobotText("foldersRequired", "Robot: choose both a PSD folder and a photo folder first.");
            return;
        }
        RobotPsdFolder = psdDir;
        RobotPhotoFolder = photoDir;

        var sheets = _allSheets
            .Select((sheet, index) => (sheet, index))
            .Where(x => RobotSheets.FirstOrDefault(o => o.Ordinal == x.index)?.IsSelected == true)
            .Select(x => new PairSourceSheet(
                x.sheet.Name,
                x.index,
                x.sheet.Rows,
                x.sheet.Columns,
                x.sheet.Columns.Where(c => c.Trim().Equals("NAMA", StringComparison.OrdinalIgnoreCase)).ToList()))
            .ToList();

        if (sheets.Count == 0)
        {
            RobotStatusText = RobotText("sheetRequired", "Robot: select at least one source sheet.");
            return;
        }

        IsLoading = true;
        try
        {
            var photos = await Task.Run(() => _photoService.CollectPhotosRecursive(photoDir));
            var psds = await Task.Run(() => Directory.EnumerateFiles(psdDir, "*.*", SearchOption.AllDirectories)
                .Where(p => p.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) ||
                            p.EndsWith(".psb", StringComparison.OrdinalIgnoreCase))
                .ToList());

            _robotPlan = await Task.Run(() => PairingPlan.Build(sheets, photos, psds, RobotPhotoFormat));

            _robotRowByIdentity.Clear();
            foreach (var (sheet, index) in _allSheets.Select((s, i) => (s, i)))
            {
                if (!sheets.Any(x => x.Ordinal == index)) continue;
                for (int r = 0; r < sheet.Rows.Count; r++)
                    _robotRowByIdentity[new PairRowIdentity(sheet.Name, index, r + 1).ToString()] = sheet.Rows[r];
            }

            RenderRobotPlan();
            RobotLogAdd(RobotFormat("planBuilt", "Plan built: {0} sheets, format {1}, {2} rows ready.", sheets.Count, RobotPhotoFormat, _robotPlan.GetReadyRows().Count));
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void RenderRobotPlan()
    {
        if (_robotPlan is null) return;
        var report = _robotPlan.BuildReport();
        RobotConflicts.Clear();
        foreach (var row in report.Conflicts) RobotConflicts.Add(new RobotConflictItem(row));
        foreach (var row in report.EmptyNames) RobotConflicts.Add(new RobotConflictItem(row));

        RobotReadySummary = RobotFormat("readySummary", "{0} ready • {1} conflicts • {2} extra photos • {3} extra PSDs • {4} empty names",
            report.ReadyCount, report.Conflicts.Count, report.SurplusPhotos.Count, report.SurplusPsds.Count, report.EmptyNames.Count);
        RobotHasPlan = true;
        _robotBatchState = null;
        RobotPreviewText = RobotText("previewPrompt", "No preview yet. Choose a mode, then select Preview Batches.");
        RobotBatchText = "";
        RobotCanMarkDone = false;
        RobotCanAdvance = false;
        RobotStatusText = RobotConflicts.Count == 0
            ? RobotText("planClean", "Plan is clear. All pairs are ready.")
            : RobotFormat("conflicts", "{0} rows need manual choices before Robot can run.", RobotConflicts.Count);
    }

    // ---------- Pratinjau batch ----------

    [RelayCommand]
    public void PreviewRobotBatches()
    {
        if (_robotPlan is null) { RobotStatusText = RobotText("buildFirst", "Robot: build a plan first."); return; }
        var readyCount = _robotPlan.GetReadyRows().Count;
        try
        {
            var preview = RobotMode == RobotMode.Bagi
                ? RobotBatchPlanner.Preview(readyCount, RobotMode, (int)RobotBatchCount, null)
                : RobotBatchPlanner.Preview(readyCount, RobotMode);
            RobotPreviewText = readyCount == 0
                ? RobotText("noRows", "No rows are ready.")
                : $"{readyCount} data → " + string.Join(" + ", preview.Sizes) + $" ({preview.BatchCount} batch)";
            RobotStatusText = RobotText("previewReady", "Preview is ready. Run one batch at a time; you control when to continue.");
        }
        catch (ArgumentOutOfRangeException ex)
        {
            RobotPreviewText = ex.Message;
        }
    }

    // ---------- Eksekusi batch (ber-gerbang) ----------

    private RobotBatchState RequireBatchState()
    {
        if (_robotPlan is null || _robotBatchState is null)
            throw new InvalidOperationException("Robot: pratinjau batch belum dibuat (klik Pratinjau Batch).");
        return _robotBatchState;
    }

    [RelayCommand]
    public void StartRobotBatches()
    {
        if (_robotPlan is null) { RobotStatusText = RobotText("buildFirst", "Robot: build a plan first."); return; }
        try
        {
            _robotBatchState = RobotMode == RobotMode.Bagi
                ? RobotBatchState.FromPlan(_robotPlan, RobotMode, (int)RobotBatchCount, null)
                : RobotBatchState.FromPlan(_robotPlan, RobotMode);
            RefreshRobotBatchUi();
            RobotLogAdd(RobotFormat("executionStarted", "Execution started: {0} batches; batch 1 has {1} rows.", _robotBatchState.TotalBatches, _robotBatchState.CurrentBatch.Count));
        }
        catch (ArgumentException ex)
        {
            RobotStatusText = RobotFormat("robotError", "Robot: {0}", ex.Message);
        }
    }

    private RobotDispatchEnvelope BuildCurrentBatchEnvelope()
    {
        var state = RequireBatchState();
        var plan = _robotPlan!;
        var rows = new List<RobotDispatchRow>();
        var errors = new List<string>();

        foreach (var identity in state.CurrentBatch)
        {
            var pair = plan.Find(identity);
            var dataRow = _robotRowByIdentity.TryGetValue(identity.ToString(), out var dr) ? dr : null;
            if (pair is null || dataRow is null)
            {
                errors.Add($"Baris {identity} tidak ditemukan di plan");
                continue;
            }
            if (pair.ChosenPhoto is null || pair.ChosenPsd is null)
            {
                errors.Add($"Baris '{pair.RawName}' belum punya pasangan foto+PSD — tidak dikirim");
                continue;
            }

            var fields = Columns.ToDictionary(c => c, c => dataRow[c]);
            if (!fields.ContainsKey("NAMA")) fields["NAMA"] = pair.RawName;
            rows.Add(new RobotDispatchRow(fields, pair.ChosenPhoto, Path.GetFileName(pair.ChosenPsd)));
        }

        if (errors.Count > 0)
            throw new InvalidOperationException("Batch tidak boleh dikirim:\n- " + string.Join("\n- ", errors));

        return new RobotDispatchEnvelope(
            $"Batch {state.CurrentBatchIndex + 1}/{state.TotalBatches}",
            rows, RobotPsdFolder, RobotPhotoFolder);
    }

    [RelayCommand]
    public async Task RunRobotBatchAsync()
    {
        if (_robotBatchState is null) { RobotStatusText = RobotText("noBatch", "Robot: no batch is running."); return; }
        if (_robotBatchState.CurrentBatchIsDone)
        {
            RobotStatusText = RobotText("alreadyDone", "This batch is already marked complete. Select Continue Batch.");
            return;
        }

        RobotDispatchEnvelope envelope;
        try
        {
            envelope = BuildCurrentBatchEnvelope();
        }
        catch (InvalidOperationException ex)
        {
            RobotStatusText = RobotFormat("sendBlocked", "Sending was blocked: {0}", ex.Message);
            RobotLogAdd(RobotFormat("sendBlockedLog", "Send blocked: {0}", ex.Message.Replace("\n", " | ")));
            return;
        }

        if (!RobotLiveDispatchArmed && _robotDispatcher is RobotPhotoshopDispatcher)
        {
            RobotStatusText = RobotText("liveUnarmed", "Live sending is not armed because strict JSX mapping has not been verified. Dispatch remains disabled.");
            RobotLogAdd(RobotText("liveGateBlocked", "Live send blocked: the gate is not armed."));
            return;
        }

        IsRobotBusy = true;
        try
        {
            var progress = new Progress<string>(msg => { RobotStatusText = msg; RobotLogAdd(msg); });
            var result = await _robotDispatcher.SendAsync(envelope, progress);
            if (result.Ok)
            {
                _robotBatchState!.MarkBatchDone();
                RefreshRobotBatchUi();
            }
            RobotStatusText = result.Message;
            foreach (var err in result.Errors.Take(5)) RobotLogAdd(RobotFormat("errorLog", "Error: {0}", err));
        }
        finally
        {
            IsRobotBusy = false;
        }
    }

    [RelayCommand]
    public void MarkRobotBatchDone()
    {
        try
        {
            RequireBatchState().MarkBatchDone();
            RefreshRobotBatchUi();
            RobotLogAdd(RobotText("batchDone", "Batch marked complete (the operator saved/closed the PSD)."));
        }
        catch (InvalidOperationException ex)
        {
            RobotStatusText = ex.Message;
        }
    }

    [RelayCommand]
    public void AdvanceRobotBatch()
    {
        try
        {
            var state = RequireBatchState();
            int next = state.CurrentBatchIndex + 2;
            state.AdvanceBatch();
            RefreshRobotBatchUi();
            RobotLogAdd(state.IsComplete
                ? RobotText("continueAllDone", "All batches are complete.")
                : RobotFormat("continueNext", "Continue to batch {0} of {1}.", next, state.TotalBatches));
        }
        catch (InvalidOperationException ex)
        {
            RobotStatusText = ex.Message;
            RobotLogAdd(RobotFormat("advanceBlocked", "Continue Batch blocked: {0}", ex.Message));
        }
    }

    private void RefreshRobotBatchUi()
    {
        var state = _robotBatchState;
        if (state is null) return;
        RobotCanMarkDone = !state.CurrentBatchIsDone && !state.IsComplete;
        RobotCanAdvance = state.CanAdvance;
        RobotBatchText = state.IsComplete
            ? RobotText("allBatchesDone", "All batches have been processed.")
            : $"Batch {state.CurrentBatchIndex + 1}/{state.TotalBatches} — {state.CurrentBatch.Count} baris" +
              (state.CurrentBatchIsDone ? " (selesai — Lanjut Batch tersedia)" : "");
    }

    // ---------- Pilihan manual per baris ----------

    [RelayCommand]
    public async Task PickRobotAssetAsync(RobotConflictItem? item)
    {
        if (item is null || _robotPlan is null) return;
        if (RequestRobotAssetPickFunc is null)
        {
            RobotStatusText = RobotText("manualPickerUnavailable", "Manual file selection is not available in this view.");
            return;
        }
        var kind = item.Row.ChosenPhoto is null ? "foto" : "psd";
        var picked = await RequestRobotAssetPickFunc(item.Identity, kind);
        if (string.IsNullOrWhiteSpace(picked)) return;
        ApplyRobotManualPick(item.Identity, kind, picked);
    }

    public void ApplyRobotManualPick(PairRowIdentity identity, string kind, string path)
    {
        if (_robotPlan is null) return;
        try
        {
            if (kind == "foto") _robotPlan.AssignPhoto(identity, path);
            else _robotPlan.AssignPsd(identity, path);
            RenderRobotPlan();
            RobotLogAdd(RobotFormat("manualPicked", "Manual {0} selected for {1}: {2}", kind, identity, Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is PairingConflictException or KeyNotFoundException or FileNotFoundException)
        {
            RobotStatusText = RobotFormat("rejected", "Rejected: {0}", ex.Message);
            RobotLogAdd(RobotFormat("manualPickRejected", "Manual selection rejected: {0}", ex.Message));
        }
    }

    [RelayCommand]
    public void ClearRobotRowAssignments(RobotConflictItem? item)
    {
        if (item is null || _robotPlan is null) return;
        try
        {
            _robotPlan.ClearAssignments(item.Identity);
            RenderRobotPlan();
            RobotLogAdd(RobotFormat("manualCleared", "Manual choices cleared for {0}.", item.Identity));
        }
        catch (Exception ex) when (ex is PairingConflictException or KeyNotFoundException)
        {
            RobotStatusText = ex.Message;
        }
    }

    // ---------- Gate live (fail closed) ----------

    /// <summary>
    /// Periksa pemetaan ketat JSX + flag ketat bridge SEBELUM meng-arm kirim live.
    /// Gagal verifikasi → tetap fail closed, tidak pernah mengubah state gate.
    /// </summary>
    public virtual bool VerifyRobotStrictMapping()
    {
        var jsxPath = ResolveJsxPath();
        var bridgeSource = FindSourceFile("PhotoshopBridgeService.cs");
        var ok = RobotPhotoshopDispatcher.StrictMappingVerified(jsxPath)
                 && RobotPhotoshopDispatcher.BridgeStrictFlagVerified(bridgeSource ?? "");
        RobotStrictMappingVerified = ok;
        if (ok) RobotLogAdd(RobotText("mappingVerified", "Strict JSX and bridge mapping verified."));
        else RobotLogAdd(RobotFormat("mappingFailed", "Strict mapping verification failed (jsx={0}, bridge={1}).", jsxPath ?? "-", bridgeSource ?? "-"));
        return ok;
    }

    [RelayCommand]
    public void EnableRobotLiveDispatch()
    {
        if (RobotLiveDispatchArmed) return;
        if (!VerifyRobotStrictMapping())
        {
            RobotStatusText = RobotText("liveNotArmed", "Live sending was not armed because strict mapping is unverified. Dispatch remains disabled.");
            return;
        }
        _robotDispatcher = CreateLiveDispatcher();
        RobotLiveDispatchArmed = true;
        RobotStatusText = RobotText("liveArmed", "Live sending is armed. Strict JSX mapping is verified.");
        RobotLogAdd(RobotText("liveArmedLog", "Live armed: Photoshop dispatcher is active."));
    }

    /// <summary>
    /// Dispatcher live produksi: lewat bridge yang selalu menulis strict_match=true.
    /// Dibuat virtual supaya harness uji bisa menyuntikkan runner palsu (tanpa Photoshop).
    /// </summary>
    protected virtual IRobotDispatcher CreateLiveDispatcher() =>
        new RobotPhotoshopDispatcher((json, psdDir, fotoDir) =>
            _psBridge.RunProcessAsync(json, psdDir, fotoDir, null, "full"));

    /// <summary>Ganti dispatcher (dipakai test untuk menyuntik mock) dan reset gate live.</summary>
    public void UseRobotDispatcher(IRobotDispatcher dispatcher)
    {
        _robotDispatcher = dispatcher;
        RobotLiveDispatchArmed = false;
        RobotStrictMappingVerified = false;
    }

    [RelayCommand]
    public void ResetRobotSession()
    {
        _robotPlan = null;
        _robotBatchState = null;
        _robotRowByIdentity.Clear();
        RobotConflicts.Clear();
        RobotHasPlan = false;
        RobotPreviewText = RobotText("noPlan", "No plan yet.");
        RobotBatchText = "";
        RobotCanMarkDone = false;
        RobotCanAdvance = false;
        RobotStatusText = RobotText("sessionReset", "Robot session reset.");
        RobotLogAdd(RobotText("sessionResetLog", "Robot session reset."));
    }

    // ---------- Launcher dialog (tanpa menyentuh view bersama) ----------

    [RelayCommand]
    public void OpenRobotPlanWindow()
    {
        RefreshRobotSheetOptions(selectAll: false);
        var dlg = new Views.Dialogs.MantraData.RobotPlanWindow { DataContext = this };
        RobotLogAdd(RobotText("dialogOpened", "Robot dialog opened."));
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            var owner = desktop.Windows.FirstOrDefault(w => w.IsActive) ?? desktop.MainWindow;
            if (owner is not null) { dlg.Show(owner); return; }
        }
        dlg.Show();
    }

    private static string? ResolveJsxPath()
    {
        var appDir = AppDomain.CurrentDomain.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(appDir, "Scripts", "bdater_process.jsx"),
            Path.Combine(appDir, "..", "..", "..", "..", "..", "Scripts", "bdater_process.jsx"),
            Path.Combine(appDir, "..", "..", "..", "Scripts", "bdater_process.jsx"),
        };
        foreach (var c in candidates)
        {
            var full = Path.GetFullPath(c);
            if (File.Exists(full)) return full;
        }
        return null;
    }

    private static string? FindSourceFile(string fileName)
    {
        var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        for (int i = 0; i < 8 && dir is not null; i++)
        {
            var candidate = Directory.EnumerateFiles(dir.FullName, fileName, SearchOption.AllDirectories).FirstOrDefault();
            if (candidate is not null) return candidate;
            dir = dir.Parent!;
        }
        return null;
    }

    private static string Coalesce(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;
}
