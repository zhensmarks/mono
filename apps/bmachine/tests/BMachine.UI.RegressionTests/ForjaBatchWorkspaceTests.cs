using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

[CollectionDefinition("Forja COM workspace", DisableParallelization = true)]
public sealed class ForjaComWorkspaceCollection { }

[Collection("Forja COM workspace")]
public class ForjaBatchWorkspaceTests
{
    [AvaloniaFact]
    public async Task OutputShortcutDropdownSwitchesRealTreesAndRetainsOnUnreadableRoot()
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("TMPDIR")!, "forja-dropdown-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var batch = new BMachine.UI.ViewModels.BatchViewModel(new FakeDatabase(), null, new FakePlatformService());
        try
        {
            await batch.Regular.InitializationTask;
            var output = Path.Combine(dir, "output"); Directory.CreateDirectory(output);
            var source = Path.Combine(dir, "02 AGUSTUS 2026", "SD FIXTURE", "PILIHIN"); Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "source.jpg"), "fixture");
            var schoolOutput = Path.Combine(output, "02 AGUSTUS 2026", "SD FIXTURE"); Directory.CreateDirectory(schoolOutput);
            File.WriteAllText(Path.Combine(schoolOutput, "master.psd"), "fixture");
            CreateShortcut(Path.Combine(schoolOutput, "PILIHIN.lnk"), source);
            CreateShortcut(Path.Combine(output, "SD FIXTURE.lnk"), schoolOutput);
            var secondOutput = Path.Combine(output, "SD SECOND"); Directory.CreateDirectory(secondOutput);
            var secondSource = Path.Combine(dir, "SD SECOND", "PILIHAN"); Directory.CreateDirectory(secondSource);
            CreateShortcut(Path.Combine(secondOutput, "PILIHAN.lnk"), secondSource);
            var secondLink = Path.Combine(output, "SD SECOND.lnk"); CreateShortcut(secondLink, secondOutput);
            File.SetCreationTimeUtc(Path.Combine(output, "SD FIXTURE.lnk"), DateTime.UtcNow.AddMinutes(-2));
            File.SetCreationTimeUtc(secondLink, DateTime.UtcNow.AddMinutes(-1));
            batch.OutputBasePath = output;
            await batch.Regular.RefreshWorkingSetCommand.ExecuteAsync(null);
            Assert.Equal(new[] { "SD FIXTURE", "SD SECOND" }, batch.Regular.WorkingSet.Select(x => x.Sekolah));
            var row = batch.Regular.WorkingSet[0];
            Assert.Equal("SD FIXTURE", row.Sekolah);
            var activated = false; batch.ForjaWorkspaceActivated += () => activated = true;
            batch.Regular.ActivateWorkingSchool(row);
            var root = Assert.Single(batch.SourceFolders);
            Assert.True(activated);
            Assert.Equal(source, root.SourcePath);
            Assert.Equal(schoolOutput, root.OutputPath);
            Assert.Same(root, batch.SelectedBatchItem);
            Assert.NotNull(root.OutputRoot);
            await batch.Regular.RefreshWorkingSetCommand.ExecuteAsync(null);
            Assert.Equal(row.Path, batch.Regular.SelectedWorkingSchool!.Path);
            Assert.Same(root, batch.SourceFolders[0]);
            batch.Regular.ActivateWorkingSchool(batch.Regular.WorkingSet[1]);
            Assert.Equal(secondSource, Assert.Single(batch.SourceFolders).SourcePath);
            Assert.Equal(secondOutput, batch.SourceFolders[0].OutputPath);
            batch.Regular.ActivateWorkingSchool(row);
            root = batch.SourceFolders[0];
            batch.OutputBasePath = Path.Combine(dir, "not-readable");
            await batch.Regular.RefreshWorkingSetCommand.ExecuteAsync(null);
            Assert.Equal(2, batch.Regular.WorkingSet.Count);
            Assert.False(string.IsNullOrWhiteSpace(batch.Regular.WorkspaceNotice));
            Assert.Same(root, batch.SourceFolders[0]);
            batch.OutputBasePath = output;
            File.Delete(Path.Combine(output, "SD FIXTURE.lnk"));
            File.Delete(secondLink);
            await batch.Regular.RefreshWorkingSetCommand.ExecuteAsync(null);
            Assert.Empty(batch.Regular.WorkingSet);
            Assert.True(File.Exists(Path.Combine(schoolOutput, "master.psd")));
        }
        finally { foreach (var root in batch.SourceFolders) root.Dispose(); Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public async Task TypoPilihanDragUsesSameOutputAsRegular()
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("TMPDIR")!, "forja-typo-" + Guid.NewGuid());
        var source = Path.Combine(dir, "02 AGUSTUS 2026", "SD TEST", "PILIHIN"); Directory.CreateDirectory(source);
        var batch = new BMachine.UI.ViewModels.BatchViewModel(new FakeDatabase(), null, new FakePlatformService());
        try
        {
            await batch.Regular.InitializationTask;
            batch.OutputBasePath = Path.Combine(dir, "output");
            batch.AddFolders([source]);
            var dragged = Assert.Single(batch.SourceFolders);
            var output = dragged.OutputPath;
            batch.Regular.OpenSchoolCommand.Execute(new BMachine.UI.Services.ForjaSchoolRow("", "", "SD TEST", Directory.GetParent(source)!.FullName));
            Assert.Equal(output, Assert.Single(batch.SourceFolders).OutputPath);
            Assert.Equal("SD TEST", batch.SourceFolders[0].DisplayName);
        }
        finally { foreach (var root in batch.SourceFolders) root.Dispose(); Directory.Delete(dir, true); }
    }

    private static void CreateShortcut(string path, string target)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell")!;
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic shortcut = shell.CreateShortcut(path);
        shortcut.TargetPath = target; shortcut.Save();
        System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
        System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
    }

    [AvaloniaFact]
    public void BatchContainsProcessingWorkspaceNotRegularInventory()
    {
        var view = new DashboardView();
        var drop = view.FindControl<Border>("BatchDropZone")!;
        Assert.DoesNotContain(drop.Parent!.GetLogicalDescendants(), c => c is ForjaRegulerView);
        Assert.NotNull(drop);
        var picker = view.FindControl<ComboBox>("BatchSchoolPicker")!;
        Assert.NotNull(picker);
        Assert.Equal(0, Grid.GetRow((Avalonia.Controls.Control)picker.Parent!));
        Assert.Equal(1, Grid.GetColumn((Avalonia.Controls.Control)picker.Parent!));
        Assert.Equal(1, Grid.GetRow(drop));
        Assert.Same(view.FindControl<Border>("BatchFooter"), picker.Parent!.Parent!.Parent);
        var regular = new ForjaRegulerView();
        Assert.DoesNotContain(regular.GetLogicalDescendants().OfType<Button>(), b => b.Content?.ToString() == "KELOLA");
        Assert.Empty(regular.GetLogicalDescendants().OfType<TreeView>());
        Assert.DoesNotContain(regular.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "FORJA REGULER");
        Assert.Null(regular.FindControl<Button>("OriginalExplorerButton"));
    }
}
