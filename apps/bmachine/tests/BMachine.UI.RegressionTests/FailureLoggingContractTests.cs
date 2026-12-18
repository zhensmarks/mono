using System.Reflection;
using Xunit;

namespace BMachine.UI.RegressionTests;

[CollectionDefinition("FailureLogging", DisableParallelization = true)]
public sealed class FailureLoggingCollection { }

[Collection("FailureLogging")]
public class FailureLoggingContractTests
{
    [Fact]
    public void DurableWriterWritesOnlyConstantContextAndExceptionType()
    {
        var type = typeof(BMachine.Core.Platform.WindowsPlatformService).Assembly
            .GetType("BMachine.Core.Diagnostics.FailureDiagnostics");
        Assert.NotNull(type);
        var method = type.GetMethod("TryWrite", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        var previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        var testRoot = Environment.GetEnvironmentVariable("BMACHINE_K3_TEST_ROOT") ?? Path.Combine(AppContext.BaseDirectory, "k3-disposable-tests");
        var root = Path.Combine(testRoot, "k3-emission-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        try
        {
            var path = Path.Combine(root, "BMachine", ".logs", "debug.log");
            method.Invoke(null, new object[] { "ERROR", "K3Fixture", "WriteContract", new InvalidOperationException("PRIVATE_TOKEN_AND_PATH") });
            var lines = File.ReadAllLines(path);
            Assert.Contains("[ERROR] K3Fixture.WriteContract: InvalidOperationException", lines);
            Assert.DoesNotContain(lines, line => line.Contains("PRIVATE_TOKEN_AND_PATH"));
        }
        finally
        {
            var evidenceRoot = Environment.GetEnvironmentVariable("BMACHINE_K3_EVIDENCE_ROOT");
            if (!string.IsNullOrEmpty(evidenceRoot) && File.Exists(Path.Combine(root, "BMachine", ".logs", "debug.log")))
            {
                Directory.CreateDirectory(evidenceRoot);
                File.Copy(Path.Combine(root, "BMachine", ".logs", "debug.log"), Path.Combine(evidenceRoot, $"debug-{Guid.NewGuid():N}.log"));
            }
            Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", previous);
            Directory.Delete(root, true);
        }
    }
}
