using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using BMachine.UI.Services.MantraData;
using ClosedXML.Excel;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Focused test Simpan ke DATER (Mantra Data): multi-sheet, suffix -DATER,
/// tipe/format Excel sel tidak-ubah dipertahankan, fallback nama bernomor saat
/// target terkunci, dan file sumber tidak pernah berubah.
/// </summary>
public class MantraDataDaterSaveTests
{
    private static string MakeTempDir(string prefix)
    {
        var dir = Path.Combine(Path.GetTempPath(), prefix + "_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Sumber 2 sheet: Data (dengan tanggal dd/mm/yyyy) dan Kelas 2.</summary>
    private static string WriteSourceWorkbook(string dir, string fileName)
    {
        var path = Path.Combine(dir, fileName);
        using var wb = new XLWorkbook();

        var ws1 = wb.Worksheets.Add("Data");
        ws1.Cell(1, 1).Value = "No";
        ws1.Cell(1, 2).Value = "Nama";
        ws1.Cell(1, 3).Value = "Tanggal Lahir";
        ws1.Cell(2, 1).Value = 1;
        ws1.Cell(2, 2).Value = "AHMAD FAIZ";
        var dateCell = ws1.Cell(2, 3);
        dateCell.Value = new DateTime(2005, 3, 4);
        dateCell.Style.NumberFormat.Format = "dd/mm/yyyy";
        ws1.Cell(3, 1).Value = 2;
        ws1.Cell(3, 2).Value = "BUDI SANTOSO";
        var dateCell2 = ws1.Cell(3, 3);
        dateCell2.Value = new DateTime(2006, 12, 31);
        dateCell2.Style.NumberFormat.Format = "dd/mm/yyyy";

        var ws2 = wb.Worksheets.Add("Kelas 2");
        ws2.Cell(1, 1).Value = "No";
        ws2.Cell(1, 2).Value = "Nama";
        ws2.Cell(2, 1).Value = 1;
        ws2.Cell(2, 2).Value = "CITRA LESTARI";
        ws2.Cell(3, 1).Value = 2;
        ws2.Cell(3, 2).Value = "DEDI KURNIAWAN";

        wb.SaveAs(path);
        return path;
    }

    private static (ExcelParserService Service, System.Collections.Generic.List<SheetResult> Sheets) Load(string path)
    {
        var service = new ExcelParserService();
        service.LoadExcel(path);
        return (service, service.GetAllSheets().ToList());
    }

    [Fact]
    public void SaveToDater_WritesAllSheets_WithDaterSuffix_InDaterFolder()
    {
        var dir = MakeTempDir("dater_multi");
        try
        {
            var source = WriteSourceWorkbook(dir, "Siswa Kelas 1.xlsx");
            var (_, sheets) = Load(source);

            var outPath = new ExcelParserService().SaveToDater(source, sheets);

            Assert.Equal(Path.Combine(dir, "DATER", "Siswa Kelas 1-DATER.xlsx"), outPath);
            Assert.True(File.Exists(outPath));

            using var wb = new XLWorkbook(outPath);
            Assert.Equal(2, wb.Worksheets.Count);
            Assert.Equal("Data", wb.Worksheet(1).Name);
            Assert.Equal("Kelas 2", wb.Worksheet(2).Name);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SaveToDater_PreservesExcelTypeAndFormat_ForUnchangedCells()
    {
        var dir = MakeTempDir("dater_type");
        try
        {
            var source = WriteSourceWorkbook(dir, "Data Siswa.xlsx");
            var (_, sheets) = Load(source);

            var outPath = new ExcelParserService().SaveToDater(source, sheets);

            using var wb = new XLWorkbook(outPath);
            var ws = wb.Worksheet("Data");
            var dateCell = ws.Cell(2, 3); // AHMAD FAIZ, tidak diubah
            Assert.Equal(XLDataType.DateTime, dateCell.DataType);
            Assert.Equal(new DateTime(2005, 3, 4), dateCell.GetDateTime());
            Assert.Equal("dd/mm/yyyy", dateCell.Style.NumberFormat.Format);

            var numberCell = ws.Cell(2, 1); // No = 1, tetap angka
            Assert.Equal(XLDataType.Number, numberCell.DataType);
            Assert.Equal(1d, numberCell.GetDouble());

            var ws2 = wb.Worksheet("Kelas 2");
            Assert.Equal("CITRA LESTARI", ws2.Cell(2, 2).GetString());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SaveToDater_EditedCell_WrittenAsText_UnchangedNeighborsKeepType()
    {
        var dir = MakeTempDir("dater_edit");
        try
        {
            var source = WriteSourceWorkbook(dir, "Data Siswa.xlsx");
            var (service, sheets) = Load(source);

            // Edit satu sel di sheet Data: nama baris pertama.
            var dataSheet = sheets.Single(s => s.Name == "Data");
            var targetRow = dataSheet.Rows.First(r => r.Values.TryGetValue("Nama", out var v) && v == "AHMAD FAIZ");
            targetRow["Nama"] = "AHMAD F CHANGED";

            var outPath = service.SaveToDater(source, sheets);

            using var wb = new XLWorkbook(outPath);
            var ws = wb.Worksheet("Data");
            Assert.Equal("AHMAD F CHANGED", ws.Cell(2, 2).GetString());
            Assert.Equal(XLDataType.Text, ws.Cell(2, 2).DataType);

            // Sel tetangga yang tidak diubah tetap tipe aslinya.
            Assert.Equal(XLDataType.DateTime, ws.Cell(2, 3).DataType);
            Assert.Equal(new DateTime(2005, 3, 4), ws.Cell(2, 3).GetDateTime());
            // Baris lain yang tidak disentuh juga tetap tanggal.
            Assert.Equal(XLDataType.DateTime, ws.Cell(3, 3).DataType);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SaveToDater_LockedTarget_FallsBackToNumberedName()
    {
        var dir = MakeTempDir("dater_lock");
        try
        {
            var source = WriteSourceWorkbook(dir, "Siswa Kelas 1.xlsx");
            var (_, sheets) = Load(source);

            var daterDir = Path.Combine(dir, "DATER");
            Directory.CreateDirectory(daterDir);
            var primary = Path.Combine(daterDir, "Siswa Kelas 1-DATER.xlsx");
            File.WriteAllText(primary, "PENANDA FILE LAMA");
            using (var lockStream = new FileStream(primary, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var outPath = new ExcelParserService().SaveToDater(source, sheets);

                Assert.Equal(Path.Combine(daterDir, "Siswa Kelas 1-DATER (2).xlsx"), outPath);
                Assert.True(File.Exists(outPath));
            }
            // Lock sudah dilepas: isi file utama tidak pernah ditimpa.
            Assert.Equal("PENANDA FILE LAMA", File.ReadAllText(primary));

            using var wb = new XLWorkbook(Path.Combine(daterDir, "Siswa Kelas 1-DATER (2).xlsx"));
            Assert.Equal(2, wb.Worksheets.Count);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SaveToDater_NeverModifiesSourceFile()
    {
        var dir = MakeTempDir("dater_src");
        try
        {
            var source = WriteSourceWorkbook(dir, "Data Siswa.xlsx");
            var before = File.ReadAllBytes(source);
            var (_, sheets) = Load(source);

            var outPath = new ExcelParserService().SaveToDater(source, sheets);
            var after = File.ReadAllBytes(source);

            Assert.Equal(Convert.ToHexString(SHA256.HashData(before)), Convert.ToHexString(SHA256.HashData(after)));
            Assert.True(File.Exists(outPath));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void GetDaterCandidatePath_NumberingIsPredictable()
    {
        var dir = MakeTempDir("dater_path");
        try
        {
            var source = Path.Combine(dir, "Kelas 3.xlsx");
            File.WriteAllText(source, "x");
            Assert.Equal(Path.Combine(dir, "DATER", "Kelas 3-DATER.xlsx"),
                ExcelParserService.GetDaterCandidatePath(source, 0));
            Assert.Equal(Path.Combine(dir, "DATER", "Kelas 3-DATER (2).xlsx"),
                ExcelParserService.GetDaterCandidatePath(source, 1));
            Assert.Equal(Path.Combine(dir, "DATER", "Kelas 3-DATER (3).xlsx"),
                ExcelParserService.GetDaterCandidatePath(source, 2));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
