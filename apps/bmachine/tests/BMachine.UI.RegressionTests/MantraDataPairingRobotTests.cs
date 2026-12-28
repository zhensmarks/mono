using System;
using System.IO;
using System.Linq;
using BMachine.UI.Models.MantraData;
using BMachine.UI.Services.MantraData;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// QC pasangan multi-sheet dan Robot Semua/Bagi — kontrak Dater: identitas baris stabil,
/// nama ganda/kandidat ambigu diblokir sampai diputus manual, satu foto/PSD tidak pernah
/// untuk dua siswa, Lanjut Batch menunggu operator.
/// </summary>
public sealed class MantraDataPairingRobotTests : IDisposable
{
    private readonly string _root;

    public MantraDataPairingRobotTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "mantra-pairing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    private static TableDataRow Row(string name, params (string Col, string Val)[] extra)
    {
        var row = new TableDataRow();
        if (name != null) row["Nama"] = name;
        foreach (var (col, val) in extra) row[col] = val;
        return row;
    }

    private static PairSourceSheet Sheet(string name, int ordinal, params TableDataRow[] rows) =>
        new(name, ordinal, rows, new[] { "Nama", "Kelas" });

    private string Touch(string fileName)
    {
        var path = Path.Combine(_root, fileName);
        File.WriteAllText(path, "x");
        return path;
    }

    private static (PairSourceSheet Sheet, string[] Photos, string[] Psds) SingleStudentFixture()
    {
        var sheet = Sheet("Kelas A", 0, Row("Budi Santoso", ("Kelas", "5A")));
        return (sheet, new[] { @"Z:\foto\budi santoso.jpg" }, new[] { @"Z:\psd\budi santoso.psd" });
    }

    [Fact]
    public void IdentityIsStableAndDistinctAcrossSheets()
    {
        var id = new PairRowIdentity("Kelas A", 0, 3);
        Assert.Equal("Kelas A#0#3", id.ToString());
        Assert.Equal(id, PairRowIdentity.Parse("Kelas A#0#3"));

        var sameRowOtherSheet = new PairRowIdentity("Kelas B", 1, 3);
        Assert.NotEqual(id, sameRowOtherSheet);
        Assert.Throws<FormatException>(() => PairRowIdentity.Parse("salah"));
    }

    [Fact]
    public void ExactUniquePhotoAndPsdBecomesReadyWithoutManualWork()
    {
        var (sheet, photos, psds) = SingleStudentFixture();
        var plan = PairingPlan.Build(new[] { sheet }, photos, psds);
        var row = plan.GetReadyRows().Single();
        Assert.Equal(new PairRowIdentity("Kelas A", 0, 1), row.Identity);
        Assert.Equal(photos[0], row.ChosenPhoto);
        Assert.Equal(psds[0], row.ChosenPsd);
        Assert.False(row.PhotoIsManual);
    }

    [Fact]
    public void DuplicateNamesAcrossSheetsBlockUntilManualResolutionPerRow()
    {
        var sheetA = Sheet("Kelas A", 0, Row("Siti Aminah"));
        var sheetB = Sheet("Kelas B", 1, Row("Siti Aminah"));
        var photoA = Touch("siti aminah.jpg");
        var photoB = Touch("siti aminah (2).jpg");
        var psdA = Touch("siti aminah.psd");
        var psdB = Touch("siti aminah 2.psd");

        var plan = PairingPlan.Build(new[] { sheetA, sheetB }, new[] { photoA, photoB }, new[] { psdA, psdB });

        // Nama dobel tidak dijalankan otomatis walau jumlah data, foto, dan PSD sama.
        Assert.All(plan.Rows, r => Assert.Equal(PairRowStatus.DuplicateName, r.Status));
        Assert.Empty(plan.GetReadyRows());

        var idA = new PairRowIdentity("Kelas A", 0, 1);
        var idB = new PairRowIdentity("Kelas B", 1, 1);
        plan.AssignPhoto(idA, photoA);
        plan.AssignPsd(idA, psdA);
        plan.AssignPhoto(idB, photoB);
        plan.AssignPsd(idB, psdB);

        var ready = plan.GetReadyRows();
        Assert.Equal(2, ready.Count);
        Assert.All(ready, r => Assert.True(r.PhotoIsManual && r.PsdIsManual));
        // Urut sheet lalu baris: Kelas A dulu, baru Kelas B.
        Assert.Equal(idA, ready[0].Identity);
        Assert.Equal(idB, ready[1].Identity);
    }

    [Fact]
    public void SameNameWithTwoPhotoFormatsIsAmbiguousUntilFormatChosen()
    {
        var sheet = Sheet("Kelas A", 0, Row("Rina"));
        var png = Touch("rina.png");
        var jpg = Touch("rina.jpg");
        var psd = Touch("rina.psd");

        var semua = PairingPlan.Build(new[] { sheet }, new[] { jpg, png }, new[] { psd }, PairPhotoFormat.Semua);
        var row = semua.Rows.Single();
        Assert.Equal(PairRowStatus.AmbiguousFormat, row.Status);
        Assert.Equal(2, row.PhotoCandidates.Count);
        Assert.Empty(semua.GetReadyRows());

        // Robot memilih satu format → kandidat tinggal satu → otomatis aman.
        var pngOnly = PairingPlan.Build(new[] { sheet }, new[] { jpg, png }, new[] { psd }, PairPhotoFormat.Png);
        var readyPng = pngOnly.GetReadyRows().Single();
        Assert.Equal(png, readyPng.ChosenPhoto);

        // Format Semua + pilihan manual per baris juga menyelesaikan ambiguitas.
        semua.AssignPhoto(row.Identity, jpg);
        semua.AssignPsd(row.Identity, psd);
        Assert.Equal(PairRowStatus.Ready, semua.Find(row.Identity)!.Status);
    }

    [Fact]
    public void ManualAssignmentCannotReusePhotoOrPsdForTwoRows()
    {
        // Dua baris bernama sama: pasangan hanya lewat pilihan manual per baris.
        var sheet = Sheet("Kelas A", 0, Row("Siti Aminah"), Row("Siti Aminah"));
        var photoA = Touch("siti aminah.jpg");
        var photoB = Touch("siti aminah (2).jpg");
        var psdShared = Touch("siti aminah.psd");
        var psdB = Touch("siti aminah (2).psd");

        var plan = PairingPlan.Build(new[] { sheet }, new[] { photoA, photoB }, new[] { psdShared, psdB });
        var idA = new PairRowIdentity("Kelas A", 0, 1);
        var idB = new PairRowIdentity("Kelas A", 0, 2);

        plan.AssignPhoto(idA, photoA);
        plan.AssignPsd(idA, psdShared);
        Assert.Equal(PairRowStatus.Ready, plan.Find(idA)!.Status);

        plan.AssignPhoto(idB, photoB);
        // Satu PSD tidak boleh dipakai untuk dua siswa dalam satu proses.
        var conflict = Assert.Throws<PairingConflictException>(() => plan.AssignPsd(idB, psdShared));
        Assert.Contains("satu PSD tidak boleh", conflict.Message, StringComparison.Ordinal);
        Assert.Equal(PairRowStatus.NeedsManualPsd, plan.Find(idB)!.Status);
        Assert.Single(plan.GetReadyRows());

        // Lepaskan seluruh pilihan baris A → PSD bebas dipakai baris B.
        plan.ClearAssignments(idA);
        Assert.Equal(PairRowStatus.AmbiguousFormat, plan.Find(idA)!.Status);
        plan.AssignPsd(idB, psdShared);
        Assert.Equal(PairRowStatus.Ready, plan.Find(idB)!.Status);
        Assert.Single(plan.GetReadyRows());
        Assert.Equal(idB, plan.GetReadyRows()[0].Identity);
    }

    [Fact]
    public void MissingPhotoMissingPsdAndEmptyNameRowsAreBlocked()
    {
        // Baris 1: tidak ada foto/PSD. Baris 2: foto cocok tapi PSD tidak ada. Baris 3: nama kosong.
        var sheet = Sheet("Kelas A", 0, Row("Tanpa Pasangan"), Row("Candra"), Row(null!));
        var plan = PairingPlan.Build(new[] { sheet },
            new[] { @"Z:\foto\candra.jpg", @"Z:\foto\orang lain.jpg" },
            new[] { @"Z:\psd\orang lain.psd" });

        Assert.Equal(PairRowStatus.MissingPhoto, plan.Find(new PairRowIdentity("Kelas A", 0, 1))!.Status);
        Assert.Equal(PairRowStatus.MissingPsd, plan.Find(new PairRowIdentity("Kelas A", 0, 2))!.Status);
        Assert.Equal(PairRowStatus.EmptyName, plan.Find(new PairRowIdentity("Kelas A", 0, 3))!.Status);
        Assert.Empty(plan.GetReadyRows());

        // Baris tidak dikenal dan nama kosong tidak menerima penugasan manual.
        Assert.Throws<KeyNotFoundException>(() =>
            plan.AssignPhoto(new PairRowIdentity("Kelas Z", 9, 9), @"Z:\foto\x.jpg"));
        Assert.Throws<PairingConflictException>(() =>
            plan.AssignPhoto(new PairRowIdentity("Kelas A", 0, 3), @"Z:\foto\candra.jpg"));

        // Tidak ada berkas sama sekali.
        var empty = PairingPlan.Build(new[] { sheet }, Array.Empty<string>(), Array.Empty<string>());
        Assert.Equal(PairRowStatus.MissingPhoto, empty.Find(new PairRowIdentity("Kelas A", 0, 1))!.Status);
    }

    [Fact]
    public void ReportSeparatesConflictsSurplusEmptyNamesAndMissingData()
    {
        var sheet = Sheet("Kelas A", 0,
            Row("Rina", ("Kelas", "5A")),
            Row(null!, ("Kelas", "5B")),
            Row("Dewi", ("Kelas", ""))); // kelas wajib kosong → data kurang
        sheet = new PairSourceSheet(sheet.Name, sheet.Ordinal, sheet.Rows, sheet.Columns, new[] { "Kelas" });

        var plan = PairingPlan.Build(new[] { sheet },
            new[] { @"Z:\foto\rina.png", @"Z:\foto\rina.jpg", @"Z:\foto\berlebih.jpg" },
            new[] { @"Z:\psd\rina.psd", @"Z:\psd\tanpa data.psd" });

        var report = plan.BuildReport();
        Assert.Contains(plan.Find(new PairRowIdentity("Kelas A", 0, 1))!, report.Conflicts); // ambigu format
        Assert.Empty(report.EmptyNames.Single().CleanName);
        Assert.Single(report.EmptyNames);
        var missing = report.MissingData.Single();
        Assert.Equal(new PairRowIdentity("Kelas A", 0, 3), missing.Identity);
        Assert.Equal(new[] { "Kelas" }, plan.MissingColumnsOf(missing.Identity));
        Assert.Contains(@"Z:\foto\berlebih.jpg", report.SurplusPhotos);
        Assert.Contains(@"Z:\psd\tanpa data.psd", report.SurplusPsds);
        Assert.Equal(0, report.ReadyCount);
    }

    [Fact]
    public void RobotSemuaSendsEveryReadyRowInOneBatchAndSkipsBlockedRows()
    {
        var sheet = Sheet("Kelas A", 0, Row("Andi"), Row("Budi"), Row("Cica"));
        var plan = PairingPlan.Build(new[] { sheet },
            new[] { @"Z:\foto\andi.jpg", @"Z:\foto\budi.jpg", @"Z:\foto\budi.png" },
            new[] { @"Z:\psd\andi.psd", @"Z:\psd\budi.psd" });

        var state = RobotBatchState.FromPlan(plan, RobotMode.Semua);
        // Andi siap otomatis; Budi (PNG+JPG) dan Cica (tanpa PSD) diblokir.
        Assert.Equal(1, state.TotalBatches);
        var preview = RobotBatchPlanner.Preview(1, RobotMode.Semua);
        Assert.Equal(new[] { 1 }, preview.Sizes);
        Assert.Single(state.CurrentBatch);
        Assert.Equal("Kelas A", state.CurrentBatch[0].SheetName);
        Assert.Equal(1, state.CurrentBatch[0].RowOrdinal);
    }

    [Fact]
    public void RobotBagiSplitsByBatchCountAndByMaxPerBatch()
    {
        Assert.Equal(new[] { 51, 50 }, RobotBatchPlanner.SplitByCount(101, 2));
        Assert.Equal(new[] { 40, 40, 21 }, RobotBatchPlanner.SplitByMax(101, 40));
        Assert.Equal(new[] { 101 }, RobotBatchPlanner.SplitByCount(101, 1));
        Assert.Equal(new[] { 1, 1 }, RobotBatchPlanner.SplitByCount(2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => RobotBatchPlanner.SplitByCount(2, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => RobotBatchPlanner.SplitByMax(5, 0));
        // Robot Bagi membutuhkan tepat satu dari: jumlah batch ATAU maksimum per batch.
        Assert.Throws<ArgumentException>(() => RobotBatchPlanner.Preview(10, RobotMode.Bagi, 2, 5));
        Assert.Throws<ArgumentException>(() => RobotBatchPlanner.Preview(10, RobotMode.Bagi));

        var ready = Enumerable.Range(1, 101)
            .Select(i => new PairRowIdentity("Kelas A", 0, i))
            .ToList();
        var byCount = new RobotBatchState(ready, RobotBatchPlanner.Preview(101, RobotMode.Bagi, batchCount: 2));
        Assert.Equal(2, byCount.TotalBatches);
        Assert.Equal(51, byCount.CurrentBatch.Count);
        var byMax = new RobotBatchState(ready, RobotBatchPlanner.Preview(101, RobotMode.Bagi, maxPerBatch: 40));
        Assert.Equal(3, byMax.TotalBatches);
    }

    [Fact]
    public void BatchStateWaitsForOperatorAndNeverRepeatsARow()
    {
        var ready = Enumerable.Range(1, 3)
            .Select(i => new PairRowIdentity("Kelas A", 0, i))
            .ToList();
        var state = new RobotBatchState(ready, RobotBatchPlanner.Preview(3, RobotMode.Bagi, batchCount: 2));

        // Lanjut Batch menunggu operator: tidak boleh maju sebelum batch ditandai selesai.
        Assert.False(state.CanAdvance);
        Assert.Throws<InvalidOperationException>(() => state.AdvanceBatch());
        Assert.Equal(0, state.CurrentBatchIndex);

        state.MarkBatchDone();
        Assert.True(state.CurrentBatchIsDone);
        Assert.Throws<InvalidOperationException>(() => state.MarkBatchDone()); // tidak boleh dobel
        state.AdvanceBatch();
        Assert.Equal(1, state.CurrentBatchIndex);
        Assert.False(state.CurrentBatchIsDone);
        Assert.Single(state.ExecutedBatches);
        Assert.Equal(2, state.ExecutedBatches[0].Identities.Count);

        state.MarkBatchDone();
        state.AdvanceBatch();
        Assert.True(state.IsComplete);
        Assert.Throws<InvalidOperationException>(() => state.MarkBatchDone());
        Assert.Equal(3, state.ExecutedBatches.SelectMany(b => b.Identities).Count());

        // Antrean tidak sinkron dengan pratinjau ditolak.
        Assert.Throws<ArgumentException>(() =>
            new RobotBatchState(ready, RobotBatchPlanner.Preview(2, RobotMode.Semua)));
        var duplicated = new[] { ready[0], ready[0] };
        Assert.Throws<ArgumentException>(() =>
            new RobotBatchState(duplicated, RobotBatchPlanner.Preview(2, RobotMode.Semua)));
    }

    [Fact]
    public void MultiSheetReadyRowsKeepTheirOwnSheetAndRowIdentity()
    {
        var sheetA = Sheet("Kelas A", 0, Row("Andi"), Row("Budi"));
        var sheetB = Sheet("Kelas B", 1, Row("Cica"));
        var plan = PairingPlan.Build(new[] { sheetA, sheetB },
            new[] { @"Z:\foto\andi.jpg", @"Z:\foto\budi.jpg", @"Z:\foto\cica.jpg" },
            new[] { @"Z:\psd\andi.psd", @"Z:\psd\budi.psd", @"Z:\psd\cica.psd" });

        var state = RobotBatchState.FromPlan(plan, RobotMode.Semua);
        var batch = state.CurrentBatch;
        Assert.Equal(3, batch.Count);
        Assert.Equal(new PairRowIdentity("Kelas A", 0, 1), batch[0]);
        Assert.Equal(new PairRowIdentity("Kelas A", 0, 2), batch[1]);
        Assert.Equal(new PairRowIdentity("Kelas B", 1, 1), batch[2]);
    }
}
