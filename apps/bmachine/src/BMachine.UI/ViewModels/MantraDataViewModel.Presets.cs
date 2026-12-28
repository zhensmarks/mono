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
/// Bagian preset Atur Kolom pada MantraDataViewModel: menyimpan preset bernama
/// dari susunan Atur Kolom terakhir, pratinjau per sheet, penerapan massal ke
/// sheet terpilih, dan undo transaksi massal (semua sheet kembali serentak).
/// File partial terpisah agar MantraDataViewModel.cs utuh tidak disentuh.
/// </summary>
public partial class MantraDataViewModel
{
    private static string PresetText(string key, string fallback) => LocalizationRuntime.Current?.GetString($"workflowpresetmsg.preset.{key}", fallback) ?? fallback;
    private static string PresetFormat(string key, string fallback, params object?[] args) => LocalizationRuntime.Current?.Format($"workflowpresetmsg.preset.{key}", args) ?? string.Format(LocalizationRuntime.Current?.CurrentLanguage ?? System.Globalization.CultureInfo.GetCultureInfo("en-US"), fallback, args);
    private ColumnPresetService? _columnPresetService;
    private ColumnPresetStore? _columnPresetStore;

    /// <summary>Layanan pencocokan/penerapan preset Atur Kolom.</summary>
    public ColumnPresetService PresetService => _columnPresetService ??= new ColumnPresetService();

    /// <summary>
    /// Penyimpanan preset (JSON). Default berdampingan dengan mantradata_settings.json;
    /// pengujian menyuntikkan store folder sementara lewat UseColumnPresetStore agar
    /// tidak menyentuh konfigurasi pengguna.
    /// </summary>
    public ColumnPresetStore PresetStore => _columnPresetStore ??= new ColumnPresetStore(
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "BMachine",
            "column-presets"));

    /// <summary>Mengganti penyimpanan preset (dipakai pengujian / lokasi kustom).</summary>
    public void UseColumnPresetStore(ColumnPresetStore store) => _columnPresetStore = store;

    [ObservableProperty]
    private ObservableCollection<ColumnPreset> _columnPresets = new();

    [ObservableProperty]
    private ColumnPreset? _selectedColumnPreset;

    [ObservableProperty]
    private bool _canUndoPresetApply = false;

    /// <summary>Spesifikasi Atur Kolom terakhir yang dikonfirmasi pengguna; dasar penyimpanan preset.</summary>
    private List<LayerTransformSpec>? _lastTransformSpecs;
    private List<string>? _lastTransformHeaders;

    /// <summary>
    /// Diingatkan oleh View setelah Atur Kolom dikonfirmasi (TransformWindow OK),
    /// sehingga tombol "Simpan Preset" tahu susunan yang baru dibuat.
    /// </summary>
    public void RememberTransformSpecs(IReadOnlyList<string> headers, IReadOnlyList<LayerTransformSpec> specs)
    {
        _lastTransformHeaders = headers.ToList();
        _lastTransformSpecs = specs
            .Where(s => s?.Entries?.Count > 0)
            .Select(s => s)
            .ToList();
        if (_lastTransformSpecs.Count == 0)
            _lastTransformSpecs = null;
    }

    public void RefreshColumnPresets()
    {
        var loaded = PresetStore.Load()
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        ColumnPresets = new ObservableCollection<ColumnPreset>(loaded);
        SelectedColumnPreset = ColumnPresets.FirstOrDefault();
        OnPropertyChanged(nameof(ColumnPresets));
    }

    /// <summary>Menyimpan preset bernama dari susunan Atur Kolom terakhir. Nama kosong
    /// diminta lewat dialog input; nama duplikat wajib konfirmasi timpa eksplisit.</summary>
    [RelayCommand]
    private Task SaveColumnPresetCommandAsync() => SaveColumnPresetCoreAsync(null, overwrite: false);

    public async Task SaveColumnPresetAsync(string? name = null, bool overwrite = false)
        => await SaveColumnPresetCoreAsync(name, overwrite);

    private async Task SaveColumnPresetCoreAsync(string? name, bool overwrite)
    {
        if (_lastTransformSpecs == null || _lastTransformHeaders == null)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(PresetText("infoTitle", "Information"), PresetText("noLayout", "No column layout is ready to save. Open Arrange Columns and apply a layout first."));
            return;
        }

        var presetName = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(presetName) && RequestInputFunc != null)
        {
            var (confirmed, value) = await RequestInputFunc(
                PresetText("saveTitle", "Save Column Preset"),
                PresetText("namePrompt", "Preset name:"),
                string.Empty);
            if (!confirmed) return;
            presetName = value.Trim();
        }
        if (string.IsNullOrWhiteSpace(presetName)) return;

        ColumnPreset preset;
        try
        {
            preset = PresetService.CreatePreset(presetName, _lastTransformHeaders, _lastTransformSpecs);
        }
        catch (ArgumentException ex)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(PresetText("attentionTitle", "Please check"), ex.Message);
            return;
        }

        try
        {
            PresetStore.Save(preset, allowOverwrite: overwrite);
        }
        catch (InvalidOperationException)
        {
            bool overwriteConfirmed = overwrite;
            if (!overwriteConfirmed && RequestConfirmFunc != null)
            {
                overwriteConfirmed = await RequestConfirmFunc(
                    PresetText("existsTitle", "Preset already exists"),
                    PresetFormat("existsPrompt", "Preset \"{0}\" already exists. Replace it with the current layout?", presetName));
            }
            if (!overwriteConfirmed) return;
            PresetStore.Save(preset, allowOverwrite: true);
        }

        RefreshColumnPresets();
        SelectedColumnPreset = ColumnPresets
            .FirstOrDefault(p => string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase));
        StatusMessage = PresetFormat("saved", "Preset \"{0}\" saved ({1} output columns).", preset.Name, preset.Layers.Count);
    }

    /// <summary>
    /// Pratinjau penerapan preset pada setiap sheet (tidak mengubah apa pun):
    /// satu baris per sheet berisi status izin, alasan blokir, dan contoh hasil.
    /// </summary>
    public List<ColumnPresetSheetPreviewRow> BuildPresetPreviewRows(ColumnPreset preset, bool overwriteAllowed)
    {
        var rows = new List<ColumnPresetSheetPreviewRow>();
        if (preset == null) return rows;

        foreach (var sheet in _allSheets)
        {
            var plan = PresetService.PlanApply(
                preset, sheet.Name, sheet.Columns, sheet.Rows, overwriteAllowed);
            var samples = plan.Preview?.Layers
                .Select(l =>
                {
                    var matchNote = string.Empty;
                    if (l.Matches.Any(m => m.IsMissing))
                        matchNote = " (" + PresetText("sourceMissing", "source column not found") + ")";
                    else if (l.Matches.Any(m => m.IsAmbiguous))
                        matchNote = " (" + PresetText("sourceAmbiguous", "source column name is ambiguous") + ")";
                    return l.OutputHeader + ": " +
                        (l.SampleValues.Count > 0 ? string.Join(" | ", l.SampleValues) : "-") + matchNote;
                })
                .ToList() ?? new List<string>();

            rows.Add(new ColumnPresetSheetPreviewRow
            {
                SheetName = sheet.Name,
                IsAllowed = plan.Allowed,
                StatusText = plan.Allowed
                    ? (plan.Preview?.RequiresOverwriteConfirmation == true
                        ? PresetText("previewOverwriteReady", "Ready — will overwrite existing output columns")
                        : PresetText("previewReady", "Ready to apply"))
                    : plan.BlockReason,
                SamplesText = string.Join("\n", samples),
                RequiresOverwrite = plan.Preview?.RequiresOverwriteConfirmation == true,
                IsSelected = plan.Allowed
            });
        }
        return rows;
    }

    /// <summary>
    /// Menerapkan preset ke beberapa sheet sekaligus. Satu sheet (aktif) memakai
    /// jalur undo bawaan; beberapa sheet menjadi satu transaksi yang dibatalkan
    /// serentak lewat UndoLastPresetApply (Ctrl+Z bawaan hanya mengembalikan
    /// sheet aktif, jadi untuk massal dipakai undo transaksi khusus).
    /// </summary>
    /// <summary>Menerapkan preset ke sheet saat ini lewat tombol tanpa dialog.</summary>
    [RelayCommand]
    private Task ApplyColumnPresetToCurrentSheetAsync()
    {
        var name = SheetNames.Count > 0 && CurrentSheetIndex >= 0 ? SheetNames[CurrentSheetIndex] : null;
        return ApplyColumnPresetAsync(SelectedColumnPreset, name == null ? null : new[] { name });
    }

    public async Task ApplyColumnPresetAsync(ColumnPreset? preset, IReadOnlyList<string>? sheetNames = null, bool overwriteAllowed = false)
    {
        if (preset == null)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(PresetText("infoTitle", "Information"), PresetText("choose", "Choose a preset first."));
            return;
        }

        var targets = (sheetNames ?? new List<string> { SheetNames.ElementAtOrDefault(Math.Max(CurrentSheetIndex, 0)) ?? "" })
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (targets.Count == 0) return;

        // Konfirmasi timpa eksplisit bila ada sheet yang sudah memiliki kolom hasil.
        if (!overwriteAllowed)
        {
            bool anyOverwrite = targets.Any(name =>
            {
                var sheet = _allSheets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
                if (sheet == null) return false;
                var plan = PresetService.PlanApply(preset, sheet.Name, sheet.Columns, sheet.Rows, overwriteAllowed: false);
                return plan.Preview?.RequiresOverwriteConfirmation == true;
            });
            if (anyOverwrite && RequestConfirmFunc != null)
            {
                overwriteAllowed = await RequestConfirmFunc(
                    PresetText("overwriteTitle", "Overwrite output columns"),
                    PresetFormat("overwrite", "Preset \"{0}\" will overwrite existing output columns on some sheets. Continue?", preset.Name));
                if (!overwriteAllowed) return;
            }
        }

        // Salin keadaan lama setiap sheet sebelum perubahan pertama (undo massal).
        var snapshots = new List<PresetSheetSnapshot>();

        // Pratinjau dulu seluruh rencana: bila satu sheet diblokir, batalkan
        // semuanya agar tidak separuh berubah (atomik per penerapan massal).
        var plans = new List<(SheetResult Sheet, ColumnPresetApplyPlan Plan)>();
        foreach (var name in targets)
        {
            var sheet = _allSheets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (sheet == null) continue;
            var plan = PresetService.PlanApply(preset, sheet.Name, sheet.Columns, sheet.Rows, overwriteAllowed);
            if (!plan.Allowed)
            {
                if (RequestAlertFunc != null)
                    await RequestAlertFunc(
                        PresetText("blockedTitle", "Cannot apply preset"),
                        PresetFormat("sheetBlocked", "Sheet \"{0}\": {1}\n\nNo sheets were changed.", sheet.Name, plan.BlockReason));
                return;
            }
            plans.Add((sheet, plan));
        }
        if (plans.Count == 0)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(PresetText("infoTitle", "Information"), PresetText("sheetMissing", "The selected sheet could not be found."));
            return;
        }

        // Satu sheet yang sedang aktif: pakai undo bawaan (PushUndo) agar konsisten
        // dengan aksi lain; banyak sheet: satu transaksi undo massal khusus preset.
        bool useBuiltinUndo = plans.Count == 1 && _allSheets.IndexOf(plans[0].Sheet) == _activeSheetIndex;
        if (useBuiltinUndo)
            PushUndo();

        var newResults = new Dictionary<int, SheetResult>();
        foreach (var (sheet, _) in plans)
        {
            snapshots.Add(new PresetSheetSnapshot(
                _allSheets.IndexOf(sheet),
                sheet.Columns.ToList(),
                sheet.Rows.Select(CloneSheetRow).ToList()));

            var (newHeaders, newRows, _) = PresetService.Apply(
                preset, sheet.Name, sheet.Columns, sheet.Rows, overwriteAllowed);
            newResults[_allSheets.IndexOf(sheet)] = sheet with
            {
                Columns = newHeaders,
                Rows = newRows,
                NeedsHeaderChoice = false
            };
        }

        foreach (var (index, result) in newResults)
            _allSheets[index] = result;

        if (!useBuiltinUndo)
        {
            _lastPresetApplySnapshots = snapshots;
            CanUndoPresetApply = true;
        }
        else
        {
            _lastPresetApplySnapshots = null;
            CanUndoPresetApply = false;
        }

        // Muat ulang tampilan sheet aktif dari hasil penerapan (tanpa PushUndo —
        // undo massal ditangani UndoLastPresetApply agar konsisten antar-sheet).
        var activeIdx = _activeSheetIndex;
        if (activeIdx >= 0 && newResults.TryGetValue(activeIdx, out var activeResult))
        {
            _skipUndo = true;
            try
            {
                ColumnFormulas.Clear();
                Columns.Clear();
                foreach (var c in activeResult.Columns) Columns.Add(c);
                Rows.ReplaceAll(activeResult.Rows.Select(CloneSheetRow));
            }
            finally
            {
                _skipUndo = false;
            }
            TotalRows = Rows.Count;
            HasData = Rows.Count > 0;
        }

        var appliedNames = string.Join(", ", plans.Select(p => p.Sheet.Name));
        StatusMessage = snapshots.Count > 1
            ? PresetFormat("appliedMany", "Preset \"{0}\" applied to {1} sheets: {2}. Use \"Undo Preset\" to revert them all.", preset.Name, snapshots.Count, appliedNames)
            : PresetFormat("appliedOne", "Preset \"{0}\" applied to {1}.", preset.Name, appliedNames);
        RefreshFilteredRows();
    }

    /// <summary>
    /// Undo transaksi penerapan preset massal: seluruh sheet yang tersentuh
    /// kembali ke keadaan sebelum penerapan, termasuk sheet aktif.
    /// </summary>
    [RelayCommand]
    public void UndoLastPresetApply()
    {
        var snapshots = _lastPresetApplySnapshots;
        if (snapshots == null || snapshots.Count == 0) return;

        _skipUndo = true;
        try
        {
            foreach (var snap in snapshots)
            {
                if (snap.SheetIndex < 0 || snap.SheetIndex >= _allSheets.Count) continue;
                _allSheets[snap.SheetIndex] = _allSheets[snap.SheetIndex] with
                {
                    Columns = snap.Headers.ToList(),
                    Rows = snap.Rows.Select(CloneSheetRow).ToList()
                };

                if (snap.SheetIndex == _activeSheetIndex)
                {
                    ColumnFormulas.Clear();
                    Columns.Clear();
                    foreach (var c in snap.Headers) Columns.Add(c);
                    Rows.ReplaceAll(snap.Rows.Select(CloneSheetRow));
                }
            }
        }
        finally
        {
            _skipUndo = false;
        }

        _lastPresetApplySnapshots = null;
        CanUndoPresetApply = false;
        TotalRows = Rows.Count;
        HasData = Rows.Count > 0;
        StatusMessage = PresetFormat("undo", "Preset undone: {0} sheets restored to their previous state.", snapshots.Count);
        RefreshFilteredRows();
    }

    /// <summary>Membuka dialog penerapan preset ke banyak sheet (butuh wiring View).</summary>
    [RelayCommand]
    public async Task OpenColumnPresetApplyAsync()
    {
        if (_allSheets.Count == 0)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(PresetText("infoTitle", "Information"), PresetText("noData", "No data is loaded. Open a file first."));
            return;
        }

        RefreshColumnPresets();
        if (ColumnPresets.Count == 0)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(PresetText("infoTitle", "Information"), PresetText("noneSaved", "No saved presets. Save an Arrange Columns layout as a preset first."));
            return;
        }

        if (RequestColumnPresetApplyFunc == null) return;
        var result = await RequestColumnPresetApplyFunc(ColumnPresets.ToList(), BuildPresetPreviewRows);
        if (!result.Confirmed || result.Preset == null) return;

        await ApplyColumnPresetAsync(result.Preset, result.SheetNames, result.OverwriteAllowed);
    }

    /// <summary>
    /// Hook dialog penerapan preset: View mengisinya untuk menampilkan
    /// ColumnPresetApplyWindow; pengujian memakai stub tanpa UI.
    /// </summary>
    public Func<IReadOnlyList<ColumnPreset>, Func<ColumnPreset, bool, List<ColumnPresetSheetPreviewRow>>, Task<ColumnPresetApplyDialogResult>>? RequestColumnPresetApplyFunc { get; set; }

    private List<PresetSheetSnapshot>? _lastPresetApplySnapshots;

    private sealed record PresetSheetSnapshot(int SheetIndex, List<string> Headers, List<TableDataRow> Rows);
}

/// <summary>Satu baris pratinjau penerapan preset pada dialog (satu sheet).</summary>
public sealed class ColumnPresetSheetPreviewRow
{
    public string SheetName { get; init; } = "";
    public bool IsAllowed { get; init; }
    public string StatusText { get; init; } = "";
    public string SamplesText { get; init; } = "";
    public bool RequiresOverwrite { get; init; }
    public bool IsSelected { get; set; }

    public bool HasSamples => !string.IsNullOrWhiteSpace(SamplesText);
    public bool IsBlocked => !IsAllowed;
    public string StatusShort => IsAllowed
        ? LocalizationRuntime.Current?.GetString("workflowpresetmsg.preset.statusReady", "Ready") ?? "Ready"
        : LocalizationRuntime.Current?.GetString("workflowpresetmsg.preset.statusBlocked", "Blocked") ?? "Blocked";
}

/// <summary>Hasil dialog penerapan preset Atur Kolom.</summary>
public sealed class ColumnPresetApplyDialogResult
{
    public bool Confirmed { get; init; }
    public ColumnPreset? Preset { get; init; }
    public IReadOnlyList<string> SheetNames { get; init; } = Array.Empty<string>();
    public bool OverwriteAllowed { get; init; }
}
