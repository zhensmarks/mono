using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BMachine.UI.Models.MantraData;

namespace BMachine.UI.Services.MantraData;

/// <summary>Rumus format foto pilihan pada dialog Robot Dater: Semua/PNG/JPG/PSD.</summary>
public enum PairPhotoFormat
{
    Semua,
    Png,
    Jpg,
    Psd
}

/// <summary>
/// Identitas stabil satu baris data lintas sheet: nama sheet + urutan sheet + urutan baris data.
/// Tidak berubah ketika baris diedit/disaring, sehingga pilihan manual pasangan tetap menempel.
/// </summary>
public sealed record PairRowIdentity(string SheetName, int SheetOrdinal, int RowOrdinal)
{
    public override string ToString() => $"{SheetName}#{SheetOrdinal}#{RowOrdinal}";

    public static PairRowIdentity Parse(string text)
    {
        var parts = text.Split('#');
        if (parts.Length != 3 || !int.TryParse(parts[1], out var sheet) || !int.TryParse(parts[2], out var row))
            throw new FormatException($"Identitas baris tidak valid: '{text}'");
        return new PairRowIdentity(parts[0], sheet, row);
    }
}

public enum PairRowStatus
{
    Ready,            // pasangan aman, boleh dikirim Robot
    DuplicateName,    // nama sama (ternormalisasi) muncul lebih dari satu baris — wajib pilih manual
    AmbiguousFormat,  // satu nama punya kandidat foto dengan beberapa format (mis. PNG + JPG)
    AmbiguousMatch,   // beberapa kandidat memenuhi ambang tapi tidak identik — tidak deterministik
    MissingPhoto,     // tidak ada kandidat foto
    MissingPsd,       // tidak ada kandidat PSD
    NeedsManualPsd,   // beberapa PSD berkandidat sama kuat — wajib pilih manual
    Conflict,         // foto/PSD sama dipakai dua baris — tidak boleh jalan tanpa aturan eksplisit Dater
    EmptyName         // nama kosong — hanya masuk laporan, tidak pernah jalan
}

public sealed class PairingRow
{
    public PairRowIdentity Identity { get; }
    public string RawName { get; }
    public string CleanName { get; }
    public PairRowStatus Status { get; internal set; }
    public string? ChosenPhoto { get; internal set; }
    public string? ChosenPsd { get; internal set; }
    public bool PhotoIsManual { get; internal set; }
    public bool PsdIsManual { get; internal set; }
    public List<string> PhotoCandidates { get; internal set; } = new();
    public List<string> PsdCandidates { get; internal set; } = new();
    public List<string> Problems { get; } = new();
    public bool IsReady => Status == PairRowStatus.Ready;
    public bool BlocksRun => !IsReady;

    internal PairingRow(PairRowIdentity identity, string rawName, string cleanName)
    {
        Identity = identity;
        RawName = rawName;
        CleanName = cleanName;
    }
}

/// <summary>Dilempar saat penugasan manual melanggar aturan: aset sama untuk dua baris, atau target tak dikenal.</summary>
public sealed class PairingConflictException : Exception
{
    public PairingConflictException(string message) : base(message) { }
}

/// <summary>
/// Laporan QC yang memisahkan kategori sesuai Dater: konflik, file berlebih,
/// nama kosong, dan data kurang — tidak digabung jadi satu keranjang.
/// </summary>
public sealed class PairingReport
{
    public IReadOnlyList<PairingRow> Conflicts { get; init; } = Array.Empty<PairingRow>();
    public IReadOnlyList<string> SurplusPhotos { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SurplusPsds { get; init; } = Array.Empty<string>();
    public IReadOnlyList<PairingRow> EmptyNames { get; init; } = Array.Empty<PairingRow>();
    public IReadOnlyList<PairingRow> MissingData { get; init; } = Array.Empty<PairingRow>();
    public int ReadyCount { get; init; }
}

/// <summary>Satu sheet sumber yang diikutkan dalam perencanaan pasangan.</summary>
public sealed class PairSourceSheet
{
    public string Name { get; }
    public int Ordinal { get; }
    public IReadOnlyList<TableDataRow> Rows { get; }
    public IReadOnlyList<string> Columns { get; }
    /// <summary>Kolom yang wajib terisi; baris dengan sel kosong di sini masuk kategori Data Kurang.</summary>
    public IReadOnlyList<string> RequiredColumns { get; }

    public PairSourceSheet(string name, int ordinal, IReadOnlyList<TableDataRow> rows,
        IReadOnlyList<string> columns, IReadOnlyList<string>? requiredColumns = null)
    {
        Name = name;
        Ordinal = ordinal;
        Rows = rows;
        Columns = columns;
        RequiredColumns = requiredColumns ?? Array.Empty<string>();
    }
}

/// <summary>
/// Rencana pasangan multi-sheet ala QC Dater: identitas baris stabil, pencocokan hanya
/// otomatis bila deterministik, dan setiap konflik diblokir sampai diputus manual per baris.
/// Satu foto/PSD tidak pernah boleh dipakai dua baris dalam satu proses.
/// </summary>
public sealed class PairingPlan
{
    private static readonly string[] NameHeaders =
    {
        "NAMA", "NAMA LENGKAP", "NAMA SISWA", "NAMA GURU", "NAMA PESERTA DIDIK", "STUDENT NAME"
    };

    private readonly Dictionary<string, PairingRow> _rows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _photoOwners = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _psdOwners = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _allPhotos;
    private readonly List<string> _allPsds;
    private readonly Dictionary<string, IReadOnlyList<string>> _requiredByRow = new(StringComparer.Ordinal);

    private PairingPlan(List<string> sheetNames, List<string> photos, List<string> psds)
    {
        SheetNames = sheetNames;
        _allPhotos = photos;
        _allPsds = psds;
    }

    public IReadOnlyList<string> SheetNames { get; }
    public IReadOnlyList<string> AllPhotos => _allPhotos;
    public IReadOnlyList<string> AllPsds => _allPsds;

    public IReadOnlyList<PairingRow> Rows => _rows.Values.ToList();
    public PairingRow? Find(PairRowIdentity identity) =>
        _rows.TryGetValue(identity.ToString(), out var row) ? row : null;

    /// <summary>
    /// Bangun rencana pasangan dari beberapa sheet + daftar foto/PSD.
    /// Keputusan otomatis hanya dibuat bila kandidat persis satu dan namanya identik
    /// setelah dinormalisasi; sisanya diblokir dan menunggu penugasan manual per baris.
    /// </summary>
    public static PairingPlan Build(
        IReadOnlyList<PairSourceSheet> sheets,
        IReadOnlyList<string> photoFiles,
        IReadOnlyList<string> psdFiles,
        PairPhotoFormat format = PairPhotoFormat.Semua,
        int scoreThreshold = 62)
    {
        var photos = photoFiles
            .Where(f => MatchesFormat(f, format))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var psds = psdFiles
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Kandidat foto per nama ternormalisasi → mendeteksi satu nama punya PNG+JPG sekaligus.
        var photosByClean = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var photo in photos)
        {
            var clean = PhotoMatcherService.CleanFileNameForMatch(Path.GetFileName(photo));
            if (clean.Length == 0) continue;
            if (!photosByClean.TryGetValue(clean, out var bucket)) photosByClean[clean] = bucket = new List<string>();
            bucket.Add(photo);
        }

        var plan = new PairingPlan(sheets.Select(s => s.Name).ToList(), photos, psds);

        // Nama ganda lintas sheet: kelompokkan menurut nama bersih.
        var nameGroups = new Dictionary<string, List<PairingRow>>(StringComparer.OrdinalIgnoreCase);

        foreach (var sheet in sheets)
        {
            for (int i = 0; i < sheet.Rows.Count; i++)
            {
                var dataRow = sheet.Rows[i];
                var rawName = ExtractName(sheet.Columns, dataRow);
                var cleanName = PhotoMatcherService.CleanFileNameForMatch(rawName);
                var identity = new PairRowIdentity(sheet.Name, sheet.Ordinal, i + 1);

                var row = new PairingRow(identity, rawName, cleanName);
                if (cleanName.Length > 0 && photosByClean.TryGetValue(cleanName, out var bucket))
                    row.PhotoCandidates.AddRange(bucket);
                row.PsdCandidates.AddRange(psds
                    .Where(p => string.Equals(
                        PhotoMatcherService.CleanFileNameForMatch(Path.GetFileNameWithoutExtension(p)),
                        cleanName, StringComparison.OrdinalIgnoreCase)));

                plan._rows[row.Identity.ToString()] = row;
                if (cleanName.Length > 0)
                {
                    if (!nameGroups.TryGetValue(cleanName, out var group)) nameGroups[cleanName] = group = new List<PairingRow>();
                    group.Add(row);
                }
                if (sheet.RequiredColumns.Count > 0)
                {
                    var missing = sheet.RequiredColumns
                        .Where(col => string.IsNullOrWhiteSpace(dataRow[col]))
                        .ToList();
                    if (missing.Count > 0)
                        plan._requiredByRow[row.Identity.ToString()] = missing;
                }
            }
        }

        foreach (var row in plan._rows.Values)
            plan.Evaluate(row, nameGroups, scoreThreshold);

        plan.MarkSharedAssetConflicts();
        return plan;
    }

    private static bool MatchesFormat(string file, PairPhotoFormat format) => format switch
    {
        PairPhotoFormat.Semua => true,
        PairPhotoFormat.Png => file.EndsWith(".png", StringComparison.OrdinalIgnoreCase),
        PairPhotoFormat.Jpg => file.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                               file.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase),
        PairPhotoFormat.Psd => file.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) ||
                               file.EndsWith(".psb", StringComparison.OrdinalIgnoreCase),
        _ => true
    };

    private static string ExtractName(IReadOnlyList<string> columns, TableDataRow row)
    {
        foreach (var column in columns)
        {
            if (!NameHeaders.Contains(column.Trim(), StringComparer.OrdinalIgnoreCase)) continue;
            var value = row[column];
            if (!string.IsNullOrWhiteSpace(value))
                return PhotoMatcherService.ExtractNameFromCell(value);
        }
        return string.Empty;
    }

    private static int PhotoScore(string cleanName, string photoFile) =>
        PhotoMatcherService.Score(cleanName,
            PhotoMatcherService.NormalizePersonName(Path.GetFileNameWithoutExtension(photoFile)));

    private void Evaluate(PairingRow row, Dictionary<string, List<PairingRow>> nameGroups, int threshold)
    {
        if (row.CleanName.Length == 0)
        {
            row.Status = PairRowStatus.EmptyName;
            row.Problems.Add("Nama kosong — perbaiki data sebelum dijalankan");
            return;
        }

        // Nama ganda: tidak boleh diputus otomatis walau jumlah data, foto, dan PSD sama.
        if (nameGroups[row.CleanName].Count > 1)
        {
            row.Status = PairRowStatus.DuplicateName;
            row.Problems.Add($"Nama '{row.RawName}' muncul di {nameGroups[row.CleanName].Count} baris — pilih foto/PSD per baris");
        }

        // Kandidat foto: hanya nama persis sama yang aman otomatis.
        var exactPhotos = row.PhotoCandidates
            .Where(p => PhotoScore(row.CleanName, p) >= 100)
            .ToList();
        if (exactPhotos.Count == 0)
        {
            var best = row.PhotoCandidates
                .Select(p => (Path: p, Score: PhotoScore(row.CleanName, p)))
                .OrderByDescending(x => x.Score).ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (best.Path is null || best.Score < threshold)
            {
                if (row.Status == PairRowStatus.Ready) row.Status = PairRowStatus.MissingPhoto;
                row.Problems.Add("Tidak ada kandidat foto yang cocok");
                row.PhotoCandidates.Clear();
            }
            else
            {
                if (row.Status == PairRowStatus.Ready) row.Status = PairRowStatus.AmbiguousMatch;
                row.Problems.Add($"Kandidat foto terbaik skor {best.Score}, bukan persis sama — butuh keputusan manual");
            }
        }
        else if (exactPhotos.Count > 1)
        {
            var formats = exactPhotos.Select(Path.GetExtension).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            row.PhotoCandidates = exactPhotos;
            if (row.Status == PairRowStatus.Ready)
                row.Status = formats.Count > 1 ? PairRowStatus.AmbiguousFormat : PairRowStatus.AmbiguousMatch;
            row.Problems.Add(formats.Count > 1
                ? "Satu nama mempunyai foto dengan beberapa format — pilih satu format"
                : "Beberapa foto bernama sama — pilih satu");
        }
        else if (row.Status == PairRowStatus.Ready)
        {
            row.ChosenPhoto = exactPhotos[0];
        }

        // Kandidat PSD: hanya nama persis sama yang aman otomatis.
        if (row.PsdCandidates.Count == 0)
        {
            if (row.Status == PairRowStatus.Ready) row.Status = PairRowStatus.MissingPsd;
            row.Problems.Add("Tidak ada PSD yang cocok");
        }
        else if (row.PsdCandidates.Count > 1)
        {
            if (row.Status == PairRowStatus.Ready) row.Status = PairRowStatus.NeedsManualPsd;
            row.Problems.Add("Beberapa PSD berkandidat — pilih manual");
        }
        else if (row.Status == PairRowStatus.Ready)
        {
            row.ChosenPsd = row.PsdCandidates[0];
        }

        if (_requiredByRow.TryGetValue(row.Identity.ToString(), out var missingCols) && missingCols.Count > 0)
            row.Problems.Add("Data kurang: " + string.Join(", ", missingCols));
    }

    /// <summary>Baris dengan sel kosong pada kolom wajib — kategori laporan Data Kurang.</summary>
    public IReadOnlyList<string> MissingColumnsOf(PairRowIdentity identity) =>
        _requiredByRow.TryGetValue(identity.ToString(), out var missing) ? missing : Array.Empty<string>();

    private void MarkSharedAssetConflicts()
    {
        var photoUse = new Dictionary<string, List<PairingRow>>(StringComparer.OrdinalIgnoreCase);
        var psdUse = new Dictionary<string, List<PairingRow>>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _rows.Values)
        {
            if (row.ChosenPhoto != null)
                Use(photoUse, row.ChosenPhoto, row);
            if (row.ChosenPsd != null)
                Use(psdUse, row.ChosenPsd, row);
        }

        foreach (var kv in photoUse.Where(x => x.Value.Count > 1))
            ApplyConflict(kv.Value, $"Foto '{Path.GetFileName(kv.Key)}' terpilih untuk {kv.Value.Count} baris");
        foreach (var kv in psdUse.Where(x => x.Value.Count > 1))
            ApplyConflict(kv.Value, $"PSD '{Path.GetFileName(kv.Key)}' terpilih untuk {kv.Value.Count} baris");
    }

    private static void Use(Dictionary<string, List<PairingRow>> use, string path, PairingRow row)
    {
        var key = Path.GetFullPath(path);
        if (!use.TryGetValue(key, out var list)) use[key] = list = new List<PairingRow>();
        list.Add(row);
    }

    private void ApplyConflict(List<PairingRow> rows, string message)
    {
        foreach (var row in rows)
        {
            row.Status = PairRowStatus.Conflict;
            row.Problems.Add(message + " — tidak boleh jalan tanpa aturan eksplisit Dater");
        }
    }

    // ---------- Penugasan manual per baris ----------

    private PairingRow RequireRow(PairRowIdentity identity)
    {
        var row = Find(identity);
        if (row is null)
            throw new KeyNotFoundException($"Baris tidak dikenal: {identity}");
        if (row.Status == PairRowStatus.EmptyName)
            throw new PairingConflictException($"Baris {identity} bernama kosong — perbaiki data dulu, tidak bisa dijalankan");
        return row;
    }

    private void Claim(string kind, string path, PairRowIdentity owner, Dictionary<string, string> owners)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new PairingConflictException($"Berkas {kind} tidak ada: '{path}'");
        var key = Path.GetFullPath(path);
        if (owners.TryGetValue(key, out var existing) && existing != owner.ToString())
            throw new PairingConflictException(
                $"{kind} '{Path.GetFileName(path)}' sudah terpakai baris {existing} — satu {kind} tidak boleh untuk dua siswa");
        owners[key] = owner.ToString();
    }

    /// <summary>Pilih foto secara manual untuk satu baris. Menolak aset yang sudah terpakai baris lain.</summary>
    public void AssignPhoto(PairRowIdentity identity, string photoPath)
    {
        var row = RequireRow(identity);
        Claim("foto", photoPath, identity, _photoOwners);
        row.ChosenPhoto = Path.GetFullPath(photoPath);
        row.PhotoIsManual = true;
        Recompute(row);
    }

    /// <summary>Pilih PSD secara manual untuk satu baris. Menolak aset yang sudah terpakai baris lain.</summary>
    public void AssignPsd(PairRowIdentity identity, string psdPath)
    {
        var row = RequireRow(identity);
        Claim("PSD", psdPath, identity, _psdOwners);
        row.ChosenPsd = Path.GetFullPath(psdPath);
        row.PsdIsManual = true;
        Recompute(row);
    }

    /// <summary>Lepaskan pilihan manual satu baris (mis. operator salah pilih) lalu aset bebas dipakai ulang.</summary>
    public void ClearAssignments(PairRowIdentity identity)
    {
        var row = RequireRow(identity);
        if (row.ChosenPhoto != null) _photoOwners.Remove(Path.GetFullPath(row.ChosenPhoto));
        if (row.ChosenPsd != null) _psdOwners.Remove(Path.GetFullPath(row.ChosenPsd));
        row.ChosenPhoto = null;
        row.ChosenPsd = null;
        row.PhotoIsManual = false;
        row.PsdIsManual = false;
        Recompute(row);
    }

    private void Recompute(PairingRow row)
    {
        if (row.ChosenPhoto != null && row.ChosenPsd != null)
            row.Status = PairRowStatus.Ready;
        else if (row.ChosenPhoto == null)
            row.Status = row.PhotoCandidates.Count == 0 ? PairRowStatus.MissingPhoto : PairRowStatus.AmbiguousFormat;
        else
            row.Status = row.PsdCandidates.Count == 0 ? PairRowStatus.MissingPsd : PairRowStatus.NeedsManualPsd;
    }

    /// <summary>Semua baris yang aman dikirim Robot, urut sheet lalu baris.</summary>
    public List<PairingRow> GetReadyRows() =>
        _rows.Values.Where(r => r.IsReady)
            .OrderBy(r => r.Identity.SheetOrdinal)
            .ThenBy(r => r.Identity.RowOrdinal)
            .ToList();

    /// <summary>Laporan QC terpisah per kategori seperti Dater.</summary>
    public PairingReport BuildReport()
    {
        var rows = _rows.Values.ToList();
        var emptyPhotoOrPsd = new HashSet<string>(
            _allPhotos.Select(p => Path.GetFullPath(p))
                .Concat(_allPsds.Select(p => Path.GetFullPath(p))),
            StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(
            rows.Where(r => r.ChosenPhoto != null).Select(r => Path.GetFullPath(r.ChosenPhoto!))
                .Concat(rows.Where(r => r.ChosenPsd != null).Select(r => Path.GetFullPath(r.ChosenPsd!))),
            StringComparer.OrdinalIgnoreCase);

        return new PairingReport
        {
            Conflicts = rows.Where(r => r.BlocksRun && r.Status != PairRowStatus.EmptyName).ToList(),
            SurplusPhotos = _allPhotos.Where(p => !used.Contains(Path.GetFullPath(p))).ToList(),
            SurplusPsds = _allPsds.Where(p => !used.Contains(Path.GetFullPath(p))).ToList(),
            EmptyNames = rows.Where(r => r.Status == PairRowStatus.EmptyName).ToList(),
            MissingData = rows.Where(r => _requiredByRow.ContainsKey(r.Identity.ToString())).ToList(),
            ReadyCount = GetReadyRows().Count
        };
    }
}
