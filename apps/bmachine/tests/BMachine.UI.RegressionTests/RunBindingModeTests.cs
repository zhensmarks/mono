using System.Xml.Linq;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Run.Text defaults to a two-way binding in Avalonia. A Run bound to a settable
/// property (e.g. CurrentVersion with StringFormat) writes the formatted text back
/// into the source, which raises PropertyChanged and re-formats it forever until the
/// stack overflows. Every bound Run must therefore be explicitly OneWay.
/// </summary>
public class RunBindingModeTests
{
    private static string ReadRepoFile(string relativePath)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "WORKSPACES.md")))
                return File.ReadAllText(Path.Combine(current.FullName, relativePath));
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the mono repository root from the test output directory.");
    }

    [Fact]
    public void EveryBoundRunIsExplicitlyOneWay()
    {
        var root = "apps/bmachine/src/BMachine.UI/Views";
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(ReadRepoRoot(root), "*.axaml", SearchOption.AllDirectories))
        {
            var document = XDocument.Parse(File.ReadAllText(file));
            foreach (var run in document.Descendants().Where(e => e.Name.LocalName == "Run"))
            {
                var text = run.Attribute("Text")?.Value;
                if (text is null || !text.Contains("{Binding", StringComparison.Ordinal)) continue;
                if (!text.Contains("Mode=OneWay", StringComparison.Ordinal))
                    offenders.Add($"{Path.GetFileName(file)}: {text}");
            }
        }

        Assert.Empty(offenders);
    }

    private static string ReadRepoRoot(string relativePath)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "WORKSPACES.md")))
                return Path.Combine(current.FullName, relativePath);
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the mono repository root from the test output directory.");
    }
}
