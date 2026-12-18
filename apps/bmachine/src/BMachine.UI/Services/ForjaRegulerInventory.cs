using System.Numerics;
using System.Text.RegularExpressions;

namespace BMachine.UI.Services;

public sealed record ForjaSchoolRow(string Bulan, string Marketing, string Sekolah, string Path,
    string Kind = "", string NoteCodes = "")
{
    // master_creator matches the query against the visible row text (Bulan + Marketing + Sekolah)
    // joined with spaces; kind/note codes stay appended so existing searches keep working.
    // Dihitung saat dipakai (bukan disimpan di cache) supaya baris cache lama ikut memakai kunci baru.
    [System.Text.Json.Serialization.JsonIgnore]
    public string SearchKey => string.Join(' ', Bulan, Marketing, Sekolah, Kind, NoteCodes).ToLowerInvariant();
    public string MarketingLabel => string.IsNullOrEmpty(Marketing) ? "–" : Marketing;
    /// <summary>Readable month for the table; the academic ordinal prefix ("06 ") is display-only.
    /// <see cref="Bulan"/> keeps the full folder name because it is the selection identity.</summary>
    public string BulanLabel => MonthLabel(Bulan);
    public static string MonthLabel(string? bulan)
    {
        var t = (bulan ?? "").Trim();
        int i = 0;
        while (i < t.Length && char.IsAsciiDigit(t[i])) i++;
        if (i == 2 && i + 1 < t.Length && (t[i] is ' ' or '.' or '-' or '_')) return t[(i + 1)..].Trim();
        return t;
    }
}

/// <summary>Month/marketing/school read straight off the path, relative to a validated root.
/// Pure string math: no storage access, so query/filter can never block on SMB.</summary>
public readonly record struct ForjaAncestry(string Bulan, string Marketing, string Sekolah);

/// <summary>Port of bmachine-rs batch.rs scan_reguler/month/subdirs and mc_scan kind/NOTE search.
/// Inventory is read-only; reparse points are never traversed.</summary>
public static class ForjaRegulerInventory
{
    public static readonly IComparer<string> NaturalOrder = Comparer<string>.Create(NaturalCompare);

    public static int NaturalCompare(string? a, string? b)
    {
        a ??= ""; b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                BigInteger x = 0, y = 0;
                while (i < a.Length && char.IsAsciiDigit(a[i])) x = x * 10 + a[i++] - '0';
                while (j < b.Length && char.IsAsciiDigit(b[j])) y = y * 10 + b[j++] - '0';
                int n = x.CompareTo(y);
                if (n != 0) return n;
            }
            else
            {
                char x = a[i], y = b[j];
                if (x is >= 'A' and <= 'Z') x = (char)(x + 32);
                if (y is >= 'A' and <= 'Z') y = (char)(y + 32);
                int n = x.CompareTo(y);
                if (n != 0) return n;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    public static bool IsMonthFolder(string name)
    {
        var p = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return p.Length == 3 && p[0].Length == 2 && p[0].All(char.IsAsciiDigit)
            && p[2].Length == 4 && p[2].All(char.IsAsciiDigit) && p[1].All(char.IsLetterOrDigit);
    }
    public static bool IsHiddenName(string name) => name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

    public static string[] Directories(string path, bool strict = false)
    {
        try
        {
            return Directory.GetDirectories(path).Where(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0)
                .Where(p => !IsHiddenName(System.IO.Path.GetFileName(p)))
                .OrderBy(p => System.IO.Path.GetFileName(p) ?? "", NaturalOrder).ToArray();
        }
        catch (Exception e) when (!strict && (e is IOException or UnauthorizedAccessException or ArgumentException)) { return []; }
    }
    private static string[] Files(string path, bool strict = false)
    {
        try { return Directory.GetFiles(path).Where(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0).ToArray(); }
        catch (Exception e) when (!strict && (e is IOException or UnauthorizedAccessException or ArgumentException)) { return []; }
    }
    public static bool IsRoot(string path) => Directory.Exists(path) && Directories(path).Any(p => IsMonthFolder(System.IO.Path.GetFileName(p)));

    /// <summary>Boundary-safe segments for Windows paths including UNC ("\\server\share\…").
    /// No I/O and no Path.GetFullPath: a bad/relative path simply fails to match the root.</summary>
    public static string[] Segments(string? path) => string.IsNullOrWhiteSpace(path)
        ? []
        : path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".").ToArray();

    /// <summary>Folder that lives inside a school and therefore is not the school itself
    /// (same marker set the Rust scanner uses: DOC / MENTAHAN* / PILIHAN* / typo).</summary>
    public static bool IsSchoolInternal(string name)
    {
        var n = name.Trim().ToUpperInvariant();
        return n == "DOC" || n.StartsWith("MENTAHAN", StringComparison.Ordinal)
            || n.StartsWith("PILIHAN", StringComparison.Ordinal) || IsPilihanName(n);
    }

    /// <summary>Derive month / marketing / school from a path relative to the validated root.
    /// Returns null when the path is outside the root, the first relative folder is not a month,
    /// or a chosen PILIHAN/typo child collapses onto nothing — callers must then leave metadata
    /// empty instead of inventing it.</summary>
    public static ForjaAncestry? Ancestry(string? root, string? path)
    {
        var r = Segments(root); var p = Segments(path);
        if (r.Length == 0 || p.Length <= r.Length) return null;
        for (int i = 0; i < r.Length; i++)
            if (!string.Equals(r[i], p[i], StringComparison.OrdinalIgnoreCase)) return null;
        var rel = p[r.Length..].ToList();
        if (!IsMonthFolder(rel[0])) return null;
        // A chosen PILIHAN/typo (or DOC/MENTAHAN) child belongs to the school above it.
        while (rel.Count > 1 && IsSchoolInternal(rel[^1])) rel.RemoveAt(rel.Count - 1);
        if (rel.Count < 2) return null;
        var school = rel[^1];
        var marketing = rel.Count >= 3 ? rel[^2].Trim() : "";
        return new ForjaAncestry(rel[0], marketing, school);
    }

    /// <summary>Session/working-set row plus authoritative inventory metadata. Inventory always
    /// wins; otherwise missing month/marketing come from the path. Outside the root nothing is
    /// fabricated, so unknown rows keep their empty fields.</summary>
    public static ForjaSchoolRow MergeSession(ForjaSchoolRow session, ForjaSchoolRow? inventory, string? root)
    {
        if (inventory is not null) return inventory;
        var a = Ancestry(root, session.Path);
        if (a is null) return session;
        return session with
        {
            Bulan = a.Value.Bulan,
            Marketing = string.IsNullOrEmpty(session.Marketing) ? a.Value.Marketing : session.Marketing,
            Sekolah = string.IsNullOrEmpty(session.Sekolah) ? a.Value.Sekolah : session.Sekolah,
        };
    }

    /// <summary>Output mirrors month/marketing/school below LocalOutput, not below the NAS root.
    /// Map only a boundary-matching mirror with a valid month; never guess from school name.</summary>
    public static string SourceIdentity(string root, string output, string path)
    {
        if (Ancestry(root, path) is not null) return path;
        var o = Segments(output); var p = Segments(path);
        if (o.Length == 0 || p.Length <= o.Length ||
            !o.Select((s, i) => string.Equals(s, p[i], StringComparison.OrdinalIgnoreCase)).All(x => x)) return path;
        var relative = p[o.Length..];
        if (!IsMonthFolder(relative[0])) return path;
        return root.TrimEnd('\\', '/') + "\\" + string.Join("\\", relative);
    }

    public static List<ForjaSchoolRow> Scan(string root)
    {
        var rows = new List<ForjaSchoolRow>();
        foreach (var month in Directories(root).Where(p => IsMonthFolder(System.IO.Path.GetFileName(p))))
            rows.AddRange(ScanMonth(month));
        return rows;
    }

    public static List<ForjaSchoolRow> ScanMonth(string month, CancellationToken token = default)
    {
        var rows = new List<ForjaSchoolRow>();
            foreach (var folder in Directories(month, strict: true))
            {
                token.ThrowIfCancellationRequested();
                var children = Directories(folder, strict: true);
                bool schoolChild = children.Any(p => {
                    var n = System.IO.Path.GetFileName(p).ToUpperInvariant();
                    return n == "DOC" || n.StartsWith("MENTAHAN", StringComparison.Ordinal)
                        || n.StartsWith("PILIHAN", StringComparison.Ordinal) || IsPilihanName(n);
                });
                if (children.Length != 0 && Files(folder, strict: true).Length == 0 && !schoolChild)
                    foreach (var school in children) rows.Add(Row(month, school, System.IO.Path.GetFileName(folder), token));
                else rows.Add(Row(month, folder, "", token));
            }
        return rows;
    }

    private static ForjaSchoolRow Row(string month, string school, string marketing, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Hanya NOTE.txt di akar sekolah yang dibaca. Versi lama menjelajah rekursif seluruh isi
        // sekolah (sampai 256 folder / 128 berkas catatan): di share SMB itu 3–9 detik per sekolah
        // (691 sekolah di "03 SEPTEMBER 2026" = >1 jam) sehingga scan bulan timeout dan kosong.
        // Folder Reguler master_creator sendiri hanya membaca nama folder, jadi metadata berat
        // tidak boleh menahan daftar sekolah.
        var noteText = "";
        try
        {
            var notePath = System.IO.Path.Combine(school, "NOTE.txt");
            if (File.Exists(notePath) && new FileInfo(notePath).Length <= 1024 * 1024)
            {
                var lines = File.ReadAllLines(notePath);
                noteText = string.Join('\n', lines);
                var line = lines.Select(x => x.Trim()).FirstOrDefault(x => x.StartsWith("MARKETING:", StringComparison.Ordinal)
                    || x.StartsWith("Marketing:", StringComparison.Ordinal));
                if (line != null && line[10..].Trim().Length != 0) marketing = line[10..].Trim();
            }
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException) { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "ForjaRegulerInventory", "Row", e);  }
        token.ThrowIfCancellationRequested();
        var name = System.IO.Path.GetFileName(school);
        return new(System.IO.Path.GetFileName(month), marketing.Trim(), name, school, DetectKind(name), NoteCodesFromText(noteText));
    }

    public static string DetectKind(string name)
    {
        var u = name.ToUpperInvariant();
        bool Has(params string[] keys) => keys.Any(u.Contains);
        if (Has("SPORTY", "SPOTRY")) return "SPORTY";
        if (Has("NON REG", "NONREG", "NON-REG")) return "NON_REG";
        if (Has("BERSAMA", "ANGKATAN", "POSTER", "KALENDER")) return "BERSAMA";
        if (Has("WISUDA", "WISHUDA", "WSD", "MANASIK", "MSK")) return "WISUDA";
        if (Has("PROFESI", "OB PROFESI", "OB")) return "PROFESI";
        if (Has("FREE") && Has("SEKOLAH", "SEKOALAH", "SEKOLA", "SEKOL", "SEKO")) return "FREE_SEKOLAH";
        if (Has("PAS") && Has("FOTO", "PHOTO", "POTO")) return "PAS_FOTO";
        if (Has("PLAKAT", "PLAKET", "PLKAT", "PLAKT") || Regex.IsMatch(u, "PLA?K[AE]?T")) return "PLAKAT";
        if (Has("MEDALI", "MENDALI")) return "MENDALI";
        if (Has("BOX") && Has("PENSIL", "PENCIL", "PENSI", "PENC")) return "BOX_PENSIL";
        if (Has("HANGING", "HANGEN", "HANGIN")) return "HANGING";
        return "UNKNOWN";
    }

    /// <summary>Kode TIPE/WSD/MSK dan kode produk di teks catatan (sama seperti versi lama, tanpa I/O).</summary>
    public static string NoteCodesFromText(string text)
    {
        text = (text ?? "").ToUpperInvariant();
        var codes = new List<string>();
        foreach (var key in new[] { "TIPE", "WSD", "MSK" })
            codes.AddRange(Regex.Matches(text, $@"(?<![A-Z0-9_]){key}\s*[-_. ]*\s*([0-9]{{1,3}})(?![A-Z0-9_])")
                .Select(m => $"{key} {int.Parse(m.Groups[1].Value)}").Distinct());
        codes.AddRange(Regex.Matches(text, @"(?<![A-Z0-9])(ATN|BWL|BML|BPL|BWP|BMP|BPP|KPL|KPP|KML|KMP|KWL|KWP)(?:[^A-Z0-9]*(10RP|8R|A3)(?=$|[^A-Z0-9]))?[^A-Z0-9]*([0-9]{3})(?![0-9])")
            .Select(m => m.Groups[1].Value + " " + (m.Groups[2].Success ? m.Groups[2].Value + " " : "") + m.Groups[3].Value).Distinct());
        return string.Join(", ", codes);
    }

    /// <summary>Kode catatan dari NOTE.txt di akar sekolah saja (tanpa jelajah rekursif).</summary>
    public static string NoteCodes(string school, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var p = System.IO.Path.Combine(school, "NOTE.txt");
            if (!File.Exists(p) || new FileInfo(p).Length > 1024 * 1024) return "";
            return NoteCodesFromText(File.ReadAllText(p));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException or IOException) { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "ForjaRegulerInventory", "NoteCodes", e);  return ""; }
    }

    public static int PilihanDistance(string name)
    {
        var a = name.Trim().ToUpperInvariant(); const string b = "PILIHAN";
        var prev = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 0; i < a.Length; i++)
        {
            var cur = new int[b.Length + 1]; cur[0] = i + 1;
            for (int j = 0; j < b.Length; j++) cur[j + 1] = Math.Min(Math.Min(prev[j + 1] + 1, cur[j] + 1), prev[j] + (a[i] == b[j] ? 0 : 1));
            prev = cur;
        }
        return prev[b.Length];
    }
    public static bool IsPilihanName(string name) => PilihanDistance(name) <= 2;
    public static string? ResolvePilihan(string school, Func<string, string?>? resolveShortcut = null)
    {
        if (!Directory.Exists(school)) return null;
        if (IsPilihanName(System.IO.Path.GetFileName(school))) return school;
        var candidates = Directories(school).Select(p => (Name: System.IO.Path.GetFileName(p), Path: p)).ToList();
        if (resolveShortcut != null)
            foreach (var f in Files(school).Where(p => p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)))
            {
                var n = System.IO.Path.GetFileNameWithoutExtension(f).Trim();
                if (!IsPilihanName(n)) continue;
                var target = resolveShortcut(f);
                if (target != null && Directory.Exists(target)) candidates.Add((n, target));
            }
        return candidates.Where(c => IsPilihanName(c.Name)).OrderBy(c => PilihanDistance(c.Name))
            .ThenBy(c => c.Name, StringComparer.Ordinal).Select(c => c.Path).FirstOrDefault();
    }
    public static string PredictOutput(string localOutput, string source)
    {
        if (string.IsNullOrEmpty(localOutput)) return "";
        var effective = IsPilihanName(System.IO.Path.GetFileName(source)) ? System.IO.Path.GetDirectoryName(source) ?? source : source;
        var dir = new DirectoryInfo(effective);
        for (int i = 0; i < 5 && dir != null; i++, dir = dir.Parent)
            if (IsMonthFolder(dir.Name)) return System.IO.Path.Combine(localOutput, System.IO.Path.GetRelativePath(dir.Parent?.FullName ?? dir.FullName, effective));
        return System.IO.Path.Combine(localOutput, System.IO.Path.GetFileName(effective));
    }
}
