using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using BMachine.UI.ViewModels;
using ClosedXML.Excel;
using Xunit;

namespace BMachine.UI.RegressionTests;

[Collection(RadialTestAppData.CollectionName)]
public sealed class MantraDataSessionPortTests
{
    [AvaloniaFact]
    public async Task EditorSaveIncludesEditsOnBothSheetsAndLeavesSourceAlone()
    {
        using var appData = RadialTestAppData.Create();
        var root = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT")!;
        var source = Path.Combine(root, "siswa.xlsx");
        using (var input = new XLWorkbook())
        {
            foreach (var name in new[] { "Kelas A", "Kelas B" })
            {
                var sheet = input.AddWorksheet(name);
                sheet.Cell("A1").Value = "Nama";
                sheet.Cell("B1").Value = "Tanggal Lahir";
                sheet.Cell("A2").Value = "Nama Contoh " + name;
                sheet.Cell("B2").Value = new DateTime(2011, 12, 5);
                sheet.Cell("B2").Style.DateFormat.Format = "dd/mm/yyyy";
            }
            input.SaveAs(source);
        }
        var before = File.ReadAllBytes(source);
        var vm = new MantraDataViewModel();
        await vm.LoadFileByPathAsync(source);
        Assert.Equal(new[] { "Kelas A", "Kelas B" }, vm.SheetNames);
        var nameColumn = vm.Columns.First(column => column.Equals("Nama", StringComparison.OrdinalIgnoreCase));
        vm.Rows[0][nameColumn] = "A Edit";
        vm.CurrentSheetIndex = 1;
        vm.Rows[0][nameColumn] = "B Edit";
        await vm.ExportDaterAsync();
        using var saved = new XLWorkbook(Path.Combine(root, "DATER", "siswa-DATER.xlsx"));
        Assert.Equal(new[] { "Kelas A", "Kelas B" }, saved.Worksheets.Select(sheet => sheet.Name));
        Assert.Equal("A Edit", saved.Worksheet(1).Cell("A2").GetString());
        Assert.Equal("B Edit", saved.Worksheet(2).Cell("A2").GetString());
        Assert.Equal(XLDataType.DateTime, saved.Worksheet(2).Cell("B2").DataType);
        Assert.Equal(before, File.ReadAllBytes(source));
    }
}
