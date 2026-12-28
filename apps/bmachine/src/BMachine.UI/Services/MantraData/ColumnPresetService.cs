using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using BMachine.UI.Models.MantraData;

namespace BMachine.UI.Services.MantraData;

/// <summary>
/// Penyimpanan preset Atur Kolom (JSON di folder pilihan, default folder data
/// Mantra Data). Directory disuntik agar pengujian memakai folder sementara dan
/// tidak menyentuh konfigurasi pengguna.
/// </summary>
public class ColumnPresetStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private readonly string _filePath;

    public ColumnPresetStore(string directory)
    {
        _filePath = Path.Combine(directory, "mantra-column-presets.json");
    }

    public string FilePath => _filePath;

    public List<ColumnPreset> Load()
    {
        if (!File.Exists(_filePath))
            return new List<ColumnPreset>();

        try
        {
            var presets = JsonSerializer.Deserialize<List<ColumnPreset>>(File.ReadAllText(_filePath), JsonOptions);
            return presets ?? new List<ColumnPreset>();
        }
        catch (JsonException)
        {
            // Berkas rusak: jangan menimpa diam-diam; kembalikan kosong dan
            // biarkan simpan berikutnya menulis berkas baru lewat tulisan atomik.
            return new List<ColumnPreset>();
        }
    }

    /// <summary>
    /// Simpan satu preset: menimpa preset bernama sama hanya bila diizinkan;
    /// tanpa izin, nama duplikat ditolak (tidak ada timpa tersirat).
    /// </summary>
    public void Save(ColumnPreset preset, bool allowOverwrite = false)
    {
        var all = Load();
        var existing = all.FindIndex(p =>
            string.Equals(p.Name?.Trim(), preset.Name?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            if (!allowOverwrite)
                throw new InvalidOperationException($"Preset dengan nama \"{preset.Name}\" sudah ada.");
            all[existing] = preset;
        }
        else
        {
            all.Add(preset);
        }
        SaveAll(all);
    }

    public void SaveAll(IReadOnlyList<ColumnPreset> presets)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        var temp = _filePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(presets, JsonOptions));
        File.Move(temp, _filePath, overwrite: true);
    }

    public bool Delete(string name)
    {
        var all = Load();
        var removed = all.RemoveAll(p =>
            string.Equals(p.Name?.Trim(), name?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (removed > 0)
            SaveAll(all);
        return removed > 0;
    }
}

/// <summary>
/// Pencocokan dan penerapan preset Atur Kolom ke beberapa sheet.
/// Kolom sumber dicocokkan menurut nama header (urutan boleh berbeda),
/// pratinjau dihitung tanpa mengubah data, dan timpa kolom yang sudah ada
/// hanya terjadi lewat konfirmasi eksplisit.
/// </summary>
public class ColumnPresetService
{
    /// <summary>
    /// Membuat preset dari hasil Atur Kolom (LayerTransformSpec berbasis indeks)
    /// pada sheet sumber; indeks diterjemahkan ke nama header agar dapat dipakai
    /// ulang di sheet lain.
    /// </summary>
    public ColumnPreset CreatePreset(string name, IReadOnlyList<string> sourceHeaders, IReadOnlyList<LayerTransformSpec> specs)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Nama preset belum diisi.");

        var preset = new ColumnPreset { Name = name.Trim() };
        var seenOutputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var spec in specs)
        {
            var layerName = spec.Name?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(layerName))
                throw new ArgumentException("Nama kolom hasil belum diisi.");
            if (!seenOutputs.Add(layerName))
                throw new ArgumentException($"Nama kolom hasil duplikat: {layerName}");

            var layer = new ColumnPresetLayer { Name = layerName, Separator = spec.Separator };
            foreach (var entry in spec.Entries)
            {
                var header = entry.SourceIndex >= 0 && entry.SourceIndex < sourceHeaders.Count
                    ? sourceHeaders[entry.SourceIndex]
                    : "";
                if (string.IsNullOrWhiteSpace(header))
                    throw new ArgumentException($"Kolom sumber untuk hasil {layerName} tidak valid.");
                layer.Entries.Add(new ColumnPresetEntry
                {
                    SourceHeader = header,
                    Use = entry.Use,
                    Prefix = entry.Prefix,
                    Separator = entry.Separator
                });
            }
            if (layer.Entries.Count == 0)
                throw new ArgumentException($"Hasil {layerName} belum mempunyai kolom sumber.");
            preset.Layers.Add(layer);
        }

        return preset;
    }

    /// <summary>
    /// Pencocokan satu header sumber preset ke daftar header sheet:
    /// cocok persis (normal) lebih dulu, lalu alias kanonik; kandidat ganda
    /// dianggap ambigu dan diblokir, bukan dipilih otomatis.
    /// </summary>
    public ColumnPresetMatch MatchSourceHeader(string sourceHeader, IReadOnlyList<string> sheetHeaders)
        => MatchSourceHeader(sourceHeader, sheetHeaders, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    private ColumnPresetMatch MatchSourceHeader(
        string sourceHeader,
        IReadOnlyList<string> sheetHeaders,
        ISet<string> excludedOutputs)
    {
        var key = TransformService.NormalizeHeader(sourceHeader);
        // Kolom hasil dari penerapan sebelumnya bukan kandidat sumber, kecuali
        // preset memang memakainya sebagai sumber (kolom lewat).
        bool isOwnOutput = excludedOutputs.Contains(key);
        var exact = sheetHeaders
            .Where(h => TransformService.NormalizeHeader(h) == key
                && (isOwnOutput || !excludedOutputs.Contains(TransformService.NormalizeHeader(h))))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (exact.Count == 1)
            return new ColumnPresetMatch { SourceHeader = sourceHeader, MatchedHeader = exact[0] };
        if (exact.Count > 1)
            return new ColumnPresetMatch
            {
                SourceHeader = sourceHeader,
                IsAmbiguous = true,
                AmbiguousCandidates = exact
            };

        var canonical = ExcelParserService.ResolveAlias(sourceHeader);
        var canonicalKey = TransformService.NormalizeHeader(canonical);
        var viaAlias = sheetHeaders
            .Where(h => !excludedOutputs.Contains(TransformService.NormalizeHeader(h)) || isOwnOutput)
            .Where(h => TransformService.NormalizeHeader(ExcelParserService.ResolveAlias(h)) == canonicalKey)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (viaAlias.Count == 1)
            return new ColumnPresetMatch { SourceHeader = sourceHeader, MatchedHeader = viaAlias[0] };
        if (viaAlias.Count > 1)
            return new ColumnPresetMatch
            {
                SourceHeader = sourceHeader,
                IsAmbiguous = true,
                AmbiguousCandidates = viaAlias
            };

        return new ColumnPresetMatch { SourceHeader = sourceHeader, IsMissing = true };
    }

    /// <summary>Pratinjau penerapan preset pada satu sheet; tidak mengubah apa pun.</summary>
    public ColumnPresetPreview Preview(
        ColumnPreset preset,
        string sheetName,
        IReadOnlyList<string> sheetHeaders,
        IReadOnlyList<TableDataRow> rows,
        int sampleCount = 3)
    {
        ValidatePreset(preset);
        var headers = sheetHeaders ?? Array.Empty<string>();
        var layerPreviews = new List<ColumnPresetLayerPreview>();
        int missing = 0, ambiguous = 0;
        var outputs = new HashSet<string>(
            preset.Layers.Select(l => TransformService.NormalizeHeader(l.Name)), StringComparer.OrdinalIgnoreCase);
        var sources = new HashSet<string>(
            preset.Layers.SelectMany(l => l.Entries).Select(e => TransformService.NormalizeHeader(e.SourceHeader)),
            StringComparer.OrdinalIgnoreCase);
        var sheetHeaderSet = new HashSet<string>(
            headers.Select(h => TransformService.NormalizeHeader(h)), StringComparer.OrdinalIgnoreCase);

        foreach (var layer in preset.Layers)
        {
            var matches = new List<ColumnPresetMatch>();
            foreach (var entry in layer.Entries.Where(e => e.Use))
            {
                var match = MatchSourceHeader(entry.SourceHeader, headers, outputs);
                matches.Add(match);
                if (match.IsMissing) missing++;
                if (match.IsAmbiguous) ambiguous++;
            }

            var samples = new List<string>();
            if (matches.All(m => m.MatchedHeader != null))
            {
                foreach (var row in rows.Take(sampleCount))
                    samples.Add(BuildLayerValue(layer, matches, row));
            }

            // Kolom hasil yang sudah ada di sheet hanya menimpa bila nilainya
            // tidak dihasilkan ulang dari sumber preset yang sama.
            bool existing = sheetHeaderSet.Contains(TransformService.NormalizeHeader(layer.Name));

            layerPreviews.Add(new ColumnPresetLayerPreview
            {
                OutputHeader = layer.Name,
                Matches = matches,
                SampleValues = samples,
                ExistingHeader = existing
            });
        }

        return new ColumnPresetPreview
        {
            SheetName = sheetName,
            Layers = layerPreviews,
            MissingCount = missing,
            AmbiguousCount = ambiguous,
            RequiresOverwriteConfirmation = layerPreviews.Any(l =>
                l.ExistingHeader && !sources.Contains(TransformService.NormalizeHeader(l.OutputHeader)))
        };
    }

    /// <summary>
    /// Membentuk rencana penerapan untuk satu sheet: hanya diizinkan bila
    /// semua kolom sumber cocok, tidak ada ambiguitas, dan timpa kolom hasil
    /// yang sudah ada disetujui secara eksplisit.
    /// </summary>
    public ColumnPresetApplyPlan PlanApply(
        ColumnPreset preset,
        string sheetName,
        IReadOnlyList<string> sheetHeaders,
        IReadOnlyList<TableDataRow> rows,
        bool overwriteAllowed = false)
    {
        var preview = Preview(preset, sheetName, sheetHeaders, rows);

        if (!preview.CanApply)
        {
            var reason = preview.AmbiguousCount > 0
                ? "Nama header sumber mencocokkan lebih dari satu kolom; pilih secara manual."
                : $"Kolom sumber tidak ditemukan: {string.Join(", ", MissingSources(preview))}.";
            return new ColumnPresetApplyPlan { SheetName = sheetName, Allowed = false, BlockReason = reason, Preview = preview };
        }

        if (preview.RequiresOverwriteConfirmation && !overwriteAllowed)
        {
            return new ColumnPresetApplyPlan
            {
                SheetName = sheetName,
                Allowed = false,
                BlockReason = $"Sheet \"{sheetName}\" sudah memiliki kolom hasil; konfirmasi timpa diperlukan.",
                Preview = preview
            };
        }

        return new ColumnPresetApplyPlan { SheetName = sheetName, Allowed = true, Preview = preview };
    }

    /// <summary>
    /// Menerapkan preset pada satu sheet dan mengembalikan susunan kolom hasil
    /// beserta salinan keadaan lama untuk undo massal. Tidak mengubah objek
    /// sumber; panggilan menampilkan hasil baru, VM yang memutasi sheet aktif.
    /// </summary>
    public (List<string> Headers, List<TableDataRow> Rows, ColumnPresetApplyReport Report) Apply(
        ColumnPreset preset,
        string sheetName,
        IReadOnlyList<string> sheetHeaders,
        IReadOnlyList<TableDataRow> rows,
        bool overwriteAllowed = false)
    {
        var plan = PlanApply(preset, sheetName, sheetHeaders, rows, overwriteAllowed);
        if (!plan.Allowed)
            throw new InvalidOperationException($"Preset \"{preset.Name}\" tidak dapat diterapkan pada \"{sheetName}\": {plan.BlockReason}");

        var snapshot = new ColumnPresetSnapshot
        {
            Headers = sheetHeaders.ToList(),
            Rows = rows.Select(CloneRow).ToList()
        };

        var headers = preset.Layers.Select(l => l.Name.Trim()).ToList();
        var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var outputs = new HashSet<string>(
            preset.Layers.Select(l => TransformService.NormalizeHeader(l.Name)), StringComparer.OrdinalIgnoreCase);
        var newRows = new List<TableDataRow>();
        int rowNum = 1;

        foreach (var row in rows)
        {
            var newRow = new TableDataRow { RowNumber = rowNum++ };
            foreach (var layer in preset.Layers)
            {
                var matches = layer.Entries.Where(e => e.Use)
                    .Select(e => MatchSourceHeader(e.SourceHeader, sheetHeaders, outputs))
                    .ToList();
                newRow[layer.Name.Trim()] = BuildLayerValue(layer, matches, row);
            }
            newRows.Add(newRow);
        }

        foreach (var layer in preset.Layers)
        {
            foreach (var entry in layer.Entries.Where(e => e.Use))
            {
                var match = MatchSourceHeader(entry.SourceHeader, sheetHeaders, outputs);
                if (match.MatchedHeader != null)
                    resolved[match.MatchedHeader] = layer.Name.Trim();
            }
        }

        var report = new ColumnPresetApplyReport
        {
            SheetName = sheetName,
            OutputHeaders = headers,
            ResolvedSources = resolved,
            Snapshot = snapshot
        };

        return (headers, newRows, report);
    }

    private string BuildLayerValue(ColumnPresetLayer layer, List<ColumnPresetMatch> matches, TableDataRow row)
    {
        var parts = new List<(string Value, string Separator)>();
        for (int i = 0; i < layer.Entries.Count; i++)
        {
            var entry = layer.Entries[i];
            if (!entry.Use) continue;
            var match = matches.First(m => m.SourceHeader == entry.SourceHeader);
            var value = match.MatchedHeader != null && row.Values.ContainsKey(match.MatchedHeader)
                ? row[match.MatchedHeader].Trim()
                : "";
            if (!string.IsNullOrWhiteSpace(value))
            {
                var separator = string.IsNullOrEmpty(entry.Separator) || entry.Separator == "<default>"
                    ? layer.Separator
                    : entry.Separator;
                separator = separator.Replace("\\n", "\n").Replace("\\t", "\t");
                parts.Add((entry.Prefix + value, separator));
            }
        }
        return string.Join("", parts.Select((p, idx) =>
            p.Value + (idx < parts.Count - 1 ? p.Separator : "")));
    }

    private static IEnumerable<string> MissingSources(ColumnPresetPreview preview)
    {
        return preview.Layers
            .SelectMany(l => l.Matches)
            .Where(m => m.IsMissing)
            .Select(m => m.SourceHeader)
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static TableDataRow CloneRow(TableDataRow row)
    {
        return new TableDataRow
        {
            RowNumber = row.RowNumber,
            Values = new Dictionary<string, string>(row.Values)
        };
    }

    private static void ValidatePreset(ColumnPreset preset)
    {
        if (preset.Layers.Count == 0)
            throw new ArgumentException("Preset belum memiliki kolom hasil.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layer in preset.Layers)
        {
            if (string.IsNullOrWhiteSpace(layer.Name))
                throw new ArgumentException("Preset memiliki kolom hasil tanpa nama.");
            if (!seen.Add(layer.Name.Trim()))
                throw new ArgumentException($"Nama kolom hasil duplikat: {layer.Name}");
            if (layer.Entries.Count == 0 || layer.Entries.All(e => !e.Use))
                throw new ArgumentException($"Hasil {layer.Name} belum mempunyai kolom sumber.");
        }
    }
}
