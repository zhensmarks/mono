using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BMachine.UI.Services;
using System.Linq;
using ImageMagick;
using NaturalSort.Extension;
namespace BMachine.UI.ViewModels;

public class MantraNamaSettings
{
    [JsonPropertyName("useRegex")]
    public bool UseRegex { get; set; } = false;
    [JsonPropertyName("caseSensitive")]
    public bool CaseSensitive { get; set; } = false;
    [JsonPropertyName("matchAllOccurrences")]
    public bool MatchAllOccurrences { get; set; } = true;
    [JsonPropertyName("excludeExtension")]
    public bool ExcludeExtension { get; set; } = true;
}
public class RenamePreviewItem : ObservableObject
{
    public string OriginalName { get; set; } = "";
    public string OriginalPath { get; set; } = "";
    public string FolderName { get; set; } = "";
    public string FolderLabel { get; set; } = "";
    public bool IsHeader { get; set; }
    public bool HasFolder => !string.IsNullOrEmpty(FolderName);

    private Bitmap? _thumbnail;
    public Bitmap? Thumbnail
    {
        get => _thumbnail;
        set => SetProperty(ref _thumbnail, value);
    }

    private string _newName = "";
    public string NewName
    {
        get => _newName;
        set => SetProperty(ref _newName, value);
    }

    // Visual indicator: sudah dipasangkan di AdvancedPairs
    private bool _isPaired;
    public bool IsPaired
    {
        get => _isPaired;
        set => SetProperty(ref _isPaired, value);
    }
}
public class AdvancedRenamePair : ObservableObject
{
    public string ReferenceName { get; set; } = "";
    public string ReferencePath { get; set; } = "";
    public RenamePreviewItem? ReferencePreview { get; set; }
    private IReadOnlyList<RenamePreviewItem> _targetOptions = Array.Empty<RenamePreviewItem>();
    public IReadOnlyList<RenamePreviewItem> TargetOptions { get => _targetOptions; set => SetProperty(ref _targetOptions, value); }
    private RenamePreviewItem? _selectedTargetItem;
    public RenamePreviewItem? SelectedTargetItem
    {
        get => _selectedTargetItem;
        set
        {
            var sameSource = string.Equals(_selectedTargetItem?.OriginalPath, value?.OriginalPath, StringComparison.OrdinalIgnoreCase);
            if (!SetProperty(ref _selectedTargetItem, value)) return;
            TargetName = value?.OriginalName ?? "";
            TargetPath = value?.OriginalPath ?? "";
            if (!sameSource) IsReviewed = false;
            TargetChanged?.Invoke(this);
        }
    }
    private string _targetName = "";
    public string TargetName { get => _targetName; set => SetProperty(ref _targetName, value); }
    private string _targetPath = "";
    public string TargetPath { get => _targetPath; set => SetProperty(ref _targetPath, value); }
    private string _resultName = "";
    public string ResultName { get => _resultName; set => SetProperty(ref _resultName, value); }
    private bool _isReviewed;
    public bool IsReviewed
    {
        get => _isReviewed;
        set
        {
            if (!SetProperty(ref _isReviewed, value)) return;
            OnPropertyChanged(nameof(ReviewStateLabel));
            ReviewChanged?.Invoke(this);
        }
    }
    private bool _isSelectedForBulkReview = false;
    public bool IsSelectedForBulkReview { get => _isSelectedForBulkReview; set => SetProperty(ref _isSelectedForBulkReview, value); }
    public string ReviewStateLabel => IsReviewed
        ? MantraNamaViewModel.Text("reviewStateReviewed", "REVIEWED")
        : MantraNamaViewModel.Text("reviewStateNotReviewed", "NOT REVIEWED");
    private string _status = MantraNamaViewModel.Text("pairStatusReady", "Ready");
    private string? _statusKey = "pairStatusReady";
    private string _statusFallback = "Ready";
    private object?[] _statusArgs = Array.Empty<object?>();
    private bool _isConflict;
    private bool _isReady;
    private string? _planIssue;
    public bool IsConflict { get => _isConflict; private set => SetProperty(ref _isConflict, value); }
    public bool IsReady { get => _isReady; private set => SetProperty(ref _isReady, value); }
    public string Status
    {
        get => _status;
        set
        {
            _statusKey = null;
            _planIssue = null;
            IsConflict = false;
            IsReady = false;
            SetProperty(ref _status, value);
        }
    }
    public void SetStatus(string key, string fallback, bool isConflict = false, params object?[] args)
    {
        _statusKey = key;
        _statusFallback = fallback;
        _statusArgs = args;
        _planIssue = null;
        IsConflict = isConflict;
        IsReady = string.Equals(key, "pairStatusReady", StringComparison.Ordinal);
        var copy = args.Length == 0
            ? MantraNamaViewModel.Text(key, fallback)
            : MantraNamaViewModel.Format(key, fallback, args);
        SetProperty(ref _status, copy, nameof(Status));
    }
    public void SetPlanIssue(string reason)
    {
        _planIssue = reason;
        _statusKey = "pairStatusConflict";
        _statusFallback = "Conflict: {0}";
        _statusArgs = new object?[] { MantraNamaViewModel.PlanIssueText(reason) };
        IsConflict = true;
        IsReady = false;
        SetProperty(ref _status, MantraNamaViewModel.PlanConflictStatus(reason), nameof(Status));
    }
    public void RefreshLocalizedStatus()
    {
        if (_planIssue != null)
        {
            _statusArgs = new object?[] { MantraNamaViewModel.PlanIssueText(_planIssue) };
            SetProperty(ref _status, MantraNamaViewModel.PlanConflictStatus(_planIssue), nameof(Status));
        }
        else if (_statusKey != null)
        {
            var copy = _statusArgs.Length == 0
                ? MantraNamaViewModel.Text(_statusKey, _statusFallback)
                : MantraNamaViewModel.Format(_statusKey, _statusFallback, _statusArgs);
            SetProperty(ref _status, copy, nameof(Status));
        }
    }
    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(ReviewStateLabel));
        RefreshLocalizedStatus();
    }

    public event Action<AdvancedRenamePair>? TargetChanged;
    public event Action<AdvancedRenamePair>? ReviewChanged;
}

public sealed record AdvancedUnmatchedFile(string Side, string FileName);

public record AdvancedRenameUndo(string OldPath, string NewPath);


public partial class MantraNamaViewModel : ObservableObject
{
    internal static string Text(string key, string fallback) => LocalizationRuntime.Current?.GetString("mantranamamsg." + key, fallback) ?? fallback;
    internal static string Format(string key, string fallback, params object?[] args) => string.Format(LocalizationRuntime.Current?.CurrentLanguage ?? System.Globalization.CultureInfo.GetCultureInfo("en-US"), Text(key, fallback), args);

    private static string PairFilterLabel(string key) => key switch
    {
        "filterPairsUnreviewed" => Text(key, "Unreviewed / uncertain"),
        "filterPairsConflict" => Text(key, "Conflicts"),
        "filterPairsUnmatched" => Text(key, "Unpaired"),
        _ => Text("filterPairsAll", "All suggestions")
    };

    private static string PairFilterKey(string value)
    {
        foreach (var key in new[] { "filterPairsAll", "filterPairsUnreviewed", "filterPairsConflict", "filterPairsUnmatched" })
        {
            var label = PairFilterLabel(key);
            if (string.Equals(value, label, StringComparison.Ordinal)
                || string.Equals(value, EnglishPairFilterLabel(key), StringComparison.Ordinal)
                || string.Equals(value, IndonesianPairFilterLabel(key), StringComparison.Ordinal)) return key;
        }
        return "filterPairsAll";
    }

    private static string EnglishPairFilterLabel(string key) => key switch
    {
        "filterPairsUnreviewed" => "Unreviewed / uncertain",
        "filterPairsConflict" => "Conflicts",
        "filterPairsUnmatched" => "Unpaired",
        _ => "All suggestions"
    };

    private static string IndonesianPairFilterLabel(string key) => key switch
    {
        "filterPairsUnreviewed" => "Belum ditinjau / ragu",
        "filterPairsConflict" => "Konflik",
        "filterPairsUnmatched" => "Tanpa pasangan",
        _ => "Semua usulan"
    };

    private static bool IsAllImagesLabel(string value) =>
        string.Equals(value, Text("filterImagesAll", "All images"), StringComparison.Ordinal)
        || string.Equals(value, "All images", StringComparison.Ordinal)
        || string.Equals(value, "Semua gambar", StringComparison.Ordinal);

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LanguageService.CurrentLanguage) && !string.IsNullOrEmpty(e.PropertyName)) return;

        var pairFilterKey = PairFilterKey(AdvancedPairFilter);
        var referenceFilter = IsAllImagesLabel(AdvancedReferenceFilter);
        var targetFilter = IsAllImagesLabel(AdvancedTargetFilter);
        var referenceSortKey = SortByKey(AdvancedReferenceSortBy);
        var targetSortKey = SortByKey(AdvancedTargetSortBy);
        OnPropertyChanged(nameof(AdvancedPairFilterOptions));
        OnPropertyChanged(nameof(AdvancedFileFilters));
        OnPropertyChanged(nameof(SortOptions));
        _isUpdatingLocalizedSelections = true;
        try
        {
            AdvancedPairFilter = PairFilterLabel(pairFilterKey);
            AdvancedReferenceSortBy = Text(referenceSortKey, "Name / No.");
            AdvancedTargetSortBy = Text(targetSortKey, "Name / No.");
            if (referenceFilter) AdvancedReferenceFilter = Text("filterImagesAll", "All images");
            if (targetFilter) AdvancedTargetFilter = Text("filterImagesAll", "All images");
        }
        finally { _isUpdatingLocalizedSelections = false; }
        foreach (var pair in AdvancedPairs) pair.RefreshLocalization();
        RefreshUnmatchedFiles();
        RefreshFolderHeaders();
        RefreshUndoLabel();
    }

    internal static string PlanIssueText(string reason) => reason switch
    {
        "satu file sumber dipakai lebih dari sekali" => Text("planIssueDuplicateSource", "One source file is used more than once"),
        "beberapa file memiliki nama tujuan yang sama" => Text("planIssueDuplicateDestination", "Several files have the same destination name"),
        "file sumber tidak ditemukan" => Text("planIssueSourceMissing", "The source file was not found"),
        "nama tujuan sudah digunakan oleh file yang tidak ikut dipindahkan" => Text("planIssueDestinationUsed", "The destination name is already in use by a file that will not be moved"),
        _ => reason
    };

    internal static string PlanConflictStatus(string reason) =>
        Format("pairStatusConflict", "Conflict: {0}", PlanIssueText(reason));


    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "BMachine", "mantra-nama-settings.json");

    private static void SaveSettings(MantraNamaSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (dir != null) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch { }
    }

    private static MantraNamaSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<MantraNamaSettings>(json) ?? new();
            }
        }
        catch { }
        return new();
    }

    public MantraNamaViewModel()
    {
        if (LocalizationRuntime.Current is { } language)
            language.PropertyChanged += OnLanguageChanged;
        var loaded = LoadSettings();
        UseRegex = loaded.UseRegex;
        CaseSensitive = loaded.CaseSensitive;
        MatchAllOccurrences = loaded.MatchAllOccurrences;
        ExcludeExtension = loaded.ExcludeExtension;
    }
    [ObservableProperty] private bool _isAdvancedMode;
    [ObservableProperty] private bool _isThumbnailMode;
    [ObservableProperty] private bool _autoPairEnabled = true;
    [ObservableProperty] private bool _advancedRenameSiblings = true;
    // Pengaturan jumlah kolom thumbnail per panel (1-4)
    [ObservableProperty] private int _advancedReferenceColumns = 2;
    [ObservableProperty] private int _advancedTargetColumns = 2;
    // Grouping per folder saat subfolder aktif
    [ObservableProperty] private bool _advancedGroupByFolder = true;
    // Urutan tetap memakai label lokal, tetapi pemilahan memakai key semantik.
    [ObservableProperty] private string _advancedReferenceSortBy = Text("sortByName", "Name / No.");
    [ObservableProperty] private string _advancedTargetSortBy = Text("sortByName", "Name / No.");
    // Backward-compat alias (dipakai di beberapa tempat lama)
    public string AdvancedSortBy
    {
        get => AdvancedReferenceSortBy;
        set { AdvancedReferenceSortBy = value; AdvancedTargetSortBy = value; }
    }
    public IReadOnlyList<string> SortOptions => new[] { Text("sortByName", "Name / No."), Text("sortByType", "Type") };
    public IReadOnlyList<int> ColumnOptions { get; } = new[] { 1, 2, 3, 4 };

    private static string SortByKey(string value) =>
        string.Equals(value, Text("sortByType", "Type"), StringComparison.Ordinal)
        || string.Equals(value, "Type", StringComparison.Ordinal)
        || string.Equals(value, "Tipe", StringComparison.Ordinal)
            ? "sortByType" : "sortByName";

    // Counter per panel
    [ObservableProperty] private int _advancedReferenceCount;
    [ObservableProperty] private int _advancedTargetCount;
    [ObservableProperty] private string _advancedUnmatchedSummary = "";

    // Undo stack
    private readonly Stack<List<AdvancedRenameUndo>> _undoStack = new();
    public bool CanUndo => _undoStack.Count > 0;
    private static string UndoLabelForCount(int count) => Format("undoLabel", "Undo rename ({0} files)", count);
    private void RefreshUndoLabel() => UndoLabel = CanUndo ? UndoLabelForCount(_undoStack.Peek().Count) : "";

    [ObservableProperty] private string _undoLabel = "";
    public bool IsListMode
    {
        get => !IsThumbnailMode;
        set { if (value) IsThumbnailMode = false; }
    }
    [ObservableProperty] private string _advancedReferenceDirectory = string.Empty;
    [ObservableProperty] private string _advancedTargetDirectory = string.Empty;
    [ObservableProperty] private string _advancedReferenceFilter = Text("filterImagesAll", "All images");
    [ObservableProperty] private string _advancedTargetFilter = Text("filterImagesAll", "All images");
    [ObservableProperty] private bool _advancedIncludeSubfolders;
    [ObservableProperty] private string _advancedReferenceSearch = string.Empty;
    [ObservableProperty] private string _advancedTargetSearch = string.Empty;
    [ObservableProperty] private RenamePreviewItem? _selectedAdvancedReference;
    [ObservableProperty] private RenamePreviewItem? _selectedAdvancedTarget;
    [ObservableProperty] private string _advancedPairFilter = Text("filterPairsAll", "All suggestions");
    public ObservableCollection<RenamePreviewItem> AdvancedReferenceFiles { get; } = new();
    public ObservableCollection<RenamePreviewItem> AdvancedTargetFiles { get; } = new();
    public ObservableCollection<AdvancedRenamePair> AdvancedPairs { get; } = new();
    public ObservableCollection<AdvancedRenamePair> VisibleAdvancedPairs { get; } = new();
    public ObservableCollection<AdvancedUnmatchedFile> AdvancedUnmatchedFiles { get; } = new();
    public IReadOnlyList<string> AdvancedPairFilterOptions => new[] { Text("filterPairsAll", "All suggestions"), Text("filterPairsUnreviewed", "Unreviewed / uncertain"), Text("filterPairsConflict", "Conflicts"), Text("filterPairsUnmatched", "Unpaired") };
    public bool ShowUnmatchedFiles => string.Equals(PairFilterKey(AdvancedPairFilter), "filterPairsUnmatched", StringComparison.Ordinal);
    public bool ShowPairList => !ShowUnmatchedFiles;
    public IReadOnlyList<string> AdvancedFileFilters => new[] { Text("filterImagesAll", "All images"), "JPG / JPEG", "PNG", "WEBP", "BMP", "GIF" };
    private List<RenamePreviewItem> _advancedReferenceMaster = new();
    private List<RenamePreviewItem> _advancedTargetMaster = new();
    private bool _isRefreshingAdvancedTargetChoices;
    private bool _isUpdatingLocalizedSelections;
    partial void OnAdvancedReferenceSearchChanged(string value) => RefreshAdvancedReferenceList();
    partial void OnAdvancedTargetSearchChanged(string value) => RefreshAdvancedTargetList();
    partial void OnAdvancedPairFilterChanged(string value)
    {
        OnPropertyChanged(nameof(ShowUnmatchedFiles));
        OnPropertyChanged(nameof(ShowPairList));
        RefreshVisibleAdvancedPairs();
    }
    partial void OnAdvancedReferenceFilterChanged(string value)
    {
        if (_isUpdatingLocalizedSelections) return;
        _advancedReferenceMaster = LoadAdvancedFiles(AdvancedReferenceDirectory, value, AdvancedReferenceSortBy);
        RefreshAdvancedReferenceList();
        if (!IsThumbnailMode && AutoPairEnabled) AutoPairByOrder();
    }
    partial void OnAdvancedTargetFilterChanged(string value)
    {
        if (_isUpdatingLocalizedSelections) return;
        _advancedTargetMaster = LoadAdvancedFiles(AdvancedTargetDirectory, value, AdvancedTargetSortBy);
        RefreshAdvancedTargetList();
        if (!IsThumbnailMode && AutoPairEnabled) AutoPairByOrder();
    }
    partial void OnAdvancedIncludeSubfoldersChanged(bool value) => ReloadAdvancedFiles();
    private void SetAdvancedPath(string path, bool reference)
    {
        if (File.Exists(path))
        {
            var directory = Path.GetDirectoryName(path) ?? string.Empty;
            if (reference) AdvancedReferenceDirectory = directory; else AdvancedTargetDirectory = directory;
            ReloadAdvancedFiles();
            var master = reference ? _advancedReferenceMaster : _advancedTargetMaster;
            var filtered = master.Where(x => string.Equals(x.OriginalPath, path, StringComparison.OrdinalIgnoreCase)).ToList();
            if (reference) _advancedReferenceMaster = filtered; else _advancedTargetMaster = filtered;
            RefreshAdvancedLists();
            return;
        }
        if (Directory.Exists(path))
        {
            if (reference) SetAdvancedReferenceDirectory(path); else SetAdvancedTargetDirectory(path);
        }
    }
    public void SetAdvancedReferenceDirectory(string directory)
    {
        AdvancedReferenceDirectory = directory;
        _advancedReferenceMaster = LoadAdvancedFiles(directory, AdvancedReferenceFilter, AdvancedReferenceSortBy);
        RefreshAdvancedReferenceList();
        if (AutoPairEnabled && _advancedTargetMaster.Count > 0) AutoPairByOrder();
    }
    public void SetAdvancedTargetDirectory(string directory)
    {
        AdvancedTargetDirectory = directory;
        _advancedTargetMaster = LoadAdvancedFiles(directory, AdvancedTargetFilter, AdvancedTargetSortBy);
        RefreshAdvancedTargetList();
        if (AutoPairEnabled && _advancedReferenceMaster.Count > 0) AutoPairByOrder();
    }
    public void SetAdvancedReferencePath(string path) => SetAdvancedPath(path, true);
    public void SetAdvancedTargetPath(string path) => SetAdvancedPath(path, false);
    private static bool SupportedImage(string path) => new[] { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    private static bool MatchesFilter(string path, string filter)
    {
        if (string.IsNullOrWhiteSpace(filter) || IsAllImagesLabel(filter)) return true;
        var ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        if (filter.Contains("JPG", StringComparison.OrdinalIgnoreCase) || filter.Contains("JPEG", StringComparison.OrdinalIgnoreCase))
        {
            return ext is "jpg" or "jpeg";
        }
        return string.Equals(ext, filter.Trim().ToLowerInvariant(), StringComparison.OrdinalIgnoreCase);
    }
    private List<RenamePreviewItem> LoadAdvancedFiles(string directory, string filter, string? sortBy = null)
    {
        if (!Directory.Exists(directory)) return new();
        try
        {
            var option = AdvancedIncludeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            var files = Directory.EnumerateFiles(directory, "*.*", option)
                .Where(SupportedImage)
                .Where(f => MatchesFilter(f, filter))
                .Take(10000)
                .ToList();
            bool group = AdvancedIncludeSubfolders && AdvancedGroupByFolder;
            bool byType = SortByKey(sortBy ?? AdvancedReferenceSortBy) == "sortByType";
            if (group)
            {
                var grouped = files.OrderBy(f => RelativeFolder(directory, f), StringComparer.OrdinalIgnoreCase.WithNaturalSort());
                grouped = byType
                    ? grouped.ThenBy(f => Path.GetExtension(f), StringComparer.OrdinalIgnoreCase.WithNaturalSort())
                              .ThenBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase.WithNaturalSort())
                    : grouped.ThenBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase.WithNaturalSort());
                files = grouped.ToList();
            }
            else
            {
                files = byType
                    ? files.OrderBy(f => Path.GetExtension(f), StringComparer.OrdinalIgnoreCase.WithNaturalSort())
                           .ThenBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase.WithNaturalSort()).ToList()
                    : files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase.WithNaturalSort()).ToList();
            }
            return files.Select(f =>
            {
                var item = new RenamePreviewItem { OriginalName = Path.GetFileName(f), OriginalPath = f, NewName = Path.GetFileName(f) };
                if (group)
                {
                    item.FolderName = Path.GetDirectoryName(f) ?? "";
                    item.FolderLabel = RelativeFolder(directory, f);
                }
                return item;
            }).ToList();
        }
        catch { return new(); }
    }
    private static string RelativeFolder(string root, string file)
    {
        try
        {
            var dir = Path.GetDirectoryName(file) ?? "";
            if (string.Equals(dir, root, StringComparison.OrdinalIgnoreCase)) return ".";
            return Path.GetRelativePath(root, dir);
        }
        catch { return Path.GetFileName(Path.GetDirectoryName(file) ?? ""); }
    }
    private static string FolderCountLabel(int count) => Format("folderFileCount", "{0} files", count);
    private void RefreshFolderHeaders()
    {
        RefreshFolderHeaders(AdvancedReferenceFiles, _advancedReferenceMaster);
        RefreshFolderHeaders(AdvancedTargetFiles, _advancedTargetMaster);
    }
    private static void RefreshFolderHeaders(IEnumerable<RenamePreviewItem> displayed, List<RenamePreviewItem> master)
    {
        foreach (var header in displayed.Where(item => item.IsHeader))
            header.NewName = FolderCountLabel(master.Count(file => string.Equals(file.FolderName, header.FolderName, StringComparison.OrdinalIgnoreCase)));
    }

    private List<RenamePreviewItem> BuildDisplayList(List<RenamePreviewItem> master, string search, int max)
    {
        var filtered = master.Where(x => string.IsNullOrWhiteSpace(search) || x.OriginalName.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        bool group = AdvancedIncludeSubfolders && AdvancedGroupByFolder;
        var result = new List<RenamePreviewItem>();
        if (!group)
        {
            foreach (var item in filtered.Take(max)) result.Add(item);
            return result;
        }
        string? last = null;
        int shown = 0;
        foreach (var item in filtered)
        {
            if (!string.Equals(last, item.FolderName, StringComparison.OrdinalIgnoreCase))
            {
                last = item.FolderName;
                var count = filtered.Count(x => string.Equals(x.FolderName, item.FolderName, StringComparison.OrdinalIgnoreCase));
                result.Add(new RenamePreviewItem { IsHeader = true, FolderName = item.FolderName, FolderLabel = item.FolderLabel, OriginalName = item.FolderLabel, NewName = FolderCountLabel(count) });
            }
            if (shown >= max) break;
            result.Add(item);
            shown++;
        }
        return result;
    }
    private void ReloadAdvancedFiles()
    {
        _advancedReferenceMaster = LoadAdvancedFiles(AdvancedReferenceDirectory, AdvancedReferenceFilter, AdvancedReferenceSortBy);
        _advancedTargetMaster = LoadAdvancedFiles(AdvancedTargetDirectory, AdvancedTargetFilter, AdvancedTargetSortBy);
        RefreshAdvancedLists();
        if (!IsThumbnailMode && AutoPairEnabled) AutoPairByOrder();
    }
    partial void OnIsThumbnailModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsListMode));
        if (!value && AutoPairEnabled) AutoPairByOrder();
        else if (value) LoadVisibleThumbnails();
    }
    partial void OnAutoPairEnabledChanged(bool value)
    {
        if (value && !IsThumbnailMode) AutoPairByOrder();
    }
    private CancellationTokenSource? _thumbnailCts;
    private void LoadVisibleThumbnails()
    {
        _thumbnailCts?.Cancel();
        _thumbnailCts = new CancellationTokenSource();
        var token = _thumbnailCts.Token;
        var refItems = AdvancedReferenceFiles.Where(x => x.Thumbnail == null && !x.IsHeader).ToList();
        var tgtItems = AdvancedTargetFiles.Where(x => x.Thumbnail == null && !x.IsHeader).ToList();
        if (refItems.Count == 0 && tgtItems.Count == 0) return;
        Task.Run(() =>
        {
            var combined = new List<RenamePreviewItem>();
            int maxCount = Math.Max(refItems.Count, tgtItems.Count);
            for (int i = 0; i < maxCount; i++)
            {
                if (i < refItems.Count) combined.Add(refItems[i]);
                if (i < tgtItems.Count) combined.Add(tgtItems[i]);
            }
            var options = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2),
                CancellationToken = token
            };
            try
            {
                Parallel.ForEach(combined, options, item =>
                {
                    if (token.IsCancellationRequested || item.Thumbnail != null) return;
                    var bmp = LoadThumbnail(item.OriginalPath);
                    if (bmp != null && !token.IsCancellationRequested)
                    {
                        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                        {
                            if (!token.IsCancellationRequested) item.Thumbnail = bmp;
                        });
                    }
                });
            }
            catch (OperationCanceledException) { }
            catch { }
        }, token);
    }
    private static Bitmap? LoadThumbnail(string path)
    {
        try
        {
            var settings = new MagickReadSettings { Width = 140, Height = 180 };
            using var img = new MagickImage(path, settings);
            img.AutoOrient();
            img.Resize(new MagickGeometry(140, 180) { IgnoreAspectRatio = false });
            using var ms = new MemoryStream();
            img.Write(ms, MagickFormat.Png);
            ms.Position = 0;
            return new Bitmap(ms);
        }
        catch
        {
            try
            {
                using var stream = File.OpenRead(path);
                return Bitmap.DecodeToWidth(stream, 140, BitmapInterpolationMode.MediumQuality);
            }
            catch { return null; }
        }
    }
    private void AutoPairByOrder()
    {
        AdvancedPairs.Clear();
        AdvancedUnmatchedFiles.Clear();
        var refList = _advancedReferenceMaster.Take(500).ToList();
        var tgtList = _advancedTargetMaster.Take(500).ToList();
        var count = Math.Min(refList.Count, tgtList.Count);
        for (int i = 0; i < count; i++)
        {
            var pair = CreateAdvancedPair(refList[i], tgtList[i]);
            AdvancedPairs.Add(pair);
        }
        RefreshUnmatchedFiles();
        RefreshPairedFlags();
        RefreshPairStatuses();
        LoadAdvancedPairThumbnails();
        StatusText = count > 0
            ? Format("draftCreated", "Initial draft created: {0} pairs NOT REVIEWED. Order is only a starting suggestion—not visual identity recognition. Check thumbnails and correct targets before marking pairs reviewed.", count)
            : Text("noFilesToSuggest", "No files available to suggest pairs for.");
    }
    private void RefreshUnmatchedFiles()
    {
        var referencesInPairs = AdvancedPairs.Select(pair => pair.ReferencePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targetsInPairs = AdvancedPairs.Select(pair => pair.TargetPath).Where(path => !string.IsNullOrWhiteSpace(path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unmatchedReferences = _advancedReferenceMaster.Where(file => !referencesInPairs.Contains(file.OriginalPath)).ToList();
        var unmatchedTargets = _advancedTargetMaster.Where(file => !targetsInPairs.Contains(file.OriginalPath)).ToList();
        AdvancedUnmatchedFiles.Clear();
        foreach (var file in unmatchedReferences) AdvancedUnmatchedFiles.Add(new AdvancedUnmatchedFile(Text("unmatchedReferenceSide", "Reference"), file.OriginalName));
        foreach (var file in unmatchedTargets) AdvancedUnmatchedFiles.Add(new AdvancedUnmatchedFile(Text("unmatchedTargetSide", "Photo"), file.OriginalName));
        var summary = new List<string>();
        if (unmatchedReferences.Count > 0) summary.Add(Format("unmatchedReferenceSummary", "Unpaired references ({0}): {1}", unmatchedReferences.Count, string.Join(", ", unmatchedReferences.Take(4).Select(file => file.OriginalName))));
        if (unmatchedTargets.Count > 0) summary.Add(Format("unmatchedTargetSummary", "Unpaired photos ({0}): {1}", unmatchedTargets.Count, string.Join(", ", unmatchedTargets.Take(4).Select(file => file.OriginalName))));
        if (_advancedReferenceMaster.Count > 500 || _advancedTargetMaster.Count > 500) summary.Add(Text("unmatchedLimitSummary", "Suggestions are limited to 500 files per side"));
        AdvancedUnmatchedSummary = summary.Count == 0 ? Text("unmatchedNoneSummary", "No unpaired files remain.") : string.Join(" · ", summary);
    }
    private AdvancedRenamePair CreateAdvancedPair(RenamePreviewItem reference, RenamePreviewItem target)
    {
        var pair = new AdvancedRenamePair
        {
            ReferenceName = reference.OriginalName,
            ReferencePath = reference.OriginalPath,
            ReferencePreview = reference,
            TargetOptions = _advancedTargetMaster.ToList()
        };
        pair.SelectedTargetItem = target;
        pair.ResultName = Path.GetFileNameWithoutExtension(reference.OriginalName) + Path.GetExtension(target.OriginalName);
        pair.TargetChanged += OnAdvancedPairTargetChanged;
        pair.ReviewChanged += _ => RefreshPairStatuses();
        return pair;
    }
    private void OnAdvancedPairTargetChanged(AdvancedRenamePair pair)
    {
        pair.ResultName = pair.SelectedTargetItem == null
            ? ""
            : Path.GetFileNameWithoutExtension(pair.ReferenceName) + Path.GetExtension(pair.TargetName);
        RefreshPairStatuses();
        RefreshPairedFlags();
        LoadAdvancedPairThumbnails();
        if (!_isRefreshingAdvancedTargetChoices) RefreshUnmatchedFiles();
    }
    private void RefreshPairStatuses()
    {
        var pairs = AdvancedPairs.ToList();
        var duplicateTargets = pairs.Where(p => !string.IsNullOrWhiteSpace(p.TargetPath))
            .GroupBy(p => p.TargetPath, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).SelectMany(g => g).ToHashSet();
        var destinations = pairs.Where(p => !string.IsNullOrWhiteSpace(p.TargetPath) && !string.IsNullOrWhiteSpace(p.ResultName))
            .Select(p => (Pair: p, Path: Path.Combine(Path.GetDirectoryName(p.TargetPath) ?? "", p.ResultName)))
            .ToList();
        var duplicateDestinations = destinations.GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).SelectMany(g => g).Select(x => x.Pair).ToHashSet();
        var reviewedSources = pairs.Where(p => p.IsReviewed && !string.IsNullOrWhiteSpace(p.TargetPath))
            .Select(p => p.TargetPath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in pairs)
        {
            if (pair.SelectedTargetItem == null || string.IsNullOrWhiteSpace(pair.TargetPath)) { pair.SetStatus("pairStatusTargetNotSelected", "Target not selected"); continue; }
            if (!File.Exists(pair.TargetPath)) { pair.SetStatus("pairStatusTargetNotFound", "Target not found"); continue; }
            if (duplicateTargets.Contains(pair)) { pair.SetStatus("pairStatusDuplicateTarget", "Conflict: duplicate target", isConflict: true); continue; }
            if (duplicateDestinations.Contains(pair)) { pair.SetStatus("pairStatusDuplicateDestination", "Conflict: duplicate destination name", isConflict: true); continue; }
            if (string.IsNullOrWhiteSpace(pair.ResultName) || Path.GetFileName(pair.ResultName) != pair.ResultName || pair.ResultName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            { pair.SetStatus("pairStatusInvalidName", "Conflict: invalid name", isConflict: true); continue; }
            var destination = Path.Combine(Path.GetDirectoryName(pair.TargetPath) ?? "", pair.ResultName);
            if (string.Equals(destination, pair.TargetPath, StringComparison.OrdinalIgnoreCase))
            { pair.SetStatus(pair.IsReviewed ? "pairStatusUnchanged" : "pairStatusNotReviewed", pair.IsReviewed ? "Unchanged" : "Not reviewed"); continue; }
            if ((File.Exists(destination) || Directory.Exists(destination)) && !reviewedSources.Contains(destination))
            { pair.SetStatus("pairStatusDestinationExists", "Conflict: destination already exists", isConflict: true); continue; }
            if (!pair.IsReviewed) { pair.SetStatus("pairStatusNotReviewed", "Not reviewed"); continue; }
            pair.SetStatus("pairStatusReady", "Ready");
        }
        RefreshVisibleAdvancedPairs();
    }
    private void RefreshVisibleAdvancedPairs()
    {
        VisibleAdvancedPairs.Clear();
        IEnumerable<AdvancedRenamePair> visible = AdvancedPairs;
        var filterKey = PairFilterKey(AdvancedPairFilter);
        if (filterKey == "filterPairsUnreviewed")
            visible = visible.Where(pair => !pair.IsReviewed || pair.IsConflict);
        else if (filterKey == "filterPairsConflict")
            visible = visible.Where(pair => pair.IsConflict);
        foreach (var pair in visible) VisibleAdvancedPairs.Add(pair);
    }
    private void LoadAdvancedPairThumbnails()
    {
        var items = AdvancedPairs.SelectMany(p => new[] { p.ReferencePreview, p.SelectedTargetItem })
            .Where(x => x != null && x.Thumbnail == null && File.Exists(x.OriginalPath))
            .Cast<RenamePreviewItem>().DistinctBy(x => x.OriginalPath, StringComparer.OrdinalIgnoreCase).ToList();
        if (items.Count == 0) return;
        _ = Task.Run(() =>
        {
            Parallel.ForEach(items, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) }, item =>
            {
                var thumbnail = LoadThumbnail(item.OriginalPath);
                if (thumbnail != null)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => item.Thumbnail = thumbnail);
            });
        });
    }
    private void RefreshPendingTargetChoices()
    {
        var choices = _advancedTargetMaster.ToList();
        var pending = AdvancedPairs.Select(pair => new { Pair = pair, TargetPath = pair.TargetPath, WasReviewed = pair.IsReviewed }).ToList();
        _isRefreshingAdvancedTargetChoices = true;
        try
        {
            foreach (var entry in pending)
            {
                entry.Pair.TargetOptions = choices;
                var refreshedSelection = choices.FirstOrDefault(x => string.Equals(x.OriginalPath, entry.TargetPath, StringComparison.OrdinalIgnoreCase));
                entry.Pair.SelectedTargetItem = refreshedSelection;
                if (refreshedSelection != null && entry.WasReviewed) entry.Pair.IsReviewed = true;
            }
        }
        finally { _isRefreshingAdvancedTargetChoices = false; }
        RefreshUnmatchedFiles();
        RefreshPairStatuses();
        LoadAdvancedPairThumbnails();
    }
    [RelayCommand] private void ClearAdvancedPairs()
    {
        AdvancedPairs.Clear();
        RefreshUnmatchedFiles();
        RefreshVisibleAdvancedPairs();
        RefreshAdvancedLists();
    }
    [RelayCommand] private void RefreshAutoPair() => AutoPairByOrder();
    [RelayCommand] private void ReviewVisibleAdvancedPairs()
    {
        var selected = VisibleAdvancedPairs.Where(pair => pair.IsSelectedForBulkReview).ToList();
        if (selected.Count == 0)
        {
            StatusText = Text("reviewNone", "Select the visible pairs you have checked.");
            return;
        }
        foreach (var pair in selected)
        {
            pair.IsReviewed = true;
            pair.IsSelectedForBulkReview = false;
        }
        RefreshPairStatuses();
        StatusText = Format("reviewMarked", "{0} selected visible pairs marked as reviewed. Conflicts remain blocked until fixed.", selected.Count);
    }
    private void RefreshAdvancedReferenceList()
    {
        AdvancedReferenceFiles.Clear();
        foreach (var item in BuildDisplayList(_advancedReferenceMaster, AdvancedReferenceSearch, 500))
            AdvancedReferenceFiles.Add(item);
        AdvancedReferenceCount = _advancedReferenceMaster.Count;
        if (IsThumbnailMode) LoadVisibleThumbnails();
    }
    private void RefreshAdvancedTargetList()
    {
        AdvancedTargetFiles.Clear();
        foreach (var item in BuildDisplayList(_advancedTargetMaster, AdvancedTargetSearch, 500))
            AdvancedTargetFiles.Add(item);
        AdvancedTargetCount = _advancedTargetMaster.Count;
        if (IsThumbnailMode) LoadVisibleThumbnails();
    }
    private void RefreshAdvancedLists()
    {
        RefreshAdvancedReferenceList();
        RefreshAdvancedTargetList();
        RefreshPairedFlags();
        RefreshPairStatuses();
    }
    private void RefreshPairedFlags()
    {
        var refPaths = new HashSet<string>(AdvancedPairs.Select(p => p.ReferencePath), StringComparer.OrdinalIgnoreCase);
        var tgtPaths = new HashSet<string>(AdvancedPairs.Select(p => p.TargetPath), StringComparer.OrdinalIgnoreCase);
        foreach (var item in _advancedReferenceMaster) item.IsPaired = refPaths.Contains(item.OriginalPath);
        foreach (var item in _advancedTargetMaster) item.IsPaired = tgtPaths.Contains(item.OriginalPath);
    }
    partial void OnAdvancedGroupByFolderChanged(bool value) => ReloadAdvancedFiles();
    partial void OnAdvancedReferenceSortByChanged(string value)
    {
        if (_isUpdatingLocalizedSelections) return;
        _advancedReferenceMaster = LoadAdvancedFiles(AdvancedReferenceDirectory, AdvancedReferenceFilter, value);
        RefreshAdvancedReferenceList();
        if (!IsThumbnailMode && AutoPairEnabled) AutoPairByOrder();
    }
    partial void OnAdvancedTargetSortByChanged(string value)
    {
        if (_isUpdatingLocalizedSelections) return;
        _advancedTargetMaster = LoadAdvancedFiles(AdvancedTargetDirectory, AdvancedTargetFilter, value);
        RefreshAdvancedTargetList();
        if (!IsThumbnailMode && AutoPairEnabled) AutoPairByOrder();
    }
    [RelayCommand] private void AddAdvancedPair()
    {
        if (SelectedAdvancedReference == null && SelectedAdvancedTarget == null)
        {
            StatusText = Text("chooseBoth", "Choose one reference file on the left and one target file on the right.");
            return;
        }
        if (SelectedAdvancedReference == null)
        {
            StatusText = Text("chooseReference", "Choose a reference file in the left panel first.");
            return;
        }
        if (SelectedAdvancedTarget == null)
        {
            StatusText = Text("chooseTarget", "Choose a target file in the right panel first.");
            return;
        }
        if (SelectedAdvancedReference.IsHeader || SelectedAdvancedTarget.IsHeader)
        {
            StatusText = Text("headerNotPairable", "Folder headers cannot be paired. Choose a file below.");
            return;
        }
        if (AdvancedPairs.Any(x => string.Equals(x.TargetPath, SelectedAdvancedTarget.OriginalPath, StringComparison.OrdinalIgnoreCase)))
        {
            StatusText = Text("targetAlreadyPaired", "That target file already has a pair.");
            return;
        }
        if (AdvancedPairs.Any(x => string.Equals(x.ReferencePath, SelectedAdvancedReference.OriginalPath, StringComparison.OrdinalIgnoreCase)))
        {
            StatusText = Text("referenceAlreadyPaired", "That reference file already has a pair.");
            return;
        }
        var pair = CreateAdvancedPair(SelectedAdvancedReference, SelectedAdvancedTarget);
        AdvancedPairs.Add(pair);
        RefreshPairStatuses();
        RefreshUnmatchedFiles();
        LoadAdvancedPairThumbnails();
        RefreshPairedFlags();
        StatusText = Format("pairAdded", "Pair added: {0} → {1}. Review it after checking the images.", SelectedAdvancedTarget.OriginalName, pair.ResultName);
    }
 
    [RelayCommand] private void RemoveAdvancedPair(AdvancedRenamePair? pair)
    {
        if (pair == null) return;
        AdvancedPairs.Remove(pair);
        RefreshAdvancedLists();
        RefreshUnmatchedFiles();
    }

    public bool AssignAdvancedTarget(AdvancedRenamePair? pair, string targetPath)
    {
        if (pair == null || !AdvancedPairs.Contains(pair)) return false;
        var target = pair.TargetOptions.FirstOrDefault(item => string.Equals(item.OriginalPath, targetPath, StringComparison.OrdinalIgnoreCase));
        if (target == null) return false;
        pair.SelectedTargetItem = target;
        StatusText = Format("targetChanged", "Target for {0} changed to {1}. The suggestion is no longer reviewed.", pair.ReferenceName, target.OriginalName);
        return true;
    }
 
    private sealed class PlannedRenameOperation(AdvancedRenamePair? pair, string sourcePath, string destinationPath)
    {
        public AdvancedRenamePair? Pair { get; } = pair;
        public string SourcePath { get; } = sourcePath;
        public string DestinationPath { get; } = destinationPath;
    }

    private static (Dictionary<AdvancedRenamePair, string> PairErrors, string? GlobalError) InspectRenamePlan(IReadOnlyList<PlannedRenameOperation> operations)
    {
        var pairErrors = new Dictionary<AdvancedRenamePair, string>();
        string? globalError = null;
        void Mark(PlannedRenameOperation operation, string reason)
        {
            if (operation.Pair != null) pairErrors.TryAdd(operation.Pair, reason);
            else globalError ??= reason;
        }

        foreach (var group in operations.GroupBy(x => x.SourcePath, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1))
            foreach (var operation in group) Mark(operation, "satu file sumber dipakai lebih dari sekali");
        foreach (var group in operations.GroupBy(x => x.DestinationPath, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1))
            foreach (var operation in group) Mark(operation, "beberapa file memiliki nama tujuan yang sama");
        foreach (var operation in operations.Where(x => !File.Exists(x.SourcePath)))
            Mark(operation, "file sumber tidak ditemukan");

        while (true)
        {
            var previousIssueCount = pairErrors.Count + (globalError == null ? 0 : 1);
            var active = operations.Where(x => x.Pair == null ? globalError == null : !pairErrors.ContainsKey(x.Pair)).ToList();
            var activeSources = active.Select(x => x.SourcePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var operation in active)
            {
                if (string.Equals(operation.SourcePath, operation.DestinationPath, StringComparison.OrdinalIgnoreCase)) continue;
                if ((File.Exists(operation.DestinationPath) || Directory.Exists(operation.DestinationPath)) && !activeSources.Contains(operation.DestinationPath))
                    Mark(operation, "nama tujuan sudah digunakan oleh file yang tidak ikut dipindahkan");
            }
            if (pairErrors.Count + (globalError == null ? 0 : 1) == previousIssueCount) break;
        }
        return (pairErrors, globalError);
    }

    private List<PlannedRenameOperation> BuildRenameOperations(IReadOnlyList<AdvancedRenamePair> pairs)
    {
        var operations = new List<PlannedRenameOperation>();
        var primarySources = pairs.Select(x => x.TargetPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in pairs)
        {
            var directory = Path.GetDirectoryName(pair.TargetPath);
            if (string.IsNullOrWhiteSpace(directory)) throw new InvalidOperationException($"Folder target tidak valid: {pair.TargetName}");
            var destination = Path.Combine(directory, pair.ResultName);
            if (!string.Equals(pair.TargetPath, destination, StringComparison.OrdinalIgnoreCase))
                operations.Add(new PlannedRenameOperation(pair, pair.TargetPath, destination));

            if (!AdvancedRenameSiblings || string.Equals(Path.GetFileNameWithoutExtension(pair.TargetName), Path.GetFileNameWithoutExtension(pair.ResultName), StringComparison.OrdinalIgnoreCase)) continue;
            var oldBase = Path.GetFileNameWithoutExtension(pair.TargetName);
            var newBase = Path.GetFileNameWithoutExtension(pair.ResultName);
            foreach (var sibling in Directory.EnumerateFiles(directory, oldBase + ".*", SearchOption.TopDirectoryOnly))
            {
                if (primarySources.Contains(sibling) || !string.Equals(Path.GetFileNameWithoutExtension(sibling), oldBase, StringComparison.OrdinalIgnoreCase)) continue;
                var siblingDestination = Path.Combine(directory, newBase + Path.GetExtension(sibling));
                if (!string.Equals(sibling, siblingDestination, StringComparison.OrdinalIgnoreCase))
                    operations.Add(new PlannedRenameOperation(pair, sibling, siblingDestination));
            }
        }
        return operations;
    }

    private static List<AdvancedRenameUndo> ExecuteTwoPhaseRename(IReadOnlyList<PlannedRenameOperation> operations, Func<bool>? isCancelled = null)
    {
        var inspection = InspectRenamePlan(operations);
        if (inspection.GlobalError != null || inspection.PairErrors.Count > 0)
            throw new IOException(inspection.GlobalError ?? inspection.PairErrors.Values.First());

        var staged = new List<(PlannedRenameOperation Operation, string TemporaryPath, bool Committed)>();
        try
        {
            foreach (var operation in operations)
            {
                if (isCancelled?.Invoke() == true) throw new OperationCanceledException();
                var directory = Path.GetDirectoryName(operation.SourcePath) ?? throw new IOException("Folder sumber tidak valid.");
                string temporaryPath;
                do { temporaryPath = Path.Combine(directory, $".bmachine-rename-{Guid.NewGuid():N}.tmp"); }
                while (File.Exists(temporaryPath) || Directory.Exists(temporaryPath));
                File.Move(operation.SourcePath, temporaryPath);
                staged.Add((operation, temporaryPath, false));
            }
            for (var index = 0; index < staged.Count; index++)
            {
                if (isCancelled?.Invoke() == true) throw new OperationCanceledException();
                var entry = staged[index];
                if (File.Exists(entry.Operation.DestinationPath) || Directory.Exists(entry.Operation.DestinationPath))
                    throw new IOException($"Tujuan muncul saat proses berjalan: {entry.Operation.DestinationPath}");
                File.Move(entry.TemporaryPath, entry.Operation.DestinationPath);
                staged[index] = (entry.Operation, entry.TemporaryPath, true);
            }
            return operations.Select(x => new AdvancedRenameUndo(x.SourcePath, x.DestinationPath)).ToList();
        }
        catch (Exception failure)
        {
            var rollbackErrors = new List<string>();
            foreach (var entry in staged.AsEnumerable().Reverse())
            {
                var currentPath = entry.Committed ? entry.Operation.DestinationPath : entry.TemporaryPath;
                try
                {
                    if (File.Exists(currentPath) && !File.Exists(entry.Operation.SourcePath) && !Directory.Exists(entry.Operation.SourcePath))
                        File.Move(currentPath, entry.Operation.SourcePath);
                    else if (File.Exists(currentPath))
                        rollbackErrors.Add($"{currentPath} tetap ada karena {entry.Operation.SourcePath} sudah digunakan");
                }
                catch (Exception rollbackFailure) { rollbackErrors.Add($"{currentPath}: {rollbackFailure.Message}"); }
            }
            if (rollbackErrors.Count > 0)
                throw new IOException($"Rename gagal ({failure.Message}); pemulihan sebagian gagal: {string.Join("; ", rollbackErrors)}", failure);
            throw;
        }
    }

    [RelayCommand]
    private async Task ExecuteAdvancedRenameAsync()
    {
        if (AdvancedPairs.Count == 0 || IsProcessing) return;
        RefreshPairStatuses();
        var reviewed = AdvancedPairs.Where(x => x.IsReviewed).ToList();
        if (reviewed.Count == 0)
        {
            StatusText = Text("noReviewedPairs", "No pairs have been reviewed yet. Check the images, correct suggestions, then mark verified pairs.");
            return;
        }
        var ready = reviewed.Where(x => x.IsReady).ToList();
        if (ready.Count == 0)
        {
            StatusText = Text("noReadyPairs", "No pairs are ready. Resolve destination conflicts or review verified pairs.");
            return;
        }

        List<PlannedRenameOperation> operations;
        try { operations = BuildRenameOperations(ready); }
        catch (Exception ex) { StatusText = Format("renamePlanCancelled", "Rename plan canceled: {0}", ex.Message); return; }
        var inspection = InspectRenamePlan(operations);
        foreach (var issue in inspection.PairErrors) issue.Key.SetPlanIssue(issue.Value);
        if (inspection.GlobalError != null)
        {
            StatusText = Format("renamePlanNoChanges", "Rename plan canceled without changes: {0}.", inspection.GlobalError);
            return;
        }
        var blocked = inspection.PairErrors.Keys.ToHashSet();
        ready = ready.Where(x => !blocked.Contains(x)).ToList();
        operations = operations.Where(x => x.Pair == null || !blocked.Contains(x.Pair)).ToList();
        if (operations.Count == 0)
        {
            StatusText = Text("nothingToApply", "Nothing to apply. The selected pairs are unchanged or have conflicts.");
            return;
        }

        IsProcessing = true;
        _isCancelled = false;
        StatusText = Format("applyingPairs", "Safely applying {0} reviewed pairs…", ready.Count);
        try
        {
            var undoBatch = await Task.Run(() => ExecuteTwoPhaseRename(operations, () => _isCancelled));
            foreach (var pair in ready) AdvancedPairs.Remove(pair);
            _undoStack.Push(undoBatch);
            RefreshUndoLabel();
            OnPropertyChanged(nameof(CanUndo));
            ReloadAdvancedFiles();
            RefreshPendingTargetChoices();
            RefreshPairStatuses();
            var notReviewed = AdvancedPairs.Count(x => !x.IsReviewed);
            var remainingConflicts = AdvancedPairs.Count(x => x.IsConflict);
            var sidecars = Math.Max(0, undoBatch.Count - ready.Count);
            var extra = sidecars > 0 ? Format("renameSidecars", ", including {0} companion files", sidecars) : "";
            StatusText = Format("renameComplete", "Done: {0} pairs renamed{1}; {2} not reviewed and {3} conflicts remain. Undo is available.", ready.Count, extra, notReviewed, remainingConflicts);
        }
        catch (OperationCanceledException)
        {
            StatusText = Text("stopped", "Rename stopped.");
            RefreshPairStatuses();
        }
        catch (Exception ex)
        {
            foreach (var pair in ready) pair.SetStatus("pairStatusTransactionCancelled", "Conflict: transaction cancelled", isConflict: true);
            StatusText = Format("renameFailed", "Rename canceled without overwriting. Check the source and destination, then try again: {0}", ex.Message);
            RefreshPairStatuses();
        }
        finally { IsProcessing = false; }
    }

    [RelayCommand]
    private async Task UndoAdvancedRenameAsync()
    {
        if (_undoStack.Count == 0 || IsProcessing) return;
        var batch = _undoStack.Peek();
        IsProcessing = true;
        _isCancelled = false;
        StatusText = Text("undoing", "Undoing rename…");
        try
        {
            var operations = batch.Select(x => new PlannedRenameOperation(null, x.NewPath, x.OldPath)).ToList();
            await Task.Run(() => ExecuteTwoPhaseRename(operations, () => _isCancelled));
            _undoStack.Pop();
            RefreshUndoLabel();
            OnPropertyChanged(nameof(CanUndo));
            ReloadAdvancedFiles();
            RefreshPendingTargetChoices();
            RefreshPairStatuses();
            StatusText = Format("undoComplete", "Undo complete: {0} files restored.", batch.Count);
        }
        catch (OperationCanceledException)
        {
            StatusText = Text("stopped", "Rename stopped.");
        }
        catch (Exception ex)
        {
            StatusText = Format("undoFailed", "Undo canceled without overwriting. Files may have changed since the rename: {0}", ex.Message);
        }
        finally { IsProcessing = false; }
    }

    [RelayCommand] private void ToggleAdvancedMode() => IsAdvancedMode = !IsAdvancedMode;
    [RelayCommand] private void ExitAdvancedMode() => IsAdvancedMode = false;
    [RelayCommand] private void SetListMode() => IsThumbnailMode = false;
    [RelayCommand] private void SetThumbnailMode() => IsThumbnailMode = true;

    [ObservableProperty]
    private string _sourceDirectory = string.Empty;

    [ObservableProperty]
    private string _filterText = string.Empty;
    partial void OnFilterTextChanged(string value) => ApplyFilter();

    [ObservableProperty]
    private string _findText = string.Empty;

    [ObservableProperty]
    private string _replaceText = string.Empty;

    [ObservableProperty]
    private bool _useRegex = false;

    [ObservableProperty]
    private bool _caseSensitive = false;

    [ObservableProperty]
    private bool _matchAllOccurrences = true;

    [ObservableProperty]
    private bool _excludeExtension = true;

    [ObservableProperty]
    private bool _isProcessing = false;

    private volatile bool _isCancelled;

    [ObservableProperty]
    private bool _isOptionsExpanded = false;

    [RelayCommand]
    public void ToggleOptions() => IsOptionsExpanded = !IsOptionsExpanded;

    /// <summary>Hentikan proses rename yang sedang berjalan (dipakai mini window / Stop &amp; Close).</summary>
    [RelayCommand]
    public void StopProcessing()
    {
        if (!IsProcessing) return;
        _isCancelled = true;
        StatusText = Text("stopping", "Stopping…");
    }

    [ObservableProperty]
    private string _statusText = Text("readyStatus", "Ready to rename files.");

    [RelayCommand]
    public void ClearList()
    {
        _masterList.Clear();
        PreviewList.Clear();
        SourceDirectory = string.Empty;
        StatusText = Text("listCleared", "List cleared.");
    }

    private List<RenamePreviewItem> _masterList = new();
    public ObservableCollection<RenamePreviewItem> PreviewList { get; } = new();

    partial void OnUseRegexChanged(bool value) { RefreshPreview(); SaveCurrentSettings(); }
    partial void OnReplaceTextChanged(string value) => RefreshPreview();
    partial void OnCaseSensitiveChanged(bool value) { RefreshPreview(); SaveCurrentSettings(); }
    partial void OnMatchAllOccurrencesChanged(bool value) { RefreshPreview(); SaveCurrentSettings(); }
    partial void OnExcludeExtensionChanged(bool value) { RefreshPreview(); SaveCurrentSettings(); }

    private void SaveCurrentSettings()
    {
        SaveSettings(new MantraNamaSettings
        {
            UseRegex = UseRegex,
            CaseSensitive = CaseSensitive,
            MatchAllOccurrences = MatchAllOccurrences,
            ExcludeExtension = ExcludeExtension
        });
    }

    [RelayCommand]
    public void RemoveParentheses()
    {
        FindText = @"[()]";
        ReplaceText = "";
        MatchAllOccurrences = true;
        UseRegex = true;
        RefreshPreview();
        StatusText = Text("removeParentheses", "Only the parentheses are removed; their contents stay: (1).jpg → 1.jpg");
    }

    public void AddFromDirectory(string directory)
    {
        SourceDirectory = directory;
        var files = Directory.GetFiles(directory).ToList();
        AddFiles(files);
    }

    public void AddFiles(System.Collections.Generic.IEnumerable<string> files)
    {
        var newFiles = files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase.WithNaturalSort()).ToList();
        foreach (var f in newFiles)
        {
            if (!_masterList.Any(x => string.Equals(x.OriginalPath, f, StringComparison.OrdinalIgnoreCase)))
            {
                _masterList.Add(new RenamePreviewItem
                {
                    OriginalName = Path.GetFileName(f),
                    OriginalPath = f,
                    NewName = Path.GetFileName(f)
                });
            }
        }
        
        if (_masterList.Any() && string.IsNullOrEmpty(SourceDirectory))
        {
            SourceDirectory = Path.GetDirectoryName(_masterList.First().OriginalPath) ?? "";
        }
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        PreviewList.Clear();
        foreach (var item in _masterList)
        {
            if (string.IsNullOrWhiteSpace(FilterText) || 
                item.OriginalName.Contains(FilterText, StringComparison.OrdinalIgnoreCase))
            {
                PreviewList.Add(item);
            }
        }
        RefreshPreview();
    }

    [RelayCommand]
    public void RemoveItem(RenamePreviewItem item)
    {
        if (item != null)
        {
            _masterList.Remove(item);
            PreviewList.Remove(item);
            RefreshPreview();
        }
    }

    private void RefreshPreview()
    {
        if (PreviewList.Count == 0)
        {
            StatusText = Text("chooseFiles", "Choose source files or a folder first.");
            return;
        }

        if (string.IsNullOrEmpty(FindText))
        {
            StatusText = Text("enterSearch", "Enter the text to find.");
            foreach (var item in PreviewList) item.NewName = item.OriginalName;
            return;
        }

        Regex? regex = null;
        RegexOptions options = CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase;
        options |= RegexOptions.Compiled;

        if (UseRegex)
        {
            try
            {
                regex = new Regex(FindText, options);
            }
            catch
            {
                StatusText = Text("invalidRegex", "The regular expression is invalid.");
                foreach (var item in PreviewList) item.NewName = item.OriginalName;
                return;
            }
        }
        else
        {
            // Escape find text for regex processing to unify logic
            regex = new Regex(Regex.Escape(FindText), options);
        }

        int changedCount = 0;
        foreach (var item in PreviewList)
        {
            string targetString = item.OriginalName;
            string extension = "";

            if (ExcludeExtension)
            {
                extension = Path.GetExtension(item.OriginalName);
                targetString = Path.GetFileNameWithoutExtension(item.OriginalName);
            }

            string newTarget = item.OriginalName;
            if (regex != null)
            {
                int maxReplacements = MatchAllOccurrences ? -1 : 1;
                newTarget = regex.Replace(targetString, ReplaceText, maxReplacements);
            }

            if (ExcludeExtension)
            {
                newTarget += extension;
            }

            item.NewName = newTarget;
            if (item.NewName != item.OriginalName) changedCount++;
        }

        StatusText = Format("filesWillChange", "{0} files will be renamed.", changedCount);
    }

    [RelayCommand]
    public async Task ExecuteRenameAsync()
    {
        if (string.IsNullOrWhiteSpace(SourceDirectory) || string.IsNullOrEmpty(FindText) || IsProcessing) return;

        IsProcessing = true;
        _isCancelled = false;
        StatusText = Text("processing", "Renaming…");

        await Task.Run(() =>
        {
            try
            {
                int count = 0;
                var itemsToProcess = PreviewList.ToList();
                var renamedItems = new System.Collections.Generic.List<(RenamePreviewItem item, string newPath)>();

                foreach (var item in itemsToProcess)
                {
                    if (_isCancelled) break;
                    if (item.OriginalName == item.NewName) continue;
                    
                    var oldPath = item.OriginalPath;
                    var newPath = Path.Combine(SourceDirectory, item.NewName);

                    if (!File.Exists(newPath))
                    {
                        File.Move(oldPath, newPath);
                        renamedItems.Add((item, newPath));
                        count++;
                    }
                }
                
                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                {
                    foreach (var (item, newPath) in renamedItems)
                    {
                        item.OriginalPath = newPath;
                        item.OriginalName = item.NewName;
                    }
                    StatusText = _isCancelled
                        ? Text("stopped", "Rename stopped.")
                        : Format("filesRenamed", "Done. Renamed {0} files.", count);
                    RefreshPreview();
                });
            }
            catch (Exception ex)
            {
                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => StatusText = Format("error", "Error: {0}", ex.Message));
            }
        });

        IsProcessing = false;
    }
}
