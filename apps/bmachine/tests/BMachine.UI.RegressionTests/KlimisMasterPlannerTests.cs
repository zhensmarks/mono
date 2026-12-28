using System;
using System.Collections.Generic;
using System.Linq;
using BMachine.UI.Services.MantraData;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Paritas Master Klimis (Dater v0.15.33, prepare_klimis_master.jsx):
/// - Pemeriksaan struktural SEMUA dijalankan sebelum satu layer pun direncanakan berubah.
/// - LABEL_/COLON_ ganda, jumlah layer antar field beda, layer nilai hilang, dan
///   master terbuka belum disimpan adalah error.
/// - Geometri slot: baseX = X minimum antar field; colonX = kanan LABEL terlebar + 8;
///   valueX = colonX + 16; isi COLON mengikuti LABEL baris per baris.
/// - Tidak menyimpan dan tidak menutup: planner murni menghasilkan payload rencana.
/// Semua tes murni logika — tidak menjalankan Photoshop dan tidak menyentuh dokumen.
/// </summary>
public class KlimisMasterPlannerTests
{
    private static KlimisMasterPlanner.KlimisLayer L(string name, double x, double y, double right) =>
        new() { Name = name, X = x, Y = y, Right = right };

    private static KlimisMasterPlanner.KlimisField F(string header, string[] labels, string[] values) =>
        new() { Header = header, Labels = labels, Values = values };

    [Fact]
    public void MissingMasterFile_FailsBeforeAnythingElse()
    {
        var plan = KlimisMasterPlanner.BuildPlan(false, @"C:\master.psd", null,
            new[] { L("NAMA", 100, 100, 200) }, new[] { F("NAMA", new[] { "Nama" }, new[] { "Budi" }) });

        Assert.False(plan.IsValid);
        Assert.Contains(plan.Errors, e => e.Contains("Master PSD tidak ditemukan: C:\\master.psd"));
        Assert.Empty(plan.Slots);
    }

    [Fact]
    public void OpenUnsavedMaster_IsRejected()
    {
        var layers = new[] { L("NAMA", 100, 100, 200), L("DATA", 300, 100, 400) };
        var fields = new[]
        {
            F("NAMA", new[] { "Nama" }, new[] { "Budi" }),
            F("DATA", new[] { "TTL" }, new[] { "Bogor, 1 Januari 2000" }),
        };

        var plan = KlimisMasterPlanner.BuildPlan(true, "master.psd", openDocSaved: false, layers, fields);

        Assert.False(plan.IsValid);
        Assert.Contains(plan.Errors, e => e.Contains("belum tersimpan"));
        Assert.Empty(plan.Slots);
    }

    [Theory]
    [InlineData("LABEL_NAMA")]
    [InlineData("COLON_NAMA")]
    [InlineData("label_nama")] // findText: trim + case-insensitive
    public void ExistingLabelOrColonLayer_IsRejected(string existing)
    {
        var layers = new List<KlimisMasterPlanner.KlimisLayer>
        {
            L("NAMA", 100, 100, 200), L(existing, 100, 110, 200),
        };
        var plan = KlimisMasterPlanner.BuildPlan(true, "master.psd", null, layers,
            new[] { F("NAMA", new[] { "Nama" }, new[] { "Budi" }) });

        Assert.False(plan.IsValid);
        Assert.Contains(plan.Errors, e => e.Contains("LABEL_/COLON_NAMA"));
    }

    [Fact]
    public void MissingValueLayer_IsRejected()
    {
        var plan = KlimisMasterPlanner.BuildPlan(true, "master.psd", null,
            new[] { L("DATA", 300, 100, 400) },
            new[] { F("NAMA", new[] { "Nama" }, new[] { "Budi" }) });

        Assert.False(plan.IsValid);
        Assert.Contains(plan.Errors, e => e.Contains("Text Layer NAMA tidak ditemukan."));
    }

    [Fact]
    public void MismatchedFieldCounts_IsRejected()
    {
        var layers = new[]
        {
            L("NAMA", 100, 100, 200), L("NAMA", 100, 140, 200),
            L("DATA", 300, 100, 400),
        };
        var plan = KlimisMasterPlanner.BuildPlan(true, "master.psd", null, layers,
            new[]
            {
                F("NAMA", new[] { "Nama" }, new[] { "Budi", "Sari" }),
                F("DATA", new[] { "TTL" }, new[] { "Bogor, 1 Januari 2000" }),
            });

        Assert.False(plan.IsValid);
        Assert.Contains(plan.Errors, e => e.Contains("Jumlah layer NAMA dan DATA berbeda"));
        Assert.Empty(plan.Slots);
    }

    [Fact]
    public void AllChecksRunBeforeAnyPlanIsProduced()
    {
        // Field pertama valid, field kedua rusak: JSX tetap menolak seluruh dokumen.
        var layers = new[]
        {
            L("NAMA", 100, 100, 200), L("DATA", 300, 100, 400), L("DATA", 300, 140, 400),
        };
        var plan = KlimisMasterPlanner.BuildPlan(true, "master.psd", null, layers,
            new[]
            {
                F("NAMA", new[] { "Nama" }, new[] { "Budi" }),
                F("DATA", new[] { "TTL" }, new[] { "Bogor, 1 Januari 2000", "Sukabumi, 2 Januari 2000" }),
            });

        Assert.False(plan.IsValid);
        Assert.Contains(plan.Errors, e => e.Contains("Jumlah layer"));
        Assert.Empty(plan.Slots);
    }

    [Fact]
    public void HappyPath_BuildsSlotPlanWithDaterGeometry()
    {
        var layers = new[]
        {
            L("NAMA", 120, 100, 260), L("DATA", 300, 100, 500),
            L("NAMA", 150, 200, 290), L("DATA", 310, 200, 520),
        };
        var fields = new[]
        {
            F("NAMA", new[] { "Nama" }, new[] { "Budi Santoso", "Sari Dewi" }),
            F("DATA", new[] { "TTL", "Alamat" }, new[] { "TTL : Bogor, 1 Januari 2000\rAlamat : Jl. Mawar 1",
                "TTL : Sukabumi, 2 Februari 2001\rAlamat : Jl. Melati 2" }),
        };

        var plan = KlimisMasterPlanner.BuildPlan(true, "master.psd", null, layers, fields,
            // Lebar LABEL hasil pengukuran duplikat di Photoshop (contoh fixture).
            (field, slot) => field.Header == "NAMA" ? 180 : 380);

        Assert.True(plan.IsValid);
        Assert.Empty(plan.Errors);

        // Slot 0 (dua field): LABEL dibariskan ke baseX = min(120, 300) = 120;
        // colonX = max(180, 380) + 8 = 388; valueX = 388 + 16 = 404; Y mengikuti sumber.
        var slot0 = plan.Slots.Where(s => s.SlotIndex == 0).ToList();
        Assert.Equal(2, slot0.Count);
        Assert.All(slot0, s => Assert.Equal(120, s.LabelX));
        Assert.All(slot0, s => Assert.Equal(388, s.ColonX));
        Assert.All(slot0, s => Assert.Equal(404, s.ValueX));

        var nama0 = slot0.Single(s => s.FieldHeader == "NAMA");
        Assert.Equal("NAMA", nama0.SourceLayerName);
        Assert.Equal("LABEL_NAMA", nama0.LabelLayerName);
        Assert.Equal("Nama", nama0.LabelContents);
        Assert.Equal(":", nama0.ColonContents);
        // Paritas JSX: item.source.textItem.contents = fromLines(field.values)
        // memakai field yang sama untuk setiap slot (master adalah template
        // pratinjau satu dataset; nilai final diisi robot, bukan master).
        Assert.Equal("Budi Santoso\rSari Dewi", nama0.ValueContents);
        Assert.Equal(100, nama0.LabelY);

        var data0 = slot0.Single(s => s.FieldHeader == "DATA");
        Assert.Equal("TTL\rAlamat", data0.LabelContents);
        Assert.Equal(":\r:", data0.ColonContents);
        Assert.Equal(100, data0.LabelY);

        // Slot 1: baseX = min(150, 310) = 150; label kanan sama → geometry sama.
        var slot1 = plan.Slots.Where(s => s.SlotIndex == 1).ToList();
        Assert.Equal(2, slot1.Count);
        Assert.All(slot1, s => Assert.Equal(150, s.LabelX));
        Assert.All(slot1, s => Assert.Equal(404, s.ValueX));
        var nama1 = slot1.Single(s => s.FieldHeader == "NAMA");
        Assert.Equal("Budi Santoso\rSari Dewi", nama1.ValueContents);
        Assert.Equal(200, nama1.LabelY);
    }

    [Fact]
    public void EmptyLabelLines_ProduceEmptyColonLines()
    {
        // Label kosong (trim) tetap baris di LABEL dan COLON berisi '' — bukan ':'.
        var layers = new[] { L("DATA", 300, 100, 500) };
        var plan = KlimisMasterPlanner.BuildPlan(true, "master.psd", null, layers,
            new[] { F("DATA", new[] { "TTL", "  ", "Alamat" }, new[] { "x" }) });

        Assert.True(plan.IsValid);
        var slot = plan.Slots.Single();
        // Paritas JSX: LABEL memakai teks mentah field.labels; hanya COLON
        // yang trim per baris (trim(line) ? ":" : "").
        Assert.Equal("TTL\r  \rAlamat", slot.LabelContents);
        Assert.Equal(":\r\r:", slot.ColonContents);
    }

    [Fact]
    public void WithoutMeasuredLabelBounds_FallsBackToSourceRight()
    {
        var layers = new[] { L("NAMA", 100, 100, 260), L("DATA", 300, 100, 500) };
        var fields = new[] { F("NAMA", new[] { "Nama" }, new[] { "Budi" }), F("DATA", new[] { "TTL" }, new[] { "TTL : Bogor" }) };

        var plan = KlimisMasterPlanner.BuildPlan(true, "master.psd", null, layers, fields);

        Assert.True(plan.IsValid);
        var slot0 = plan.Slots.Where(s => s.SlotIndex == 0).ToList();
        // colonX = max(260, 500) + 8 = 508; valueX = 524.
        Assert.All(slot0, s => Assert.Equal(508, s.ColonX));
        Assert.All(slot0, s => Assert.Equal(524, s.ValueX));
        Assert.All(slot0, s => Assert.Equal(100, s.LabelX));
    }

    [Fact]
    public void ExtractLabelPattern_PicksMostCommonPattern_AndWarnsOnDivergence()
    {
        var values = new List<string>
        {
            "TTL : Bogor\rAlamat : Jl. Mawar 1",
            "TTL : Sukabumi\rAlamat : Jl. Melati 2",
            "TTL : Bandung", // label Alamat hilang → catatan, bukan gagal
        };

        var (labels, warnings) = KlimisMasterPlanner.ExtractLabelPattern(values);

        Assert.Equal(new[] { "TTL", "Alamat" }, labels);
        Assert.Contains(warnings, w => w.Contains("pola label berbeda") || w.Contains("urutan label berbeda"));
    }

    [Fact]
    public void ExtractLabelPattern_EmptyOrUnpatternedRows_AreOnlyWarnings()
    {
        var (labels, warnings) = KlimisMasterPlanner.ExtractLabelPattern(new[] { "", "   " });
        Assert.Empty(labels);
        Assert.NotEmpty(warnings);

        var (labels2, _) = KlimisMasterPlanner.ExtractLabelPattern(new[] { "tanpa titik dua" });
        Assert.Empty(labels2);
    }
}
