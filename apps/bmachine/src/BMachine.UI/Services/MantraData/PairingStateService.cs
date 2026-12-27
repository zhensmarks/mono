using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BMachine.UI.Models.MantraData;

namespace BMachine.UI.Services.MantraData;

/// <summary>Result of one DATER-style pairing analysis pass (pure data, no UI, no writes).</summary>
public sealed class PairingScanResult
{
    public List<PairingRowUpdate> Rows { get; init; } = new();
    public int ExtraPhotoCount { get; init; }
    public int ExtraPsdCount { get; init; }
    public int SurplusFileCount { get; init; }
}

/// <summary>Per-row outcome of <see cref="PairingStateService.Analyze"/>; applied to the row by the view model.</summary>
public sealed class PairingRowUpdate
{
    public TableDataRow Row { get; init; } = null!;
    public string RawName { get; init; } = "";
    public PairingRowState State { get; init; }
    public string DetailKey { get; init; } = "";
    public string? PhotoPath { get; init; }
    public string? PsdPath { get; init; }
    public bool IsPhotoManual { get; init; }
    public bool IsPsdManual { get; init; }
    public bool IsSuggested { get; init; }
    public bool IsSkipped { get; init; }
    public bool PhotoFileExists { get; init; }
    public bool PsdFileExists { get; init; }
    /// <summary>Exact-name photo bucket candidate for this occurrence (empty when none). Suggestion redirects are in <see cref="PhotoPath"/>.</summary>
    public string RawPhotoCandidate { get; init; } = "";
    /// <summary>Exact-name PSD bucket candidate for this occurrence (empty when none).</summary>
    public string RawPsdCandidate { get; init; } = "";
}

/// <summary>
/// DATER-derived pairing state engine for Mantra Data.
/// Pure and thread-safe: static methods only, no UI, no file writes, no global culture mutation.
/// Only <see cref="File.Exists(string)"/> is called (cached per call) to build the exists flags.
/// </summary>
public static class PairingStateService
{
    /// <summary>Minimum combined suggestion score (0.65 * charSimilarity + 0.35 * tokenScore).</summary>
    public const double SuggestionThreshold = 0.64;

    // ------------------------------------------------------------------ normalization

    private static readonly Regex ImageExtRegex = new(@"\.(?:jpe?g|png|psd|psb)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LeadingParenNumberRegex = new(@"^\s*\(\s*\d+\s*\)\s*", RegexOptions.Compiled);
    private static readonly Regex LeadingNumberRegex = new(@"^\s*\d+\s*[.\-_)]\s*", RegexOptions.Compiled);
    private static readonly Regex TrailingParenNumberRegex = new(@"\s*\(\s*\d+\s*\)\s*$", RegexOptions.Compiled);
    private static readonly Regex NamaMarkerRegex = new(@"^\s*nama\s*:\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NamaExtractRegex = new(@"nama\s*:\s*(.+?)(?=\s+[A-Za-z][^:\r\n]{0,40}:|\s*$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TrailingAcademicTitleRegex = new(
        @"\s+(?:[smd]\.[a-z.]+|(?:gr|dr|dra|drs|ir)\.?)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FirstLineLabelRegex = new(@"^[^:\r\n]{1,40}\s*:", RegexOptions.Compiled);
    private static readonly Regex SeparatorRegex = new(@"[._\-]+", RegexOptions.Compiled);
    private static readonly Regex SpacesRegex = new(@"\s+", RegexOptions.Compiled);

    private static readonly Regex LeadingParenSortRegex = new(@"^\s*\(\s*(\d+)\s*\)", RegexOptions.Compiled);
    private static readonly Regex LeadingNumSortRegex = new(@"^\s*(\d+)\s*[.\-_)]", RegexOptions.Compiled);
    private static readonly Regex TrailingParenSortRegex = new(@"\(\s*(\d+)\s*\)\s*$", RegexOptions.Compiled);

    private static readonly HashSet<string> NameHeaders = new(StringComparer.Ordinal)
    {
        "nama lengkap", "nama", "name", "nama siswa", "nama guru", "nama peserta didik", "student name"
    };

    /// <summary>
    /// DATER name normalization pipeline (invariant casing):
    /// lower → strip image extension → leading "(N)" → leading "N."/"N-"/"N_"/"N)" → trailing "(N)"
    /// → unwrap whole "(text)" → "Nama:" → cut first comma → strip trailing academic title
    /// → "[._-]+" to space → single spaces → trim.
    /// </summary>
    public static string NormalizeName(string? value)
    {
        var text = (value ?? string.Empty).ToLowerInvariant();
        if (text.Length == 0) return string.Empty;

        text = ImageExtRegex.Replace(text, string.Empty);
        text = LeadingParenNumberRegex.Replace(text, string.Empty);
        text = LeadingNumberRegex.Replace(text, string.Empty);
        text = TrailingParenNumberRegex.Replace(text, string.Empty);
        text = UnwrapWholeParentheses(text);
        text = NamaMarkerRegex.Replace(text, string.Empty);

        int comma = text.IndexOf(',');
        if (comma >= 0) text = text.Substring(0, comma);

        text = TrailingAcademicTitleRegex.Replace(text, string.Empty);

        text = SeparatorRegex.Replace(text, " ");
        text = SpacesRegex.Replace(text, " ");
        return text.Trim();
    }

    private static string UnwrapWholeParentheses(string text)
    {
        var s = text.Trim();
        while (s.Length >= 2 && s[0] == '(' && s[s.Length - 1] == ')')
        {
            int depth = 0;
            bool wrapsWhole = true;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')')
                {
                    depth--;
                    if (depth == 0 && i < s.Length - 1) { wrapsWhole = false; break; }
                }
            }
            if (!wrapsWhole || depth != 0) break;
            s = s.Substring(1, s.Length - 2).Trim();
        }
        return s;
    }

    /// <summary>Extracts the raw name text from a cell: text after a "Nama:" marker, else the first non-empty line.</summary>
    public static string ExtractRawName(string? cellValue)
    {
        if (string.IsNullOrWhiteSpace(cellValue)) return string.Empty;

        var marker = NamaExtractRegex.Match(cellValue);
        if (marker.Success)
        {
            var captured = marker.Groups[1].Value.Trim();
            if (captured.Length > 0) return captured;
        }

        foreach (var line in cellValue.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0) return trimmed;
        }
        return string.Empty;
    }

    // ------------------------------------------------------------------ name column detection

    private static string CleanHeader(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return string.Empty;
        var s = SpacesRegex.Replace(header.Trim().ToLowerInvariant(), " ");
        return s.TrimEnd(':', '.', ' ');
    }

    /// <summary>
    /// First header whose cleaned/casefold value is a known name header; else a "Data" column that
    /// carries "Nama:" blocks; else column 0.
    /// </summary>
    public static int DetectNameColumn(IReadOnlyList<string>? columns) => DetectNameColumn(columns, null);

    public static int DetectNameColumn(IReadOnlyList<string>? columns, IReadOnlyList<TableDataRow>? rows)
    {
        if (columns == null || columns.Count == 0) return -1;

        for (int i = 0; i < columns.Count; i++)
        {
            if (NameHeaders.Contains(CleanHeader(columns[i]))) return i;
        }

        if (rows != null && rows.Count > 0)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                if (!string.Equals(CleanHeader(columns[i]), "data", StringComparison.Ordinal)) continue;
                var column = columns[i];
                foreach (var row in rows)
                {
                    if (row == null) continue;
                    if (NamaExtractRegex.IsMatch(row[column] ?? string.Empty)) return i;
                }
            }
        }

        return 0;
    }

    private static string ReadRawName(IReadOnlyList<string> columns, int nameColumn, TableDataRow row)
    {
        string cell = string.Empty;
        bool isDataColumn = false;
        if (nameColumn >= 0 && nameColumn < columns.Count)
        {
            isDataColumn = string.Equals(CleanHeader(columns[nameColumn]), "data", StringComparison.Ordinal);
            cell = row[columns[nameColumn]] ?? string.Empty;
        }
        else
        {
            // Defensive: no columns supplied — look for a name-like key in Values, then legacy RawName.
            foreach (var kv in row.Values)
            {
                if (NameHeaders.Contains(CleanHeader(kv.Key))) { cell = kv.Value ?? string.Empty; break; }
            }
            if (string.IsNullOrWhiteSpace(cell)) cell = row.RawName ?? string.Empty;
        }

        if (isDataColumn)
        {
            var marker = NamaExtractRegex.Match(cell);
            if (marker.Success)
            {
                var captured = marker.Groups[1].Value.Trim();
                if (captured.Length > 0) return captured;
            }

            foreach (var line in cell.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var validLine = line.Trim();
                if (validLine.Length == 0) continue;
                // In a free-text "Data" column, a "Label: value" first line is not a name.
                return FirstLineLabelRegex.IsMatch(validLine) ? string.Empty : validLine;
            }
            return string.Empty;
        }

        return ExtractRawName(cell);
    }

    // ------------------------------------------------------------------ analyze

    private sealed class RowWork
    {
        public TableDataRow Row = null!;
        public int Index;
        public string RawName = "";
        public string Key = "";
        public int Occurrence;
        public string? BucketPhoto;
        public string? BucketPsd;
        public string? PhotoPath;
        public string? PsdPath;
        public bool PhotoChoice;
        public bool PsdChoice;
        public bool Suggested;
        public bool Skipped;
        public bool PhotoFileExists;
        public bool PsdFileExists;
        public PairingRowState State;
        public string DetailKey = "";
        public bool IsSuggestedFlag;
        public bool GroupDuplicate;
        public bool PathDuplicate;
    }

    private sealed class Inventory
    {
        public readonly Dictionary<string, List<string>> Buckets = new(StringComparer.Ordinal);
        public readonly List<string> KeysInOrder = new();
        public int TotalFiles;

        public int Count(string key) => Buckets.TryGetValue(key, out var list) ? list.Count : 0;

        public string? At(string key, int occurrence)
            => Buckets.TryGetValue(key, out var list) && occurrence >= 0 && occurrence < list.Count ? list[occurrence] : null;

        public int DistinctFormatClasses(string key)
        {
            if (!Buckets.TryGetValue(key, out var list) || list.Count == 0) return 0;
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in list) set.Add(PhotoFormatClass(file));
            return set.Count;
        }
    }

    private static string SafeExtension(string path)
    {
        try { return (Path.GetExtension(path) ?? string.Empty).ToLowerInvariant(); }
        catch { return string.Empty; }
    }

    private static bool IsAcceptedExtension(string ext, PairPhotoFormat format, bool photos)
    {
        if (!photos) return ext is ".psd" or ".psb";
        return format switch
        {
            PairPhotoFormat.Png => ext == ".png",
            PairPhotoFormat.Jpg => ext is ".jpg" or ".jpeg",
            PairPhotoFormat.Psd => ext == ".psd",
            _ => ext is ".jpg" or ".jpeg" or ".png" or ".psd"
        };
    }

    private static string PhotoFormatClass(string path)
    {
        var ext = SafeExtension(path);
        return ext switch
        {
            ".jpg" or ".jpeg" => "jpg",
            ".png" => "png",
            ".psd" => "psd",
            ".psb" => "psb",
            _ => ext
        };
    }

    private static int? ExtractSortNumber(string path)
    {
        string stem;
        try { stem = Path.GetFileNameWithoutExtension(path) ?? string.Empty; }
        catch { stem = path; }

        var m = LeadingParenSortRegex.Match(stem);
        if (!m.Success) m = LeadingNumSortRegex.Match(stem);
        if (!m.Success) m = TrailingParenSortRegex.Match(stem);
        if (m.Success && int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var n))
            return n;
        return null;
    }

    private static int ComparePathsNaturally(string a, string b)
    {
        var na = ExtractSortNumber(a);
        var nb = ExtractSortNumber(b);
        int c = (na.HasValue ? 0 : 1).CompareTo(nb.HasValue ? 0 : 1);
        if (c != 0) return c;
        if (na.HasValue && nb.HasValue)
        {
            c = na.Value.CompareTo(nb.Value);
            if (c != 0) return c;
        }
        c = StringComparer.OrdinalIgnoreCase.Compare(a, b);
        if (c != 0) return c;
        return StringComparer.Ordinal.Compare(a, b);
    }

    private static Inventory BuildInventory(IReadOnlyList<string>? files, PairPhotoFormat format, bool photos)
    {
        var inventory = new Inventory();
        if (files == null) return inventory;

        foreach (var file in files)
        {
            if (string.IsNullOrWhiteSpace(file)) continue;
            var ext = SafeExtension(file);
            if (!IsAcceptedExtension(ext, format, photos)) continue;

            string key;
            try { key = NormalizeName(Path.GetFileNameWithoutExtension(file)); }
            catch { continue; }
            if (key.Length == 0) continue;

            if (!inventory.Buckets.TryGetValue(key, out var list))
            {
                list = new List<string>();
                inventory.Buckets[key] = list;
                inventory.KeysInOrder.Add(key);
            }
            list.Add(file);
            inventory.TotalFiles++;
        }

        foreach (var list in inventory.Buckets.Values)
            list.Sort(ComparePathsNaturally);

        return inventory;
    }

    private static bool HasManualEvidence(TableDataRow row)
        => row.IsPhotoManual || row.IsPsdManual || row.IsForced || row.Decision == MatchDecisionStatus.Confirmed;

    private static bool HasPhotoChoice(TableDataRow row)
        => row.IsPhotoManual || row.IsForced || row.Decision == MatchDecisionStatus.Confirmed;

    private static bool HasPsdChoice(TableDataRow row)
        => row.IsPsdManual || row.IsForced || row.Decision == MatchDecisionStatus.Confirmed;

    private static string ResolveStoredPsdPath(TableDataRow row, IReadOnlyList<string>? psdFiles)
    {
        if (!string.IsNullOrWhiteSpace(row.MatchedPsdPath)) return row.MatchedPsdPath.Trim();

        var fromValues = row["_MATCHED_PSD_PATH"];
        if (!string.IsNullOrWhiteSpace(fromValues)) return fromValues.Trim();

        var fileName = row["_MATCHED_PSD_FILE"];
        if (string.IsNullOrWhiteSpace(fileName)) fileName = row.MatchedPsd;
        if (string.IsNullOrWhiteSpace(fileName) || fileName == "-") return string.Empty;

        fileName = fileName.Trim();
        try { fileName = Path.GetFileName(fileName); }
        catch { return string.Empty; }
        if (fileName.Length == 0) return string.Empty;

        // 1) Resolve inside the supplied PSD inventory by filename (covers recursive folders).
        if (psdFiles != null && psdFiles.Count > 0)
        {
            string? match = null;
            foreach (var file in psdFiles)
            {
                if (string.IsNullOrWhiteSpace(file)) continue;
                string candidateName;
                try { candidateName = Path.GetFileName(file) ?? string.Empty; }
                catch { continue; }
                if (!string.Equals(candidateName, fileName, StringComparison.OrdinalIgnoreCase)) continue;
                if (match == null || StringComparer.OrdinalIgnoreCase.Compare(file, match) < 0) match = file;
            }
            if (match != null) return match;

            // 2) Not in the inventory any more: anchor at the folder root so FileMissing can surface it.
            try
            {
                var root = Path.GetDirectoryName(psdFiles[0]);
                if (!string.IsNullOrWhiteSpace(root)) return Path.Combine(root, fileName);
            }
            catch { /* ignore malformed inventory paths */ }
        }

        return string.Empty;
    }

    private static string NormalizePathKey(string path)
    {
        var p = path.Trim();
        try { p = Path.GetFullPath(p); } catch { /* keep the raw text */ }
        return p.Replace('\\', '/').TrimEnd('/');
    }

    private static string DetailKeyFor(PairingRowState state) => state switch
    {
        PairingRowState.EmptyName => "emptyName",
        PairingRowState.NameMismatch => "nameMismatch",
        PairingRowState.MissingBoth => "missingBoth",
        PairingRowState.MissingPhoto => "missingPhoto",
        PairingRowState.MissingPsd => "missingPsd",
        PairingRowState.DuplicateFile => "duplicateFile",
        PairingRowState.AmbiguousFormat => "ambiguousFormat",
        PairingRowState.CountMismatch => "countMismatch",
        PairingRowState.FileMissing => "fileMissing",
        PairingRowState.Ready => "ready",
        PairingRowState.Manual => "manual",
        PairingRowState.Skipped => "skipped",
        PairingRowState.NeedsTarget => "needsTarget",
        _ => string.Empty
    };

    /// <summary>
    /// Analyzes the pairing state of every row against the supplied file lists.
    /// Deterministic: buckets are matched by normalized name, occurrence k of a name group takes
    /// bucket[k] (numbered files sorted naturally first). Manual/confirmed choices, skips and
    /// suggestions are layered on top. No UI, no writes, no culture mutation.
    /// </summary>
    public static PairingScanResult Analyze(
        IReadOnlyList<string>? columns,
        IReadOnlyList<TableDataRow>? rows,
        IReadOnlyList<string>? photoFiles,
        IReadOnlyList<string>? psdFiles,
        PairPhotoFormat photoFormat = PairPhotoFormat.Semua)
    {
        var safeColumns = columns ?? Array.Empty<string>();
        var safeRows = rows ?? Array.Empty<TableDataRow>();
        var safePsdFiles = psdFiles ?? Array.Empty<string>();

        var photoInventory = BuildInventory(photoFiles, photoFormat, photos: true);
        var psdInventory = BuildInventory(psdFiles, photoFormat, photos: false);

        // ---- rows, raw names, normalized keys ----
        var works = new List<RowWork>(safeRows.Count);
        for (int i = 0; i < safeRows.Count; i++)
        {
            var row = safeRows[i];
            if (row == null) continue;
            works.Add(new RowWork { Row = row, Index = works.Count });
        }

        var nameColumn = DetectNameColumn(safeColumns, works.Select(w => w.Row).ToList());
        foreach (var w in works)
        {
            w.RawName = ReadRawName(safeColumns, nameColumn, w.Row);
            w.Key = NormalizeName(w.RawName);
        }

        // ---- group non-blank keys in first-appearance order ----
        var groups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var groupOrder = new List<string>();
        foreach (var w in works)
        {
            if (w.Key.Length == 0) continue;
            if (!groups.TryGetValue(w.Key, out var list))
            {
                list = new List<int>();
                groups[w.Key] = list;
                groupOrder.Add(w.Key);
            }
            w.Occurrence = list.Count;
            list.Add(w.Index);
        }

        // ---- exact-name bucket candidates (occurrence k → bucket[k]) ----
        foreach (var w in works)
        {
            if (w.Key.Length == 0) continue;
            w.BucketPhoto = photoInventory.At(w.Key, w.Occurrence);
            w.BucketPsd = psdInventory.At(w.Key, w.Occurrence);
        }

        // ---- chosen (manual/confirmed) paths ----
        foreach (var w in works)
        {
            var row = w.Row;
            w.Skipped = row.IsPairingSkipped;

            // A stored suggestion redirect is not a choice; it is re-derived on every pass.
            bool previousSuggestion = row.IsPairingSuggested && !HasManualEvidence(row);

            var storedPhoto = (row["_MATCHED_PHOTO_PATH"] ?? string.Empty).Trim();
            var storedPsd = ResolveStoredPsdPath(row, safePsdFiles);

            w.PhotoChoice = !previousSuggestion && HasPhotoChoice(row) && storedPhoto.Length > 0;
            w.PsdChoice = !previousSuggestion && HasPsdChoice(row) && storedPsd.Length > 0;

            w.PhotoPath = w.PhotoChoice ? storedPhoto : w.BucketPhoto;
            w.PsdPath = w.PsdChoice ? storedPsd : w.BucketPsd;
        }

        // ---- uniqueness suggestions (greedy, deterministic) ----
        ApplySuggestions(works, groups, photoInventory, psdInventory);

        // ---- base state per row ----
        var existsCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        bool Exists(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (!existsCache.TryGetValue(path, out var ok))
            {
                try { ok = File.Exists(path); }
                catch { ok = false; }
                existsCache[path] = ok;
            }
            return ok;
        }

        foreach (var w in works)
        {
            bool photoPresent = w.PhotoPath != null;
            bool psdPresent = w.PsdPath != null;
            w.PhotoFileExists = photoPresent && Exists(w.PhotoPath);
            w.PsdFileExists = psdPresent && Exists(w.PsdPath);

            PairingRowState state;
            if (w.Key.Length == 0)
            {
                state = PairingRowState.EmptyName;
            }
            else if (w.Suggested)
            {
                state = PairingRowState.NameMismatch;
            }
            else
            {
                bool photoChoiceMissing = w.PhotoChoice && !w.PhotoFileExists;
                bool psdChoiceMissing = w.PsdChoice && !w.PsdFileExists;

                if (photoChoiceMissing || psdChoiceMissing) state = PairingRowState.FileMissing;
                else if (!photoPresent && !psdPresent) state = PairingRowState.MissingBoth;
                else if (!photoPresent) state = PairingRowState.MissingPhoto;
                else if (!psdPresent) state = PairingRowState.MissingPsd;
                else
                {
                    int dataCount = groups[w.Key].Count;
                    int photoCount = photoInventory.Count(w.Key);
                    int psdCount = psdInventory.Count(w.Key);
                    bool balanced = dataCount == photoCount && dataCount == psdCount;

                    if (balanced && dataCount > 1)
                    {
                        state = PairingRowState.DuplicateFile;
                        w.GroupDuplicate = true;
                    }
                    else if (!balanced && photoFormat == PairPhotoFormat.Semua && photoInventory.DistinctFormatClasses(w.Key) > 1)
                        state = PairingRowState.AmbiguousFormat;
                    else if (!balanced) state = PairingRowState.CountMismatch;
                    else state = PairingRowState.Ready;
                }
            }

            w.State = state;
        }

        // ---- duplicate selected path across rows (skipped rows neither count nor conflict) ----
        var photoUse = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var psdUse = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in works)
        {
            if (w.Skipped) continue;
            if (w.PhotoPath != null)
            {
                var k = NormalizePathKey(w.PhotoPath);
                photoUse[k] = photoUse.TryGetValue(k, out var c) ? c + 1 : 1;
            }
            if (w.PsdPath != null)
            {
                var k = NormalizePathKey(w.PsdPath);
                psdUse[k] = psdUse.TryGetValue(k, out var c) ? c + 1 : 1;
            }
        }

        foreach (var w in works)
        {
            if (w.Skipped) continue;
            bool photoDup = w.PhotoPath != null && photoUse[NormalizePathKey(w.PhotoPath)] > 1;
            bool psdDup = w.PsdPath != null && psdUse[NormalizePathKey(w.PsdPath)] > 1;
            w.PathDuplicate = photoDup || psdDup;
            if (w.PathDuplicate && w.State is PairingRowState.Ready or PairingRowState.CountMismatch or PairingRowState.AmbiguousFormat or PairingRowState.DuplicateFile)
                w.State = PairingRowState.DuplicateFile;
        }

        // ---- skip overlay, then manual overlay ----
        foreach (var w in works)
        {
            var row = w.Row;
            if (w.Skipped)
            {
                w.State = PairingRowState.Skipped;
                w.IsSuggestedFlag = false;
            }
            else
            {
                bool manualEvidence = HasManualEvidence(row);
                bool manualOk = manualEvidence
                    && w.PhotoPath != null && w.PsdPath != null
                    && w.PhotoFileExists && w.PsdFileExists
                    && !w.PathDuplicate
                    && w.State is not (PairingRowState.FileMissing or PairingRowState.Skipped)
                    && (!w.GroupDuplicate || (w.PhotoChoice && w.PsdChoice));
                if (manualOk) w.State = PairingRowState.Manual;
                w.IsSuggestedFlag = w.Suggested;
            }
            w.DetailKey = DetailKeyFor(w.State);
        }

        // ---- extra counts (files not consumed by a data occurrence) ----
        long usedPhotos = 0;
        long usedPsds = 0;
        foreach (var key in groupOrder)
        {
            int dataCount = groups[key].Count;
            usedPhotos += Math.Min(photoInventory.Count(key), dataCount);
            usedPsds += Math.Min(psdInventory.Count(key), dataCount);
        }
        int extraPhotos = (int)Math.Max(0, photoInventory.TotalFiles - usedPhotos);
        int extraPsds = (int)Math.Max(0, psdInventory.TotalFiles - usedPsds);

        // ---- build updates ----
        var updates = new List<PairingRowUpdate>(works.Count);
        foreach (var w in works)
        {
            updates.Add(new PairingRowUpdate
            {
                Row = w.Row,
                RawName = w.RawName,
                State = w.State,
                DetailKey = w.DetailKey,
                PhotoPath = w.PhotoPath,
                PsdPath = w.PsdPath,
                IsPhotoManual = w.Row.IsPhotoManual,
                IsPsdManual = w.Row.IsPsdManual,
                IsSuggested = w.IsSuggestedFlag,
                IsSkipped = w.Skipped,
                PhotoFileExists = w.PhotoFileExists,
                PsdFileExists = w.PsdFileExists,
                RawPhotoCandidate = w.BucketPhoto ?? string.Empty,
                RawPsdCandidate = w.BucketPsd ?? string.Empty
            });
        }

        return new PairingScanResult
        {
            Rows = updates,
            ExtraPhotoCount = extraPhotos,
            ExtraPsdCount = extraPsds,
            SurplusFileCount = extraPhotos + extraPsds
        };
    }

    // ------------------------------------------------------------------ suggestions

    private static void ApplySuggestions(
        List<RowWork> works,
        Dictionary<string, List<int>> groups,
        Inventory photoInventory,
        Inventory psdInventory)
    {
        if (groups.Count == 0 || photoInventory.TotalFiles == 0 || psdInventory.TotalFiles == 0) return;

        // Orphan keys: exactly one photo + one psd with that key, and no data row owns the key.
        var orphanKeys = new List<string>();
        foreach (var key in photoInventory.KeysInOrder)
        {
            if (photoInventory.Count(key) != 1) continue;
            if (psdInventory.Count(key) != 1) continue;
            if (groups.ContainsKey(key)) continue;
            orphanKeys.Add(key);
        }
        if (orphanKeys.Count == 0) return;

        // Only a single data record for a key that has no exact photo and no exact psd bucket
        // and no manual/confirmed choice can be redirected to an orphan pair.
        var candidateRows = new List<RowWork>();
        foreach (var w in works)
        {
            if (w.Key.Length == 0 || w.Skipped) continue;
            if (groups[w.Key].Count != 1) continue;
            if (photoInventory.Count(w.Key) != 0 || psdInventory.Count(w.Key) != 0) continue;
            if (HasManualEvidence(w.Row)) continue;
            if (w.PhotoChoice || w.PsdChoice) continue;
            if (w.BucketPhoto != null || w.BucketPsd != null) continue;
            candidateRows.Add(w);
        }
        if (candidateRows.Count == 0) return;

        var pairs = new List<(int RowIndex, string Key, double Score)>();
        foreach (var w in candidateRows)
        {
            foreach (var key in orphanKeys)
            {
                double score = SuggestionScore(w.Key, key);
                if (score >= SuggestionThreshold && IsPlausibleSuggestion(w.Key, key, score))
                    pairs.Add((w.Index, key, score));
            }
        }
        if (pairs.Count == 0) return;

        // Best score first; deterministic tie-break by row order then orphan key.
        pairs.Sort((a, b) =>
        {
            int c = b.Score.CompareTo(a.Score);
            if (c != 0) return c;
            c = a.RowIndex.CompareTo(b.RowIndex);
            if (c != 0) return c;
            return string.CompareOrdinal(a.Key, b.Key);
        });

        var usedRows = new HashSet<int>();
        var usedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in pairs)
        {
            if (usedRows.Contains(pair.RowIndex) || usedKeys.Contains(pair.Key)) continue;
            usedRows.Add(pair.RowIndex);
            usedKeys.Add(pair.Key);

            var w = works[pair.RowIndex];
            w.Suggested = true;
            w.PhotoPath = photoInventory.Buckets[pair.Key][0];
            w.PsdPath = psdInventory.Buckets[pair.Key][0];
        }
    }

    /// <summary>
    /// Guard against loose 0.64-threshold false positives: the two keys must share a token
    /// (or one token must be a prefix/suffix of the other), short single tokens are rejected,
    /// and differing numeric tokens require an otherwise near-identical score.
    /// </summary>
    private static bool IsPlausibleSuggestion(string dataKey, string fileKey, double score)
    {
        if (dataKey.Length < 4 || fileKey.Length < 4)
        {
            // Only close variants of short names are allowed (e.g. "budi" vs "bud").
            if (CharSimilarity(dataKey, fileKey) < 0.85) return false;
        }

        var dataTokens = dataKey.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var fileTokens = fileKey.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool tokenAffinity = false;
        foreach (var dt in dataTokens)
        {
            foreach (var ft in fileTokens)
            {
                if (string.Equals(dt, ft, StringComparison.Ordinal)
                    || dt.StartsWith(ft, StringComparison.Ordinal)
                    || ft.StartsWith(dt, StringComparison.Ordinal))
                {
                    tokenAffinity = true;
                    break;
                }
            }
            if (tokenAffinity) break;
        }
        if (!tokenAffinity) return false;

        var dataNums = dataTokens.Where(t => t.All(char.IsDigit)).OrderBy(t => t, StringComparer.Ordinal).ToList();
        var fileNums = fileTokens.Where(t => t.All(char.IsDigit)).OrderBy(t => t, StringComparer.Ordinal).ToList();
        if (!dataNums.SequenceEqual(fileNums, StringComparer.Ordinal) && score < 0.85)
            return false;

        return true;
    }

    /// <summary>0.65 * charSimilarity + 0.35 * tokenScore; charSimilarity = 1 - Levenshtein / maxLength.</summary>
    public static double SuggestionScore(string dataKey, string fileKey)
    {
        if (string.IsNullOrEmpty(dataKey) || string.IsNullOrEmpty(fileKey)) return 0;

        double charSimilarity = CharSimilarity(dataKey, fileKey);

        var dataTokens = dataKey.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var fileTokens = fileKey.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int maxTokens = Math.Max(dataTokens.Length, fileTokens.Length);
        double tokenScore = 0;
        if (maxTokens > 0)
        {
            double sum = 0;
            for (int i = 0; i < maxTokens; i++)
            {
                if (i >= dataTokens.Length || i >= fileTokens.Length) continue;
                string a = dataTokens[i];
                string b = fileTokens[i];
                if (string.Equals(a, b, StringComparison.Ordinal)) sum += 1.0;
                else if (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)) sum += 1.0;
                else sum += CharSimilarity(a, b);
            }
            tokenScore = sum / maxTokens;
        }

        return 0.65 * charSimilarity + 0.35 * tokenScore;
    }

    /// <summary>1 - Levenshtein(a, b) / max(len). Invariant, allocation-light two-row DP.</summary>
    private static double CharSimilarity(string a, string b)
    {
        int la = a.Length, lb = b.Length;
        if (la == 0 && lb == 0) return 1.0;
        if (la == 0 || lb == 0) return 0.0;

        var prev = new int[lb + 1];
        var curr = new int[lb + 1];
        for (int j = 0; j <= lb; j++) prev[j] = j;

        for (int i = 1; i <= la; i++)
        {
            curr[0] = i;
            for (int j = 1; j <= lb; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int deletion = prev[j] + 1;
                int insertion = curr[j - 1] + 1;
                int substitution = prev[j - 1] + cost;
                curr[j] = Math.Min(Math.Min(deletion, insertion), substitution);
            }
            (prev, curr) = (curr, prev);
        }

        return 1.0 - (double)prev[lb] / Math.Max(la, lb);
    }
}
