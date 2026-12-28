using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BMachine.UI.Models.MantraData;
using BMachine.UI.Services.MantraData;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Regresi preset Atur Kolom yang dapat dipakai ulang: dicocokkan menurut nama
/// header lintas sheet, pratinjau tanpa perubahan, dan tanpa timpa tersirat.
/// </summary>
public sealed class MantraDataColumnPresetTests : IDisposable
{
    private readonly string _dir;
    private readonly ColumnPresetStore _store;
    private readonly ColumnPresetService _service = new();

    public MantraDataColumnPresetTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "bm-colpreset-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _store = new ColumnPresetStore(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static TableDataRow Row(int number, params (string Header, string Value)[] cells)
    {
        var row = new TableDataRow { RowNumber = number };
        foreach (var (header, value) in cells)
            row[header] = value;
        return row;
    }

    private static LayerTransformSpec NamaDataSpec(List<string> headers)
    {
        var nama = headers.FindIndex(h => h.Equals("Nama", StringComparison.OrdinalIgnoreCase));
        var ttl = headers.FindIndex(h => h.Contains("Tanggal Lahir", StringComparison.OrdinalIgnoreCase));
        return new LayerTransformSpec
        {
            Name = "NAMA",
            Separator = "\n",
            Entries =
            {
                new LayerTransformEntry { SourceIndex = nama, Use = true, Prefix = "" },
                new LayerTransformEntry { SourceIndex = ttl, Use = true, Prefix = "Nama : " }
            }
        };
    }

    [Fact]
    public void CreatePresetStoresHeaderNamesNotIndexes()
    {
        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        var preset = _service.CreatePreset("Coba", headers, new[] { NamaDataSpec(headers) });

        var layer = Assert.Single(preset.Layers);
        Assert.Equal("NAMA", layer.Name);
        Assert.Equal(new[] { "Nama", "Tanggal Lahir" }, layer.Entries.Select(e => e.SourceHeader));
    }

    [Fact]
    public void StoreRoundTripAndRejectsDuplicateNameWithoutOverwrite()
    {
        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        var preset = _service.CreatePreset("Rapikan Siswa", headers, new[] { NamaDataSpec(headers) });
        _store.Save(preset);

        var loaded = _store.Load();
        var preset2 = Assert.Single(loaded);
        Assert.Equal("Rapikan Siswa", preset2.Name);
        Assert.Equal("NAMA", preset2.Layers[0].Name);
        Assert.Equal("Nama", preset2.Layers[0].Entries[0].SourceHeader);

        Assert.Throws<InvalidOperationException>(() => _store.Save(
            _service.CreatePreset("rapikan siswa", headers, new[] { NamaDataSpec(headers) })));

        _store.Save(_service.CreatePreset("rapikan siswa", headers, new[] { NamaDataSpec(headers) }), allowOverwrite: true);
        Assert.Single(_store.Load());

        Assert.True(_store.Delete("Rapikan Siswa"));
        Assert.Empty(_store.Load());
        Assert.False(_store.Delete("Rapikan Siswa"));
    }

    [Fact]
    public void PreviewMatchesByHeaderNameAcrossDifferentColumnOrderAndIsReadOnly()
    {
        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        var preset = _service.CreatePreset("Siswa", headers, new[] { NamaDataSpec(headers) });

        // Sheet lain: urutan kolom terbalik, header memakai alias.
        var otherHeaders = new List<string> { "Tgl Lahir", "Nama Lengkap" };
        var rows = new List<TableDataRow>
        {
            Row(1, ("Tgl Lahir", "05/12/2011"), ("Nama Lengkap", "Alya Contoh"))
        };

        var preview = _service.Preview(preset, "Kelas B", otherHeaders, rows);

        Assert.True(preview.CanApply);
        Assert.False(preview.RequiresOverwriteConfirmation);
        var layer = Assert.Single(preview.Layers);
        Assert.All(layer.Matches, m => Assert.False(m.IsMissing || m.IsAmbiguous));
        Assert.Equal("Nama Lengkap", layer.Matches[0].MatchedHeader);
        // Alias dicocokkan ke header asli sheet, bukan nama kanonik.
        Assert.Equal("Tgl Lahir", layer.Matches[1].MatchedHeader);
        Assert.Equal("Alya Contoh\nNama : 05/12/2011", Assert.Single(layer.SampleValues));

        // Pratinjau tidak mengubah baris sumber.
        Assert.Equal(1, rows[0].RowNumber);
        Assert.Equal(2, rows[0].Values.Count);
    }

    [Fact]
    public void PreviewBlocksAmbiguousAndMissingSources()
    {
        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        var preset = _service.CreatePreset("Siswa", headers, new[] { NamaDataSpec(headers) });

        // Dua kolom beda kapital dengan nama sama -> ambigu, diblokir.
        var dupHeaders = new List<string> { "Nama", "NAMA", "Tanggal Lahir" };
        var dupPreview = _service.Preview(preset, "Ganda", dupHeaders, new List<TableDataRow>());
        Assert.False(dupPreview.CanApply);
        Assert.Equal(1, dupPreview.AmbiguousCount);
        Assert.Equal(new[] { "Nama", "NAMA" },
            Assert.Single(dupPreview.Layers).Matches.First(m => m.IsAmbiguous).AmbiguousCandidates);

        // Sheet tanpa kolom tanggal -> hilang, diblokir.
        var shortPreview = _service.Preview(preset, "Kurang", new List<string> { "Nama" }, new List<TableDataRow>());
        Assert.False(shortPreview.CanApply);
        Assert.Equal(1, shortPreview.MissingCount);
    }

    [Fact]
    public void ApplyNeverOverwritesImplicitlyAndRequiresExplicitConfirmation()
    {
        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        var dataSpec = new LayerTransformSpec
        {
            Name = "DATA",
            Separator = "\n",
            Entries = { new LayerTransformEntry { SourceIndex = 0, Use = true, Prefix = "Nama : " } }
        };
        var preset = _service.CreatePreset("Siswa", headers, new[] { NamaDataSpec(headers), dataSpec });

        // Sheet sudah punya kolom DATA berisi catatan lain yang bukan sumber preset.
        var sheetHeaders = new List<string> { "Nama", "Tanggal Lahir", "DATA" };
        var rows = new List<TableDataRow>
        {
            Row(1, ("Nama", "Budi"), ("Tanggal Lahir", "01/02/2010"), ("DATA", "data lama"))
        };

        var plan = _service.PlanApply(preset, "Data", sheetHeaders, rows, overwriteAllowed: false);
        Assert.False(plan.Allowed);
        Assert.Contains("konfirmasi timpa", plan.BlockReason);
        Assert.Throws<InvalidOperationException>(() =>
            _service.Apply(preset, "Data", sheetHeaders, rows, overwriteAllowed: false));

        // Dengan konfirmasi eksplisit, kolom lama digantikan susunan hasil.
        var (newHeaders, newRows, report) = _service.Apply(preset, "Data", sheetHeaders, rows, overwriteAllowed: true);
        Assert.Equal(new[] { "NAMA", "DATA" }, newHeaders);
        Assert.Equal("Budi\nNama : 01/02/2010", newRows[0]["NAMA"]);
        Assert.Equal("Nama : Budi", newRows[0]["DATA"]);

        // Salinan keadaan lama utuh untuk undo massal.
        Assert.Equal(sheetHeaders, report.Snapshot.Headers);
        Assert.Equal("data lama", report.Snapshot.Rows[0]["DATA"]);
        Assert.Equal("NAMA", report.ResolvedSources["Tanggal Lahir"]);
    }

    [Fact]
    public void ApplyProducesSameResultOnSheetsWithDifferentColumnOrder()
    {
        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        var preset = _service.CreatePreset("Siswa", headers, new[] { NamaDataSpec(headers) });

        var rowsA = new List<TableDataRow> { Row(1, ("Nama", "Alya"), ("Tanggal Lahir", "05/12/2011")) };
        var rowsB = new List<TableDataRow> { Row(1, ("Tanggal Lahir", "05/12/2011"), ("Nama", "Alya")) };

        var (_, rowsAppliedA, _) = _service.Apply(preset, "A", headers, rowsA);
        var (_, rowsAppliedB, _) = _service.Apply(preset, "B", new List<string> { "Tanggal Lahir", "Nama" }, rowsB);

        Assert.Equal(rowsAppliedA[0]["NAMA"], rowsAppliedB[0]["NAMA"]);
    }

    [Fact]
    public void EmptyRowsSheetAppliesWithoutChangeInValuesAndPreviewHandlesEmpty()
    {
        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        var preset = _service.CreatePreset("Siswa", headers, new[] { NamaDataSpec(headers) });

        var preview = _service.Preview(preset, "Kosong", headers, new List<TableDataRow>());
        Assert.True(preview.CanApply);
        Assert.Empty(Assert.Single(preview.Layers).SampleValues);

        var (newHeaders, newRows, _) = _service.Apply(preset, "Kosong", headers, new List<TableDataRow>());
        Assert.Equal(new[] { "NAMA" }, newHeaders);
        Assert.Empty(newRows);
    }

    [Fact]
    public void TransformServiceBuiltInPresetsStillWork()
    {
        var transform = new TransformService();
        var headers = new List<string>
        {
            "Nama", "NISN", "Tempat Lahir", "Tanggal Lahir", "Alamat", "RT", "RW",
            "Kelurahan", "Kecamatan", "Kode Pos"
        };
        var rows = new List<TableDataRow>
        {
            Row(1, ("Nama", "Alya"), ("NISN", "0059123456"), ("Tempat Lahir", "Bogor"),
                ("Tanggal Lahir", "05/12/2011"), ("Alamat", "Jl. Mawar 1"), ("RT", "2"), ("RW", "5"),
                ("Kelurahan", "Sukamaju"), ("Kecamatan", "Cibinong"), ("Kode Pos", "16911"))
        };

        var available = transform.GetAvailablePresets(headers);
        Assert.Contains(available, p => p.Code == "student_data");

        var (newHeaders, newRows) = transform.ApplyPreset("student_data", headers, rows);
        Assert.Equal(new[] { "Nama", "DATA" }, newHeaders);
        Assert.StartsWith("0059123456", newRows[0]["DATA"]);
        Assert.Contains("Jl. Mawar 1, RT 02, RW 05", newRows[0]["DATA"]);
        Assert.Equal("Alya", newRows[0]["Nama"]);
    }
}
