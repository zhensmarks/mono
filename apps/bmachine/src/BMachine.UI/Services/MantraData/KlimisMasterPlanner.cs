using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BMachine.UI.Services.MantraData;

/// <summary>
/// Port paket Master Klimis Dater v0.15.33 (_internal/resources/prepare_klimis_master.jsx).
/// Membangun RENCANA pembuatan layer LABEL_/COLON_/nilai dari master PSD tanpa
/// menyentuh Photoshop sama sekali: hasilnya payload yang bisa diverifikasi
/// (preview) sebelum JSX yang sama dijalankan. Tidak ada mutasi dokumen di sini;
/// jalur JSX tidak menyimpan dan tidak menutup PSD, demikian pula planner ini.
///
/// Paritas terhadap prepare_klimis_master.jsx:
/// - Semua pemeriksaan struktural dijalankan lebih dahulu, sebelum layer pertama
///   dimodifikasi ("All structural checks above run before any layer is modified.").
/// - findText: ArtLayer TEXT dengan nama trim case-insensitive sama dengan header,
///   dikumpulkan dari seluruh kedalaman grup (LayerSet).
/// - LABEL_{header} / COLON_{header} yang sudah ada → gagal (tidak boleh membuat ganda).
/// - Jumlah layer tiap field harus sama dengan field pertama.
/// - Per slot: baseX = X terkecil antar field; colonX = kanan LABEL terlebar + 8;
///   valueX = colonX + 16; Y tiap layer mengikuti layer sumbernya.
/// - Isi COLON mengikuti LABEL baris per baris: label tidak kosong → ':', kosong → ''.
/// - Isi layer nilai = field values dipisah '\r'. Font/gaya tidak diubah rencana.
/// </summary>
public static class KlimisMasterPlanner
{
    public const string ColonMarker = ":";
    public const double ColonGapPx = 8;
    public const double ValueGapPx = 16;
    public const string LineSeparator = "\r"; // fromLines: lines.join("\r")

    public sealed class KlimisLayer
    {
        public string Name { get; init; } = string.Empty;
        public double X { get; init; }
        public double Y { get; init; }
        /// <summary>Nilai bounds[2] layer dalam px (kanan kotak teks).</summary>
        public double Right { get; init; }
    }

    public sealed class KlimisField
    {
        public string Header { get; init; } = string.Empty;
        public IReadOnlyList<string> Labels { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> Values { get; init; } = Array.Empty<string>();
    }

    public sealed record KlimisSlotPlan
    {
        public int SlotIndex { get; init; }
        public string FieldHeader { get; init; } = string.Empty;
        public string SourceLayerName { get; init; } = string.Empty;
        public string LabelLayerName { get; init; } = string.Empty;
        public string LabelContents { get; init; } = string.Empty;
        public string ColonLayerName { get; init; } = string.Empty;
        public string ColonContents { get; init; } = string.Empty;
        public string ValueContents { get; init; } = string.Empty;
        public double LabelX { get; init; }
        public double LabelY { get; init; }
        public double ColonX { get; init; }
        public double ValueX { get; init; }
    }

    public sealed class KlimisMasterPlan
    {
        public bool IsValid { get; init; }
        public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
        public IReadOnlyList<KlimisSlotPlan> Slots { get; init; } = Array.Empty<KlimisSlotPlan>();
    }

    /// <summary>
    /// Master PSD harus ada; bila file sudah terbuka di Photoshop dengan perubahan
    /// belum tersimpan, JSX menolak (hasil tidak bercampur). openDocSaved = null
    /// berarti file tidak sedang terbuka.
    /// </summary>
    public static KlimisMasterPlan BuildPlan(
        bool masterFileExists,
        string masterPath,
        bool? openDocSaved,
        IReadOnlyList<KlimisLayer> layers,
        IReadOnlyList<KlimisField> fields,
        Func<KlimisField, int, double>? labelRightProvider = null)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (!masterFileExists)
        {
            errors.Add($"Master PSD tidak ditemukan: {masterPath}");
            return new KlimisMasterPlan { IsValid = false, Errors = errors, Warnings = warnings };
        }

        if (openDocSaved == false)
        {
            errors.Add(
                "Master sudah terbuka dengan perubahan belum tersimpan. " +
                "Simpan atau tutup dahulu agar hasil tidak bercampur.");
        }

        // sourceLayers(): cari layer nilai, tolak LABEL_/COLON_ yang sudah ada.
        var groups = new List<List<KlimisLayer>>();
        foreach (var field in fields)
        {
            var values = FindTextLayers(layers, field.Header);
            if (values.Count == 0)
            {
                errors.Add($"Text Layer {field.Header} tidak ditemukan.");
                groups.Add(new List<KlimisLayer>());
                continue;
            }
            var labels = FindTextLayers(layers, "LABEL_" + field.Header);
            var colons = FindTextLayers(layers, "COLON_" + field.Header);
            if (labels.Count > 0 || colons.Count > 0)
            {
                errors.Add(
                    $"Master sudah memiliki LABEL_/COLON_{field.Header}. " +
                    "Gunakan master asli agar tidak membuat layer ganda.");
            }
            groups.Add(values);
        }

        if (groups.Count > 0 && groups[0].Count == 0)
        {
            // Field pertama gagal: JSX lempar sebelum menghitung count.
            if (errors.Count == 0)
                errors.Add($"Text Layer {fields[0].Header} tidak ditemukan.");
        }
        else
        {
            var count = groups.Count > 0 ? groups[0].Count : 0;
            for (var f = 1; f < groups.Count; f++)
            {
                if (groups[f].Count != count)
                {
                    errors.Add("Jumlah layer NAMA dan DATA berbeda. Samakan jumlahnya pada master.");
                    break;
                }
            }
        }

        if (errors.Count > 0)
            return new KlimisMasterPlan { IsValid = false, Errors = errors, Warnings = warnings };

        // Semua pemeriksaan lolos → susun rencana per slot, sama seperti loop JSX.
        var slots = new List<KlimisSlotPlan>();
        var count2 = groups[0].Count;
        for (var index = 0; index < count2; index++)
        {
            double? baseX = null;
            var colonX = double.NegativeInfinity;
            var items = new List<(KlimisField Field, KlimisLayer Source, double Y)>();
            for (var fieldIndex = 0; fieldIndex < fields.Count; fieldIndex++)
            {
                var field = fields[fieldIndex];
                var source = groups[fieldIndex][index];
                var originalX = source.X;
                var originalY = source.Y;
                if (baseX == null || originalX < baseX) baseX = originalX;

                var labelLines = field.Labels;
                var labelContents = JoinLines(labelLines);
                var marks = new List<string>();
                foreach (var line in labelLines)
                    marks.Add(Trim(line).Length > 0 ? ColonMarker : string.Empty);
                var colonContents = JoinLines(marks);
                var labelRight = labelRightProvider != null
                    ? labelRightProvider(field, index)
                    // Tanpa pengukuran Photoshop: pakai bounds[2] sumber. JSX
                    // mengukur duplikat LABEL setelah isinya diganti; beri
                    // labelRightProvider bila lebar LABEL sebenarnya diketahui.
                    : source.Right;
                if (labelRight > colonX) colonX = labelRight;
                items.Add((field, source, originalY));
                slots.Add(new KlimisSlotPlan
                {
                    SlotIndex = index,
                    FieldHeader = field.Header,
                    SourceLayerName = source.Name,
                    LabelLayerName = "LABEL_" + field.Header,
                    LabelContents = labelContents,
                    ColonLayerName = "COLON_" + field.Header,
                    ColonContents = colonContents,
                    ValueContents = JoinLines(field.Values),
                    LabelX = baseX ?? 0,      // diperbaiki setelah loop field selesai
                    LabelY = originalY,
                    ColonX = colonX,          // sementara; final di bawah
                    ValueX = 0,
                });
            }

            colonX += ColonGapPx;
            var valueX = colonX + ValueGapPx;
            // Perbaiki posisi final slot terakhir blok ini (satu slot per entry JSX
            // menulis LABEL baseX, COLON colonX, nilai valueX setelah semua field diukur).
            var perField = fields.Count;
            for (var i = slots.Count - perField; i < slots.Count; i++)
            {
                var s = slots[i];
                slots[i] = s with { LabelX = baseX ?? 0, ColonX = colonX, ValueX = valueX };
            }
        }

        return new KlimisMasterPlan { IsValid = true, Errors = errors, Warnings = warnings, Slots = slots };
    }

    /// <summary>
    /// Padanan findText(): kumpulkan SEMUA Text Layer dengan nama sama
    /// (trim, case-insensitive) ke seluruh kedalaman.
    /// </summary>
    public static List<KlimisLayer> FindTextLayers(IReadOnlyList<KlimisLayer> layers, string name)
    {
        var wanted = Trim(name).ToLowerInvariant();
        var result = new List<KlimisLayer>();
        foreach (var layer in layers)
        {
            if (Trim(layer.Name).ToLowerInvariant() == wanted) result.Add(layer);
        }
        return result;
    }

    public static string JoinLines(IReadOnlyList<string> lines) => string.Join(LineSeparator, lines);

    public static string Trim(string value) => (value ?? string.Empty).Trim();

    private static readonly Regex LabelValueRegex =
        new(@"^\s*([^:\r\n]+?)\s*:\s*(.*)$", RegexOptions.Compiled);

    /// <summary>
    /// "Pola label yang paling umum dipakai untuk master": baris 'Label : nilai'
    /// pada kolom DATA hasil Atur Kolom. Label kosong/hilang jadi catatan,
    /// bukan penghalang (PANDUAN: "Baris kosong atau label yang kurang tampil
    /// sebagai catatan, tetapi tidak menghalangi pembuatan master").
    /// </summary>
    public static (IReadOnlyList<string> Labels, IReadOnlyList<string> Warnings) ExtractLabelPattern(
        IReadOnlyList<string> dataValues)
    {
        var warnings = new List<string>();
        var patternCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new List<IReadOnlyList<string>>();

        foreach (var raw in dataValues)
        {
            var lines = SplitLines(raw);
            var labels = new List<string>();
            foreach (var line in lines)
            {
                if (Trim(line).Length == 0) continue;
                var match = LabelValueRegex.Match(line);
                if (match.Success)
                    labels.Add(Trim(match.Groups[1].Value));
            }
            if (labels.Count == 0)
            {
                warnings.Add("Satu baris tidak memuat pola 'Label : nilai'.");
                continue;
            }
            rows.Add(labels);
            var key = string.Join("\u0001", labels);
            patternCounts[key] = patternCounts.TryGetValue(key, out var n) ? n + 1 : 1;
        }

        if (rows.Count == 0)
            return (Array.Empty<string>(), warnings);

        var bestKey = patternCounts.OrderByDescending(kv => kv.Value).First().Key;
        var bestLabels = bestKey.Split('\u0001');
        var majority = patternCounts[bestKey];
        if (majority < rows.Count)
            warnings.Add(
                $"{rows.Count - majority} baris memakai pola label berbeda; pola terumum dipakai untuk master.");
        var differing = rows.Count(r => !r.SequenceEqual(bestLabels, StringComparer.OrdinalIgnoreCase));
        if (differing > 0 && !warnings.Any(w => w.Contains("pola label berbeda")))
            warnings.Add($"{differing} baris mempunyai urutan label berbeda; label hilang jadi catatan QC.");
        return (bestLabels, warnings);
    }

    public static string[] SplitLines(string value) =>
        (value ?? string.Empty).Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
}
