using BMachine.UI.Services.MantraData;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class DuxRenderServiceTests
{
    [Fact]
    public async Task RenderAsync_InvokesBundledHelper_AndProducesJpgAndLayeredPsd()
    {
        var master = @"D:\#DATA ABENG\MASTER\PLAKAT\WISUDA\PLW-001.psd";
        var photo = @"D:\#DATA ABENG\DUX\_internal\assets\front.png";
        if (!File.Exists(master) || !File.Exists(photo))
            return; // sample assets are workstation-local; helper self-test covers CI

        var service = new DuxRenderService();
        Assert.True(service.IsAvailable, $"helper={service.ScriptPath}");
        Assert.Contains("BMachine.UI.dux_render.py", typeof(DuxRenderService).Assembly.GetManifestResourceNames());
        var dir = Path.Combine(Path.GetTempPath(), "bm-dux-svc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var result = await service.RenderAsync(new DuxRenderRequest
            {
                MasterPath = master,
                PhotoPath = photo,
                Columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["NAMA"] = "Budi Santoso",
                    ["2025 - 2026"] = "2026 - 2027"
                },
                ColumnOrder = new List<string> { "NAMA", "2025 - 2026" },
                OutputDirectory = dir,
                BaseName = "plw-service-test",
                Overwrite = false
            });

            Assert.True(result.Ok, result.Error + " | " + result.Reason);
            var file = Assert.Single(result.Files);
            Assert.True(File.Exists(file), file);
            Assert.True(new FileInfo(file).Length > 10_000, $"unexpectedly small JPG: {new FileInfo(file).Length}");
            Assert.True(result.PsdVerified, "layered PSD not verified by helper: " + result.Reason);
            Assert.True(File.Exists(result.PsdPath), result.PsdPath);
            Assert.True(new FileInfo(result.PsdPath).Length > 100_000, $"unexpectedly small PSD: {new FileInfo(result.PsdPath).Length}");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
