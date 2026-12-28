using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using BMachine.UI.Models.MantraData;
using BMachine.UI.Services.MantraData;
using BMachine.UI.ViewModels;
using ClosedXML.Excel;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Alur VM preset Atur Kolom: simpan preset bernama dari susunan Atur Kolom,
/// pratinjau per sheet, penerapan massal lintas sheet (urutan kolom berbeda),
/// dan undo massal yang mengembalikan semua sheet serentak.
/// </summary>
[Collection(RadialTestAppData.CollectionName)]
public sealed class MantraDataPresetFlowTests
{
    private static string CreateWorkbook(string path)
    {
        using var input = new XLWorkbook();
        // Kelas A: urutan standar; Kelas B: urutan kolom terbalik + alias header;
        // Kelas C: kolom tanggal hilang (harus diblokir).
        var a = input.AddWorksheet("Kelas A");
        a.Cell("A1").Value = "Nama";
        a.Cell("B1").Value = "Tanggal Lahir";
        a.Cell("A2").Value = "Alya Contoh";
        a.Cell("B2").Value = "05/12/2011";

        var b = input.AddWorksheet("Kelas B");
        b.Cell("A1").Value = "Tgl Lahir";
        b.Cell("B1").Value = "Nama Lengkap";
        b.Cell("A2").Value = "05/12/2011";
        b.Cell("B2").Value = "Bima Contoh";

        var c = input.AddWorksheet("Kelas C");
        c.Cell("A1").Value = "Nama";
        c.Cell("A2").Value = "Citra Contoh";

        input.SaveAs(path);
        return path;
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
                new LayerTransformEntry { SourceIndex = nama, Use = true },
                new LayerTransformEntry { SourceIndex = ttl, Use = true, Prefix = "Nama : " }
            }
        };
    }

    [AvaloniaFact]
    public async Task SavePresetFromConfirmedTransformPersistsAndReloads()
    {
        using var appData = RadialTestAppData.Create();
        var root = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT")!;
        var storeDir = Path.Combine(root, "presets");
        Directory.CreateDirectory(storeDir);

        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        var vm = new MantraDataViewModel();
        vm.UseColumnPresetStore(new ColumnPresetStore(storeDir));

        // Simulasikan Atur Kolom yang dikonfirmasi pengguna.
        vm.RememberTransformSpecs(headers, new[] { NamaDataSpec(headers) });
        await vm.SaveColumnPresetAsync("Rapikan Siswa");

        var saved = Assert.Single(vm.ColumnPresets);
        Assert.Equal("Rapikan Siswa", saved.Name);
        Assert.Equal("NAMA", saved.Layers[0].Name);
        Assert.Equal(new[] { "Nama", "Tanggal Lahir" }, saved.Layers[0].Entries.Select(e => e.SourceHeader));

        // Berkas benar-benar tertulis dan dimuat ulang dengan nama sama (case-insensitive).
        var vm2 = new MantraDataViewModel();
        vm2.UseColumnPresetStore(new ColumnPresetStore(storeDir));
        vm2.RefreshColumnPresets();
        Assert.Single(vm2.ColumnPresets);

        // Tanpa izin timpa, nama duplikat ditolak dan daftar tetap satu.
        vm.RememberTransformSpecs(headers, new[] { NamaDataSpec(headers) });
        await vm.SaveColumnPresetAsync("rapikan siswa");
        Assert.Single(vm.ColumnPresets);

        // Dengan konfirmasi timpa (stub dialog menyetujui), jumlah tetap satu.
        vm.RequestConfirmFunc = (title, message) => Task.FromResult(true);
        await vm.SaveColumnPresetAsync("rapikan siswa");
        Assert.Single(vm.ColumnPresets);

        // Tanpa susunan Atur Kolom tersimpan, penyimpanan ditolak dengan pesan.
        var vm3 = new MantraDataViewModel();
        vm3.UseColumnPresetStore(new ColumnPresetStore(storeDir));
        string? alert = null;
        vm3.RequestAlertFunc = (title, message) => { alert = message; return Task.CompletedTask; };
        await vm3.SaveColumnPresetAsync("Kosong");
        Assert.NotNull(alert);
    }

    [AvaloniaFact]
    public async Task PreviewPerSheetFlagsMissingColumnsAndAllowsValidSheets()
    {
        using var appData = RadialTestAppData.Create();
        var root = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT")!;
        var source = CreateWorkbook(Path.Combine(root, "siswa-preview.xlsx"));

        var vm = new MantraDataViewModel();
        vm.UseColumnPresetStore(new ColumnPresetStore(Path.Combine(root, "presets-preview")));
        await vm.LoadFileByPathAsync(source);
        Assert.Equal(new[] { "Kelas A", "Kelas B", "Kelas C" }, vm.SheetNames);

        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        vm.RememberTransformSpecs(headers, new[] { NamaDataSpec(headers) });
        await vm.SaveColumnPresetAsync("Pratinjau");
        var preset = Assert.Single(vm.ColumnPresets);

        var rows = vm.BuildPresetPreviewRows(preset, overwriteAllowed: false);
        Assert.Equal(3, rows.Count);

        var a = rows.Single(r => r.SheetName == "Kelas A");
        Assert.True(a.IsAllowed);
        Assert.False(a.RequiresOverwrite);
        Assert.Contains("Alya Contoh", a.SamplesText);

        var b = rows.Single(r => r.SheetName == "Kelas B");
        Assert.True(b.IsAllowed);
        Assert.Contains("Bima Contoh", b.SamplesText);

        var c = rows.Single(r => r.SheetName == "Kelas C");
        Assert.False(c.IsAllowed);
        Assert.Contains("Tanggal Lahir", c.StatusText);

        // Pratinjau tidak mengubah data.
        Assert.Equal(new[] { "Nama", "Tanggal Lahir" }, vm.Columns);
    }

    [AvaloniaFact]
    public async Task ApplyAcrossSheetsMatchesByHeaderNameAndUndoRestoresAllSheets()
    {
        using var appData = RadialTestAppData.Create();
        var root = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT")!;
        var source = CreateWorkbook(Path.Combine(root, "siswa-apply.xlsx"));

        var vm = new MantraDataViewModel();
        vm.UseColumnPresetStore(new ColumnPresetStore(Path.Combine(root, "presets-apply")));
        await vm.LoadFileByPathAsync(source);

        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        vm.RememberTransformSpecs(headers, new[] { NamaDataSpec(headers) });
        await vm.SaveColumnPresetAsync("Massal");
        var preset = Assert.Single(vm.ColumnPresets);

        await vm.ApplyColumnPresetAsync(preset, new[] { "Kelas A", "Kelas B" });

        Assert.True(vm.CanUndoPresetApply);
        Assert.Contains("Undo Preset", vm.StatusMessage, StringComparison.Ordinal);

        // Sheet aktif (Kelas A) langsung menampilkan hasil.
        Assert.Equal(new[] { "NAMA" }, vm.Columns);
        Assert.Equal("Alya Contoh\nNama : 05/12/2011", vm.Rows[0]["NAMA"]);

        // Sheet lain benar-benar berubah di belakang layar (urutan kolom berbeda tetap cocok).
        vm.CurrentSheetIndex = 1;
        Assert.Equal(new[] { "NAMA" }, vm.Columns);
        Assert.Equal("Bima Contoh\nNama : 05/12/2011", vm.Rows[0]["NAMA"]);
        vm.CurrentSheetIndex = 0;

        // Undo massal: semua sheet kembali serentak, termasuk sheet aktif.
        vm.UndoLastPresetApply();
        Assert.False(vm.CanUndoPresetApply);
        Assert.Equal(new[] { "Nama", "Tanggal Lahir" }, vm.Columns);
        Assert.Equal("Alya Contoh", vm.Rows[0]["Nama"]);
        Assert.Equal("05/12/2011", vm.Rows[0]["Tanggal Lahir"]);

        vm.CurrentSheetIndex = 1;
        // Parser menormalkan alias header ("Tgl Lahir"→"Tanggal Lahir", "Nama
        // Lengkap"→"Nama"); urutan kolom tetap berbeda dan tetap dicocokkan.
        Assert.Equal(new[] { "Tanggal Lahir", "Nama" }, vm.Columns);
        Assert.Equal("Bima Contoh", vm.Rows[0]["Nama"]);
    }

    [AvaloniaFact]
    public async Task ApplyBlockedSheetAbortsEverythingAtomically()
    {
        using var appData = RadialTestAppData.Create();
        var root = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT")!;
        var source = CreateWorkbook(Path.Combine(root, "siswa-block.xlsx"));

        var vm = new MantraDataViewModel();
        vm.UseColumnPresetStore(new ColumnPresetStore(Path.Combine(root, "presets-block")));
        await vm.LoadFileByPathAsync(source);

        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        vm.RememberTransformSpecs(headers, new[] { NamaDataSpec(headers) });
        await vm.SaveColumnPresetAsync("Atomik");
        var preset = Assert.Single(vm.ColumnPresets);

        string? alert = null;
        vm.RequestAlertFunc = (title, message) => { alert = message; return Task.CompletedTask; };

        await vm.ApplyColumnPresetAsync(preset, new[] { "Kelas A", "Kelas C" });

        // Kelas C tidak punya kolom tanggal: seluruh penerapan dibatalkan.
        Assert.NotNull(alert);
        Assert.Contains("Kelas C", alert);
        Assert.False(vm.CanUndoPresetApply);
        Assert.Equal(new[] { "Nama", "Tanggal Lahir" }, vm.Columns);
        Assert.Equal("Alya Contoh", vm.Rows[0]["Nama"]);
    }

    [AvaloniaFact]
    public async Task SingleActiveSheetApplyUsesBuiltinUndo()
    {
        using var appData = RadialTestAppData.Create();
        var root = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT")!;
        var source = CreateWorkbook(Path.Combine(root, "siswa-single.xlsx"));

        var vm = new MantraDataViewModel();
        vm.UseColumnPresetStore(new ColumnPresetStore(Path.Combine(root, "presets-single")));
        await vm.LoadFileByPathAsync(source);

        var headers = new List<string> { "Nama", "Tanggal Lahir" };
        vm.RememberTransformSpecs(headers, new[] { NamaDataSpec(headers) });
        await vm.SaveColumnPresetAsync("Tunggal");
        var preset = Assert.Single(vm.ColumnPresets);

        await vm.ApplyColumnPresetAsync(preset, new[] { "Kelas A" });
        Assert.False(vm.CanUndoPresetApply); // undo bawaan yang berlaku
        Assert.Equal(new[] { "NAMA" }, vm.Columns);

        vm.Undo();
        Assert.Equal(new[] { "Nama", "Tanggal Lahir" }, vm.Columns);
        Assert.Equal("Alya Contoh", vm.Rows[0]["Nama"]);
    }
}
