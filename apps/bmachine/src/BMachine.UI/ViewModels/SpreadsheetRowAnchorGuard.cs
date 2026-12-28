namespace BMachine.UI.ViewModels;

using BMachine.UI.Services;

/// <summary>
/// Jangkar identitas satu baris: nomor baris sheet, sidik jari seluruh baris saat dimuat,
/// dan nilai tampilan (untuk pesan ke pengguna).
/// </summary>
internal readonly record struct SpreadsheetRowAnchor(
    int SheetRowNumber,
    string Fingerprint,
    string Display);

internal readonly record struct SpreadsheetAnchorMismatch(
    int SheetRowNumber,
    string ExpectedDisplay,
    string ActualDisplay);

/// <summary>
/// Pengaman anti "grid basi". Nomor baris dihitung sekali saat load; kalau sheet berubah
/// setelahnya (baris disisip/dihapus/di-cut), penulisan akan mendarat di baris yang salah
/// (gejala: isi 540-545 tapi masuk 539-544). Guard ini membandingkan sidik jari baris di
/// sheet dengan sidik jari saat dimuat, sebelum ada satu sel pun ditulis.
/// </summary>
internal static class SpreadsheetRowAnchorGuard
{
    /// <summary>
    /// Membandingkan setiap jangkar dengan nilai sheet yang baru dibaca.
    /// <paramref name="sheetValues"/> adalah hasil bacaan mulai
    /// <paramref name="firstSheetRow"/>; indeks 0 = baris <paramref name="firstSheetRow"/>.
    /// Baris yang seluruhnya kosong dilewati karena tidak bisa dipakai sebagai jangkar.
    /// </summary>
    public static List<SpreadsheetAnchorMismatch> FindMismatches(
        IEnumerable<SpreadsheetRowAnchor> anchors,
        IList<IList<object>>? sheetValues,
        int firstSheetRow,
        int columnCount)
    {
        var mismatches = new List<SpreadsheetAnchorMismatch>();
        if (firstSheetRow < 1) return mismatches;

        foreach (var anchor in anchors)
        {
            if (SpreadsheetRowFingerprint.IsEmpty(anchor.Fingerprint)) continue;

            var index = anchor.SheetRowNumber - firstSheetRow;
            var row = sheetValues != null && index >= 0 && index < sheetValues.Count
                ? sheetValues[index]
                : null;

            var actualFingerprint = SpreadsheetRowFingerprint.FromSheetRow(row, columnCount);
            if (string.Equals(actualFingerprint, anchor.Fingerprint, StringComparison.Ordinal))
                continue;

            mismatches.Add(new SpreadsheetAnchorMismatch(
                anchor.SheetRowNumber,
                SpreadsheetRowFingerprint.DisplayOf(anchor.Fingerprint),
                SpreadsheetRowFingerprint.DisplayOfSheetRow(row)));
        }

        return mismatches;
    }

    /// <summary>Pesan siap tampil untuk pengguna, menyebut baris pertama yang bergeser.</summary>
    public static string Describe(IReadOnlyList<SpreadsheetAnchorMismatch> mismatches)
    {
        var first = mismatches[0];
        var runtime = LocalizationRuntime.Current;
        var more = mismatches.Count > 1
            ? runtime?.Format("sheet.anchorGuard.more", mismatches.Count - 1) ?? $" (and {mismatches.Count - 1} more rows)"
            : string.Empty;
        var fallback = $"The sheet data changed since it was last loaded{more}: sheet row {first.SheetRowNumber} shows '{first.ActualDisplay}', while the loaded data expected '{first.ExpectedDisplay}'. Save was cancelled so rows are not written to the wrong place — click Refresh; your edits stay saved as a draft and come back after reload.";
        return runtime?.Format("sheet.anchorGuard.message", more, first.SheetRowNumber, first.ActualDisplay, first.ExpectedDisplay) ?? fallback;
    }
}
