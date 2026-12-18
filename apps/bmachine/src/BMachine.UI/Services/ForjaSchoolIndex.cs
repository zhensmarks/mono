namespace BMachine.UI.Services;

/// <summary>Immutable in-memory substring index. Queries never touch storage; results
/// are capped for the sidebar, while all rows remain in the index/cache.</summary>
public sealed class ForjaSchoolIndex
{
    private readonly ForjaSchoolRow[] _rows;
    private readonly Dictionary<string, List<int>> _grams = new(StringComparer.Ordinal);
    public ForjaSchoolIndex(IEnumerable<ForjaSchoolRow> rows)
    {
        _rows = rows.ToArray();
        for (int i = 0; i < _rows.Length; i++)
        {
            var key = _rows[i].SearchKey;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int j = 0; j + 3 <= key.Length; j++)
            {
                string gram = key.Substring(j, 3);
                if (!seen.Add(gram)) continue;
                if (!_grams.TryGetValue(gram, out var list)) _grams[gram] = list = [];
                list.Add(i);
            }
        }
    }
    public List<ForjaSchoolRow> Search(string query, string month = "", int limit = 200)
    {
        query = query.Trim().ToLowerInvariant();
        if (query.Length == 0 || limit <= 0) return [];
        return Candidates(query).Select(i => _rows[i]).Where(r => (month.Length == 0 || r.Bulan == month)
            && r.SearchKey.Contains(query, StringComparison.Ordinal)).Take(limit).ToList();
    }

    /// <summary>Semua baris dalam lingkup bulan (query kosong). Dipakai agar daftar langsung
    /// menampilkan seluruh sekolah + hitungan total, seperti tabel Folder Reguler master_creator.</summary>
    public List<ForjaSchoolRow> All(string month = "") =>
        Enumerable.Range(0, _rows.Length).Select(i => _rows[i])
            .Where(r => month.Length == 0 || r.Bulan == month).ToList();

    /// <summary>Jumlah baris yang cocok tanpa batas tampilan — dasar teks "Tampil: x / y".</summary>
    public int Count(string query, string month = "")
    {
        query = query.Trim().ToLowerInvariant();
        return Candidates(query).Select(i => _rows[i]).Count(r => (month.Length == 0 || r.Bulan == month)
            && r.SearchKey.Contains(query, StringComparison.Ordinal));
    }

    private IEnumerable<int> Candidates(string query)
    {
        if (query.Length < 3) return Enumerable.Range(0, _rows.Length);
        List<int>? smallest = null;
        for (int j = 0; j + 3 <= query.Length; j++)
        {
            if (!_grams.TryGetValue(query.Substring(j, 3), out var ids)) return [];
            if (smallest == null || ids.Count < smallest.Count) smallest = ids;
        }
        return smallest!;
    }
}
