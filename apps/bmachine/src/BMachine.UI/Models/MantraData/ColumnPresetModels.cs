using System;
using System.Collections.Generic;

namespace BMachine.UI.Models.MantraData;

/// <summary>
/// Satu kolom sumber di dalam sebuah kolom hasil preset Atur Kolom.
/// Disimpan menurut NAMA header (bukan indeks) agar preset tetap berlaku
/// pada sheet lain yang urutan kolomnya berbeda (paritas PANDUAN Dater:
/// "Jika urutan kolom berbeda, Dater tetap mencari menurut nama header").
/// </summary>
public sealed class ColumnPresetEntry
{
    public string SourceHeader { get; set; } = "";
    public bool Use { get; set; } = true;
    public string Prefix { get; set; } = "";
    public string Separator { get; set; } = "<default>";
}

/// <summary>
/// Satu kolom hasil preset (mis. NAMA atau DATA) beserta aturan penggabungannya.
/// </summary>
public sealed class ColumnPresetLayer
{
    public string Name { get; set; } = "";
    public string Separator { get; set; } = "\n";
    public List<ColumnPresetEntry> Entries { get; set; } = new();
}

/// <summary>
/// Preset Atur Kolom yang dapat dipakai ulang: susunan kolom hasil yang
/// dipetakan ke kolom sumber menurut nama header.
/// </summary>
public sealed class ColumnPreset
{
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<ColumnPresetLayer> Layers { get; set; } = new();
}

/// <summary>Hasil pencocokan satu entri preset ke header sebuah sheet.</summary>
public sealed class ColumnPresetMatch
{
    public string SourceHeader { get; init; } = "";
    /// <summary>Header persis pada sheet yang cocok; null bila hilang atau ambigu.</summary>
    public string? MatchedHeader { get; init; }
    public bool IsMissing { get; init; }
    public bool IsAmbiguous { get; init; }
    /// <summary>Kandidat lebih dari satu; diblokir sampai diputuskan, tidak dipilih otomatis.</summary>
    public IReadOnlyList<string> AmbiguousCandidates { get; init; } = Array.Empty<string>();
}

/// <summary>Pratinjau satu kolom hasil pada satu sheet.</summary>
public sealed class ColumnPresetLayerPreview
{
    public string OutputHeader { get; init; } = "";
    public IReadOnlyList<ColumnPresetMatch> Matches { get; init; } = Array.Empty<ColumnPresetMatch>();
    /// <summary>Contoh hasil (maks. sampleCount) dari baris pertama sheet.</summary>
    public IReadOnlyList<string> SampleValues { get; init; } = Array.Empty<string>();
    /// <summary>Header sheet yang sudah memakai nama kolom hasil ini.</summary>
    public bool ExistingHeader { get; init; }
}

/// <summary>Pratinjau penerapan preset pada satu sheet; tidak mengubah data.</summary>
public sealed class ColumnPresetPreview
{
    public string SheetName { get; init; } = "";
    public IReadOnlyList<ColumnPresetLayerPreview> Layers { get; init; } = Array.Empty<ColumnPresetLayerPreview>();
    public int MissingCount { get; init; }
    public int AmbiguousCount { get; init; }
    /// <summary>Sheet sudah memiliki kolom hasil; penerapan menimpa, jadi wajib konfirmasi eksplisit.</summary>
    public bool RequiresOverwriteConfirmation { get; init; }
    public bool CanApply => MissingCount == 0 && AmbiguousCount == 0;
}

/// <summary>Rencana satu sheet yang diizinkan diterapi dari dialog penerapan massal.</summary>
public sealed class ColumnPresetApplyPlan
{
    public string SheetName { get; init; } = "";
    public bool Allowed { get; init; }
    public string BlockReason { get; init; } = "";
    public ColumnPresetPreview? Preview { get; init; }
}

/// <summary>Laporan penerapan preset pada satu sheet.</summary>
public sealed class ColumnPresetApplyReport
{
    public string SheetName { get; init; } = "";
    public IReadOnlyList<string> OutputHeaders { get; init; } = Array.Empty<string>();
    public IReadOnlyDictionary<string, string> ResolvedSources { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// Salinan header dan baris sebelum penerapan; dipakai VM untuk transaksi
    /// undo massal (Ctrl+Z membatalkan penerapan massal sekaligus).
    /// </summary>
    public ColumnPresetSnapshot Snapshot { get; init; } = new();
}

/// <summary>Salinan keadaan sheet sebelum preset diterapkan.</summary>
public sealed class ColumnPresetSnapshot
{
    public IReadOnlyList<string> Headers { get; init; } = Array.Empty<string>();
    public IReadOnlyList<TableDataRow> Rows { get; init; } = Array.Empty<TableDataRow>();
}
