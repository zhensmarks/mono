using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BMachine.UI.Models.MantraData;
using BMachine.UI.Services.MantraData;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Contract tests for the DATER-derived pairing engine (PairingRowState / TableDataRow pairing
/// fields / PairingStateService.Analyze). Pure logic + temp files; no UI, no Photoshop, no
/// global culture mutation.
/// </summary>
public class MantraDataPairingStateTests : IDisposable
{
    private static readonly string[] Cols = { "No", "NAMA LENGKAP", "NISN" };

    private readonly string _root;

    public MantraDataPairingStateTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bmx-pairstate-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ------------------------------------------------------------------ helpers

    private string Touch(string relative)
    {
        var path = Path.Combine(_root, relative);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    private static TableDataRow Row(int number, string? name, string nameColumn = "NAMA LENGKAP")
    {
        var row = new TableDataRow { RowNumber = number };
        row["No"] = number.ToString(CultureInfo.InvariantCulture);
        if (name != null) row[nameColumn] = name;
        return row;
    }

    private static void Apply(TableDataRow row, PairingRowUpdate update)
    {
        row.PairingState = update.State;
        row.PairingDetailKey = update.DetailKey;
        row.IsPhotoManual = update.IsPhotoManual;
        row.IsPsdManual = update.IsPsdManual;
        row.IsPairingSkipped = update.IsSkipped;
        row.IsPairingSuggested = update.IsSuggested;
        row.PhotoFileExists = update.PhotoFileExists;
        row.PsdFileExists = update.PsdFileExists;
    }

    // ------------------------------------------------------------------ normalization

    [Theory]
    [InlineData("(1) Budi Santoso (2).jpg", "budi santoso")]
    [InlineData("01. Budi Santoso", "budi santoso")]
    [InlineData("2-Budi_Santoso", "budi santoso")]
    [InlineData("(Budi Santoso)", "budi santoso")]
    [InlineData("Nama: Budi Santoso, S.Pd", "budi santoso")]
    [InlineData("Budi Santoso S.Pd.", "budi santoso")]
    [InlineData("Budi Santoso, M.Pd", "budi santoso")]
    [InlineData("  Budi   Santoso  ", "budi santoso")]
    [InlineData("Budi.Santoso", "budi santoso")]
    [InlineData("BUDI_SANTOSO.PSD", "budi santoso")]
    [InlineData("   ", "")]
    public void NormalizeName_FollowsDaterPipeline(string input, string expected)
    {
        Assert.Equal(expected, PairingStateService.NormalizeName(input));
    }

    [Fact]
    public void ExtractRawName_PrefersNamaMarkerThenFirstNonEmptyLine()
    {
        Assert.Equal("Budi Santoso", PairingStateService.ExtractRawName("NIS: 123\nNama: Budi Santoso\nKelas: X"));
        Assert.Equal("Budi Santoso", PairingStateService.ExtractRawName("\n  Budi Santoso  \nNISN 999"));
        Assert.Equal(string.Empty, PairingStateService.ExtractRawName("   "));
    }

    // ------------------------------------------------------------------ states

    [Fact]
    public void Ready_RowPairsNormalizedPhotoAndPsd()
    {
        var photo = Touch("foto/(1) Budi Santoso.jpg");
        var psd = Touch("psd/BUDI_SANTOSO.psd");
        var row = Row(1, "Budi Santoso, S.Pd");

        var scan = PairingStateService.Analyze(Cols, new[] { row }, new[] { photo }, new[] { psd });
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.Ready, u.State);
        Assert.Equal("ready", u.DetailKey);
        Assert.Equal(photo, u.PhotoPath);
        Assert.Equal(psd, u.PsdPath);
        Assert.Equal(photo, u.RawPhotoCandidate);
        Assert.Equal(psd, u.RawPsdCandidate);
        Assert.True(u.PhotoFileExists);
        Assert.True(u.PsdFileExists);
        Assert.False(u.IsPhotoManual);
        Assert.False(u.IsPsdManual);
        Assert.False(u.IsSuggested);
        Assert.False(u.IsSkipped);
        Assert.Equal(0, scan.ExtraPhotoCount);
        Assert.Equal(0, scan.ExtraPsdCount);
        Assert.Equal(0, scan.SurplusFileCount);

        Apply(row, u);
        Assert.True(row.IsPairingRunnable);
    }

    [Fact]
    public void EmptyName_BlankCellsAreReportedAndDoNotConsumeFiles()
    {
        var photo = Touch("foto/Budi Santoso.jpg");
        var psd = Touch("psd/Budi Santoso.psd");
        var rows = new[] { Row(1, "   "), Row(2, "Budi Santoso") };

        var scan = PairingStateService.Analyze(Cols, rows, new[] { photo }, new[] { psd });

        Assert.Equal(PairingRowState.EmptyName, scan.Rows[0].State);
        Assert.Equal("emptyName", scan.Rows[0].DetailKey);
        Assert.Null(scan.Rows[0].PhotoPath);
        Assert.Null(scan.Rows[0].PsdPath);

        Assert.Equal(PairingRowState.Ready, scan.Rows[1].State);
        Assert.Equal(photo, scan.Rows[1].PhotoPath);
        Assert.Equal(0, scan.ExtraPhotoCount);
    }

    [Fact]
    public void MissingStates_DistinguishBothPhotoAndPsd()
    {
        var rows = new[] { Row(1, "Andi"), Row(2, "Budi"), Row(3, "Citra") };
        var budiPhoto = Touch("foto/Budi.jpg");
        var citraPsd = Touch("psd/Citra.psd");

        var scan = PairingStateService.Analyze(Cols, rows, new[] { budiPhoto }, new[] { citraPsd });

        Assert.Equal(PairingRowState.MissingBoth, scan.Rows[0].State);
        Assert.Equal("missingBoth", scan.Rows[0].DetailKey);
        Assert.Null(scan.Rows[0].PhotoPath);
        Assert.Null(scan.Rows[0].PsdPath);

        Assert.Equal(PairingRowState.MissingPsd, scan.Rows[1].State);
        Assert.Equal("missingPsd", scan.Rows[1].DetailKey);
        Assert.Equal(budiPhoto, scan.Rows[1].PhotoPath);
        Assert.Null(scan.Rows[1].PsdPath);

        Assert.Equal(PairingRowState.MissingPhoto, scan.Rows[2].State);
        Assert.Equal("missingPhoto", scan.Rows[2].DetailKey);
        Assert.Equal(citraPsd, scan.Rows[2].PsdPath);
        Assert.Null(scan.Rows[2].PhotoPath);
    }

    [Fact]
    public void DuplicateGroup_EqualCountsGreaterThanOne_IsDuplicateFile()
    {
        var rows = new[] { Row(1, "Budi"), Row(2, "Budi") };
        var p1 = Touch("foto/(1) Budi.jpg");
        var p2 = Touch("foto/(2) Budi.jpg");
        var s1 = Touch("psd/(1) Budi.psd");
        var s2 = Touch("psd/(2) Budi.psd");

        var scan = PairingStateService.Analyze(Cols, rows, new[] { p2, p1 }, new[] { s2, s1 });

        Assert.All(scan.Rows, u => Assert.Equal(PairingRowState.DuplicateFile, u.State));
        Assert.All(scan.Rows, u => Assert.Equal("duplicateFile", u.DetailKey));
        // Occurrence k takes the naturally sorted bucket[k].
        Assert.Equal(p1, scan.Rows[0].PhotoPath);
        Assert.Equal(p2, scan.Rows[1].PhotoPath);
        Assert.Equal(s1, scan.Rows[0].PsdPath);
        Assert.Equal(s2, scan.Rows[1].PsdPath);

        Apply(rows[0], scan.Rows[0]);
        Assert.False(rows[0].IsPairingRunnable);
    }

    [Fact]
    public void CountMismatch_ExtraFilesForSameName()
    {
        var row = Row(1, "Budi");
        var p1 = Touch("foto/Budi (1).jpg");
        var p2 = Touch("foto/Budi (2).jpg");
        var psd = Touch("psd/Budi.psd");

        var scan = PairingStateService.Analyze(Cols, new[] { row }, new[] { p2, p1 }, new[] { psd });
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.CountMismatch, u.State);
        Assert.Equal("countMismatch", u.DetailKey);
        Assert.Equal(p1, u.PhotoPath);
        Assert.Equal(psd, u.PsdPath);
        Assert.Equal(1, scan.ExtraPhotoCount);
        Assert.Equal(0, scan.ExtraPsdCount);
        Assert.Equal(1, scan.SurplusFileCount);
    }

    [Fact]
    public void AmbiguousFormat_OnlyUnderSemua_AndCollapsesWithExplicitFormat()
    {
        var jpg = Touch("foto/Budi.jpg");
        var png = Touch("foto/Budi.png");
        var psd = Touch("psd/Budi.psd");
        var photos = new[] { jpg, png };
        var psds = new[] { psd };

        var semua = PairingStateService.Analyze(Cols, new[] { Row(1, "Budi") }, photos, psds, PairPhotoFormat.Semua);
        Assert.Equal(PairingRowState.AmbiguousFormat, semua.Rows[0].State);
        Assert.Equal("ambiguousFormat", semua.Rows[0].DetailKey);

        var pngOnly = PairingStateService.Analyze(Cols, new[] { Row(1, "Budi") }, photos, psds, PairPhotoFormat.Png);
        Assert.Equal(PairingRowState.Ready, pngOnly.Rows[0].State);
        Assert.Equal(png, pngOnly.Rows[0].PhotoPath);

        var jpgOnly = PairingStateService.Analyze(Cols, new[] { Row(1, "Budi") }, photos, psds, PairPhotoFormat.Jpg);
        Assert.Equal(PairingRowState.Ready, jpgOnly.Rows[0].State);
        Assert.Equal(jpg, jpgOnly.Rows[0].PhotoPath);

        var psdOnlyFormat = PairingStateService.Analyze(Cols, new[] { Row(1, "Budi") }, photos, psds, PairPhotoFormat.Psd);
        Assert.Equal(PairingRowState.MissingPhoto, psdOnlyFormat.Rows[0].State);
    }

    [Fact]
    public void JpgAndJpeg_AreOneFormatClass_SoCountsDifferInsteadOfAmbiguousFormat()
    {
        var a = Touch("foto/Budi.jpg");
        var b = Touch("foto/Budi.jpeg");
        var psd = Touch("psd/Budi.psd");

        var scan = PairingStateService.Analyze(Cols, new[] { Row(1, "Budi") }, new[] { a, b }, new[] { psd }, PairPhotoFormat.Semua);

        Assert.Equal(PairingRowState.CountMismatch, scan.Rows[0].State);
    }

    [Fact]
    public void Semua_AcceptsPsdPhotoAndPsbPsd()
    {
        var photo = Touch("foto/Budi.psd");
        var psd = Touch("psd/Budi.psb");

        var scan = PairingStateService.Analyze(Cols, new[] { Row(1, "Budi") }, new[] { photo }, new[] { psd });

        Assert.Equal(PairingRowState.Ready, scan.Rows[0].State);
        Assert.Equal(photo, scan.Rows[0].PhotoPath);
        Assert.Equal(psd, scan.Rows[0].PsdPath);
    }

    // ------------------------------------------------------------------ suggestions

    [Fact]
    public void Suggestion_OrphanPairIsRedirectedAsNameMismatch_NotRunnable()
    {
        var orphanPhoto = Touch("foto/Budi Santosa.jpg");
        var orphanPsd = Touch("psd/Budi Santosa.psd");
        var row = Row(1, "Budi Santoso");

        var scan = PairingStateService.Analyze(Cols, new[] { row }, new[] { orphanPhoto }, new[] { orphanPsd });
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.NameMismatch, u.State);
        Assert.Equal("nameMismatch", u.DetailKey);
        Assert.True(u.IsSuggested);
        Assert.Equal(orphanPhoto, u.PhotoPath);
        Assert.Equal(orphanPsd, u.PsdPath);
        Assert.Equal(string.Empty, u.RawPhotoCandidate);
        Assert.Equal(1, scan.ExtraPhotoCount);
        Assert.Equal(1, scan.ExtraPsdCount);

        Apply(row, u);
        Assert.False(row.IsPairingRunnable);
    }

    [Fact]
    public void Suggestion_NotAppliedWhenScoreBelowThreshold()
    {
        var photo = Touch("foto/Zulkifli Rahman.jpg");
        var psd = Touch("psd/Zulkifli Rahman.psd");

        var scan = PairingStateService.Analyze(Cols, new[] { Row(1, "Budi Santoso") }, new[] { photo }, new[] { psd });
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.MissingBoth, u.State);
        Assert.False(u.IsSuggested);
        Assert.Null(u.PhotoPath);
    }

    [Fact]
    public void Suggestion_NotAppliedWhenDataKeyAlreadyHasPsdBucket()
    {
        var orphanPhoto = Touch("foto/Budi Santosa.jpg");
        var ownPsd = Touch("psd/Budi Santoso.psd");
        var orphanPsd = Touch("psd/Budi Santosa.psd");

        var scan = PairingStateService.Analyze(
            Cols, new[] { Row(1, "Budi Santoso") }, new[] { orphanPhoto }, new[] { ownPsd, orphanPsd });
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.MissingPhoto, u.State);
        Assert.False(u.IsSuggested);
        Assert.Equal(ownPsd, u.PsdPath);
    }

    [Fact]
    public void Suggestion_GreedyUniqueWithDeterministicTieBreak()
    {
        var orphanPhoto = Touch("foto/Rina Kartina.jpg");
        var orphanPsd = Touch("psd/Rina Kartina.psd");
        var rows = new[] { Row(1, "Rina Kartika"), Row(2, "Rina Kartini") };

        var scan = PairingStateService.Analyze(Cols, rows, new[] { orphanPhoto }, new[] { orphanPsd });

        double first = PairingStateService.SuggestionScore("rina kartika", "rina kartina");
        double second = PairingStateService.SuggestionScore("rina kartini", "rina kartina");
        Assert.Equal(first, second, 10);
        Assert.True(first >= PairingStateService.SuggestionThreshold);

        Assert.Equal(PairingRowState.NameMismatch, scan.Rows[0].State);
        Assert.True(scan.Rows[0].IsSuggested);
        Assert.Equal(orphanPhoto, scan.Rows[0].PhotoPath);

        // The single orphan pair is consumed once: the equal-scoring second row stays unpaired.
        Assert.Equal(PairingRowState.MissingBoth, scan.Rows[1].State);
        Assert.False(scan.Rows[1].IsSuggested);
        Assert.Null(scan.Rows[1].PhotoPath);
    }

    [Fact]
    public void Suggestion_IsReDerivedOnReanalysis_InsteadOfBecomingExplicitChoice()
    {
        var orphanPhoto = Touch("foto/Budi Santosa.jpg");
        var orphanPsd = Touch("psd/Budi Santosa.psd");
        var row = Row(1, "Budi Santoso");

        var first = PairingStateService.Analyze(Cols, new[] { row }, new[] { orphanPhoto }, new[] { orphanPsd });
        Apply(row, first.Rows[0]);
        // Simulate what ApplyPairingResult writes back for a suggested row.
        row.Values["_MATCHED_PHOTO_PATH"] = first.Rows[0].PhotoPath!;
        row.MatchedPsdPath = first.Rows[0].PsdPath!;
        row.MatchedPsd = Path.GetFileName(first.Rows[0].PsdPath!);

        var second = PairingStateService.Analyze(Cols, new[] { row }, new[] { orphanPhoto }, new[] { orphanPsd });

        Assert.Equal(PairingRowState.NameMismatch, second.Rows[0].State);
        Assert.True(second.Rows[0].IsSuggested);
        Assert.Equal(orphanPhoto, second.Rows[0].PhotoPath);
    }

    // ------------------------------------------------------------------ overlays

    [Fact]
    public void Manual_BothChosenFilesValid_IsManualAndPreservesConfirmedPaths()
    {
        var manualPhoto = Touch("manual/budi-manual.jpg");
        var manualPsd = Touch("manual/budi-manual.psd");
        var bucketPhoto = Touch("foto/Budi Santoso.jpg");
        var bucketPsd = Touch("psd/Budi Santoso.psd");

        var row = Row(1, "Budi Santoso");
        row.IsPhotoManual = true;
        row.IsPsdManual = true;
        row.Values["_MATCHED_PHOTO_PATH"] = manualPhoto;
        row.MatchedPsdPath = manualPsd;
        row.MatchedPsd = "budi-manual.psd";

        var scan = PairingStateService.Analyze(Cols, new[] { row }, new[] { bucketPhoto }, new[] { bucketPsd });
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.Manual, u.State);
        Assert.Equal("manual", u.DetailKey);
        Assert.Equal(manualPhoto, u.PhotoPath);
        Assert.Equal(manualPsd, u.PsdPath);
        Assert.Equal(bucketPhoto, u.RawPhotoCandidate);
        Assert.True(u.IsPhotoManual);
        Assert.True(u.IsPsdManual);
        Assert.True(u.PhotoFileExists);
        Assert.True(u.PsdFileExists);

        Apply(row, u);
        Assert.True(row.IsPairingRunnable);
    }

    [Fact]
    public void Manual_ForcedConfirmedWithoutManualFlags_IsManual()
    {
        var photo = Touch("manual/forced.jpg");
        var psd = Touch("manual/forced.psd");
        var row = Row(1, "Budi Santoso");
        row.IsForced = true;
        row.Decision = MatchDecisionStatus.Confirmed;
        row.Values["_MATCHED_PHOTO_PATH"] = photo;
        row.MatchedPsdPath = psd;

        var scan = PairingStateService.Analyze(Cols, new[] { row }, Array.Empty<string>(), Array.Empty<string>());

        Assert.Equal(PairingRowState.Manual, scan.Rows[0].State);
        Assert.Equal("manual", scan.Rows[0].DetailKey);
        Assert.Equal(photo, scan.Rows[0].PhotoPath);
        Assert.Equal(psd, scan.Rows[0].PsdPath);
    }

    [Fact]
    public void Manual_IncompleteChosenFiles_StayMissing()
    {
        var photo = Touch("manual/only-photo.jpg");
        var row = Row(1, "Budi Santoso");
        row.IsPhotoManual = true;
        row.Values["_MATCHED_PHOTO_PATH"] = photo;

        var scan = PairingStateService.Analyze(Cols, new[] { row }, Array.Empty<string>(), Array.Empty<string>());
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.MissingPsd, u.State);
        Assert.Equal("missingPsd", u.DetailKey);
        Assert.Equal(photo, u.PhotoPath);
    }

    [Fact]
    public void Skipped_AlwaysWinsOverOtherStates()
    {
        var photo = Touch("foto/Budi.jpg");
        var psd = Touch("psd/Budi.psd");
        var row = Row(1, "Budi");
        row.IsPairingSkipped = true;

        var scan = PairingStateService.Analyze(Cols, new[] { row }, new[] { photo }, new[] { psd });
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.Skipped, u.State);
        Assert.Equal("skipped", u.DetailKey);
        Assert.True(u.IsSkipped);
        Assert.False(u.IsSuggested);

        Apply(row, u);
        Assert.False(row.IsPairingRunnable);
    }

    [Fact]
    public void FileMissing_ChosenPathNoLongerExists()
    {
        var missingPhoto = Path.Combine(_root, "pindah", "budi.jpg");
        var psd = Touch("psd/budi.psd");
        var row = Row(1, "Budi Santoso");
        row.IsPhotoManual = true;
        row.IsPsdManual = true;
        row.Values["_MATCHED_PHOTO_PATH"] = missingPhoto;
        row.MatchedPsdPath = psd;

        var scan = PairingStateService.Analyze(Cols, new[] { row }, Array.Empty<string>(), Array.Empty<string>());
        var u = Assert.Single(scan.Rows);

        Assert.Equal(PairingRowState.FileMissing, u.State);
        Assert.Equal("fileMissing", u.DetailKey);
        Assert.False(u.PhotoFileExists);
        Assert.True(u.PsdFileExists);
        Assert.Equal(missingPhoto, u.PhotoPath);
        Assert.Equal(psd, u.PsdPath);
        Assert.True(u.IsPhotoManual);
    }

    // ------------------------------------------------------------------ duplicates across rows

    [Fact]
    public void DuplicateChosenPath_TwoManualRowsSharingAFile_AreDuplicateFile()
    {
        var sharedPhoto = Touch("manual/shared.jpg");
        var psdA = Touch("manual/a.psd");
        var psdB = Touch("manual/b.psd");

        var andi = Row(1, "Andi Wijaya");
        andi.IsPhotoManual = true;
        andi.IsPsdManual = true;
        andi.Values["_MATCHED_PHOTO_PATH"] = sharedPhoto;
        andi.MatchedPsdPath = psdA;

        var budi = Row(2, "Budi Santoso");
        budi.IsPhotoManual = true;
        budi.IsPsdManual = true;
        budi.Values["_MATCHED_PHOTO_PATH"] = sharedPhoto;
        budi.MatchedPsdPath = psdB;

        var scan = PairingStateService.Analyze(Cols, new[] { andi, budi }, Array.Empty<string>(), Array.Empty<string>());

        Assert.All(scan.Rows, u => Assert.Equal(PairingRowState.DuplicateFile, u.State));
        Assert.All(scan.Rows, u => Assert.Equal("duplicateFile", u.DetailKey));
        Assert.All(scan.Rows, u => Assert.True(u.IsPhotoManual));
    }

    [Fact]
    public void DuplicateChosenPath_ManualPickCollidingWithOtherRowsBucket_BlocksBothRows()
    {
        var andiPhoto = Touch("foto/Andi Wijaya.jpg");
        var budiPhoto = Touch("foto/Budi Santoso.jpg");
        var andiPsd = Touch("psd/Andi Wijaya.psd");
        var budiPsd = Touch("psd/Budi Santoso.psd");

        var andi = Row(1, "Andi Wijaya");
        andi.IsPhotoManual = true;
        andi.Values["_MATCHED_PHOTO_PATH"] = budiPhoto;

        var budi = Row(2, "Budi Santoso");

        var scan = PairingStateService.Analyze(
            Cols, new[] { andi, budi }, new[] { andiPhoto, budiPhoto }, new[] { andiPsd, budiPsd });

        Assert.Equal(PairingRowState.DuplicateFile, scan.Rows[0].State);
        Assert.Equal(PairingRowState.DuplicateFile, scan.Rows[1].State);
        Assert.Equal(budiPhoto, scan.Rows[0].PhotoPath);
        Assert.Equal(andiPsd, scan.Rows[0].PsdPath);
    }

    [Fact]
    public void DuplicateChosenPath_IgnoredWhenOneRowIsSkipped()
    {
        var sharedPhoto = Touch("manual/shared.jpg");
        var sharedPsd = Touch("manual/shared.psd");

        var andi = Row(1, "Andi Wijaya");
        andi.IsPhotoManual = true;
        andi.IsPsdManual = true;
        andi.IsPairingSkipped = true;
        andi.Values["_MATCHED_PHOTO_PATH"] = sharedPhoto;
        andi.MatchedPsdPath = sharedPsd;

        var budi = Row(2, "Budi Santoso");
        budi.IsPhotoManual = true;
        budi.IsPsdManual = true;
        budi.Values["_MATCHED_PHOTO_PATH"] = sharedPhoto;
        budi.MatchedPsdPath = sharedPsd;

        var scan = PairingStateService.Analyze(Cols, new[] { andi, budi }, Array.Empty<string>(), Array.Empty<string>());

        Assert.Equal(PairingRowState.Skipped, scan.Rows[0].State);
        Assert.Equal(PairingRowState.Manual, scan.Rows[1].State);
        Assert.Equal("manual", scan.Rows[1].DetailKey);
    }

    // ------------------------------------------------------------------ listing / columns / extras

    [Fact]
    public void ExtraCounts_ReportOrphanAndSurplusFiles()
    {
        var budiPhoto = Touch("foto/Budi Santoso.jpg");
        var budiPsd = Touch("psd/Budi Santoso.psd");
        var andiPhoto = Touch("foto/Andi Wijaya.jpg");
        var andiPsd = Touch("psd/Andi Wijaya.psd");
        var citraPhoto = Touch("foto/Citra Lestari.jpg");
        var citraPsd = Touch("psd/Citra Lestari.psd");

        var scan = PairingStateService.Analyze(
            Cols,
            new[] { Row(1, "Budi Santoso") },
            new[] { budiPhoto, andiPhoto, citraPhoto },
            new[] { budiPsd, andiPsd, citraPsd });

        Assert.Equal(PairingRowState.Ready, scan.Rows[0].State);
        Assert.Equal(2, scan.ExtraPhotoCount);
        Assert.Equal(2, scan.ExtraPsdCount);
        Assert.Equal(4, scan.SurplusFileCount);
    }

    [Fact]
    public void NameColumn_UsesHeaderAlias()
    {
        var columns = new[] { "No", "NISN", "NAMA SISWA" };
        var photo = Touch("foto/Budi Santoso.jpg");
        var psd = Touch("psd/Budi Santoso.psd");
        var row = Row(1, null);
        row["NAMA SISWA"] = "Budi Santoso";
        row["NISN"] = "1234";

        var scan = PairingStateService.Analyze(columns, new[] { row }, new[] { photo }, new[] { psd });

        Assert.Equal(2, PairingStateService.DetectNameColumn(columns));
        Assert.Equal(PairingRowState.Ready, scan.Rows[0].State);
    }

    [Fact]
    public void NameColumn_ExtractsEmbeddedNamaFromDataColumn()
    {
        var columns = new[] { "No", "Data" };
        var photo = Touch("foto/Budi Santoso.jpg");
        var psd = Touch("psd/Budi Santoso.psd");
        var row = Row(1, null);
        row["Data"] = "NIS: 123\nNama: Budi Santoso\nKelas: X";

        var scan = PairingStateService.Analyze(columns, new[] { row }, new[] { photo }, new[] { psd });

        Assert.Equal(1, PairingStateService.DetectNameColumn(columns, new[] { row }));
        Assert.Equal(PairingRowState.Ready, scan.Rows[0].State);
    }

    [Fact]
    public void NameColumn_FallsBackToFirstColumn_WhenNoAliasMatches()
    {
        var columns = new[] { "No", "Keterangan" };
        var photo = Touch("foto/Budi Santoso.jpg");
        var psd = Touch("psd/Budi Santoso.psd");
        var row = Row(1, null);
        row["No"] = "Budi Santoso";

        var scan = PairingStateService.Analyze(columns, new[] { row }, new[] { photo }, new[] { psd });

        Assert.Equal(0, PairingStateService.DetectNameColumn(columns));
        Assert.Equal(PairingRowState.Ready, scan.Rows[0].State);
    }

    [Fact]
    public void ShortRows_DoNotThrow()
    {
        var columns = new[] { "No", "NAMA LENGKAP", "NISN", "Kelas" };
        var row = new TableDataRow { RowNumber = 1 };

        var scan = PairingStateService.Analyze(columns, new[] { row }, Array.Empty<string>(), Array.Empty<string>());

        Assert.Equal(PairingRowState.EmptyName, scan.Rows[0].State);
    }

    // ------------------------------------------------------------------ culture

    [Fact]
    public void Analyze_UsesInvariantCasing_AndDoesNotMutateCulture()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var turkish = new CultureInfo("tr-TR");
            CultureInfo.CurrentCulture = turkish;
            CultureInfo.CurrentUICulture = turkish;

            var photo = Touch("foto/BUDI ISMAIL.jpg");
            var psd = Touch("psd/BUDI ISMAIL.psd");
            var row = Row(1, "BUDI ISMAIL");

            // Invariant lower: "I" becomes "i", not the Turkish dotless "ı".
            Assert.Equal("budi ismail", PairingStateService.NormalizeName("BUDI ISMAIL"));

            var scan = PairingStateService.Analyze(Cols, new[] { row }, new[] { photo }, new[] { psd });
            Assert.Equal(PairingRowState.Ready, scan.Rows[0].State);

            Assert.Equal("tr-TR", CultureInfo.CurrentCulture.Name);
            Assert.Equal("tr-TR", CultureInfo.CurrentUICulture.Name);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    // ------------------------------------------------------------------ TableDataRow model

    [Fact]
    public void TableDataRow_DefaultsAndIsPairingRunnable()
    {
        var row = new TableDataRow();

        Assert.Equal(PairingRowState.None, row.PairingState);
        Assert.Equal(string.Empty, row.PairingDetail);
        Assert.Equal(string.Empty, row.PairingDetailKey);
        Assert.Equal("-", row.MatchedPsd);
        Assert.Equal(string.Empty, row.MatchedPsdPath);
        Assert.False(row.IsPhotoManual);
        Assert.False(row.IsPsdManual);
        Assert.False(row.IsPairingSkipped);
        Assert.False(row.IsPairingSuggested);
        Assert.False(row.PhotoFileExists);
        Assert.False(row.PsdFileExists);
        Assert.False(row.IsPairingRunnable);

        row.PairingState = PairingRowState.Ready;
        Assert.True(row.IsPairingRunnable);

        row.PairingState = PairingRowState.Manual;
        Assert.True(row.IsPairingRunnable);

        row.IsPairingSkipped = true;
        Assert.False(row.IsPairingRunnable);

        row.IsPairingSkipped = false;
        row.PairingState = PairingRowState.NameMismatch;
        Assert.False(row.IsPairingRunnable);

        row.PairingState = PairingRowState.DuplicateFile;
        Assert.False(row.IsPairingRunnable);
    }

    [Fact]
    public void TableDataRow_NotifyPairingChanged_RaisesItemIndexerOnce()
    {
        var row = new TableDataRow();
        var names = new List<string?>();
        row.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        row.NotifyPairingChanged();

        Assert.Equal(1, names.Count(n => n == "Item[]"));
        Assert.Contains(nameof(TableDataRow.PairingState), names);
        Assert.Contains(nameof(TableDataRow.PairingDetail), names);
        Assert.Contains(nameof(TableDataRow.IsPairingRunnable), names);
    }

    [Fact]
    public void TableDataRow_Indexer_NoOpGuardStillSkipsEqualValue()
    {
        var row = new TableDataRow();
        row["NAMA"] = "Budi";
        int itemChanges = 0;
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "Item[]") itemChanges++;
        };

        row["NAMA"] = "Budi";
        Assert.Equal(0, itemChanges);

        row["NAMA"] = "Citra";
        Assert.Equal(1, itemChanges);

        Assert.Equal("Citra", row["NAMA"]);
        Assert.Equal(string.Empty, row["TIDAK_ADA"]);
    }

    [Fact]
    public void TableDataRow_SyncPairingHiddenKeys_MirrorsPsdPathAndFileName()
    {
        var row = new TableDataRow
        {
            MatchedPsd = "budi.psd",
            MatchedPsdPath = Path.Combine(_root, "psd", "budi.psd")
        };

        row.SyncPairingHiddenKeys();

        Assert.Equal(row.MatchedPsdPath, row["_MATCHED_PSD_PATH"]);
        Assert.Equal("budi.psd", row["_MATCHED_PSD_FILE"]);
    }

    [Fact]
    public void DuplicateGroup_ManualPhotoAndPsdForBothRows_ResolvesToManual()
    {
        var p1 = Touch("foto/(1) Budi.jpg");
        var p2 = Touch("foto/(2) Budi.jpg");
        var s1 = Touch("psd/(1) Budi.psd");
        var s2 = Touch("psd/(2) Budi.psd");
        var row1 = Row(1, "Budi");
        row1.IsPhotoManual = true;
        row1.IsPsdManual = true;
        row1.Values["_MATCHED_PHOTO_PATH"] = p1;
        row1.MatchedPsdPath = s1;
        var row2 = Row(2, "Budi");
        row2.IsPhotoManual = true;
        row2.IsPsdManual = true;
        row2.Values["_MATCHED_PHOTO_PATH"] = p2;
        row2.MatchedPsdPath = s2;

        var scan = PairingStateService.Analyze(Cols, new[] { row1, row2 }, new[] { p1, p2 }, new[] { s1, s2 });

        Assert.All(scan.Rows, u => Assert.Equal(PairingRowState.Manual, u.State));
    }

    [Fact]
    public void ExtractRawName_StopsAtNextLabel_AndDataColumnLabelOnlyIsEmpty()
    {
        Assert.Equal("Andi", PairingStateService.ExtractRawName("Nama: Andi NISN: 123"));
        Assert.Equal("Andi", PairingStateService.ExtractRawName("Alamat: Jalan X\nNama: Andi\nKelas: X"));

        var cols = new[] { "Data" };
        var photo = Touch("foto/Budi.jpg");
        var psd = Touch("psd/Budi.psd");
        var named = new TableDataRow { RowNumber = 1 };
        named["Data"] = "Alamat: Jalan X\nNama: Budi\nNISN: 5";
        var unnamed = new TableDataRow { RowNumber = 2 };
        unnamed["Data"] = "Alamat: Jalan X";

        var scan = PairingStateService.Analyze(cols, new[] { named, unnamed }, new[] { photo }, new[] { psd });

        Assert.Equal(PairingRowState.Ready, scan.Rows[0].State);
        Assert.Equal(PairingRowState.EmptyName, scan.Rows[1].State);
    }

    [Fact]
    public void Suggestion_RejectsShortLookalikeAndConflictingNumbers()
    {
        var aliPhoto = Touch("foto/Ani.jpg");
        var aliPsd = Touch("psd/Ani.psd");
        var aliScan = PairingStateService.Analyze(Cols, new[] { Row(1, "Ali") }, new[] { aliPhoto }, new[] { aliPsd });
        Assert.Equal(PairingRowState.MissingBoth, aliScan.Rows[0].State);
        Assert.False(aliScan.Rows[0].IsSuggested);

        var gitaPhoto = Touch("foto/Gita 2.jpg");
        var gitaPsd = Touch("psd/Gita 2.psd");
        var gitaScan = PairingStateService.Analyze(Cols, new[] { Row(1, "Gita 1") }, new[] { gitaPhoto }, new[] { gitaPsd });
        Assert.Equal(PairingRowState.MissingBoth, gitaScan.Rows[0].State);
        Assert.False(gitaScan.Rows[0].IsSuggested);
    }
}
