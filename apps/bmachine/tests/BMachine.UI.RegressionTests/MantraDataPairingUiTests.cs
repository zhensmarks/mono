using System.Collections.Specialized;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Models.MantraData;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class MantraDataPairingUiTests
{
    [AvaloniaFact]
    public async Task ScanPairing_UpdatesRowsCountsAndFilters()
    {
        var root = Path.Combine(Path.GetTempPath(), "bm-pair-ui-" + Guid.NewGuid().ToString("N"));
        var photoDir = Path.Combine(root, "foto");
        var psdDir = Path.Combine(root, "psd");
        Directory.CreateDirectory(photoDir);
        Directory.CreateDirectory(psdDir);
        try
        {
            var budiPhoto = Path.Combine(photoDir, "Budi Santoso.jpg");
            var sitiPhoto = Path.Combine(photoDir, "Siti Aminah.jpg");
            var budiPsd = Path.Combine(psdDir, "Budi Santoso.psd");
            var sitiPsd = Path.Combine(psdDir, "Siti Aminah.psd");
            File.WriteAllBytes(budiPhoto, new byte[] { 1, 2, 3 });
            File.WriteAllBytes(sitiPhoto, new byte[] { 1, 2, 3 });
            File.WriteAllBytes(budiPsd, new byte[] { 4, 5, 6, 7 });

            var vm = new MantraDataViewModel(new FakeDatabase());
            vm.Columns.Add("Nama");
            var budi = new TableDataRow { RowNumber = 1, Values = new() { ["Nama"] = "Budi Santoso" } };
            var siti = new TableDataRow { RowNumber = 2, Values = new() { ["Nama"] = "Siti Aminah" } };
            vm.Rows.ReplaceAll(new[] { budi, siti });

            vm.MasterPsdFolderPath = psdDir;
            vm.PhotoFolderPath = photoDir;
            await vm.ScanPairingAsync();

            Assert.Equal(PairingRowState.Ready, budi.PairingState);
            Assert.True(budi.IsPairingRunnable);
            Assert.Equal(PairingRowState.MissingPsd, siti.PairingState);
            Assert.False(siti.IsPairingRunnable);
            Assert.Equal(1, vm.RunnableCount);
            Assert.Equal(1, vm.PsdMissingCount);

            vm.PhotoStatusFilter = "BISA_DIJALANKAN";
            Assert.Same(budi, Assert.Single(vm.FilteredRows));

            vm.PhotoStatusFilter = "PSD_HILANG";
            Assert.Same(siti, Assert.Single(vm.FilteredRows));

            vm.PhotoStatusFilter = "KEY_TIDAK_DIKENAL";
            Assert.Empty(vm.FilteredRows);

            // Manual PSD pick resolves the missing side and marks the row manual.
            File.WriteAllBytes(sitiPsd, new byte[] { 4, 5, 6, 8 });
            vm.SetManualPsdMatch(siti, sitiPsd);
            Assert.Equal(PairingRowState.Manual, siti.PairingState);
            Assert.True(siti.IsPairingRunnable);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
