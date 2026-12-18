using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

public partial class BatchViewModel
{
    // One instance owned by BATCH and shared by both list hosts.
    public ForjaRegulerViewModel Regular { get; private set; } = null!;

    public event Action? ForjaWorkspaceActivated;

    public string? ResolveForjaShortcut(string path)
    {
        object? shell = null, shortcut = null;
        try
        {
            if (!OperatingSystem.IsWindows() || !File.Exists(path) || !Path.IsPathFullyQualified(path)
                || !path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            shell = Activator.CreateInstance(type);
            shortcut = ((dynamic)shell!).CreateShortcut(Path.GetFullPath(path));
            string target = ((dynamic)shortcut).TargetPath;
            return Path.IsPathFullyQualified(target) && Directory.Exists(target) ? Path.GetFullPath(target) : null;
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "BatchViewModel", "ResolveForjaShortcut", failure);  return null; }
        finally
        {
            if (shortcut != null && System.Runtime.InteropServices.Marshal.IsComObject(shortcut)) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
            if (shell != null && System.Runtime.InteropServices.Marshal.IsComObject(shell)) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    public void OpenForjaSchool(string source, string school)
    {
        var output = ForjaRegulerInventory.PredictOutput(OutputBasePath, source);
        try
        {
            Directory.GetFileSystemEntries(source);
            if (Directory.Exists(output)) Directory.GetFileSystemEntries(output);
        }
        catch (Exception e) { Regular.WorkspaceNotice = "Workspace lama dipertahankan: " + e.Message; return; }
        AddFolders([source]); // existing source/output watchers, tree selections and processing flows
        if (SourceFolders.FirstOrDefault() is not { } root) return;
        root.DisplayName = root.OutputHeader = school;
        root.OutputPath = output;
        root.SetupOutputWatcher();
        SelectedBatchItem = root;
        UpdateRootRowVisibility();
        ForjaWorkspaceActivated?.Invoke();
    }
}
