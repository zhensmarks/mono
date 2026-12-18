namespace BMachine.UI.Services;

/// <summary>Rust batch.rs RegulerCache fingerprint/diff/merge; cache is inventory, not opened-folder history.</summary>
public sealed record ForjaRegulerCache(string Dir, Dictionary<string, long> Months, List<ForjaSchoolRow> Rows)
{
    public int Version { get; init; }
    public static Dictionary<string, long> Fingerprints(string root) => ForjaRegulerInventory.Directories(root, strict: true)
        .Where(p => ForjaRegulerInventory.IsMonthFolder(Path.GetFileName(p)))
        .ToDictionary(p => Path.GetFileName(p)!, p => Directory.GetLastWriteTimeUtc(p).Ticks);

    /// <summary>Repair cache rows written by older builds: empty month/marketing copied from
    /// session rows are re-derived from the path. Rows that cannot be placed in a known month
    /// are dropped instead of invented; <c>Complete=false</c> tells the caller to rescan.</summary>
    public static (List<ForjaSchoolRow> Rows, bool Complete) Migrate(string root, Dictionary<string, long> months,
        IEnumerable<ForjaSchoolRow>? rows)
    {
        var result = new List<ForjaSchoolRow>();
        bool complete = true;
        foreach (var row in rows ?? [])
        {
            var bulan = row.Bulan ?? "";
            ForjaAncestry? fromPath = null;
            if (bulan.Length == 0 || !months.ContainsKey(bulan))
            {
                fromPath = ForjaRegulerInventory.Ancestry(root, row.Path);
                if (fromPath is null || !months.ContainsKey(fromPath.Value.Bulan)) { complete = false; continue; }
                bulan = fromPath.Value.Bulan;
            }
            var marketing = row.Marketing ?? "";
            if (marketing.Length == 0)
            {
                fromPath ??= ForjaRegulerInventory.Ancestry(root, row.Path);
                if (fromPath is not null) marketing = fromPath.Value.Marketing;
            }
            result.Add(row with { Bulan = bulan, Marketing = marketing });
        }
        return (result, complete);
    }

    public List<ForjaSchoolRow> Refresh(string root, Dictionary<string, long> current)
    {
        if (!Dir.Equals(root, StringComparison.OrdinalIgnoreCase)) return ForjaRegulerInventory.Scan(root);
        var changed = current.Where(p => !Months.TryGetValue(p.Key, out var old) || p.Value == 0 || old != p.Value)
            .Select(p => p.Key).ToHashSet();
        var rows = Rows.Where(r => r.Bulan.Length != 0 && current.ContainsKey(r.Bulan) && !changed.Contains(r.Bulan)).ToList();
        foreach (var month in changed) rows.AddRange(ForjaRegulerInventory.ScanMonth(Path.Combine(root, month)));
        return rows.OrderBy(r => r.Bulan, ForjaRegulerInventory.NaturalOrder)
            .ThenBy(r => r.Sekolah, ForjaRegulerInventory.NaturalOrder).ToList();
    }
}
