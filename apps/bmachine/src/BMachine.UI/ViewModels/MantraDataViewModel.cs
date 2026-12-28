using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using BMachine.SDK;
using BMachine.UI.Models;
using BMachine.UI.Models.MantraData;
using BMachine.UI.Services;
using BMachine.UI.Services.MantraData;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;

public partial class MantraDataViewModel : ObservableObject
{
    private static string WorkflowText(string key, string fallback, params object[] args)
    {
        var language = LocalizationRuntime.Current;
        var text = language?.GetString(key, fallback) ?? fallback;
        return args.Length == 0
            ? text
            : string.Format(language?.CurrentLanguage ?? CultureInfo.GetCultureInfo("en-US"), text, args);
    }

    private static int ExtractLeadingFileNumber(string fileName)
    {
        var match = System.Text.RegularExpressions.Regex.Match(fileName ?? string.Empty, @"^\s*\(\s*(\d+)\s*\)");
        return match.Success && int.TryParse(match.Groups[1].Value, out var number) ? number : int.MaxValue;
    }

    private static readonly string[] NameHeaders =
    {
        "NAMA", "NAMA LENGKAP", "NAMA SISWA", "NAMA GURU", "NAMA PESERTA DIDIK", "STUDENT NAME"
    };

    private static bool IsPsdFile(string file) =>
        file.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) ||
        file.EndsWith(".psb", StringComparison.OrdinalIgnoreCase);

    private static bool IsPhotoDisplayFile(string file)
    {
        var ext = Path.GetExtension(file);
        return string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Photo inventory predicate per DATER format (Semua also accepts .psd as a photo source).</summary>
    private static bool IsPhotoFileForFormat(string file, PairPhotoFormat format)
    {
        var ext = Path.GetExtension(file);
        if (format == PairPhotoFormat.Png) return string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase);
        if (format == PairPhotoFormat.Jpg)
            return string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase);
        if (format == PairPhotoFormat.Psd) return string.Equals(ext, ".psd", StringComparison.OrdinalIgnoreCase);
        return string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".psd", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Recursive enumeration that never throws: an unreadable sub-folder stops the walk and
    /// whatever was collected so far is returned. Call from a background task, not the UI thread.
    /// </summary>
    private static List<string> EnumerateFilesSafe(string folder, Func<string, bool> predicate)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(folder)) return list;
        try
        {
            if (!Directory.Exists(folder)) return list;
            foreach (var file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
            {
                if (predicate(file)) list.Add(file);
            }
        }
        catch (Exception)
        {
            // Unauthorized / vanished folder: keep the files enumerated so far.
        }
        return list;
    }

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        try { return Path.GetFullPath(path); }
        catch (Exception) { return path; }
    }

    private readonly MantraDataSettings _settings;
    private readonly ExcelParserService _excelService;
    private readonly WordParserService _wordService;
    private readonly PhotoMatcherService _photoService;
    private readonly PhotoshopBridgeService _psBridge;
    private readonly DuxRenderService _duxRenderService = new();
    private readonly TransformService _transformService;
    private readonly LocalAIService _aiService;
    private readonly IDatabase? _database;

    public MantraDataSettings Settings => _settings;
    public TransformService TransformService => _transformService;
    public LocalAIService AiService => _aiService;

    [ObservableProperty]
    private string _masterPsdFolderPath = string.Empty;

    [ObservableProperty]
    private string _photoFolderPath = string.Empty;

    [ObservableProperty]
    private int _masterPsdFileCount;

    [ObservableProperty]
    private int _photoFileCount;

    /// <summary>Format foto yang dipakai saat memindai pasangan (Semua/PNG/JPG/PSD).</summary>
    [ObservableProperty]
    private PairPhotoFormat _photoFormat = PairPhotoFormat.Semua;

    public string MasterPsdStatus => string.IsNullOrWhiteSpace(MasterPsdFolderPath)
        ? WorkflowText("workflowops.status.process.psdFolderMissing", "No PSD folder selected")
        : WorkflowText("workflowops.status.process.psdFolderReady", "{0} PSD files ready", MasterPsdFileCount);

    public string PhotoFolderStatus => string.IsNullOrWhiteSpace(PhotoFolderPath)
        ? WorkflowText("workflowops.status.process.photoFolderMissing", "No photo folder selected")
        : WorkflowText("workflowops.status.process.photoFolderReady", "{0} JPG files", PhotoFileCount);

    // ---- Pairing scan state (folder counting + ScanPairingAsync coordination) ----
    private int _masterPsdCountVersion;
    private int _photoCountVersion;
    private int _pairingScanVersion;
    private bool _pairingScanRunning;
    private bool _pairingScanPending;
    private bool _hasScanResults;
    private List<string> _cachedPhotoFiles = new();
    private List<string> _cachedPsdFiles = new();

    partial void OnPhotoFormatChanged(PairPhotoFormat value)
    {
        QueuePairingScan();
    }

    public void SetMasterPsdFolder(string path) => SetMasterPsdFolderCore(path, triggerScan: true);

    private void SetMasterPsdFolderCore(string path, bool triggerScan)
    {
        var folder = path ?? string.Empty;
        MasterPsdFolderPath = folder;
        _settings.LastPsdFolder = folder;
        _settings.Save();

        var version = ++_masterPsdCountVersion;
        OnPropertyChanged(nameof(MasterPsdStatus));

        if (string.IsNullOrWhiteSpace(folder))
        {
            MasterPsdFileCount = 0;
            OnPropertyChanged(nameof(MasterPsdStatus));
        }
        else
        {
            // Recursive enumeration can sit on a network share for seconds: never on the UI thread.
            _ = CountFolderFilesAsync(folder, version, psdFolder: true, triggerAutoMatch: false);
        }

        if (triggerScan) QueuePairingScan();
    }

    public void SetPhotoFolder(string path)
    {
        var folder = path ?? string.Empty;
        PhotoFolderPath = folder;
        _settings.LastPhotoFolder = folder;
        _settings.Save();

        var version = ++_photoCountVersion;
        OnPropertyChanged(nameof(PhotoFolderStatus));

        if (string.IsNullOrWhiteSpace(folder))
        {
            PhotoFileCount = 0;
            OnPropertyChanged(nameof(PhotoFolderStatus));
        }
        else
        {
            _ = CountFolderFilesAsync(folder, version, psdFolder: false, triggerAutoMatch: true);
        }

        QueuePairingScan();
    }

    private async Task CountFolderFilesAsync(string folder, int version, bool psdFolder, bool triggerAutoMatch)
    {
        var count = await Task.Run(() =>
        {
            Func<string, bool> predicate = psdFolder ? IsPsdFile : IsPhotoDisplayFile;
            return EnumerateFilesSafe(folder, predicate).Count;
        });

        if (psdFolder)
        {
            if (version != _masterPsdCountVersion) return;
            if (!string.Equals(folder, MasterPsdFolderPath, StringComparison.OrdinalIgnoreCase)) return;
            MasterPsdFileCount = count;
            OnPropertyChanged(nameof(MasterPsdStatus));
            return;
        }

        if (version != _photoCountVersion) return;
        if (!string.Equals(folder, PhotoFolderPath, StringComparison.OrdinalIgnoreCase)) return;
        PhotoFileCount = count;
        OnPropertyChanged(nameof(PhotoFolderStatus));

        if (triggerAutoMatch && count > 0 && Rows.Count > 0)
        {
            // Pairing scan is the single source of photo matching; do not race it with legacy fuzzy auto-match.
            QueuePairingScan();
        }
    }

    /// <summary>
    /// Matching ulang seluruh baris terhadap folder foto aktif. Tidak memerlukan
    /// master PSD — hanya pasangkan nama baris ke file foto terbaik yang tersedia.
    /// </summary>
    public async Task AutoMatchPhotosAsync()
    {
        if (string.IsNullOrWhiteSpace(PhotoFolderPath) || Rows.Count == 0) return;
        if (!Directory.Exists(PhotoFolderPath)) return;

        IsLoading = true;
        StatusMessage = WorkflowText("workflowops.status.static.01", "Matching photos to the data…");

        var rowsSnapshot = Rows.ToList();
        var columnsSnapshot = Columns.ToList();
        var photoDir = PhotoFolderPath;

        // Baris yang sudah dipilih manual/terkonfirmasi atau dilewati tidak boleh ditimpa
        // auto-match, dan fotonya tidak boleh dipakai baris lain.
        var locked = new bool[rowsSnapshot.Count];
        var claimedPhotos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < rowsSnapshot.Count; i++)
        {
            var lockedRow = rowsSnapshot[i];
            locked[i] = lockedRow.IsPairingSkipped || lockedRow.IsPhotoManual || lockedRow.IsForced
                || lockedRow.Decision == MatchDecisionStatus.Confirmed;
            if (!locked[i]) continue;
            var lockedPath = lockedRow["_MATCHED_PHOTO_PATH"];
            if (!string.IsNullOrWhiteSpace(lockedPath)) claimedPhotos.Add(NormalizePath(lockedPath));
        }

        var results = await Task.Run(() =>
        {
            var photos = new List<string>();
            foreach (var photo in _photoService.CollectPhotosRecursive(photoDir))
            {
                if (!claimedPhotos.Contains(NormalizePath(photo))) photos.Add(photo);
            }
            int threshold = _settings.PhotoMatchThreshold;

            // 1. Ambil nama tiap baris + daftar kandidat foto berperingkat.
            var rowCandidates = new List<(string photo, int score)>[rowsSnapshot.Count];
            for (int i = 0; i < rowsSnapshot.Count; i++)
            {
                var row = rowsSnapshot[i];
                if (locked[i])
                {
                    rowCandidates[i] = new List<(string, int)>();
                    continue;
                }
                var name = string.Empty;
                foreach (var column in columnsSnapshot)
                {
                    if (!NameHeaders.Contains(column.Trim(), StringComparer.OrdinalIgnoreCase)) continue;
                    var value = row[column];
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        name = PhotoMatcherService.ExtractNameFromCell(value);
                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(name))
                {
                    rowCandidates[i] = new List<(string, int)>();
                    continue;
                }

                rowCandidates[i] = photos
                    .Select(f => (photo: f, score: PhotoMatcherService.Score(name, Path.GetFileNameWithoutExtension(f))))
                    .Where(x => x.score > 0)
                    .OrderByDescending(x => x.score)
                    .ThenBy(x => x.photo, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            // 2. Pemasangan 1:1 — satu file foto hanya boleh dipakai SATU baris.
            //    Semua pasangan diurutkan skor tertinggi dulu, sehingga baris yang
            //    benar-benar cocok (skor tinggi) yang memenangkan fotonya; baris lain
            //    tidak boleh menyerobot file yang sama.
            var allPairs = new List<(int idx, string photo, int score)>();
            for (int i = 0; i < rowCandidates.Length; i++)
                foreach (var c in rowCandidates[i])
                    allPairs.Add((i, c.photo, c.score));

            var assigned = new Dictionary<int, (string photo, int score)>();
            var usedPhotos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var photoWinner = new Dictionary<string, (int idx, int score)>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in allPairs.OrderByDescending(x => x.score).ThenBy(x => x.idx))
            {
                if (assigned.ContainsKey(p.idx) || usedPhotos.Contains(p.photo)) continue;
                assigned[p.idx] = (p.photo, p.score);
                usedPhotos.Add(p.photo);
                photoWinner[p.photo] = (p.idx, p.score);
            }

            // 3. Susun hasil akhir + klasifikasi status.
            //    - Menang & skor >= ambang  -> COCOK
            //    - Menang tapi skor < ambang -> PERLU REVIEW
            //    - Kalah dari baris lain yang skornya SERI untuk file terbaiknya
            //      (mis. dua data nama kembar) -> AMBIGU
            //    - Tidak dapat foto sama sekali -> TIDAK ADA (Belum Ada)
            var outResults = new List<(int idx, string path, string fileName, int score, bool matched, string status)>();
            for (int i = 0; i < rowsSnapshot.Count; i++)
            {
                if (locked[i]) continue;
                var top = rowCandidates[i].FirstOrDefault();

                if (!assigned.TryGetValue(i, out var a))
                {
                    // Kandidat terbaiknya dipakai baris lain dengan skor sama → ambig.
                    if (top.photo != null &&
                        photoWinner.TryGetValue(top.photo, out var w) && w.idx != i && w.score == top.score)
                        outResults.Add((i, string.Empty, "-", 0, false, "AMBIGU"));
                    else
                        outResults.Add((i, string.Empty, "-", 0, false, "TIDAK ADA"));
                    continue;
                }

                bool matched = a.score >= threshold;
                var status = matched ? "COCOK" : "PERLU REVIEW";
                outResults.Add((i, a.photo, Path.GetFileName(a.photo), a.score, matched, status));
            }

            return outResults;
        });

        foreach (var (idx, photoPath, fileName, score, matched, serviceStatus) in results)
        {
            var row = rowsSnapshot[idx];
            if (locked[idx]) continue;
            row.Values["_MATCHED_PHOTO_PATH"] = photoPath;
            row.MatchedPhoto = fileName;
            row.MatchScore = score;
            row.IsPhotoMatched = matched;

            row.MatchStatus = serviceStatus switch
            {
                "NAMA KOSONG" => WorkflowText("workflowops.status.photo.nameMissing", "Name is missing"),
                "TIDAK ADA" => WorkflowText("workflowops.status.photo.notFound", "No match found"),
                "PERLU REVIEW" => WorkflowText("workflowops.status.photo.review", "Needs review"),
                "AMBIGU" => WorkflowText("workflowops.status.photo.ambiguous", "Ambiguous"),
                "PERSIS" => WorkflowText("workflowops.status.photo.exact", "Exact match"),
                "COCOK" => WorkflowText("workflowops.status.photo.matched", "Matched"),
                _ => serviceStatus
            };
            row.MatchCandidate = fileName;
            row.NeedsConfirmation = !string.IsNullOrWhiteSpace(photoPath) && !matched;
            row.Decision = string.IsNullOrWhiteSpace(photoPath)
                ? MatchDecisionStatus.NotFound
                : string.Equals(serviceStatus, "AMBIGU", StringComparison.OrdinalIgnoreCase)
                    ? MatchDecisionStatus.Ambiguous
                    : matched
                        ? MatchDecisionStatus.Likely
                        : MatchDecisionStatus.Review;
            row.MatchNote = row.Decision switch
            {
                MatchDecisionStatus.NotFound => string.Empty,
                MatchDecisionStatus.Ambiguous => WorkflowText("workflowops.status.photo.noteAmbiguous", "More than one record has a similar name/photo"),
                MatchDecisionStatus.Likely => WorkflowText("workflowops.status.photo.noteAutoMatched", "Photo matched automatically"),
                _ => WorkflowText("workflowops.status.photo.noteConfirm", "Best candidate; confirmation required")
            };
            row.NotifyPhotoPreviewChanged();
        }


        MatchedPhotosCount = CountMatchedPhotos();
        RefreshPhotoStatusCounts();
        IsLoading = false;
        StatusMessage = MatchedPhotosCount > 0
            ? WorkflowText("workflowops.status.photo.summaryMatched", "{0} of {1} photos matched.", MatchedPhotosCount, Rows.Count)
            : WorkflowText("workflowops.status.photo.summaryNone", "No photos matched. Check the folder or choose a photo manually.");

        // Pairing state has to follow the freshly matched photos.
        QueuePairingScan();
    }


    [ObservableProperty]
    private string _currentFilePath = string.Empty;

    [ObservableProperty]
    private string _statusMessage = WorkflowText("workflowops.status.static.00", "Ready. Open a data file or drop a spreadsheet here.");

    [ObservableProperty]
    private bool _isLoading = false;

    [ObservableProperty]
    private string _searchFilter = string.Empty;

    /// <summary>Selected search scope: empty = all real data columns (+ row number), otherwise one column name.</summary>
    [ObservableProperty]
    private string _searchColumn = string.Empty;

    /// <summary>0 = all columns, N = Columns[N - 1]. Bound to the search scope ComboBox.</summary>
    [ObservableProperty]
    private int _searchColumnIndex = 0;

    /// <summary>Items for the search scope ComboBox; item 0 is the localized "All columns" label.</summary>
    public ObservableCollection<string> SearchColumnItems { get; } = new();

    private bool _updatingSearchColumns;

    [ObservableProperty]
    private int _totalRows = 0;

    // Filter cepat berdasarkan status pasangan foto (chip bar di atas tabel).
    [ObservableProperty]
    private string _photoStatusFilter = "SEMUA";

    [ObservableProperty]
    private int _reviewCount;
    [ObservableProperty]
    private int _gandaCount;
    [ObservableProperty]
    private int _cocokCount;
    [ObservableProperty]
    private int _belumCount;

    // DATER-style per-row pairing counters (single pass in RefreshPhotoStatusCounts).
    [ObservableProperty]
    private int _readyCount;
    [ObservableProperty]
    private int _manualCount;
    [ObservableProperty]
    private int _nameMismatchCount;
    [ObservableProperty]
    private int _bothMissingCount;
    [ObservableProperty]
    private int _photoMissingCount;
    [ObservableProperty]
    private int _psdMissingCount;
    [ObservableProperty]
    private int _duplicateCount;
    [ObservableProperty]
    private int _ambiguousFormatCount;
    [ObservableProperty]
    private int _countMismatchCount;
    [ObservableProperty]
    private int _fileMissingCount;
    [ObservableProperty]
    private int _emptyNameCount;
    [ObservableProperty]
    private int _skippedCount;

    /// <summary>Rows the pairing engine considers runnable: Ready + Manual (skipped rows never count).</summary>
    public int RunnableCount => ReadyCount + ManualCount;

    /// <summary>
    /// Klasifikasi status pasangan foto sebuah baris (legacy):
    /// COCOK / REVIEW / GANDA (ambigu) / BELUM / HILANG.
    /// Sumber utama adalah MatchDecisionStatus (Decision) yang diisi konsisten
    /// oleh jalur auto-match maupun Proses Photoshop.
    /// Existence comes from the pairing scan cache (PairingState.FileMissing) — this method
    /// runs inside the live filter pass for every row and must never touch the disk.
    /// </summary>
    private static string ClassifyPhotoStatus(TableDataRow row)
    {
        var path = row["_MATCHED_PHOTO_PATH"];
        if (string.IsNullOrWhiteSpace(path)) return "BELUM";
        if (row.PairingState == PairingRowState.FileMissing) return "HILANG";

        switch (row.Decision)
        {
            case MatchDecisionStatus.Conflict:
                return "GANDA";
            case MatchDecisionStatus.Ambiguous:
                return "GANDA";
            case MatchDecisionStatus.Confirmed:
            case MatchDecisionStatus.Likely:
                return "COCOK";
            case MatchDecisionStatus.Review:
                return "REVIEW";
            default:
                return row.IsPhotoMatched ? "COCOK" : "REVIEW";
        }
    }

    public void RefreshPhotoStatusCounts()
    {
        int ready = 0, manual = 0, nameMismatch = 0, bothMissing = 0, photoMissing = 0, psdMissing = 0,
            duplicate = 0, ambiguousFormat = 0, countMismatch = 0, fileMissing = 0, emptyName = 0, skipped = 0;
        int review = 0, ganda = 0, cocok = 0, belum = 0;

        foreach (var row in Rows)
        {
            var state = row.PairingState;
            if (state == PairingRowState.None)
            {
                // Row never evaluated by the pairing scan: legacy classification, cached existence.
                switch (ClassifyPhotoStatus(row))
                {
                    case "COCOK": cocok++; break;
                    case "GANDA": ganda++; break;
                    case "HILANG": fileMissing++; belum++; break;
                    case "REVIEW": review++; break;
                    default: belum++; break;
                }
                continue;
            }

            switch (state)
            {
                case PairingRowState.Ready:
                    ready++; cocok++; break;
                case PairingRowState.Manual:
                    manual++; cocok++; break;
                case PairingRowState.NameMismatch:
                    nameMismatch++; review++; break;
                case PairingRowState.MissingBoth:
                    bothMissing++; belum++; break;
                case PairingRowState.MissingPhoto:
                    photoMissing++; belum++; break;
                case PairingRowState.MissingPsd:
                    psdMissing++; belum++; break;
                case PairingRowState.DuplicateFile:
                    duplicate++; ganda++; break;
                case PairingRowState.AmbiguousFormat:
                    ambiguousFormat++; review++; break;
                case PairingRowState.CountMismatch:
                    countMismatch++; review++; break;
                case PairingRowState.FileMissing:
                    fileMissing++; belum++; break;
                case PairingRowState.EmptyName:
                    emptyName++; belum++; break;
                case PairingRowState.Skipped:
                    skipped++; break;
                case PairingRowState.NeedsTarget:
                    review++; break;
            }
        }

        ReadyCount = ready;
        ManualCount = manual;
        NameMismatchCount = nameMismatch;
        BothMissingCount = bothMissing;
        PhotoMissingCount = photoMissing;
        PsdMissingCount = psdMissing;
        DuplicateCount = duplicate;
        AmbiguousFormatCount = ambiguousFormat;
        CountMismatchCount = countMismatch;
        FileMissingCount = fileMissing;
        EmptyNameCount = emptyName;
        SkippedCount = skipped;

        ReviewCount = review;
        GandaCount = ganda;
        CocokCount = cocok;
        BelumCount = belum;
        OnPropertyChanged(nameof(RunnableCount));
    }

    private int CountMatchedPhotos() =>
        Rows.Count(r => !string.IsNullOrWhiteSpace(r["_MATCHED_PHOTO_PATH"]));

    [ObservableProperty]
    private int _matchedPhotosCount = 0;

    [ObservableProperty]
    private int _selectedRowCount = 0;

    [ObservableProperty]
    private DataJobKind _jobKind = DataJobKind.YearbookStudent;

    [ObservableProperty]
    private string _formulaText = string.Empty;

    [ObservableProperty]
    private bool _canUndo = false;
    [ObservableProperty]
    private bool _canRedo = false;

    [ObservableProperty]
    private bool _hasData = false;

    [ObservableProperty]
    private string _replaceText = string.Empty;

    [ObservableProperty]
    private bool _isAdvancedSearchOpen = false;

    // Multi-sheet support
    private List<SheetResult> _allSheets = new();
    private int _activeSheetIndex = -1;
    [ObservableProperty] private ObservableCollection<string> _sheetNames = new();
    [ObservableProperty] private int _currentSheetIndex = -1;

    // Callbacks for View to present dialogs
    public Func<Task<(string? PsdFolder, string? PhotoFolder, bool IsRevision, List<string> RevisionFields, bool UseDirectRender)>>? RequestProcessPsdDialogFunc { get; set; }
    public Func<string, string, Task>? RequestAlertFunc { get; set; }
    public Func<string, string, Task<bool>>? RequestConfirmFunc { get; set; }
    public Func<string, string, string, Task<(bool Confirmed, string Value)>>? RequestInputFunc { get; set; }
    public Func<IEnumerable<string>, string?, Task<(bool Confirmed, string Find, string Replace, string? TargetColumn, bool MatchCase)>>? RequestFindReplaceFunc { get; set; }
    public Func<IEnumerable<string>, string?, Task<(bool Confirmed, string Source, string Separator, string ColA, string ColB, bool DeleteSource)>>? RequestSplitColumnFunc { get; set; }
    public Func<IEnumerable<string>, IEnumerable<string>?, TableDataRow?, Task<(bool Confirmed, List<string> SelectedColumns, string MergeFormat, string Separator, string NewColumnName, bool DeleteSource)>>? RequestCustomMergeFunc { get; set; }
    public Func<List<string>, List<TableDataRow>, Task<TransformDialogResult>>? RequestTransformFunc { get; set; }
    public Func<List<DataCleaningSuggestion>, Task<CleanerDialogResult>>? RequestCleanerFunc { get; set; }
    public Func<TableDataRow, Task<string?>>? RequestManualPhotoFunc { get; set; }
    public Func<TableDataRow, Task<string?>>? RequestManualPsdFunc { get; set; }
    public Func<Task<string?>>? RequestMasterPsdFolderFunc { get; set; }
    public Func<Task<string?>>? RequestPhotoFolderFunc { get; set; }

    [RelayCommand]
    private async Task PickMasterPsdFolderAsync()
    {
        if (RequestMasterPsdFolderFunc == null) return;
        var path = await RequestMasterPsdFolderFunc();
        if (!string.IsNullOrWhiteSpace(path)) SetMasterPsdFolder(path);
    }

    [RelayCommand]
    private async Task PickPhotoFolderAsync()
    {
        if (RequestPhotoFolderFunc == null) return;
        var path = await RequestPhotoFolderFunc();
        if (!string.IsNullOrWhiteSpace(path)) SetPhotoFolder(path);
    }

    public ObservableCollection<string> Columns { get; } = new();
    public RangeObservableCollection<TableDataRow> Rows { get; } = new();
    public RangeObservableCollection<TableDataRow> FilteredRows { get; } = new();
    public Dictionary<string, string> ColumnFormulas { get; } = new(StringComparer.OrdinalIgnoreCase);

    // 150 ms -> one filter pass after typing settles; avoids clearing/refilling the grid per key.
    private static readonly TimeSpan LiveFilterDelay = TimeSpan.FromMilliseconds(150);
    private readonly UiDebouncedAction _liveFilterDebounce;

    public bool HasActiveFilter =>
        !string.IsNullOrWhiteSpace(SearchFilter)
        || !string.Equals(PhotoStatusFilter, "SEMUA", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<DataJobKind> JobKinds { get; } =
        Enum.GetValues<DataJobKind>().ToList();

    private readonly Stack<TableSnapshot> _undoStack = new();
    private readonly Stack<TableSnapshot> _redoStack = new();
    private const int MaxUndo = 30;
    private bool _skipUndo;
    private TableSnapshot? _transformPreviewBase;

    public MantraDataViewModel(IDatabase? database = null)
    {
        _database = database;
        _settings = MantraDataSettings.Load();
        _excelService = new ExcelParserService();
        _wordService = new WordParserService();
        _photoService = new PhotoMatcherService();
        _psBridge = new PhotoshopBridgeService(_settings);
        _transformService = new TransformService();
        _aiService = new LocalAIService { IsEnabled = _settings.AiEnabled };
        _liveFilterDebounce = new UiDebouncedAction(RefreshFilteredRows, LiveFilterDelay);

        Rows.CollectionChanged += (s, e) => {
            if (!_isBulkLoadingRows) RefreshFilteredRows();
        };
        Columns.CollectionChanged += (s, e) => RebuildSearchColumnItems();
        RebuildSearchColumnItems();
    }

    private bool _isBulkLoadingRows = false;

    public void SetManualPhotoMatch(TableDataRow row, string photoPath)
    {
        if (row == null || string.IsNullOrWhiteSpace(photoPath)) return;

        if (!File.Exists(photoPath))
        {
            StatusMessage = WorkflowText("workflowops.status.pairing.fileNotFound", "The chosen file was not found: {0}", Path.GetFileName(photoPath));
            return;
        }
        if (IsPhotoPathUsedByAnotherRow(row, photoPath))
        {
            RejectPairingAction(WorkflowText("workflowops.status.pairing.duplicatePhoto", "This photo is already used by another row. Clear or skip that row first."));
            return;
        }

        var fileName = Path.GetFileName(photoPath);
        row.MatchedPhoto = fileName;
        row.MatchScore = 1000;
        row.IsPhotoMatched = true;
        row.MatchStatus = WorkflowText("workflowops.status.photo.manual", "Selected manually");
        row.MatchNote = WorkflowText("workflowops.status.photo.noteManual", "Photo selected by the user");
        row.MatchCandidate = fileName;
        row.MatchReason = WorkflowText("workflowops.status.photo.reasonManual", "Manual confirmation");
        row.Confidence = 100;
        row.Decision = MatchDecisionStatus.Confirmed;
        row.IsForced = true;
        row.NeedsConfirmation = false;
        row.Values["_MATCHED_PHOTO_PATH"] = photoPath;
        row.IsPhotoManual = true;
        row.IsPairingSkipped = false;
        row.IsPairingSuggested = false;
        row.NotifyPhotoPreviewChanged();
        ReanalyzePairing();
    }

    public void SetManualPhotoMatch(string rowName, string photoPath)
    {
        var row = Rows.FirstOrDefault(r => string.Equals(r["Nama"], rowName, StringComparison.OrdinalIgnoreCase))
            ?? Rows.FirstOrDefault(r => NameHeaders.Any(header =>
                Columns.Contains(header) && string.Equals(r[header], rowName, StringComparison.OrdinalIgnoreCase)));
        if (row != null) SetManualPhotoMatch(row, photoPath);
    }

    /// <summary>Menyetujui foto kandidat yang sudah dipasangkan otomatis untuk baris ini,
    /// tanpa mengganti file. Menandai baris sebagai terkonfirmasi (COCOK).</summary>
    public void AcceptPhotoMatch(TableDataRow? row) => AcceptRowPairing(row);

    [RelayCommand]
    private void AcceptPhoto(TableDataRow? row) => AcceptPhotoMatch(row);

    [RelayCommand]
    private async Task SelectManualPhotoAsync(TableDataRow? row) => await PickRowPhotoAsync(row);

    // ---------------------------------------------------------------------
    // DATER-style per-row pairing actions
    // ---------------------------------------------------------------------

    /// <summary>DATER "✓ Gunakan": confirms the row's photo and/or PSD candidate as a manual choice.</summary>
    [RelayCommand]
    private void AcceptRowPairing(TableDataRow? row)
    {
        if (row == null) return;
        if (row.PairingState == PairingRowState.EmptyName)
        {
            StatusMessage = WorkflowText("workflowops.status.pairing.nothingToAccept", "There is no valid photo or PSD to confirm for this row.");
            return;
        }

        var photoPath = row["_MATCHED_PHOTO_PATH"] ?? string.Empty;
        var psdPath = !string.IsNullOrWhiteSpace(row.MatchedPsdPath) ? row.MatchedPsdPath : row["_MATCHED_PSD_PATH"] ?? string.Empty;

        var photoValid = !string.IsNullOrWhiteSpace(photoPath) && File.Exists(photoPath);
        var psdValid = !string.IsNullOrWhiteSpace(psdPath) && File.Exists(psdPath);

        if (!photoValid && !psdValid)
        {
            StatusMessage = WorkflowText("workflowops.status.pairing.nothingToAccept", "There is no valid photo or PSD to confirm for this row.");
            return;
        }
        if (photoValid && IsPhotoPathUsedByAnotherRow(row, photoPath))
        {
            RejectPairingAction(WorkflowText("workflowops.status.pairing.duplicatePhoto", "This photo is already used by another row. Clear or skip that row first."));
            return;
        }
        if (psdValid && IsPsdPathUsedByAnotherRow(row, psdPath))
        {
            RejectPairingAction(WorkflowText("workflowops.status.pairing.duplicatePsd", "This PSD is already used by another row. Clear or skip that row first."));
            return;
        }

        if (photoValid)
        {
            var fileName = Path.GetFileName(photoPath);
            row.Values["_MATCHED_PHOTO_PATH"] = photoPath;
            row.MatchedPhoto = fileName;
            row.MatchCandidate = fileName;
            row.MatchScore = row.MatchScore > 0 ? row.MatchScore : 1000;
            row.IsPhotoMatched = true;
            row.MatchStatus = WorkflowText("workflowops.status.photo.accepted", "Accepted");
            row.MatchNote = WorkflowText("workflowops.status.photo.noteAccepted", "Candidate photo approved by the user");
            row.MatchReason = WorkflowText("workflowops.status.photo.reasonManual", "Manual confirmation");
            row.Confidence = 100;
            row.Decision = MatchDecisionStatus.Confirmed;
            row.IsForced = true;
            row.NeedsConfirmation = false;
            row.IsPhotoManual = true;
        }
        if (psdValid)
        {
            var psdName = Path.GetFileName(psdPath);
            row.Values["_MATCHED_PSD_PATH"] = psdPath;
            row.Values["_MATCHED_PSD_FILE"] = psdName;
            row.MatchedPsdPath = psdPath;
            row.MatchedPsd = psdName;
            row.IsPsdManual = true;
        }

        row.IsPairingSuggested = false;
        row.IsPairingSkipped = false;
        row.NotifyPhotoPreviewChanged();
        ReanalyzePairing();
    }

    [RelayCommand]
    private async Task PickRowPhotoAsync(TableDataRow? row)
    {
        if (row == null || RequestManualPhotoFunc == null) return;
        var path = await RequestManualPhotoFunc(row);
        if (!string.IsNullOrWhiteSpace(path)) SetManualPhotoMatch(row, path);
    }

    [RelayCommand]
    private async Task PickRowPsdAsync(TableDataRow? row)
    {
        if (row == null || RequestManualPsdFunc == null) return;
        var path = await RequestManualPsdFunc(row);
        if (!string.IsNullOrWhiteSpace(path)) SetManualPsdMatch(row, path);
    }

    /// <summary>Chooses a PSD for one row (exists + duplicate guarded); never clears the photo side.</summary>
    public void SetManualPsdMatch(TableDataRow row, string psdPath)
    {
        if (row == null || string.IsNullOrWhiteSpace(psdPath)) return;

        if (!File.Exists(psdPath))
        {
            StatusMessage = WorkflowText("workflowops.status.pairing.fileNotFound", "The chosen file was not found: {0}", Path.GetFileName(psdPath));
            return;
        }
        if (IsPsdPathUsedByAnotherRow(row, psdPath))
        {
            RejectPairingAction(WorkflowText("workflowops.status.pairing.duplicatePsd", "This PSD is already used by another row. Clear or skip that row first."));
            return;
        }

        var psdName = Path.GetFileName(psdPath);
        row.Values["_MATCHED_PSD_PATH"] = psdPath;
        row.Values["_MATCHED_PSD_FILE"] = psdName;
        row.MatchedPsdPath = psdPath;
        row.MatchedPsd = psdName;
        row.IsPsdManual = true;
        row.IsPairingSkipped = false;
        row.NotifyPairingChanged();
        ReanalyzePairing();
    }

    /// <summary>Clears only the in-memory photo selection of a row; the file on disk is untouched.</summary>
    [RelayCommand]
    private void ClearRowPhoto(TableDataRow? row)
    {
        if (row == null) return;

        row.Values["_MATCHED_PHOTO_PATH"] = string.Empty;
        row.MatchedPhoto = "-";
        row.MatchScore = 0;
        row.IsPhotoMatched = false;
        row.MatchCandidate = string.Empty;
        row.MatchStatus = WorkflowText("workflowops.status.photo.notFound", "No match found");
        row.MatchNote = string.Empty;
        row.MatchReason = string.Empty;
        row.Confidence = 0;
        row.Decision = MatchDecisionStatus.NotFound;
        row.IsForced = false;
        row.NeedsConfirmation = false;
        row.IsPhotoManual = false;
        row.IsPairingSuggested = false;
        row.NotifyPhotoPreviewChanged();
        ReanalyzePairing();
    }

    /// <summary>Clears only the in-memory PSD selection of a row; the file on disk is untouched.</summary>
    [RelayCommand]
    private void ClearRowPsd(TableDataRow? row)
    {
        if (row == null) return;

        row.Values["_MATCHED_PSD_PATH"] = string.Empty;
        row.Values["_MATCHED_PSD_FILE"] = string.Empty;
        row.MatchedPsdPath = string.Empty;
        row.MatchedPsd = "-";
        row.IsPsdManual = false;
        row.NotifyPairingChanged();
        ReanalyzePairing();
    }

    /// <summary>Toggles the DATER "Lewati / Lanjutkan" skip overlay for one row.</summary>
    [RelayCommand]
    private void ToggleRowSkip(TableDataRow? row)
    {
        if (row == null) return;
        row.IsPairingSkipped = !row.IsPairingSkipped;
        row.NotifyPairingChanged();
        ReanalyzePairing();
    }

    private void RejectPairingAction(string message)
    {
        StatusMessage = message;
        if (RequestAlertFunc != null)
        {
            _ = RequestAlertFunc(WorkflowText("workflowops.dialogvm.pairingBlockedTitle", "Action blocked"), message);
        }
    }

    private bool IsPhotoPathUsedByAnotherRow(TableDataRow row, string photoPath)
    {
        var full = NormalizePath(photoPath);
        foreach (var other in Rows)
        {
            if (ReferenceEquals(other, row) || other.IsPairingSkipped) continue;
            var otherPath = other["_MATCHED_PHOTO_PATH"];
            if (string.IsNullOrWhiteSpace(otherPath)) continue;
            if (string.Equals(NormalizePath(otherPath), full, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private bool IsPsdPathUsedByAnotherRow(TableDataRow row, string psdPath)
    {
        var full = NormalizePath(psdPath);
        foreach (var other in Rows)
        {
            if (ReferenceEquals(other, row) || other.IsPairingSkipped) continue;
            var otherPath = !string.IsNullOrWhiteSpace(other.MatchedPsdPath) ? other.MatchedPsdPath : other["_MATCHED_PSD_PATH"];
            if (string.IsNullOrWhiteSpace(otherPath)) continue;
            if (string.Equals(NormalizePath(otherPath), full, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------------
    // Pairing scan / apply
    // ---------------------------------------------------------------------

    /// <summary>Queues a background pairing scan; requests that arrive while a scan runs are coalesced.</summary>
    public void QueuePairingScan()
    {
        _pairingScanVersion++; // invalidate any in-flight scan that used the previous folder/rows snapshot
        _pairingScanPending = true;
        if (_pairingScanRunning) return;
        _ = DrainPairingScansAsync();
    }

    private async Task DrainPairingScansAsync()
    {
        if (_pairingScanRunning) return;
        _pairingScanRunning = true;
        try
        {
            while (_pairingScanPending)
            {
                _pairingScanPending = false;
                await ScanPairingCoreAsync(_pairingScanVersion);
            }
        }
        finally
        {
            _pairingScanRunning = false;
        }
    }

    [RelayCommand]
    public async Task ScanPairingAsync()
    {
        _pairingScanVersion++;
        _pairingScanPending = false;
        await ScanPairingCoreAsync(_pairingScanVersion);
        if (_pairingScanPending && !_pairingScanRunning) QueuePairingScan();
    }

    private async Task ScanPairingCoreAsync(int version)
    {
        var rows = Rows.ToList();
        var columns = Columns.ToList();
        var photoDir = PhotoFolderPath;
        var psdDir = MasterPsdFolderPath;
        var format = PhotoFormat;

        try
        {
            var scan = await Task.Run(() =>
            {
                var photos = EnumerateFilesSafe(photoDir, f => IsPhotoFileForFormat(f, format));
                var psds = EnumerateFilesSafe(psdDir, IsPsdFile);
                var result = PairingStateService.Analyze(columns, rows, photos, psds, format);
                return (result, photos, psds);
            });

            // Stale-result guard: a newer scan (folder/format/rows change) started while this one ran.
            if (version != _pairingScanVersion) return;

            _cachedPhotoFiles = scan.photos;
            _cachedPsdFiles = scan.psds;
            _hasScanResults = true;
            ApplyPairingResult(scan.result);

            var runnable = RunnableCount;
            var skipped = SkippedCount;
            var attention = Math.Max(0, Rows.Count - runnable - skipped);
            StatusMessage = WorkflowText("workflowops.status.pairing.summary",
                "Pairing check: {0} ready, {1} need attention, {2} skipped.", runnable, attention, skipped);
        }
        catch (Exception ex)
        {
            StatusMessage = WorkflowText("workflowops.status.pairing.failed", "Pairing check failed: {0}", ex.Message);
        }
    }

    /// <summary>
    /// Copies a pairing scan result onto the rows, then refreshes counts + the filtered view once.
    /// Never raises per-row events in a loop: exactly one <see cref="TableDataRow.NotifyPairingChanged"/> per row.
    /// </summary>
    public void ApplyPairingResult(PairingScanResult? result)
    {
        if (result == null) return;

        var hasPhotoFolder = !string.IsNullOrWhiteSpace(PhotoFolderPath);
        var hasPsdFolder = !string.IsNullOrWhiteSpace(MasterPsdFolderPath);

        foreach (var update in result.Rows)
        {
            if (update == null || update.Row == null) continue;
            ApplyPairingRowUpdate(update.Row, update, hasPhotoFolder, hasPsdFolder);
        }

        MatchedPhotosCount = CountMatchedPhotos();
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    private void ApplyPairingRowUpdate(TableDataRow row, PairingRowUpdate update, bool hasPhotoFolder, bool hasPsdFolder)
    {
        // ---- Photo side ----
        var previousPhoto = row["_MATCHED_PHOTO_PATH"] ?? string.Empty;
        var photoPath = update.PhotoPath ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(photoPath))
        {
            var photoName = Path.GetFileName(photoPath);
            var samePhoto = string.Equals(previousPhoto, photoPath, StringComparison.OrdinalIgnoreCase);
            row.Values["_MATCHED_PHOTO_PATH"] = photoPath;
            row.MatchedPhoto = photoName;
            row.MatchCandidate = photoName;
            if (!samePhoto && !row.IsPhotoManual && !row.IsForced && row.Decision != MatchDecisionStatus.Confirmed)
            {
                // Legacy matching fields follow the newly resolved path; confirmed/manual fields are left alone.
                row.Decision = update.PhotoFileExists ? MatchDecisionStatus.Likely : MatchDecisionStatus.Review;
                row.MatchScore = 0;
                row.IsPhotoMatched = update.PhotoFileExists;
                row.NeedsConfirmation = !update.PhotoFileExists;
                row.MatchStatus = update.PhotoFileExists
                    ? WorkflowText("workflowops.status.photo.matched", "Matched")
                    : WorkflowText("workflowops.status.photo.review", "Needs review");
                row.MatchNote = update.PhotoFileExists
                    ? WorkflowText("workflowops.status.photo.noteAutoMatched", "Photo matched automatically")
                    : WorkflowText("workflowops.status.photo.noteConfirm", "Best candidate; confirmation required");
            }
        }
        else if (!string.IsNullOrWhiteSpace(previousPhoto) && (hasPhotoFolder || !File.Exists(previousPhoto)))
        {
            // Explicit clear: the scan resolved no photo for this row. Without a photo folder an
            // existing file on disk is kept so an unrelated scan never wipes a valid selection.
            row.Values["_MATCHED_PHOTO_PATH"] = string.Empty;
            row.MatchedPhoto = "-";
            row.MatchScore = 0;
            row.IsPhotoMatched = false;
            row.MatchCandidate = string.Empty;
            row.NeedsConfirmation = false;
            if (row.Decision is MatchDecisionStatus.Confirmed or MatchDecisionStatus.Likely
                or MatchDecisionStatus.Review or MatchDecisionStatus.Ambiguous or MatchDecisionStatus.Conflict)
            {
                row.Decision = MatchDecisionStatus.NotFound;
            }
            row.MatchStatus = WorkflowText("workflowops.status.photo.notFound", "No match found");
            row.MatchNote = string.Empty;
        }

        // ---- PSD side ----
        var psdPath = update.PsdPath ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(psdPath))
        {
            var psdName = Path.GetFileName(psdPath);
            row.Values["_MATCHED_PSD_PATH"] = psdPath;
            row.Values["_MATCHED_PSD_FILE"] = psdName;
            row.MatchedPsdPath = psdPath;
            row.MatchedPsd = psdName;
        }
        else
        {
            var hasChosenPsdPath = !string.IsNullOrWhiteSpace(row.MatchedPsdPath)
                || !string.IsNullOrWhiteSpace(row["_MATCHED_PSD_PATH"]);
            var hasFileNameOnly = string.IsNullOrWhiteSpace(row["_MATCHED_PSD_PATH"])
                && (!string.IsNullOrWhiteSpace(row["_MATCHED_PSD_FILE"])
                    || (!string.IsNullOrEmpty(row.MatchedPsd) && row.MatchedPsd != "-"));
            if (hasChosenPsdPath || (hasFileNameOnly && hasPsdFolder))
            {
                row.Values["_MATCHED_PSD_PATH"] = string.Empty;
                row.Values["_MATCHED_PSD_FILE"] = string.Empty;
                row.MatchedPsdPath = string.Empty;
                row.MatchedPsd = "-";
            }
        }

        // ---- Pairing state/flags ----
        row.IsPhotoManual = update.IsPhotoManual;
        row.IsPsdManual = update.IsPsdManual;
        row.IsPairingSkipped = update.IsSkipped;
        row.IsPairingSuggested = update.IsSuggested;
        row.PhotoFileExists = update.PhotoFileExists;
        row.PsdFileExists = update.PsdFileExists;
        row.PairingState = update.State;
        row.PairingDetailKey = update.DetailKey ?? string.Empty;
        row.PairingDetail = PairingDetailLabel(update.DetailKey ?? string.Empty);
        row.NotifyPairingChanged();
    }

    /// <summary>
    /// Re-runs the pairing analysis in memory against the last folder inventory (no disk enumeration)
    /// so manual/clear/skip actions update row state, counts and the filter immediately.
    /// </summary>
    private void ReanalyzePairing()
    {
        MatchedPhotosCount = CountMatchedPhotos();
        if (Rows.Count == 0)
        {
            RefreshPhotoStatusCounts();
            RefreshFilteredRows();
            return;
        }

        var foldersConfigured = !string.IsNullOrWhiteSpace(PhotoFolderPath) || !string.IsNullOrWhiteSpace(MasterPsdFolderPath);
        if (!_hasScanResults && foldersConfigured)
        {
            // Nothing inventoried yet: queue a real scan instead of judging rows against empty file lists.
            QueuePairingScan();
            return;
        }

        var result = PairingStateService.Analyze(Columns.ToList(), Rows.ToList(), _cachedPhotoFiles, _cachedPsdFiles, PhotoFormat);
        ApplyPairingResult(result);
    }

    // ---------------------------------------------------------------------
    // Labels (view + detail text)
    // ---------------------------------------------------------------------

    public string PairingStateLabel(PairingRowState state) => state switch
    {
        PairingRowState.Ready => WorkflowText("workflowops.view.pairStatusReady", "READY"),
        PairingRowState.Manual => WorkflowText("workflowops.view.pairStatusManual", "CHOSEN MANUALLY"),
        PairingRowState.Skipped => WorkflowText("workflowops.view.pairStatusSkipped", "SKIPPED"),
        PairingRowState.NameMismatch => WorkflowText("workflowops.view.pairStatusNameMismatch", "NAME DOESN'T MATCH"),
        PairingRowState.MissingBoth => WorkflowText("workflowops.view.pairStatusMissingBoth", "PHOTO + PSD MISSING"),
        PairingRowState.MissingPhoto => WorkflowText("workflowops.view.pairStatusMissingPhoto", "PHOTO MISSING"),
        PairingRowState.MissingPsd => WorkflowText("workflowops.view.pairStatusMissingPsd", "PSD MISSING"),
        PairingRowState.DuplicateFile => WorkflowText("workflowops.view.pairStatusDuplicate", "DUPLICATE — PICK FILES"),
        PairingRowState.AmbiguousFormat => WorkflowText("workflowops.view.pairStatusAmbiguousFormat", "PICK PHOTO FORMAT"),
        PairingRowState.CountMismatch => WorkflowText("workflowops.view.pairStatusCountMismatch", "COUNTS DIFFER"),
        PairingRowState.FileMissing => WorkflowText("workflowops.view.pairStatusFileMissing", "FILE NOT FOUND"),
        PairingRowState.EmptyName => WorkflowText("workflowops.view.pairStatusEmptyName", "NAME EMPTY"),
        PairingRowState.NeedsTarget => WorkflowText("workflowops.view.pairStatusNeedsTarget", "NEEDS TARGET"),
        _ => WorkflowText("workflowops.view.pairStatusNone", "NOT CHECKED"),
    };

    public string PairingDetailLabel(string key)
    {
        var token = (key ?? string.Empty).Trim();
        return token.ToLowerInvariant() switch
        {
            "emptyname" => WorkflowText("workflowops.view.pairDetailEmptyName", "Data name cannot be recognized."),
            "namemismatch" => WorkflowText("workflowops.view.pairDetailNameMismatch", "File name differs from the data. Check it, then press ✓ Use."),
            "missingboth" => WorkflowText("workflowops.view.pairDetailMissingBoth", "Photo and PSD have not been chosen."),
            "missingphoto" => WorkflowText("workflowops.view.pairDetailMissingPhoto", "Photo has not been chosen."),
            "missingpsd" => WorkflowText("workflowops.view.pairDetailMissingPsd", "PSD has not been chosen."),
            "duplicatefile" => WorkflowText("workflowops.view.pairDetailDuplicate", "Pick photo and PSD manually so duplicate names are not swapped."),
            "ambiguousformat" => WorkflowText("workflowops.view.pairDetailAmbiguousFormat", "More than one photo format for this name. Pick PNG/JPG/PSD or choose a photo for this row."),
            "countmismatch" => WorkflowText("workflowops.view.pairDetailCountMismatch", "Data, photo, and PSD counts differ."),
            "filemissing" => WorkflowText("workflowops.view.pairDetailFileMissing", "The chosen file is no longer at that path."),
            "ready" => WorkflowText("workflowops.view.pairDetailReady", "Data, photo, and PSD match."),
            "manual" => WorkflowText("workflowops.view.pairDetailManual", "Chosen files are ready. Click a file name to replace it or × to clear."),
            "skipped" => WorkflowText("workflowops.view.pairDetailSkipped", "Skipped for this session."),
            "needstarget" => WorkflowText("workflowops.view.pairDetailNeedsTarget", "Pick the photo target before continuing."),
            _ => string.Empty,
        };
    }

    public string PairingFilterLabel(string key)
    {
        var k = (key ?? string.Empty).Trim().ToUpperInvariant();
        return k switch
        {
            "" or "SEMUA" => WorkflowText("workflow.view.filterAll", "All"),
            "BISA_DIJALANKAN" => WorkflowText("workflow.view.filterRunnable", "Ready to run"),
            "NAMA_BELUM_COCOK" => WorkflowText("workflow.view.filterNameMismatch", "Name doesn't match"),
            "FOTO_PSD_HILANG" => WorkflowText("workflow.view.filterBothMissing", "No photo + PSD"),
            "FOTO_HILANG" => WorkflowText("workflow.view.filterPhotoMissing", "No photo"),
            "PSD_HILANG" => WorkflowText("workflow.view.filterPsdMissing", "No PSD"),
            "DUPLIKAT" => WorkflowText("workflow.view.filterDuplicate", "Duplicate — pick files"),
            "PILIH_FORMAT_FOTO" => WorkflowText("workflow.view.filterFormat", "Pick photo format"),
            "JUMLAH_BERBEDA" => WorkflowText("workflow.view.filterCountMismatch", "Counts differ"),
            "TIDAK_DITEMUKAN" => WorkflowText("workflow.view.filterFileMissing", "File not found"),
            "NAMA_KOSONG" => WorkflowText("workflow.view.filterEmptyName", "Name empty"),
            "DILEWATI" => WorkflowText("workflow.view.filterSkipped", "Skipped"),
            "DIPILIH_MANUAL" => WorkflowText("workflow.view.filterManual", "Chosen manually"),
            "GANDA" => WorkflowText("workflow.view.filterAmbiguous", "Ambiguous / duplicate"),
            "REVIEW" => WorkflowText("workflow.view.filterReview", "Needs review"),
            "COCOK" => WorkflowText("workflow.matched", "Matched"),
            "BELUM" => WorkflowText("workflow.view.filterMissing", "No photo"),
            _ => key ?? string.Empty,
        };
    }

    // ---------------------------------------------------------------------
    // Search column scope
    // ---------------------------------------------------------------------

    private void RebuildSearchColumnItems()
    {
        var items = new List<string>(Columns.Count + 1)
        {
            WorkflowText("workflow.view.searchAllColumns", "All columns")
        };
        items.AddRange(Columns);

        _updatingSearchColumns = true;
        try
        {
            var same = SearchColumnItems.Count == items.Count;
            if (same)
            {
                for (var i = 0; i < items.Count; i++)
                {
                    if (!string.Equals(SearchColumnItems[i], items[i], StringComparison.Ordinal))
                    {
                        same = false;
                        break;
                    }
                }
            }
            if (!same)
            {
                SearchColumnItems.Clear();
                foreach (var item in items) SearchColumnItems.Add(item);
            }

            // Keep the previously selected column when it still exists in the (new) column list.
            var index = 0;
            if (Columns.Count > 0 && !string.IsNullOrEmpty(_searchColumn))
            {
                var colIndex = Columns.IndexOf(_searchColumn);
                if (colIndex >= 0) index = colIndex + 1;
            }

            if (SearchColumnIndex != index)
            {
                _searchColumnIndex = index;
                OnPropertyChanged(nameof(SearchColumnIndex));
            }

            // While Columns is temporarily empty (Clear + refill) keep the remembered name so a
            // sheet switch can restore the selection once the columns are back.
            if (Columns.Count > 0)
            {
                var resolved = index > 0 ? Columns[index - 1] : string.Empty;
                if (!string.Equals(_searchColumn, resolved, StringComparison.Ordinal))
                {
                    _searchColumn = resolved;
                    OnPropertyChanged(nameof(SearchColumn));
                }
            }
        }
        finally
        {
            _updatingSearchColumns = false;
        }
    }

    partial void OnSearchColumnIndexChanged(int value)
    {
        if (_updatingSearchColumns) return;
        var idx = value;
        if (idx < 0 || idx > Columns.Count) idx = 0;
        if (idx != value)
        {
            SearchColumnIndex = idx;
            return;
        }

        var column = idx > 0 ? Columns[idx - 1] : string.Empty;
        if (!string.Equals(_searchColumn, column, StringComparison.Ordinal))
        {
            _searchColumn = column;
            OnPropertyChanged(nameof(SearchColumn));
        }
        RefreshFilteredRows();
    }

    partial void OnSearchColumnChanged(string value)
    {
        if (_updatingSearchColumns) return;
        var idx = 0;
        if (!string.IsNullOrWhiteSpace(value))
        {
            var colIndex = Columns.IndexOf(value);
            if (colIndex >= 0) idx = colIndex + 1;
        }
        if (SearchColumnIndex != idx)
        {
            _updatingSearchColumns = true;
            try { SearchColumnIndex = idx; }
            finally { _updatingSearchColumns = false; }
        }
        if (idx == 0 && !string.IsNullOrWhiteSpace(value))
        {
            _searchColumn = string.Empty;
            OnPropertyChanged(nameof(SearchColumn));
        }
        RefreshFilteredRows();
    }


    public void RefreshFilteredRows()
    {
        _liveFilterDebounce.Cancel();
        var term = (SearchFilter ?? string.Empty).Trim();
        var filter = PhotoStatusFilter ?? "SEMUA";
        var matched = new List<TableDataRow>(Rows.Count);

        foreach (var row in Rows)
        {
            if (filter != "SEMUA" && !RowMatchesPhotoFilter(row, filter)) continue;
            if (!string.IsNullOrEmpty(term) && !RowMatchesSearch(row, term)) continue;
            matched.Add(row);
        }

        // Avoid a full DataGrid reset when the visible row references did not change.
        if (FilteredRows.Count == matched.Count)
        {
            var unchanged = true;
            for (var i = 0; i < matched.Count; i++)
            {
                if (!ReferenceEquals(FilteredRows[i], matched[i]))
                {
                    unchanged = false;
                    break;
                }
            }
            if (unchanged) return;
        }

        // One Reset notification instead of Clear + N Add events per keystroke.
        FilteredRows.ReplaceAll(matched);
    }

    private bool RowMatchesSearch(TableDataRow row, string term)
    {
        var column = SearchColumn;
        if (!string.IsNullOrEmpty(column) && Columns.Contains(column))
        {
            // Single-column scope: only the selected real data column (never hidden "_" keys, never RowNumber).
            var cell = row[column];
            return !string.IsNullOrEmpty(cell)
                && cell.Contains(term, StringComparison.OrdinalIgnoreCase);
        }

        if (row.RowNumber.ToString(CultureInfo.InvariantCulture)
            .Contains(term, StringComparison.OrdinalIgnoreCase))
            return true;

        // All-columns scope: row number + every real data column only; hidden pairing keys
        // (_MATCHED_PHOTO_PATH, _MATCHED_PSD_FILE, ...) live in Values but are never searched.
        var columns = Columns;
        for (var i = 0; i < columns.Count; i++)
        {
            var val = row[columns[i]];
            if (!string.IsNullOrEmpty(val)
                && val.Contains(term, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Re-applies an active live filter after a two-way bound cell was edited.
    /// No-op when no search/photo filter is active.
    /// </summary>
    public void ScheduleFilterRefresh()
    {
        if (HasActiveFilter) _liveFilterDebounce.Schedule();
    }

    /// <summary>
    /// Filter key → row predicate. Uses only cached row state (PairingState + cached existence flags);
    /// no File.Exists in this pass. Rows not yet evaluated by a scan fall back to legacy classification.
    /// </summary>
    private static bool RowMatchesPhotoFilter(TableDataRow row, string filter)
    {
        var key = (filter ?? "SEMUA").Trim().ToUpperInvariant();
        if (key.Length == 0 || key == "SEMUA") return true;

        var state = row.PairingState;
        if (state == PairingRowState.None)
        {
            var legacy = ClassifyPhotoStatus(row);
            return key switch
            {
                "REVIEW" => legacy is "REVIEW" or "HILANG",
                "GANDA" => legacy == "GANDA",
                "COCOK" => legacy == "COCOK",
                "BELUM" => legacy == "BELUM",
                "BISA_DIJALANKAN" => legacy == "COCOK",
                "DUPLIKAT" => legacy == "GANDA",
                "TIDAK_DITEMUKAN" or "HILANG" => legacy == "HILANG",
                "DILEWATI" => row.IsPairingSkipped,
                "NAMA_BELUM_COCOK" => legacy == "REVIEW",
                "FOTO_PSD_HILANG" or "FOTO_HILANG" or "PSD_HILANG" or "NAMA_KOSONG" => legacy == "BELUM",
                "PILIH_FORMAT_FOTO" or "JUMLAH_BERBEDA" => false,
                _ => false,
            };
        }

        return key switch
        {
            "BISA_DIJALANKAN" => row.IsPairingRunnable,
            "DIPILIH_MANUAL" => state == PairingRowState.Manual,
            "NAMA_BELUM_COCOK" => state == PairingRowState.NameMismatch,
            "FOTO_PSD_HILANG" => state == PairingRowState.MissingBoth,
            "FOTO_HILANG" => state == PairingRowState.MissingPhoto,
            "PSD_HILANG" => state == PairingRowState.MissingPsd,
            "DUPLIKAT" => state == PairingRowState.DuplicateFile,
            "PILIH_FORMAT_FOTO" => state == PairingRowState.AmbiguousFormat,
            "JUMLAH_BERBEDA" => state == PairingRowState.CountMismatch,
            "TIDAK_DITEMUKAN" or "HILANG" => state == PairingRowState.FileMissing,
            "NAMA_KOSONG" => state == PairingRowState.EmptyName,
            "DILEWATI" => state == PairingRowState.Skipped,
            "REVIEW" => state is PairingRowState.NameMismatch or PairingRowState.AmbiguousFormat
                or PairingRowState.CountMismatch or PairingRowState.MissingBoth
                or PairingRowState.MissingPhoto or PairingRowState.MissingPsd
                or PairingRowState.FileMissing or PairingRowState.EmptyName
                or PairingRowState.NeedsTarget,
            "GANDA" => state == PairingRowState.DuplicateFile,
            "COCOK" => state is PairingRowState.Ready or PairingRowState.Manual,
            "BELUM" => state is PairingRowState.EmptyName or PairingRowState.MissingBoth
                or PairingRowState.MissingPhoto or PairingRowState.MissingPsd
                or PairingRowState.FileMissing,
            _ => false,
        };
    }

    partial void OnPhotoStatusFilterChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveFilter));
        RefreshFilteredRows();
    }

    partial void OnSearchFilterChanged(string value)
    {
        // Keep the TextBox binding immediate, but coalesce the expensive grid refresh.
        // Clearing the query applies at once so removing the last character feels instant.
        if (string.IsNullOrWhiteSpace(value))
            RefreshFilteredRows();
        else
            _liveFilterDebounce.Schedule();
    }

    partial void OnCurrentSheetIndexChanged(int value)
    {
        SwitchToSheet(value);
    }

    public void SwitchToSheet(int index)
    {
        if (index < 0 || index >= _allSheets.Count) return;
        if (index == _activeSheetIndex) return;

        if (_activeSheetIndex >= 0 && _activeSheetIndex < _allSheets.Count)
        {
            var previous = _allSheets[_activeSheetIndex];
            _allSheets[_activeSheetIndex] = previous with
            {
                Columns = Columns.ToList(),
                Rows = Rows.Select(CloneSheetRow).ToList()
            };
        }

        var target = _allSheets[index];

        PushUndo();
        ColumnFormulas.Clear();
        Columns.Clear();
        foreach (var c in target.Columns) Columns.Add(c);

        // RangeObservableCollection: Bulk replace (single notification)
        Rows.ReplaceAll(target.Rows.Select(CloneSheetRow));
        _activeSheetIndex = index;

        TotalRows = Rows.Count; HasData = Rows.Count > 0;
        StatusMessage = WorkflowText("workflowops.status.dynamic.17", "Displaying sheet: {0} ({1} rows)", target.Name, TotalRows);
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();

        if (!string.IsNullOrWhiteSpace(PhotoFolderPath) || !string.IsNullOrWhiteSpace(MasterPsdFolderPath))
        {
            QueuePairingScan();
        }
    }

    [RelayCommand]
    public void NextSheet()
    {
        if (SheetNames.Count == 0) return;
        CurrentSheetIndex = (CurrentSheetIndex + 1) % SheetNames.Count;
    }

    [RelayCommand]
    public void PreviousSheet()
    {
        if (SheetNames.Count == 0) return;
        CurrentSheetIndex = (CurrentSheetIndex - 1 + SheetNames.Count) % SheetNames.Count;
    }

    // Full row copy: keeps every legacy photo field AND every pairing-layer field so a
    // sheet switch / undo never drops pairing metadata.
    private static TableDataRow CloneSheetRow(TableDataRow source) => TableSnapshot.RowSnap.From(source).ToRow();

    public async Task LoadFileByPathAsync(string path)
    {
        if (!File.Exists(path)) return;
        if (IsLoading) return;

        IsLoading = true;
        StatusMessage = WorkflowText("workflowops.status.dynamic.18", "Reading {0}…", Path.GetFileName(path));

        try
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var parsed = await Task.Run(() =>
            {
                if (ext == ".docx") return _wordService.LoadWordDocx(path);
                if (ext is ".csv" or ".tsv" or ".txt") return _excelService.LoadDelimited(path);
                return _excelService.LoadExcel(path);
            });

            bool choseHeaderForUnrecognizedSheets = false;
            var uncertainSheets = ext == ".docx"
                ? new List<SheetResult>()
                : _excelService.GetAllSheets().Where(sheet => sheet.NeedsHeaderChoice).ToList();
            if (uncertainSheets.Count > 0 && RequestConfirmFunc != null)
            {
                var examples = string.Join("\n", uncertainSheets.Take(4).Select(sheet =>
                {
                    var first = sheet.SourceMatrix?.FirstOrDefault(row => row.Any(v => v != null && !string.IsNullOrWhiteSpace(v.ToString())));
                    var preview = first == null ? "" : string.Join(" | ", first.Take(5).Select(v => v?.ToString() ?? ""));
                    return $"• {sheet.Name}: {preview}";
                }));
                var decision = await RequestConfirmFunc(
                    WorkflowText("workflowops.dialogvm.unrecognizedHeadersTitle", "Headers need review"),
                    WorkflowText("workflowops.dialogvm.unrecognizedHeadersBody", "No recognizable headers were found on these sheets:\n{0}\n\nYes: use the first non-empty row as the header (it will not be included as data).\nNo: keep every row as data and use generic column names.", examples));
                if (decision)
                {
                    choseHeaderForUnrecognizedSheets = true;
                    _excelService.UseFirstNonEmptyRowAsHeaderForUnrecognizedSheets();
                }
            }

            PushUndo();
            ColumnFormulas.Clear();
            CurrentFilePath = path;
            _activeSheetIndex = -1;
            if (ext == ".docx")
            {
                _allSheets = new List<SheetResult>();
                SheetNames = new ObservableCollection<string>();
                CurrentSheetIndex = -1;
                Columns.Clear();
                foreach (var column in parsed.Columns) Columns.Add(column);
                _isBulkLoadingRows = true;
                Rows.ReplaceAll(parsed.Rows);
                _isBulkLoadingRows = false;
            }
            else
            {
                _allSheets = _excelService.GetAllSheets()
                    .GroupBy(sheet => sheet.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .ToList();
                SheetNames = new ObservableCollection<string>(_allSheets.Select(sheet => sheet.Name));
                CurrentSheetIndex = -1;
                if (SheetNames.Count > 0)
                {
                    CurrentSheetIndex = 0;
                    if (_activeSheetIndex != 0) SwitchToSheet(0);
                }
                else
                {
                    Columns.Clear();
                    Rows.Clear();
                }
            }

            TotalRows = Rows.Count;
            HasData = Rows.Count > 0;
            var reviewCount = _allSheets.Count(sheet => sheet.NeedsHeaderChoice);
            StatusMessage = WorkflowText("workflowops.status.dynamic.19", "Loaded {0} rows from {1}", TotalRows, Path.GetFileName(path));
            if (reviewCount > 0)
                StatusMessage += " " + WorkflowText("workflowops.status.dynamic.20", "Headers were not recognized on {0} sheets; all rows were kept with generic columns—review or rename the columns.", reviewCount);
            else if (choseHeaderForUnrecognizedSheets)
                StatusMessage += " " + WorkflowText("workflowops.status.dynamic.21", "The first row was used as the header as requested.");
            if (_allSheets.Any(sheet => sheet.Columns.Any(column => column.StartsWith("Catatan Impor", StringComparison.OrdinalIgnoreCase))))
                StatusMessage += " " + WorkflowText("workflowops.status.dynamic.22", "Text before the header was saved in the Import Notes column.");
            RefreshFilteredRows();
            RefreshPhotoStatusCounts();

            if (!string.IsNullOrWhiteSpace(PhotoFolderPath) || !string.IsNullOrWhiteSpace(MasterPsdFolderPath))
                QueuePairingScan();
        }
        catch (Exception ex)
        {
            StatusMessage = WorkflowText("workflowops.status.dynamic.23", "Failed to load file: {0}", ex.Message);
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.loadErrorTitle", "File load error"), WorkflowText("workflowops.dialogvm.loadErrorBody", "Could not open the file:\n{0}", ex.Message));
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task ExportDaterAsync()
    {
        if (Rows.Count == 0 || string.IsNullOrEmpty(CurrentFilePath))
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.noExportDataTitle", "No data to export"), WorkflowText("workflowops.dialogvm.noExportDataBody", "There is no table data to export yet."));
            return;
        }

        try
        {
            var sheets = _allSheets.ToList();
            if (sheets.Count == 0)
            {
                sheets.Add(new SheetResult("Sheet1", Columns.ToList(), Rows.Select(CloneSheetRow).ToList()));
            }
            else if (_activeSheetIndex >= 0 && _activeSheetIndex < sheets.Count)
            {
                // Flush the live active sheet (including edits not yet committed by a sheet switch)
                // before writing every sheet to DATER/<name>-DATER.xlsx.
                sheets[_activeSheetIndex] = sheets[_activeSheetIndex] with
                {
                    Columns = Columns.ToList(),
                    Rows = Rows.Select(CloneSheetRow).ToList()
                };
            }

            var outPath = _excelService.SaveToDater(CurrentFilePath, sheets);
            StatusMessage = WorkflowText("workflowops.status.dynamic.24", "Data exported to the DATER folder: {0}", Path.GetFileName(outPath));
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.exportDaterSuccessTitle", "DATER export complete"), WorkflowText("workflowops.dialogvm.exportDaterSuccessBody", "The export was saved to:\n{0}", outPath));
        }
        catch (Exception ex)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.exportDaterErrorTitle", "DATER export error"), WorkflowText("workflowops.dialogvm.exportDaterErrorBody", "Could not export to DATER: {0}", ex.Message));
        }
    }

    public async Task ExportToFormatAsync(string format, string savePath)
    {
        if (Rows.Count == 0) return;

        try
        {
            switch (format.ToLowerInvariant())
            {
                case "txt":
                    _excelService.ExportToTxt(savePath, Columns.ToList(), Rows.ToList());
                    break;
                case "csv":
                    _excelService.ExportToCsv(savePath, Columns.ToList(), Rows.ToList());
                    break;
                case "xlsx":
                    _excelService.ExportToXlsx(savePath, Columns.ToList(), Rows.ToList());
                    break;
            }
            StatusMessage = WorkflowText("workflowops.status.dynamic.25", "Export complete: {0}", Path.GetFileName(savePath));
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.exportSuccessTitle", "Export complete"), WorkflowText("workflowops.dialogvm.exportSuccessBody", "The data was exported to:\n{0}", savePath));
        }
        catch (Exception ex)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.exportErrorTitle", "Export error"), WorkflowText("workflowops.dialogvm.exportErrorBody", "Could not export the data:\n{0}", ex.Message));
        }
    }

    public void ApplyTitleCase(IEnumerable<TableDataRow> selectedRows, string? targetColumn = null)
    {
        var list = selectedRows.ToList();
        if (list.Count == 0) return;

        PushUndo();
        foreach (var row in list)
        {
            if (!string.IsNullOrEmpty(targetColumn))
            {
                row[targetColumn] = ExcelParserService.ToTitleCase(row[targetColumn]);
            }
            else
            {
                foreach (var col in Columns)
                {
                    row[col] = ExcelParserService.ToTitleCase(row[col]);
                }
            }
        }
        StatusMessage = WorkflowText("workflowops.status.dynamic.26", "Converting {0} rows to title case.", list.Count);
    }

    public void TransformCells(IEnumerable<(TableDataRow Row, string Column)> cells, Func<string, string, string> transform, string doneMessage)
    {
        var list = cells.Where(c => !string.IsNullOrEmpty(c.Column) && Columns.Contains(c.Column)).ToList();
        if (list.Count == 0) return;

        PushUndo();
        foreach (var (row, col) in list)
            row[col] = transform(col, row[col] ?? string.Empty);

        StatusMessage = doneMessage;
        RefreshFilteredRows();
    }

    public void SmartCleanCells(IEnumerable<(TableDataRow Row, string Column)> cells)
    {
        var list = cells.ToList();
        TransformCells(list, (col, val) => YearbookLayoutService.SmartClean(col, val),
            $"Rapikan otomatis: {list.Count} sel disesuaikan untuk buku tahunan / ID card.");
    }

    public void CleanupSchoolData()
    {
        if (Rows.Count == 0)
        {
            StatusMessage = WorkflowText("workflowops.status.static.02", "There is no data to clean up yet.");
            return;
        }

        PushUndo();
        string mappingWarning = string.Empty;
        _skipUndo = true;
        try
        {
            if (Columns.Count > 0)
            {
                ApplyJobLayout();
                if (StatusMessage.Contains("sumber dengan nilai bertentangan", StringComparison.OrdinalIgnoreCase) ||
                    StatusMessage.Contains("Header gabungan", StringComparison.OrdinalIgnoreCase))
                    mappingWarning = StatusMessage;
            }

            foreach (var row in Rows)
            {
                foreach (var col in Columns.ToList())
                    row[col] = YearbookLayoutService.SmartClean(col, row[col]);
            }

            var ttl = FindCanonical("TTL");
            var tempat = FindCanonical("TEMPAT LAHIR");
            bool yearbook = JobKind is DataJobKind.YearbookStudent or DataJobKind.YearbookTeacher;
            if (yearbook && ttl != null)
            {
                int withTtl = Rows.Count(r => !string.IsNullOrWhiteSpace(r[ttl]));
                int missingPlace = Rows.Count(r =>
                    !string.IsNullOrWhiteSpace(r[ttl]) &&
                    (tempat == null || string.IsNullOrWhiteSpace(r[tempat])));
                if (withTtl > 0 && missingPlace >= Math.Max(1, withTtl / 4))
                    SplitTtlColumn(ttl);
            }

            if (yearbook && FindCanonical("TEMPAT LAHIR") != null && FindCanonical("TGL LAHIR") != null)
                BuildTtlFromParts();

            var no = FindCanonical("NO");
            if (no != null && Rows.All(r => string.IsNullOrWhiteSpace(r[no])))
                FillNumberSeries(no, Rows.ToList());
        }
        finally
        {
            _skipUndo = false;
        }

        StatusMessage = WorkflowText("workflowops.status.dynamic.27", "All data was cleaned up for {0}.", DataJobKindInfo.Label(JobKind)) +
            (mappingWarning.Length > 0 ? $" {mappingWarning}" : string.Empty);
        RefreshFilteredRows();
    }

    private string? FindCanonical(string canonical) =>
        Columns.FirstOrDefault(c => YearbookLayoutService.CanonicalName(c) == canonical);

    public QuickTransformResult ExpandGenderLabelsColumn(string targetColumn) =>
        ApplyQuickTransform(targetColumn, QuickTransformService.NormalizeGenderValue, "Jenis kelamin");

    public QuickTransformResult FormatIndonesianDateColumn(string targetColumn) =>
        ApplyQuickTransform(targetColumn, QuickTransformService.FormatIndonesianDateValue, "Tanggal Indonesia");

    private QuickTransformResult ApplyQuickTransform(
        string targetColumn,
        Func<string?, string?> transform,
        string label)
    {
        if (string.IsNullOrWhiteSpace(targetColumn) || !Columns.Contains(targetColumn))
        {
            StatusMessage = WorkflowText("workflowops.status.static.03", "Choose a target column for the transformation first.");
            return new QuickTransformResult(0, 0);
        }

        var updates = new List<(TableDataRow Row, string Value)>();
        var skipped = 0;
        foreach (var row in Rows)
        {
            var original = row[targetColumn];
            var converted = transform(original);
            if (converted != null && !string.Equals(original, converted, StringComparison.Ordinal))
                updates.Add((row, converted));
            else
                skipped++;
        }

        if (updates.Count > 0)
        {
            PushUndo();
            foreach (var (row, value) in updates)
                row[targetColumn] = value;
        }

        StatusMessage = WorkflowText("workflowops.status.dynamic.28", "{0} ({1}): {2} changed, {3} skipped (empty/no match).", label, targetColumn, updates.Count, skipped);
        return new QuickTransformResult(updates.Count, skipped);
    }

    public void ApplyDateFormat(IEnumerable<TableDataRow> selectedRows, string targetColumn, string formatType = "Full")
    {
        var list = selectedRows.ToList();
        if (list.Count == 0 || string.IsNullOrEmpty(targetColumn)) return;

        PushUndo();
        foreach (var row in list)
        {
            row[targetColumn] = ExcelParserService.FormatIndonesianDate(row[targetColumn], formatType);
        }
        StatusMessage = WorkflowText("workflowops.status.dynamic.29", "Date format ({0}) applied to column {1}.", formatType, targetColumn);
    }

    public void ApplyPhonePrefix(IEnumerable<TableDataRow> selectedRows, string targetColumn)
    {
        var list = selectedRows.ToList();
        if (list.Count == 0 || string.IsNullOrEmpty(targetColumn)) return;

        PushUndo();
        foreach (var row in list)
            row[targetColumn] = YearbookLayoutService.CleanPhone(row[targetColumn]);
        StatusMessage = WorkflowText("workflowops.status.dynamic.30", "Phone numbers cleaned in column {0}.", targetColumn);
    }

    public void CustomMergeColumns(IReadOnlyList<string> cols, string mergeFormat, string separator, string newColName, bool deleteSource = true)
    {
        if (cols == null || cols.Count < 2 || string.IsNullOrWhiteSpace(newColName)) return;

        PushUndo();

        int firstIdx = cols.Select(c => Columns.IndexOf(c)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
        bool isTemplate = mergeFormat != "separator" && mergeFormat.Contains("{A}");

        foreach (var row in Rows)
        {
            var values = cols.Select(c => row[c]?.Trim() ?? string.Empty).ToList();

            string merged;
            if (isTemplate && cols.Count == 2)
            {
                var a = values[0];
                var b = values[1];
                if (string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b))
                    merged = string.Empty;
                else if (string.IsNullOrEmpty(a))
                    merged = b;
                else if (string.IsNullOrEmpty(b))
                    merged = a;
                else
                    merged = mergeFormat.Replace("{A}", a).Replace("{B}", b);
            }
            else
            {
                var nonEmpty = values.Where(v => !string.IsNullOrEmpty(v)).ToList();
                merged = string.Join(separator, nonEmpty);
            }

            row[newColName] = merged;
        }

        if (deleteSource)
        {
            foreach (var col in cols)
            {
                if (col != newColName)
                {
                    DeleteColumnInternal(col);
                }
            }
        }

        if (!Columns.Contains(newColName))
        {
            if (firstIdx >= 0 && firstIdx <= Columns.Count)
                Columns.Insert(firstIdx, newColName);
            else
                Columns.Add(newColName);
        }

        var srcLabel = string.Join(" + ", cols);
        StatusMessage = WorkflowText("workflowops.status.dynamic.31", "Column '{0}' was merged from: {1}.", newColName, srcLabel);
        RefreshFilteredRows();
    }

    [RelayCommand]
    public async Task OpenTransformDialog()
    {
        if (Rows.Count == 0 || Columns.Count == 0)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.noTransformDataTitle", "No data"), WorkflowText("workflowops.dialogvm.noTransformDataBody", "There is no data to transform. Open a file first."));
            return;
        }

        if (RequestTransformFunc == null) return;

        var result = await RequestTransformFunc(Columns.ToList(), Rows.ToList());
        if (!result.Confirmed)
        {
            RestoreTransformPreview();
            return;
        }

        List<string> baseHeaders;
        List<TableDataRow> baseRows;
        if (_transformPreviewBase != null)
        {
            (baseHeaders, baseRows) = SnapshotToTable(_transformPreviewBase);
            CommitTransformPreview();
        }
        else
        {
            baseHeaders = Columns.ToList();
            baseRows = Rows.ToList();
            PushUndo();
        }

        try
        {
            var (newHeaders, newRows) = _transformService.BuildLayerSheet(
                baseHeaders,
                baseRows,
                result.Layers);
            ReplaceTable(newHeaders, newRows);
            var names = string.Join(", ", result.Layers.Select(l => l.Name));
            StatusMessage = WorkflowText("workflowops.status.dynamic.32", "Result columns applied: {0}. {1} result rows.", names, newRows.Count);
        }
        catch (Exception ex)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.transformErrorTitle", "Transformation error"), WorkflowText("workflowops.dialogvm.transformErrorBody", "The transformation failed: {0}", ex.Message));
        }
    }

    [RelayCommand]
    public async Task OpenCleanerDialog()
    {
        if (Rows.Count == 0)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.noCleanupDataTitle", "No data"), WorkflowText("workflowops.dialogvm.noCleanupDataBody", "There is no data to clean up. Open a file first."));
            return;
        }

        if (RequestCleanerFunc == null) return;

        var suggestions = DataCleanerService.AnalyzeSheet(Columns.ToList(), Rows.ToList());
        var merged = new List<DataCleaningSuggestion>(suggestions);

        if (Settings.AiEnabled &&
            !string.IsNullOrWhiteSpace(Settings.AiEndpoint) &&
            !string.IsNullOrWhiteSpace(Settings.AiModel))
        {
            try
            {
                var sample = Rows.Take(20)
                    .Select(r => Columns.Select(c => r[c] ?? "").ToList())
                    .ToList();
                var ai = await AiService.AnalyzeCleanupSuggestionsAsync(
                    Columns.ToList(), sample, Settings.AiProvider, Settings.AiEndpoint, Settings.AiApiKey, Settings.AiModel);
                if (ai.Count > 0)
                {
                    var existing = new HashSet<string>(
                        merged.Select(s => s.Code), StringComparer.OrdinalIgnoreCase);
                    foreach (var s in ai)
                    {
                        if (existing.Add(s.Code))
                            merged.Add(s);
                    }
                }
            }
            catch
            {
                // AI tidak tersedia; lanjut dengan rekomendasi automatis saja.
            }
        }

        var result = await RequestCleanerFunc(merged);
        if (!result.Applied || result.SelectedCodes.Count == 0) return;

        PushUndo();

        try
        {
            DataCleanerService.ApplySuggestions(Columns, Rows, result.SelectedCodes);

            int num = 1;
            foreach (var r in Rows)
                r.RowNumber = num++;

            TotalRows = Rows.Count; HasData = Rows.Count > 0;
            StatusMessage = WorkflowText("workflowops.status.dynamic.33", "Data cleanup applied: {0} actions.", result.SelectedCodes.Count);
            RefreshFilteredRows();
        }
        catch (Exception ex)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.cleanupErrorTitle", "Cleanup error"), WorkflowText("workflowops.dialogvm.cleanupErrorBody", "Cleanup failed: {0}", ex.Message));
        }
    }

    private void ReplaceTable(List<string> newHeaders, List<TableDataRow> newRows)
    {
        ColumnFormulas.Clear();

        Columns.Clear();
        foreach (var h in newHeaders) Columns.Add(h);

        // RangeObservableCollection: Bulk replace (single notification)
        Rows.ReplaceAll(newRows);
        _hasScanResults = false;
        _pairingScanVersion++; // in-flight scan results reference the old row objects

        TotalRows = Rows.Count;
        HasData = Rows.Count > 0;
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    public void ApplyTransformPreview(IReadOnlyList<string> headers, IReadOnlyList<LayerTransformSpec> specs)
    {
        if (_transformPreviewBase == null)
            _transformPreviewBase = TableSnapshot.Capture(Columns, Rows, ColumnFormulas);

        if (specs.Count == 0) return;

        try
        {
            var (baseHeaders, baseRows) = SnapshotToTable(_transformPreviewBase);
            var (newHeaders, newRows) = _transformService.BuildLayerSheet(
                baseHeaders,
                baseRows,
                specs.ToList());
            ReplaceTable(newHeaders, newRows);
        }
        catch (Exception)
        {
            // Spesifikasi belum lengkap saat mengetik — biarkan preview terakhir yang valid.
        }
    }

    public void CommitTransformPreview()
    {
        if (_transformPreviewBase == null) return;

        _undoStack.Push(_transformPreviewBase);
        if (_undoStack.Count > MaxUndo)
        {
            var keep = _undoStack.Take(MaxUndo).Reverse().ToList();
            _undoStack.Clear();
            foreach (var s in keep)
                _undoStack.Push(s);
        }
        _redoStack.Clear();
        CanRedo = false;
        CanUndo = _undoStack.Count > 0;
        _transformPreviewBase = null;
    }

    public void RestoreTransformPreview()
    {
        if (_transformPreviewBase == null) return;

        _transformPreviewBase.Restore(Columns, Rows, ColumnFormulas);
        _transformPreviewBase = null;
        TotalRows = Rows.Count;
        HasData = Rows.Count > 0;
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    private static (List<string> Headers, List<TableDataRow> Rows) SnapshotToTable(TableSnapshot snapshot)
    {
        var rows = snapshot.Rows.Select(s => s.ToRow()).ToList();
        return (snapshot.Columns.ToList(), rows);
    }

    public void InsertColumn(string newColName, int targetIndex = -1)
    {
        if (string.IsNullOrWhiteSpace(newColName)) return;

        if (Columns.Contains(newColName))
        {
            if (RequestAlertFunc != null)
                _ = RequestAlertFunc(WorkflowText("workflowops.dialogvm.duplicateColumnTitle", "Column already exists"), WorkflowText("workflowops.dialogvm.duplicateColumnBody", "A column named '{0}' already exists.", newColName));
            return;
        }

        PushUndo();

        if (targetIndex >= 0 && targetIndex <= Columns.Count)
        {
            Columns.Insert(targetIndex, newColName);
        }
        else
        {
            Columns.Add(newColName);
        }

        foreach (var row in Rows)
        {
            row[newColName] = string.Empty;
        }

        StatusMessage = WorkflowText("workflowops.status.dynamic.34", "Column '{0}' added.", newColName);
    }

    public void MoveColumn(string colName, int direction)
    {
        if (string.IsNullOrEmpty(colName)) return;
        int curIdx = Columns.IndexOf(colName);
        if (curIdx == -1) return;

        int newIdx = curIdx + direction;
        if (newIdx < 0 || newIdx >= Columns.Count) return;

        PushUndo();
        Columns.Move(curIdx, newIdx);
        StatusMessage = WorkflowText("workflowops.status.dynamic.35", "Column '{0}' moved to position {1}.", colName, newIdx + 1);
    }

    public void ReorderColumns(IEnumerable<string> newOrder)
    {
        var list = newOrder.Where(c => Columns.Contains(c)).ToList();
        if (list.Count != Columns.Count) return;

        bool changed = false;
        for (int i = 0; i < list.Count; i++)
        {
            if (Columns[i] != list[i])
            {
                changed = true;
                break;
            }
        }
        if (!changed) return;

        PushUndo();
        for (int i = 0; i < list.Count; i++)
        {
            int oldIdx = Columns.IndexOf(list[i]);
            if (oldIdx != i)
            {
                Columns.Move(oldIdx, i);
            }
        }
    }

    public void RenameColumn(string oldName, string newName)
    {
        if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName) || oldName == newName) return;

        PushUndo();
        int idx = Columns.IndexOf(oldName);
        if (idx == -1) return;

        Columns[idx] = newName;

        foreach (var row in Rows)
        {
            var val = row[oldName];
            row.Values.Remove(oldName);
            row[newName] = val;
        }

        StatusMessage = WorkflowText("workflowops.status.dynamic.36", "Column '{0}' renamed to '{1}'.", oldName, newName);
    }

    public void DeleteColumn(string colName)
    {
        if (string.IsNullOrWhiteSpace(colName) || !Columns.Contains(colName)) return;

        PushUndo();
        Columns.Remove(colName);
        ColumnFormulas.Remove(colName);
        foreach (var row in Rows)
        {
            row.Values.Remove(colName);
        }

        StatusMessage = WorkflowText("workflowops.status.dynamic.37", "Column '{0}' deleted.", colName);
    }

    public void SetRowHighlight(IEnumerable<TableDataRow> selectedRows, string colorHex)
    {
        var list = selectedRows.ToList();
        foreach (var row in list)
        {
            row.TagColor = colorHex;
        }
        StatusMessage = WorkflowText("workflowops.status.dynamic.38", "Color highlight applied to {0} rows.", list.Count);
    }

    public void ClearRowHighlight(IEnumerable<TableDataRow> selectedRows)
    {
        var list = selectedRows.ToList();
        foreach (var row in list)
        {
            row.TagColor = "#00000000";
        }
        StatusMessage = WorkflowText("workflowops.status.dynamic.39", "Color highlights cleared from {0} rows.", list.Count);
    }

    public void DeleteRows(IEnumerable<TableDataRow> selectedRows)
    {
        var list = selectedRows.ToList();
        if (list.Count == 0) return;

        PushUndo();
        foreach (var r in list)
        {
            Rows.Remove(r);
        }

        int num = 1;
        foreach (var r in Rows)
        {
            r.RowNumber = num++;
        }

        TotalRows = Rows.Count; HasData = Rows.Count > 0;
        StatusMessage = WorkflowText("workflowops.status.dynamic.40", "{0} rows deleted from the table.", list.Count);
        MatchedPhotosCount = CountMatchedPhotos();
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    [RelayCommand]
    public async Task ProcessPhotoshopAsync()
    {
        if (Rows.Count == 0)
        {
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.emptyTableTitle", "No data"), WorkflowText("workflowops.dialogvm.emptyTableBody", "The table is empty."));
            return;
        }

        string psdDir = string.Empty;
        string photoDir = string.Empty;
        bool isRevision = false;
        bool useDirectRender = false;
        List<string> revisionFields = new();

        if (RequestProcessPsdDialogFunc != null)
        {
            var res = await RequestProcessPsdDialogFunc();
            if (string.IsNullOrEmpty(res.PsdFolder))
                return;

            psdDir = res.PsdFolder;
            isRevision = res.IsRevision;
            useDirectRender = res.UseDirectRender;
            revisionFields = res.RevisionFields ?? new List<string>();

            if (isRevision)
            {
                if (revisionFields.Count == 0)
                    return;
            }
            else
            {
                if (string.IsNullOrEmpty(res.PhotoFolder))
                    return;
                photoDir = res.PhotoFolder;
            }
        }

        if (string.IsNullOrEmpty(psdDir))
            return;

        _settings.LastPsdFolder = psdDir;
        if (!isRevision)
        {
            _settings.LastPhotoFolder = photoDir;
        }
        _settings.Save();

        if (!isRevision && useDirectRender)
        {
            await ProcessDirectRenderAsync(psdDir, photoDir);
            return;
        }

        IsLoading = true;
        StatusMessage = isRevision
            ? "Menganalisis template PSD untuk revisi..."
            : "Menganalisis template PSD dan mencocokkan foto...";


        // Ukuran kesiapan PSD-driven (dihitung di bawah, dipakai oleh pesan konfirmasi
        // dan pesan hasil agar konsisten — proses Photoshop berjalan per template PSD).
        int psdReady = 0;
        int psdTotal = 0;
        if (!isRevision)
        {
            // Snapshot Rows ke list lokal agar aman diakses dari background thread
            var rowsSnapshot = Rows.ToList();
            var columnsSnapshot = Columns.ToList();

            // Semua kalkulasi matching di background thread — JANGAN set ObservableProperty dari sini
                var matchResults = await Task.Run(() =>
            {
                var photos = _photoService.CollectPhotosRecursive(photoDir);
                var psdFiles = Directory.Exists(psdDir)
                    ? Directory.EnumerateFiles(psdDir, "*.*", SearchOption.AllDirectories)
                        .Where(p => p.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) ||
                                    p.EndsWith(".psb", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(p => ExtractLeadingFileNumber(Path.GetFileName(p)))
                        .ThenBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
                        .ToList()
                    : new List<string>();

                int matchCount = 0;
                    var results = new List<(int idx, string matchedPhoto, int matchScore, bool isPassed, string matchedPhotoPath, string status, string note, string candidate, MatchDecisionStatus decision)>(rowsSnapshot.Count);

                string ExtractRowName(TableDataRow r)
                {
                    foreach (var column in columnsSnapshot)
                    {
                        if (!NameHeaders.Contains(column.Trim(), StringComparer.OrdinalIgnoreCase)) continue;
                        var value = r[column];
                        if (!string.IsNullOrWhiteSpace(value))
                            return PhotoMatcherService.ExtractNameFromCell(value);
                    }
                    return string.Empty;
                }

                // PSD manual/terkonfirmasi yang masih ada dan berada di folder PSD yang dipilih:
                // jangan ditimpa heuristik, dan file-nya tidak boleh diberikan ke baris lain.
                // (JSX mencocokkan _MATCHED_PSD_FILE di dalam psd_dir, jadi hanya pilihan dari folder ini yang berlaku.)
                var manualPsdByRow = new Dictionary<int, string>();
                var reservedPsdNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < rowsSnapshot.Count; i++)
                {
                    var r = rowsSnapshot[i];
                    if (r.IsPairingSkipped) continue;
                    if (!r.IsPsdManual && r.Decision != MatchDecisionStatus.Confirmed) continue;
                    var chosenPsd = !string.IsNullOrWhiteSpace(r.MatchedPsdPath) ? r.MatchedPsdPath : r["_MATCHED_PSD_PATH"] ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(chosenPsd) || !File.Exists(chosenPsd)) continue;
                    var chosenName = Path.GetFileName(chosenPsd);
                    if (!psdFiles.Any(p => string.Equals(Path.GetFileName(p), chosenName, StringComparison.OrdinalIgnoreCase))) continue;
                    manualPsdByRow[i] = chosenPsd;
                    reservedPsdNames.Add(chosenName);
                }

                for (int i = 0; i < rowsSnapshot.Count; i++)
                {
                    var row = rowsSnapshot[i];
                    if (row.IsPairingSkipped)
                    {
                        // Baris dilewati: salin apa adanya, tanpa penugasan foto/PSD.
                        results.Add((i, row.MatchedPhoto, row.MatchScore, row.IsPhotoMatched, row["_MATCHED_PHOTO_PATH"], row.MatchStatus, row.MatchNote, row.MatchCandidate, row.Decision));
                        continue;
                    }
                    var name = string.Empty;
                    foreach (var column in columnsSnapshot)
                    {
                        if (!NameHeaders.Contains(column.Trim(), StringComparer.OrdinalIgnoreCase)) continue;
                        var value = row[column];
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            name = PhotoMatcherService.ExtractNameFromCell(value);
                            break;
                        }
                    }

                    // Sumber utama pasangan foto adalah hasil di tampilan (AutoMatchPhotos /
                    // pilihan manual). Jangan ditimpa heuristik PSD — apa yang tampil di
                    // tabel itulah yang dikirim ke Photoshop.
                    string? matchedPhotoPath = null;
                    string matchedFileName = "-";
                    int matchScore = 0;

                    var existingPhoto = row["_MATCHED_PHOTO_PATH"];
                    if (!string.IsNullOrWhiteSpace(existingPhoto) && File.Exists(existingPhoto))
                    {
                        matchedPhotoPath = existingPhoto;
                        matchedFileName = Path.GetFileName(existingPhoto);
                        matchScore = row.MatchScore > 0 ? row.MatchScore : 100;
                    }

                    var matchedPsd = manualPsdByRow.TryGetValue(i, out var manualPsdPath)
                        ? manualPsdPath
                        : psdFiles
                            .Select(p => new { Path = p, Score = _photoService.MatchDataRowToPsd(name, Path.GetFileName(p)) })
                            .Where(x => x.Score >= 300)
                            .OrderByDescending(x => x.Score)
                            .ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
                            .Select(x => x.Path)
                            .FirstOrDefault();

                    if (matchedPhotoPath == null && !string.IsNullOrEmpty(name))
                    {
                        var match = _photoService.FindBestMatch(name, photos, _settings.PhotoMatchThreshold);
                        if (match.IsPassed)
                        {
                            matchedPhotoPath = match.MatchedFilePath;
                            matchedFileName = match.MatchedFileName;
                            matchScore = match.Score;
                        }
                    }

                    if (matchedPhotoPath == null && !string.IsNullOrEmpty(matchedPsd))
                    {
                        var viaPsd = _photoService.MatchPhotoToPsd(Path.GetFileName(matchedPsd), photos);
                        if (!string.IsNullOrEmpty(viaPsd))
                        {
                            matchedPhotoPath = viaPsd;
                            matchedFileName = Path.GetFileName(viaPsd);
                            matchScore = 100;
                        }
                        else
                        {
                            matchedFileName = $"[PSD] {Path.GetFileName(matchedPsd)}";
                        }
                    }

                    // isPassed hanya true bila ada FOTO nyata yang cocok (bukan sekadar
                    // ada PSD). Kandidat foto di bawah ambang tetap berstatus REVIEW.
                    bool photoOk = !string.IsNullOrEmpty(matchedPhotoPath) &&
                                   (row.IsPhotoMatched || row.Decision == MatchDecisionStatus.Confirmed
                                    || row.Decision == MatchDecisionStatus.Likely);
                    bool isPassed = photoOk;
                    if (isPassed) matchCount++;
                    var status = string.IsNullOrEmpty(name)
                        ? WorkflowText("workflowops.status.photo.nameMissing", "Name is missing")
                        : (isPassed
                            ? WorkflowText("workflowops.status.photo.ready", "Ready to process")
                            : WorkflowText("workflowops.status.photo.review", "Needs review"));
                    var note = isPassed
                        ? WorkflowText("workflowops.status.photo.noteCandidateFound", "Candidate found")
                        : WorkflowText("workflowops.status.photo.noteNoSafeCandidate", "No safe candidate found");
                    var decision = !string.IsNullOrEmpty(matchedPhotoPath)
                        ? (row.IsForced
                            ? MatchDecisionStatus.Confirmed
                            : (photoOk ? MatchDecisionStatus.Likely : MatchDecisionStatus.Review))
                        : MatchDecisionStatus.NotFound;
                    results.Add((i, matchedFileName, matchScore, isPassed, matchedPhotoPath ?? string.Empty, status, note, matchedFileName, decision));
                }
                // 1. Tentukan pasangan PSD untuk setiap baris data.
                //    HANYA pasangan yang benar-benar sinkron (nama PSD identik dengan
                //    nama foto/data baris) yang dipasangkan. Baris tanpa pasangan
                //    persis dibiarkan kosong supaya tidak diproses secara acak.
                var psdAssignments = new Dictionary<int, string>(); // rowIdx -> psdFileName
                var psdFullPaths = new Dictionary<int, string>(); // rowIdx -> full PSD path
                var usedPsds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var reserved in reservedPsdNames) usedPsds.Add(reserved);
                foreach (var kv in manualPsdByRow)
                {
                    psdAssignments[kv.Key] = Path.GetFileName(kv.Value);
                    psdFullPaths[kv.Key] = kv.Value;
                }

                var psdPathByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var psd in psdFiles)
                {
                    var psdFileName = Path.GetFileName(psd);
                    if (!psdPathByName.ContainsKey(psdFileName)) psdPathByName[psdFileName] = psd;
                }

                var pairScores = new List<(int rowIdx, string psdFile, int score, int rowMatchScore)>();
                for (int rIdx = 0; rIdx < rowsSnapshot.Count; rIdx++)
                {
                    var r = rowsSnapshot[rIdx];
                    if (r.IsPairingSkipped || manualPsdByRow.ContainsKey(rIdx)) continue;
                    var rName = ExtractRowName(r);

                    // Anchor foto HANYA dipakai kalau pasangan foto baris ini benar-benar
                    // terkonfirmasi (IsPhotoMatched / COCOK). Kandidat skor rendah yang
                    // masih berstatus REVIEW tidak boleh menyerobot PSD milik baris lain.
                    var rPhoto = r.IsPhotoMatched ? results[rIdx].matchedPhotoPath : string.Empty;

                    var rPhotoClean = string.IsNullOrWhiteSpace(rPhoto)
                        ? string.Empty
                        : PhotoMatcherService.CleanFileNameForMatch(Path.GetFileName(rPhoto));
                    var rNameClean = PhotoMatcherService.CleanFileNameForMatch(rName);

                    foreach (var psd in psdFiles)
                    {
                        var psdName = Path.GetFileName(psd);
                        if (reservedPsdNames.Contains(psdName)) continue;
                        var psdClean = PhotoMatcherService.CleanFileNameForMatch(psdName);
                        if (string.IsNullOrEmpty(psdClean)) continue;

                        var photoStrict = !string.IsNullOrEmpty(rPhotoClean) &&
                            string.Equals(rPhotoClean, psdClean, StringComparison.OrdinalIgnoreCase);
                        var nameStrict = !string.IsNullOrEmpty(rNameClean) &&
                            string.Equals(rNameClean, psdClean, StringComparison.OrdinalIgnoreCase);

                        // Anchor WAJIB nama data == nama PSD. Foto tidak boleh menjadi
                        // pengganti: foto yang salah pasang (mis. kandidat skor rendah)
                        // tidak boleh menyerobot PSD milik baris lain.
                        // 10000 = data + foto + PSD sinkron (paling diutamakan)
                        // 9000  = data + PSD sinkron (foto menyusul via jalur eksplisit)
                        int sc = 0;
                        if (nameStrict && photoStrict) sc = 10000;
                        else if (nameStrict) sc = 9000;

                        if (sc > 0)
                        {
                            pairScores.Add((rIdx, psdName, sc, r.MatchScore));
                        }
                    }
                }

                // Pasangkan secara greedy: skor tertinggi menang; bila seri, baris dengan
                // skor pasangan foto lebih tinggi yang menang. 1 PSD = 1 baris.
                foreach (var pair in pairScores
                    .OrderByDescending(x => x.score)
                    .ThenByDescending(x => x.rowMatchScore))
                {
                    if (!psdAssignments.ContainsKey(pair.rowIdx) && !usedPsds.Contains(pair.psdFile))
                    {
                        psdAssignments[pair.rowIdx] = pair.psdFile;
                        usedPsds.Add(pair.psdFile);
                        if (psdPathByName.TryGetValue(pair.psdFile, out var fullPsdPath))
                            psdFullPaths[pair.rowIdx] = fullPsdPath;
                    }
                }

                // Untuk setiap baris, simpan _MATCHED_PSD_FILE ke results (disisipkan melalui side-channel baris asli karena tuple results sudah fix, kita tulis di bawah setelah Task.Run atau bisa update dictionary row)
                // Agar aman, kita tulis ke r["_MATCHED_PSD_FILE"] langsung karena r adalah reference,
                // ATAU lebih aman kita pass keluar via dictionary psdAssignments.

                int readyCount = psdFiles.Count(psd =>
                {
                    var pName = Path.GetFileName(psd);
                    var matchedPair = psdAssignments.FirstOrDefault(x => string.Equals(x.Value, pName, StringComparison.OrdinalIgnoreCase));
                    if (matchedPair.Value == null) return false;
                    var rPhoto = results[matchedPair.Key].matchedPhotoPath;
                    return !string.IsNullOrWhiteSpace(rPhoto) && File.Exists(rPhoto);
                });

                return (results, matchCount, psdReady: readyCount, psdTotal: psdFiles.Count, psdAssignments, psdFullPaths);
            });

            foreach (var (idx, matchedPhoto, matchScore, isPassed, matchedPhotoPath, status, note, candidate, decision) in matchResults.results)
            {
                var row = rowsSnapshot[idx];
                if (row.IsPairingSkipped) continue; // skipped rows keep their photo/PSD fields untouched
                row.MatchedPhoto = matchedPhoto;
                row.MatchScore = matchScore;
                row.IsPhotoMatched = isPassed;
                row.MatchStatus = status;
                row.MatchNote = note;
                row.MatchCandidate = candidate;
                row.Decision = decision;
                row.NeedsConfirmation = !isPassed && !string.IsNullOrWhiteSpace(matchedPhotoPath);
                row.Values["_MATCHED_PHOTO_PATH"] = matchedPhotoPath;
                if (matchResults.psdAssignments.TryGetValue(idx, out var assignedPsd) && !string.IsNullOrWhiteSpace(assignedPsd))
                {
                    row.Values["_MATCHED_PSD_FILE"] = assignedPsd;
                    row.MatchedPsd = assignedPsd;
                    if (matchResults.psdFullPaths.TryGetValue(idx, out var assignedPsdPath))
                    {
                        row.Values["_MATCHED_PSD_PATH"] = assignedPsdPath;
                        row.MatchedPsdPath = assignedPsdPath;
                    }
                }
                else if (!row.IsPsdManual)
                {
                    // Non-manual rows follow this run's heuristic result: clear a stale PSD choice.
                    // Manual picks are never overwritten (they are reserved earlier in the scan).
                    row.Values["_MATCHED_PSD_FILE"] = string.Empty;
                    row.Values["_MATCHED_PSD_PATH"] = string.Empty;
                    row.MatchedPsd = "-";
                    row.MatchedPsdPath = string.Empty;
                }
                row.NotifyPairingChanged();
            }

            // Jaga-jaga: bila satu file foto tetap dipakai >1 baris (mis. hasil
            // pilih manual), pemenangnya adalah baris dengan skor tertinggi —
            // hanya baris yang KALAH yang ditandai AMBIGU, bukan yang cocok.
            var procBest = new Dictionary<string, (int idx, int score)>(StringComparer.OrdinalIgnoreCase);
            for (int r = 0; r < rowsSnapshot.Count; r++)
            {
                if (rowsSnapshot[r].IsPairingSkipped) continue;
                var p = rowsSnapshot[r]["_MATCHED_PHOTO_PATH"];
                if (string.IsNullOrWhiteSpace(p)) continue;
                var sc = rowsSnapshot[r].MatchScore;
                if (!procBest.TryGetValue(p, out var cur) || sc > cur.score)
                    procBest[p] = (r, sc);
            }
            for (int r = 0; r < rowsSnapshot.Count; r++)
            {
                var row = rowsSnapshot[r];
                if (row.IsPairingSkipped) continue;
                var p = row["_MATCHED_PHOTO_PATH"];
                if (string.IsNullOrWhiteSpace(p)) continue;
                if (procBest.TryGetValue(p, out var best) && best.idx != r && row.Decision != MatchDecisionStatus.Confirmed)
                {
                    row.Decision = MatchDecisionStatus.Conflict;
                    row.MatchStatus = WorkflowText("workflowops.status.photo.ambiguous", "Ambiguous");
                    row.MatchNote = WorkflowText("workflowops.status.photo.noteDuplicateUse", "The same photo is used by more than one record");
                    row.NeedsConfirmation = true;
                    row.IsPhotoMatched = false;
                }
            }
            psdReady = matchResults.psdReady;
            psdTotal = matchResults.psdTotal;
            MatchedPhotosCount = matchResults.matchCount;
            RefreshPhotoStatusCounts();
        }

        string confirmMsg;
        if (isRevision)
        {
            confirmMsg = WorkflowText("workflowops.dialogvm.photoshopRevisionConfirmBody", "Ready to update data in the PSD template:\n\nUpdated columns: {0}\nRows: {1}\nPSD folder: {2}\n\nPhotos will not be added again. Continue with the Photoshop update?", string.Join(", ", revisionFields), Rows.Count, Path.GetFileName(psdDir));
        }
        else
        {
            confirmMsg = WorkflowText("workflowops.dialogvm.photoshopFullConfirmBody", "Ready to process data in Photoshop:\n\nRows: {0}\nPSD templates: {1}\nReady (data + photo): {2} of {3}\nPhotos matched in the table: {4} of {0}\nPSD folder: {5}\n\n{6}Continue with automatic rendering in Photoshop?", Rows.Count, psdTotal, psdReady, psdTotal, MatchedPhotosCount, Path.GetFileName(psdDir), psdTotal > 0 && psdReady < psdTotal ? WorkflowText("workflowops.dialogvm.photoshopSkippedWarning", "Warning: {0} PSD templates have no matching data/photo and will be skipped.\n\n", psdTotal - psdReady) : string.Empty);
        }

        if (RequestConfirmFunc != null)
        {
            var confirmTitle = WorkflowText("workflowops.dialogvm.photoshopConfirmTitle", "Confirm Photoshop processing");
            var confirmRes = await RequestConfirmFunc(confirmTitle, confirmMsg);
            if (!confirmRes)
            {
                IsLoading = false;
                StatusMessage = isRevision
                    ? WorkflowText("workflowops.status.photoshop.01", "Photoshop revision was canceled by the user.")
                    : WorkflowText("workflowops.status.photoshop.02", "Photoshop processing was canceled by the user.");
                return;
            }
        }

        // Segarkan state folder VM (tanpa memicu matching ulang) supaya prefill dialog
        // dan status toolbar di run berikutnya memakai folder yang baru dipilih.
        // triggerScan: false — a pairing scan here would race the payload written below.
        SetMasterPsdFolderCore(psdDir, triggerScan: false);
        if (!isRevision)
        {
            PhotoFolderPath = photoDir;
            OnPropertyChanged(nameof(PhotoFolderStatus));
            if (!string.IsNullOrWhiteSpace(photoDir))
            {
                _ = CountFolderFilesAsync(photoDir, ++_photoCountVersion, psdFolder: false, triggerAutoMatch: false);
            }
        }

        var daterDir = Path.Combine(Path.GetDirectoryName(CurrentFilePath) ?? Environment.CurrentDirectory, "DATER");
        if (!Directory.Exists(daterDir)) Directory.CreateDirectory(daterDir);
        var jsonPath = Path.Combine(daterDir, "yb_process_data_table.json");

        var payload = new
        {
            header = Columns.ToList(),
            rows = Rows.Select(r =>
            {
                var dict = Columns.ToDictionary(c => c, c => r[c]);
                // Skipped rows are blanked so the strict JSX mapping never picks them up.
                dict["_MATCHED_PHOTO_PATH"] = (isRevision || r.IsPairingSkipped) ? "" : r["_MATCHED_PHOTO_PATH"];
                dict["_MATCHED_PSD_FILE"] = r.IsPairingSkipped ? "" : r["_MATCHED_PSD_FILE"];
                return dict;
            }).ToList()
        };
        await File.WriteAllTextAsync(jsonPath, System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

        try
        {
            var progress = new Progress<string>(msg => StatusMessage = msg);
            var report = await _psBridge.RunProcessAsync(jsonPath, psdDir, photoDir, progress,
                operation: isRevision ? "revision" : "full",
                fields: isRevision ? revisionFields : null);

            var unresolvedPsd = Math.Max(0, psdTotal - report.RowsProcessed);
            StatusMessage = isRevision
                ? WorkflowText("workflowops.status.photoshop.03", "Revision complete. {0} records updated; {1} not processed.", report.RowsProcessed, unresolvedPsd)
                : WorkflowText("workflowops.status.photoshop.04", "Photoshop processing complete. {0} of {1} PSD templates processed; {2} skipped (no matching data/photo).", report.RowsProcessed, psdTotal, unresolvedPsd);
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.photoshopResultTitle", "Photoshop processing results"),
                    isRevision
                        ? WorkflowText("workflowops.dialogvm.photoshopRevisionResultBody", "Total rows: {0}\nRows updated: {1}\nNot processed: {2}\n\nCheck skipped PSD files: match their names to the data, or use Choose photo on the relevant row.", Rows.Count, report.RowsProcessed, unresolvedPsd)
                        : WorkflowText("workflowops.dialogvm.photoshopFullResultBody", "Total rows: {0}\nPSD templates: {1}\nFully matched: {2}\nSkipped (no matching data/photo): {3}\n\nCheck skipped PSD files: match their names to the data, or use Choose photo on the relevant row.", Rows.Count, psdTotal, report.RowsProcessed, unresolvedPsd));
        }
        catch (Exception ex)
        {
            StatusMessage = WorkflowText("workflowops.status.dynamic.41", "Photoshop processing error: {0}", ex.Message);
            if (RequestAlertFunc != null)
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.photoshopErrorTitle", "Photoshop error"), WorkflowText("workflowops.dialogvm.photoshopErrorBody", "Photoshop processing failed:\n{0}", ex.Message));
        }
        finally
        {
            IsLoading = false;
            if (!string.IsNullOrWhiteSpace(psdDir) || !string.IsNullOrWhiteSpace(PhotoFolderPath))
                QueuePairingScan();
        }
    }

    /// <summary>
    /// DUX-style direct render path: no Photoshop window/COM. Uses the pairing scan as the source of
    /// truth for photo/PSD per row, then calls the bundled Python helper (psd-tools + Pillow) to
    /// produce JPG output for every runnable row into &lt;data folder&gt;/DATER/DirectRender.
    /// </summary>
    private async Task ProcessDirectRenderAsync(string psdDir, string photoDir)
    {
        IsLoading = true;
        try
        {
            if (!Directory.Exists(psdDir) || !Directory.Exists(photoDir))
            {
                if (RequestAlertFunc != null)
                    await RequestAlertFunc(
                        WorkflowText("workflowops.dialogvm.directRenderTitle", "Direct render"),
                        WorkflowText("workflowops.dialogvm.dirMissingBody", "The PSD or photo folder does not exist."));
                return;
            }

            if (!_duxRenderService.IsAvailable)
            {
                if (RequestAlertFunc != null)
                    await RequestAlertFunc(
                        WorkflowText("workflowops.dialogvm.directRenderTitle", "Direct render"),
                        WorkflowText("workflowops.dialogvm.directRenderUnavailableBody",
                            "Direct render helper or Python is not available. Expected Scripts/DuxRender/dux_render.py and Python 3 with psd-tools + Pillow."));
                return;
            }

            MasterPsdFolderPath = psdDir;
            PhotoFolderPath = photoDir;
            _settings.LastPsdFolder = psdDir;
            _settings.LastPhotoFolder = photoDir;
            _settings.Save();

            StatusMessage = WorkflowText("workflowops.status.directRenderScan", "Preparing direct render — scanning photo and PSD pairs...");
            var columnsSnapshot = Columns.ToList();
            var rowsSnapshot = Rows.ToList();
            var scan = await Task.Run(() =>
            {
                var photos = EnumerateFilesSafe(photoDir, f => IsPhotoFileForFormat(f, PhotoFormat));
                var psds = EnumerateFilesSafe(psdDir, IsPsdFile);
                return PairingStateService.Analyze(columnsSnapshot, rowsSnapshot, photos, psds, PhotoFormat);
            });
            ApplyPairingResult(scan);

            var runnable = rowsSnapshot
                .Where(r => r.IsPairingRunnable && !r.IsPairingSkipped)
                .ToList();
            if (runnable.Count == 0)
            {
                StatusMessage = WorkflowText("workflowops.status.directRenderNoRows", "Direct render: no runnable rows. Fix photo/PSD pairing first.");
                RefreshPhotoStatusCounts();
                RefreshFilteredRows();
                if (RequestAlertFunc != null)
                    await RequestAlertFunc(
                        WorkflowText("workflowops.dialogvm.directRenderTitle", "Direct render"),
                        WorkflowText("workflowops.dialogvm.directRenderNoRowsBody",
                            "No runnable rows. Check the pairing status (missing photo/PSD, duplicate, or name mismatch) before rendering."));
                return;
            }

            var dataDir = Path.GetDirectoryName(CurrentFilePath);
            if (string.IsNullOrWhiteSpace(dataDir)) dataDir = Environment.CurrentDirectory;
            var outputDir = Path.Combine(dataDir, "DATER", "DirectRender");
            Directory.CreateDirectory(outputDir);

            int ok = 0, qc = 0, failed = 0, psdSaved = 0;
            var errors = new List<string>();
            var batchRequests = new List<DuxRenderBatchRequest>();
            var batchMeta = new Dictionary<string, (int RowNumber, string DisplayName)>(StringComparer.Ordinal);
            int index = 0;
            foreach (var row in runnable)
            {
                index++;
                var master = row.MatchedPsdPath;
                if (string.IsNullOrWhiteSpace(master) || !File.Exists(master))
                {
                    var psdName = row.MatchedPsd;
                    if (string.IsNullOrWhiteSpace(psdName)) psdName = row["_MATCHED_PSD_FILE"];
                    if (!string.IsNullOrWhiteSpace(psdName))
                    {
                        var candidate = Path.Combine(psdDir, psdName);
                        if (File.Exists(candidate)) master = candidate;
                    }
                }
                var photo = row["_MATCHED_PHOTO_PATH"];
                if (string.IsNullOrWhiteSpace(photo)) photo = row.MatchedPhoto;
                if (string.IsNullOrWhiteSpace(master) || !File.Exists(master)
                    || string.IsNullOrWhiteSpace(photo) || !File.Exists(photo))
                {
                    failed++;
                    errors.Add($"#{row.RowNumber}: file not found");
                    continue;
                }

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var col in columnsSnapshot)
                    values[col] = row[col] ?? string.Empty;

                var displayName = values.FirstOrDefault(kv => NameHeaders.Contains(kv.Key.Trim(), StringComparer.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(kv.Value)).Value;
                if (string.IsNullOrWhiteSpace(displayName)) displayName = row.RawName;
                if (string.IsNullOrWhiteSpace(displayName)) displayName = "card";
                var safe = SanitizeFileName(displayName);
                var baseName = $"{row.RowNumber:000}_{safe}";
                int suffix = 1;
                while (Directory.EnumerateFiles(outputDir, baseName + "*").Any())
                {
                    suffix++;
                    baseName = $"{row.RowNumber:000}_{safe}_{suffix}";
                }

                var id = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                batchRequests.Add(new DuxRenderBatchRequest
                {
                    Id = id,
                    Request = new DuxRenderRequest
                    {
                        MasterPath = master,
                        PhotoPath = photo,
                        Columns = values,
                        ColumnOrder = columnsSnapshot,
                        OutputDirectory = outputDir,
                        BaseName = baseName,
                        Overwrite = false
                    }
                });
                batchMeta[id] = (row.RowNumber, displayName);
            }

            if (batchRequests.Count > 0)
            {
                StatusMessage = WorkflowText("workflowops.status.directRenderBatch",
                    "Direct render: processing {0} cards in one batch...", batchRequests.Count);
                var batchResults = await _duxRenderService.RenderBatchAsync(batchRequests);
                foreach (var item in batchRequests)
                {
                    var result = batchResults.TryGetValue(item.Id, out var found)
                        ? found
                        : new DuxRenderResult { Ok = false, Error = "No result returned for batch item." };
                    var meta = batchMeta[item.Id];
                    if (result.Ok)
                    {
                        ok++;
                        if (result.NeedsQc) qc++;
                        if (result.PsdVerified) psdSaved++;
                    }
                    else
                    {
                        failed++;
                        errors.Add($"#{meta.RowNumber} {meta.DisplayName}: {result.Error}");
                    }
                }
            }

            StatusMessage = WorkflowText("workflowops.status.directRenderDone",
                "Direct render complete: {0}/{1} cards{2}. Output: {3}",
                ok, runnable.Count,
                qc > 0 ? $", {qc} need QC" : string.Empty,
                outputDir);
            RefreshPhotoStatusCounts();
            RefreshFilteredRows();

            if (RequestAlertFunc != null)
            {
                var body = WorkflowText("workflowops.dialogvm.directRenderDoneBody",
                    "Rendered: {0}/{1}\nNeed QC: {2}\nFailed: {3}\nOutput folder: {4}",
                    ok, runnable.Count, qc, failed, outputDir);
                body += "\n" + WorkflowText("workflowops.dialogvm.directRenderPsdLine",
                    "Layered PSD: {0}/{1}", psdSaved, ok);
                if (errors.Count > 0)
                    body += "\n\n" + string.Join("\n", errors.Take(6));
                await RequestAlertFunc(WorkflowText("workflowops.dialogvm.directRenderTitle", "Direct render"), body);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = WorkflowText("workflowops.status.directRenderError", "Direct render error: {0}", ex.Message);
            if (RequestAlertFunc != null)
                await RequestAlertFunc(
                    WorkflowText("workflowops.dialogvm.directRenderTitle", "Direct render"),
                    WorkflowText("workflowops.dialogvm.directRenderErrorBody", "Direct render failed:\n{0}", ex.Message));
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = (name ?? string.Empty).Trim()
            .Select(c => invalid.Contains(c) || c == '\\' || c == '/' || c == ':' ? '_' : c)
            .ToArray();
        var result = new string(chars).Trim(' ', '.');
        if (result.Length == 0) result = "card";
        return result.Length > 80 ? result[..80] : result;
    }

    public void PushUndo()
    {
        if (_skipUndo) return;
        _undoStack.Push(TableSnapshot.Capture(Columns, Rows, ColumnFormulas));
        if (_undoStack.Count > MaxUndo)
        {
            var keep = _undoStack.Take(MaxUndo).Reverse().ToList();
            _undoStack.Clear();
            foreach (var s in keep)
                _undoStack.Push(s);
        }
        _redoStack.Clear();
        CanRedo = false;
        CanUndo = _undoStack.Count > 0;
    }

    public void Undo()
    {
        if (_undoStack.Count == 0) return;
        var currentSnap = TableSnapshot.Capture(Columns, Rows, ColumnFormulas);
        _redoStack.Push(currentSnap);
        if (_redoStack.Count > MaxUndo)
        {
            var keep = _redoStack.Take(MaxUndo).Reverse().ToList();
            _redoStack.Clear();
            foreach (var s in keep)
                _redoStack.Push(s);
        }
        var snap = _undoStack.Pop();
        snap.Restore(Columns, Rows, ColumnFormulas);
        TotalRows = Rows.Count; HasData = Rows.Count > 0;
        CanUndo = _undoStack.Count > 0;
        CanRedo = _redoStack.Count > 0;
        StatusMessage = WorkflowText("workflowops.status.static.05", "Undo: the last step was reverted.");
        MatchedPhotosCount = CountMatchedPhotos();
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    public IReadOnlyDictionary<string, string> SnapshotRow(TableDataRow row)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var col in Columns)
            d[col] = row[col] ?? string.Empty;
        return d;
    }

    public void ApplyFormulaToColumn(string formula, string targetColumn)
    {
        if (string.IsNullOrWhiteSpace(formula) || string.IsNullOrWhiteSpace(targetColumn)) return;
        if (!Columns.Contains(targetColumn)) return;

        PushUndo();
        var f = formula.Trim();
        if (!f.StartsWith('=')) f = "=" + f;
        ColumnFormulas[targetColumn] = f;

        int ok = 0, err = 0;
        foreach (var row in Rows)
        {
            try
            {
                row[targetColumn] = FormulaEngine.Evaluate(f, SnapshotRow(row), Columns);
                ok++;
            }
            catch (FormulaException)
            {
                row[targetColumn] = "#ERR!";
                err++;
            }
        }

        StatusMessage = err == 0
            ? $"Rumus diterapkan ke kolom {targetColumn} ({ok} baris)."
            : $"Rumus di {targetColumn}: {ok} berhasil, {err} error (#ERR!).";
        RefreshFilteredRows();
    }

    public void ApplyFormulaToRows(string formula, string targetColumn, IEnumerable<TableDataRow> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0 || string.IsNullOrWhiteSpace(formula) || string.IsNullOrWhiteSpace(targetColumn))
            return;

        PushUndo();
        var f = formula.Trim();
        if (!f.StartsWith('=')) f = "=" + f;

        int ok = 0, err = 0;
        foreach (var row in list)
        {
            try
            {
                row[targetColumn] = FormulaEngine.Evaluate(f, SnapshotRow(row), Columns);
                ok++;
            }
            catch (FormulaException)
            {
                row[targetColumn] = "#ERR!";
                err++;
            }
        }

        StatusMessage = err == 0
            ? $"Rumus dijalankan pada {ok} sel ({targetColumn})."
            : $"Rumus: {ok} berhasil, {err} error.";
        RefreshFilteredRows();
    }

    public void RecalcColumnFormulas()
    {
        if (ColumnFormulas.Count == 0)
        {
            StatusMessage = WorkflowText("workflowops.status.static.06", "There are no saved column formulas.");
            return;
        }

        PushUndo();
        int err = 0;
        foreach (var kv in ColumnFormulas.ToList())
        {
            if (!Columns.Contains(kv.Key)) continue;
            foreach (var row in Rows)
            {
                try
                {
                    row[kv.Key] = FormulaEngine.Evaluate(kv.Value, SnapshotRow(row), Columns);
                }
                catch (FormulaException)
                {
                    row[kv.Key] = "#ERR!";
                    err++;
                }
            }
        }
        StatusMessage = err == 0 ? WorkflowText("workflowops.status.static.07", "All column formulas have been recalculated.") : WorkflowText("workflowops.status.dynamic.42", "Recalculation finished with {0} errors.", err);
        RefreshFilteredRows();
    }

    public void FillDown(IReadOnlyList<(TableDataRow Row, string Column, string Value)> cellsByColumnTop)
    {
        if (cellsByColumnTop.Count == 0) return;
        PushUndo();
        foreach (var cell in cellsByColumnTop)
            cell.Row[cell.Column] = cell.Value;
        StatusMessage = WorkflowText("workflowops.status.dynamic.43", "Fill down: {0} cells.", cellsByColumnTop.Count);
        RefreshFilteredRows();
    }

    public void FillNumberSeries(string column, IList<TableDataRow> rows, int startAt = 1)
    {
        if (string.IsNullOrEmpty(column) || rows.Count == 0) return;
        PushUndo();
        int n = startAt;
        foreach (var row in rows)
        {
            row[column] = n.ToString(CultureInfo.InvariantCulture);
            n++;
        }
        StatusMessage = WorkflowText("workflowops.status.dynamic.44", "Numbered {0}–{1} in column {2}.", startAt, n - 1, column);
        RefreshFilteredRows();
    }

    public void SortByColumn(string column, bool ascending)
    {
        if (string.IsNullOrEmpty(column) || !Columns.Contains(column)) return;
        PushUndo();
        var sorted = ascending
            ? Rows.OrderBy(r => r[column], StringComparer.CurrentCultureIgnoreCase).ToList()
            : Rows.OrderByDescending(r => r[column], StringComparer.CurrentCultureIgnoreCase).ToList();

        Rows.Clear();
        int num = 1;
        foreach (var r in sorted)
        {
            r.RowNumber = num++;
            Rows.Add(r);
        }
        TotalRows = Rows.Count; HasData = Rows.Count > 0;
        StatusMessage = ascending
            ? $"Diurutkan A-Z menurut {column}."
            : $"Diurutkan Z-A menurut {column}.";
        RefreshFilteredRows();
    }

    public int FindReplace(string find, string replace, string? column, bool matchCase)
    {
        if (string.IsNullOrEmpty(find)) return 0;
        PushUndo();
        var cmp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int count = 0;
        var cols = string.IsNullOrEmpty(column) ? Columns.ToList() : new List<string> { column };

        foreach (var row in Rows)
        {
            foreach (var col in cols)
            {
                var val = row[col] ?? string.Empty;
                if (val.IndexOf(find, cmp) < 0) continue;
                row[col] = matchCase
                    ? val.Replace(find, replace)
                    : ReplaceIgnoreCase(val, find, replace);
                count++;
            }
        }

        StatusMessage = WorkflowText("workflowops.status.dynamic.45", "Find and replace: {0} cells changed.", count);
        RefreshFilteredRows();
        return count;
    }

    private static string ReplaceIgnoreCase(string input, string find, string replace)
    {
        if (find.Length == 0) return input;
        var sb = new System.Text.StringBuilder();
        int i = 0;
        while (i < input.Length)
        {
            int idx = input.IndexOf(find, i, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                sb.Append(input[i..]);
                break;
            }
            sb.Append(input, i, idx - i);
            sb.Append(replace);
            i = idx + find.Length;
        }
        return sb.ToString();
    }

    public void SplitColumn(string source, string delimiter, string colA, string colB, bool deleteSource)
    {
        if (string.IsNullOrEmpty(source) || !Columns.Contains(source)) return;
        PushUndo();
        if (!Columns.Contains(colA)) InsertColumnInternal(colA, Columns.IndexOf(source) + 1);
        if (!Columns.Contains(colB)) InsertColumnInternal(colB, Columns.IndexOf(colA) + 1);

        foreach (var row in Rows)
        {
            var parts = YearbookLayoutService.SplitByDelimiter(row[source], delimiter, 2);
            row[colA] = parts[0];
            row[colB] = parts[1];
        }

        if (deleteSource && source != colA && source != colB)
            DeleteColumnInternal(source);

        StatusMessage = WorkflowText("workflowops.status.dynamic.46", "Column {0} split into {1} and {2}.", source, colA, colB);
        RefreshFilteredRows();
    }

    public void SplitTtlColumn(string source)
    {
        if (string.IsNullOrEmpty(source) || !Columns.Contains(source)) return;
        PushUndo();

        const string tempat = "TEMPAT LAHIR";
        const string tgl = "TGL LAHIR";
        int idx = Columns.IndexOf(source);
        if (!Columns.Contains(tempat)) InsertColumnInternal(tempat, idx + 1);
        if (!Columns.Contains(tgl)) InsertColumnInternal(tgl, Columns.IndexOf(tempat) + 1);

        foreach (var row in Rows)
        {
            var (a, b) = YearbookLayoutService.SplitTtl(row[source]);
            row[tempat] = a;
            row[tgl] = b;
        }

        StatusMessage = WorkflowText("workflowops.status.static.08", "The birth details were split into TEMPAT LAHIR and TGL LAHIR automatically.");
        RefreshFilteredRows();
    }

    [RelayCommand]
    public void UndoLast() => Undo();

    public void Redo()
    {
        if (_redoStack.Count == 0) return;
        var currentSnap = TableSnapshot.Capture(Columns, Rows, ColumnFormulas);
        _undoStack.Push(currentSnap);
        CanUndo = _undoStack.Count > 0;

        var snap = _redoStack.Pop();
        snap.Restore(Columns, Rows, ColumnFormulas);
        TotalRows = Rows.Count; HasData = Rows.Count > 0;
        CanRedo = _redoStack.Count > 0;
        StatusMessage = WorkflowText("workflowops.status.static.09", "Redo: the changes have been applied again.");
        MatchedPhotosCount = CountMatchedPhotos();
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    [RelayCommand]
    public void RedoLast() => Redo();

    [RelayCommand]
    public void ClearData()
    {
        if (Rows.Count == 0 && Columns.Count == 0) return;
        PushUndo();
        Rows.Clear();
        Columns.Clear();
        ColumnFormulas.Clear();
        _allSheets.Clear();
        _activeSheetIndex = -1;
        SheetNames.Clear();
        CurrentSheetIndex = -1;
        CurrentFilePath = string.Empty;
        TotalRows = 0;
        HasData = false;
        SearchFilter = string.Empty;
        SearchColumn = string.Empty;
        SearchColumnIndex = 0;
        _cachedPhotoFiles = new List<string>();
        _cachedPsdFiles = new List<string>();
        _hasScanResults = false;
        _pairingScanVersion++; // drop any in-flight scan that still references the old rows
        MatchedPhotosCount = 0;
        ReplaceText = string.Empty;
        IsAdvancedSearchOpen = false;
        StatusMessage = WorkflowText("workflowops.status.static.10", "The data is closed. You can now open another data file.");
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    [RelayCommand]
    public void ToggleAdvancedSearch()
    {
        IsAdvancedSearchOpen = !IsAdvancedSearchOpen;
    }

    [RelayCommand]
    public async Task QuickReplaceAll()
    {
        if (string.IsNullOrEmpty(SearchFilter))
        {
            if (RequestAlertFunc != null) _ = RequestAlertFunc(WorkflowText("workflowops.dialogvm.findTextMissingTitle", "Search text required"), WorkflowText("workflowops.dialogvm.findTextMissingBody", "Enter the text you want to find first."));
            return;
        }
        var pattern = System.Text.RegularExpressions.Regex.Escape(SearchFilter);
        int count = 0;
        var previewValues = new List<string>();
        foreach (var row in Rows)
        {
            foreach (var col in Columns)
            {
                var val = row[col];
                if (!string.IsNullOrEmpty(val) && val.IndexOf(SearchFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    count++;
                    if (previewValues.Count < 5)
                        previewValues.Add(val);
                }
            }
        }

        if (count == 0)
        {
            StatusMessage = WorkflowText("workflowops.status.static.11", "Find and replace found no matching values.");
            if (RequestAlertFunc != null) _ = RequestAlertFunc(WorkflowText("workflowops.dialogvm.noSearchMatchTitle", "No matches"), WorkflowText("workflowops.dialogvm.noSearchMatchBody", "No cell values match '{0}'.", SearchFilter));
            return;
        }

        string preview = WorkflowText("workflowops.dialogvm.findReplacePreview", "Found {0} cell values matching '{1}'.\n\nValues to be replaced:\n{2}", count, SearchFilter, string.Join("\n", previewValues.Select(v => $"- {v}")));

        if (RequestConfirmFunc != null)
        {
            var ok = await RequestConfirmFunc(WorkflowText("workflowops.dialogvm.findReplaceConfirmTitle", "Confirm find and replace"), WorkflowText("workflowops.dialogvm.findReplaceConfirmBody", "{0}\n\nReplace all matches with '{1}'?", preview, ReplaceText ?? string.Empty));
            if (!ok) return;
        }

        PushUndo();
        int applied = 0;
        foreach (var row in Rows)
        {
            foreach (var col in Columns)
            {
                var val = row[col];
                if (!string.IsNullOrEmpty(val) && val.IndexOf(SearchFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    row[col] = System.Text.RegularExpressions.Regex.Replace(val, pattern, ReplaceText ?? string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    applied++;
                }
            }
        }
        StatusMessage = WorkflowText("workflowops.status.dynamic.47", "Find and replace complete: {0} cell values updated.", applied);
        RefreshFilteredRows();
    }

    [RelayCommand]
    public async Task ApplyLayoutAsync()
    {
        if (Columns.Count == 0 && Rows.Count == 0)
        {
            await NewTableAsync();
            return;
        }
        ApplyJobLayout();
    }

    [RelayCommand]
    public void RecalcFormulas() => RecalcColumnFormulas();

    [RelayCommand]
    public void CleanupAll() => CleanupSchoolData();

    public void BuildTtlFromParts()
    {
        var tempat = Columns.FirstOrDefault(c => YearbookLayoutService.CanonicalName(c) == "TEMPAT LAHIR") ?? "TEMPAT LAHIR";
        var tgl = Columns.FirstOrDefault(c => YearbookLayoutService.CanonicalName(c) == "TGL LAHIR") ?? "TGL LAHIR";
        if (!Columns.Contains(tempat) || !Columns.Contains(tgl))
        {
            StatusMessage = WorkflowText("workflowops.status.static.12", "The TEMPAT LAHIR and TGL LAHIR columns are required to build TTL.");
            return;
        }

        PushUndo();
        if (!Columns.Contains("TTL"))
            InsertColumnInternal("TTL", Columns.IndexOf(tgl) + 1);

        foreach (var row in Rows)
        {
            var a = row[tempat]?.Trim() ?? string.Empty;
            var b = row[tgl]?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(a)) row["TTL"] = b;
            else if (string.IsNullOrEmpty(b)) row["TTL"] = a;
            else row["TTL"] = $"{a}, {b}";
        }
        ColumnFormulas["TTL"] = "=TTL([TEMPAT LAHIR],[TGL LAHIR])";
        StatusMessage = WorkflowText("workflowops.status.static.13", "The TTL column was filled from the birthplace and birth date.");
        RefreshFilteredRows();
    }

    public void TrimAllCells()
    {
        if (Rows.Count == 0) return;
        PushUndo();
        foreach (var row in Rows)
        {
            foreach (var col in Columns)
            {
                var v = row[col];
                if (string.IsNullOrEmpty(v)) continue;
                row[col] = string.Join(' ', v.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            }
        }
        StatusMessage = WorkflowText("workflowops.status.static.14", "Extra spaces were removed from all cells.");
        RefreshFilteredRows();
    }

    public void NormalizeGenderColumn(string? column)
    {
        var col = column;
        if (string.IsNullOrEmpty(col))
            col = Columns.FirstOrDefault(c => YearbookLayoutService.CanonicalName(c) == "JK");
        if (string.IsNullOrEmpty(col) || !Columns.Contains(col))
        {
            StatusMessage = WorkflowText("workflowops.status.static.15", "The gender column (JK) was not found.");
            return;
        }

        PushUndo();
        foreach (var row in Rows)
            row[col] = YearbookLayoutService.NormalizeGender(row[col]);
        StatusMessage = WorkflowText("workflowops.status.dynamic.48", "Gender normalized to L / P in column {0}.", col);
        RefreshFilteredRows();
    }

    public int MarkDuplicates(string? column)
    {
        var col = column;
        if (string.IsNullOrEmpty(col))
            col = Columns.FirstOrDefault(c => YearbookLayoutService.CanonicalName(c) == "NAMA")
                  ?? Columns.FirstOrDefault();
        if (string.IsNullOrEmpty(col)) return 0;

        PushUndo();
        foreach (var row in Rows)
            row.TagColor = "#00000000";

        var groups = Rows
            .Select(r => (Row: r, Key: YearbookLayoutService.Collapse(r[col])))
            .Where(x => x.Key.Length > 0)
            .GroupBy(x => x.Key)
            .Where(g => g.Count() > 1)
            .ToList();

        int marked = 0;
        foreach (var g in groups)
        {
            foreach (var item in g)
            {
                item.Row.TagColor = "#33EF4444";
                marked++;
            }
        }

        StatusMessage = marked == 0
            ? $"Tidak ada duplikat di kolom {col}."
            : $"{marked} baris duplikat di kolom {col} ditandai merah.";
        RefreshFilteredRows();
        return marked;
    }

    public void ApplyJobLayout()
    {
        PushUndo();
        var target = YearbookLayoutService.ColumnsFor(JobKind).ToList();

        var renameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var mergeMap = new List<(string Source, string Target)>();
        foreach (var col in Columns.ToList())
        {
            var canon = YearbookLayoutService.CanonicalNameForJob(col, JobKind);
            if (canon == null || string.Equals(canon, col, StringComparison.Ordinal)) continue;

            var existingTarget = Columns.FirstOrDefault(name => string.Equals(name, canon, StringComparison.OrdinalIgnoreCase));
            bool targetWillBeRenamed = renameMap.Values.Contains(canon, StringComparer.OrdinalIgnoreCase);
            bool ambiguousIdentifier = YearbookLayoutService.IsAmbiguousIdentifierHeader(col);
            bool sameColumnIgnoringCase = string.Equals(existingTarget, col, StringComparison.Ordinal);
            if (sameColumnIgnoringCase && !ambiguousIdentifier)
                renameMap[col] = canon;
            else if (existingTarget == null && !targetWillBeRenamed && !ambiguousIdentifier)
                renameMap[col] = canon;
            else
                mergeMap.Add((col, canon));
        }

        foreach (var kv in renameMap)
            RenameColumnInternal(kv.Key, kv.Value);

        var conflictingSources = new List<string>();
        var retainedAmbiguousSources = new List<string>();
        foreach (var (source, targetName) in mergeMap)
        {
            if (!Columns.Contains(source)) continue;
            bool ambiguousIdentifier = YearbookLayoutService.IsAmbiguousIdentifierHeader(source);
            var destination = Columns.FirstOrDefault(name => string.Equals(name, targetName, StringComparison.OrdinalIgnoreCase));
            if (destination == null)
            {
                if (!ambiguousIdentifier)
                {
                    RenameColumnInternal(source, targetName);
                    continue;
                }
                InsertColumnInternal(targetName, Columns.Count);
                destination = targetName;
            }

            bool canMerge = Rows.All(row => string.IsNullOrWhiteSpace(row[destination]) ||
                string.IsNullOrWhiteSpace(row[source]) || string.Equals(row[destination], row[source], StringComparison.Ordinal));
            if (!canMerge)
            {
                conflictingSources.Add(source);
                continue;
            }

            foreach (var row in Rows)
                if (string.IsNullOrWhiteSpace(row[destination]) && !string.IsNullOrWhiteSpace(row[source]))
                    row[destination] = row[source];
            if (ambiguousIdentifier)
                retainedAmbiguousSources.Add(source);
            else
                DeleteColumnInternal(source);
        }

        foreach (var name in target)
        {
            if (!Columns.Contains(name))
                InsertColumnInternal(name, Columns.Count);
        }

        ReorderColumns(target);
        var mappingNotes = new List<string>();
        if (conflictingSources.Count > 0)
            mappingNotes.Add($"Sumber dengan nilai bertentangan dipertahankan: {string.Join(", ", conflictingSources)}.");
        if (retainedAmbiguousSources.Count > 0)
            mappingNotes.Add($"Header gabungan disalin ke kolom keluaran tetapi sumber asli tetap dipertahankan; periksa apakah ID adalah NISN atau NIP: {string.Join(", ", retainedAmbiguousSources)}.");
        StatusMessage = WorkflowText("workflowops.status.dynamic.49", "Column layout: {0}.", DataJobKindInfo.Label(JobKind)) +
            (mappingNotes.Count > 0 ? " " + string.Join(" ", mappingNotes) : string.Empty);
        RefreshFilteredRows();
    }

    public void ReorderColumns(IReadOnlyList<string> preferredFirst)
    {
        var ordered = new List<string>();
        foreach (var name in preferredFirst)
        {
            if (Columns.Contains(name) && !ordered.Contains(name))
                ordered.Add(name);
        }
        foreach (var name in Columns)
        {
            if (!ordered.Contains(name))
                ordered.Add(name);
        }

        for (int i = 0; i < ordered.Count; i++)
        {
            int current = Columns.IndexOf(ordered[i]);
            if (current != i && current >= 0)
                Columns.Move(current, i);
        }
    }

    public void InsertRow(int index = -1)
    {
        PushUndo();
        var row = new TableDataRow();
        foreach (var col in Columns)
            row[col] = string.Empty;

        if (index < 0 || index > Rows.Count)
            Rows.Add(row);
        else
            Rows.Insert(index, row);

        int num = 1;
        foreach (var r in Rows)
            r.RowNumber = num++;
        TotalRows = Rows.Count; HasData = Rows.Count > 0;
        StatusMessage = WorkflowText("workflowops.status.static.16", "A new row was inserted.");
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    public void ClearCells(IEnumerable<(TableDataRow Row, string Column)> cells)
    {
        var list = cells.ToList();
        if (list.Count == 0) return;
        PushUndo();
        foreach (var (row, col) in list)
            row[col] = string.Empty;
        StatusMessage = WorkflowText("workflowops.status.dynamic.50", "{0} cells cleared.", list.Count);
        RefreshFilteredRows();
    }

    [RelayCommand]
    public async Task NewTableAsync()
    {
        if (Rows.Count > 0 || Columns.Count > 0)
        {
            if (RequestConfirmFunc != null)
            {
                var ask = await RequestConfirmFunc(
                    WorkflowText("workflowops.dialogvm.newTableTitle", "Create a new table?"),
                    WorkflowText("workflowops.dialogvm.newTableBody", "Create an empty table for this job type? The currently open data will be replaced."));
                if (!ask) return;
            }
        }

        PushUndo();
        _allSheets.Clear();
        _activeSheetIndex = -1;
        SheetNames.Clear();
        CurrentSheetIndex = -1;
        Columns.Clear();
        Rows.Clear();
        ColumnFormulas.Clear();
        foreach (var c in YearbookLayoutService.ColumnsFor(JobKind))
            Columns.Add(c);

        var row = new TableDataRow { RowNumber = 1 };
        foreach (var c in Columns)
            row[c] = string.Empty;
        Rows.Add(row);

        CurrentFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            JobKind == DataJobKind.IdCardStudent || JobKind == DataJobKind.IdCardStaff
                ? "idcard_baru.xlsx"
                : "buku_tahunan_baru.xlsx");
        TotalRows = 1;
        _cachedPhotoFiles = new List<string>();
        _cachedPsdFiles = new List<string>();
        _hasScanResults = false;
        _pairingScanVersion++;
        MatchedPhotosCount = 0;
        StatusMessage = WorkflowText("workflowops.status.dynamic.51", "New table: {0}. Enter data or paste from Excel.", DataJobKindInfo.Label(JobKind));
        RefreshPhotoStatusCounts();
        RefreshFilteredRows();
    }

    private void InsertColumnInternal(string newColName, int targetIndex)
    {
        if (Columns.Contains(newColName)) return;
        if (targetIndex >= 0 && targetIndex <= Columns.Count)
            Columns.Insert(targetIndex, newColName);
        else
            Columns.Add(newColName);
        foreach (var row in Rows)
        {
            if (!row.Values.ContainsKey(newColName))
                row[newColName] = string.Empty;
        }
    }

    private void DeleteColumnInternal(string colName)
    {
        if (!Columns.Contains(colName)) return;
        Columns.Remove(colName);
        ColumnFormulas.Remove(colName);
        foreach (var row in Rows)
            row.Values.Remove(colName);
    }

    private void RenameColumnInternal(string oldName, string newName)
    {
        int idx = Columns.IndexOf(oldName);
        if (idx < 0) return;
        Columns[idx] = newName;
        if (ColumnFormulas.Remove(oldName, out var f))
            ColumnFormulas[newName] = f;
        foreach (var row in Rows)
        {
            var val = row[oldName];
            row.Values.Remove(oldName);
            row[newName] = val;
        }
    }

    private sealed class TableSnapshot
    {
        public List<string> Columns { get; init; } = new();
        public List<RowSnap> Rows { get; init; } = new();
        public Dictionary<string, string> Formulas { get; init; } = new();

        public static TableSnapshot Capture(
            ObservableCollection<string> columns,
            ObservableCollection<TableDataRow> rows,
            Dictionary<string, string> formulas)
        {
            return new TableSnapshot
            {
                Columns = columns.ToList(),
                Formulas = new Dictionary<string, string>(formulas, StringComparer.OrdinalIgnoreCase),
                Rows = rows.Select(RowSnap.From).ToList()
            };
        }

        public void Restore(
            ObservableCollection<string> columns,
            ObservableCollection<TableDataRow> rows,
            Dictionary<string, string> formulas)
        {
            columns.Clear();
            foreach (var c in Columns) columns.Add(c);

            formulas.Clear();
            foreach (var kv in Formulas) formulas[kv.Key] = kv.Value;

            rows.Clear();
            foreach (var s in Rows)
            {
                rows.Add(s.ToRow());
            }
        }

        /// <summary>
        /// Complete copy of a row: cell values + hidden pairing keys PLUS every legacy photo
        /// field and every pairing-layer field. Used by undo/redo, transform snapshots and
        /// sheet cloning so no pairing metadata is dropped on restore.
        /// </summary>
        public sealed class RowSnap
        {
            public int RowNumber { get; set; }
            public bool IsSelected { get; set; }
            public string TagColor { get; set; } = "#00000000";

            // Legacy photo-matching metadata
            public string MatchedPhoto { get; set; } = "-";
            public int MatchScore { get; set; }
            public bool IsPhotoMatched { get; set; }
            public string MatchStatus { get; set; } = "BELUM DIPERIKSA";
            public string MatchNote { get; set; } = string.Empty;
            public string MatchCandidate { get; set; } = string.Empty;
            public bool IsForced { get; set; }
            public string Status { get; set; } = string.Empty;
            public string Note { get; set; } = string.Empty;
            public string MatchReason { get; set; } = string.Empty;
            public int Confidence { get; set; }
            public string SourceRowId { get; set; } = string.Empty;
            public string RawName { get; set; } = string.Empty;
            public string CleanName { get; set; } = string.Empty;
            public MatchDecisionStatus Decision { get; set; } = MatchDecisionStatus.NotFound;
            public bool NeedsConfirmation { get; set; } = true;

            // Pairing layer
            public PairingRowState PairingState { get; set; } = PairingRowState.None;
            public string PairingDetail { get; set; } = string.Empty;
            public string PairingDetailKey { get; set; } = string.Empty;
            public bool IsPhotoManual { get; set; }
            public bool IsPsdManual { get; set; }
            public bool IsPairingSkipped { get; set; }
            public bool IsPairingSuggested { get; set; }
            public string MatchedPsd { get; set; } = "-";
            public string MatchedPsdPath { get; set; } = string.Empty;
            public bool PhotoFileExists { get; set; }
            public bool PsdFileExists { get; set; }

            public Dictionary<string, string> Values { get; set; } = new();

            public static RowSnap From(TableDataRow r) => new()
            {
                RowNumber = r.RowNumber,
                IsSelected = r.IsSelected,
                TagColor = r.TagColor,
                MatchedPhoto = r.MatchedPhoto,
                MatchScore = r.MatchScore,
                IsPhotoMatched = r.IsPhotoMatched,
                MatchStatus = r.MatchStatus,
                MatchNote = r.MatchNote,
                MatchCandidate = r.MatchCandidate,
                IsForced = r.IsForced,
                Status = r.Status,
                Note = r.Note,
                MatchReason = r.MatchReason,
                Confidence = r.Confidence,
                SourceRowId = r.SourceRowId,
                RawName = r.RawName,
                CleanName = r.CleanName,
                Decision = r.Decision,
                NeedsConfirmation = r.NeedsConfirmation,
                PairingState = r.PairingState,
                PairingDetail = r.PairingDetail,
                PairingDetailKey = r.PairingDetailKey,
                IsPhotoManual = r.IsPhotoManual,
                IsPsdManual = r.IsPsdManual,
                IsPairingSkipped = r.IsPairingSkipped,
                IsPairingSuggested = r.IsPairingSuggested,
                MatchedPsd = r.MatchedPsd,
                MatchedPsdPath = r.MatchedPsdPath,
                PhotoFileExists = r.PhotoFileExists,
                PsdFileExists = r.PsdFileExists,
                Values = new Dictionary<string, string>(r.Values)
            };

            public TableDataRow ToRow() => new()
            {
                RowNumber = RowNumber,
                IsSelected = IsSelected,
                TagColor = TagColor,
                MatchedPhoto = MatchedPhoto,
                MatchScore = MatchScore,
                IsPhotoMatched = IsPhotoMatched,
                MatchStatus = MatchStatus,
                MatchNote = MatchNote,
                MatchCandidate = MatchCandidate,
                IsForced = IsForced,
                Status = Status,
                Note = Note,
                MatchReason = MatchReason,
                Confidence = Confidence,
                SourceRowId = SourceRowId,
                RawName = RawName,
                CleanName = CleanName,
                Decision = Decision,
                NeedsConfirmation = NeedsConfirmation,
                PairingState = PairingState,
                PairingDetail = PairingDetail,
                PairingDetailKey = PairingDetailKey,
                IsPhotoManual = IsPhotoManual,
                IsPsdManual = IsPsdManual,
                IsPairingSkipped = IsPairingSkipped,
                IsPairingSuggested = IsPairingSuggested,
                MatchedPsd = MatchedPsd,
                MatchedPsdPath = MatchedPsdPath,
                PhotoFileExists = PhotoFileExists,
                PsdFileExists = PsdFileExists,
                Values = new Dictionary<string, string>(Values)
            };
        }
    }
}
