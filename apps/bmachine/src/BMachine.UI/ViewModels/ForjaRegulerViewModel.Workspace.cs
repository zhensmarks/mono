using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;

public partial class ForjaRegulerViewModel
{
    private readonly SemaphoreSlim _workspaceGate = new(1);
    private HashSet<string> _shortcutTargets = new(StringComparer.OrdinalIgnoreCase);
    private bool _activatingWorkspace;
    public bool IsRefreshingWorkingSet { get; private set; }
    [ObservableProperty] private string _workspaceNotice = "";

    [RelayCommand]
    private async Task RefreshWorkingSet()
    {
        if (_batch == null) return;
        await _workspaceGate.WaitAsync();
        try
        {
            var output = _batch.OutputBasePath;
            if (string.IsNullOrWhiteSpace(output)) return;
            // Snapshot completely before modifying session state. Failed/unreadable scans retain it.
            var found = await Task.Run(() => ReadOutputShortcuts(output, _batch.ResolveForjaShortcut));
            if (output != _batch.OutputBasePath) return;
            var selected = SelectedWorkingSchool?.Path;
            var manual = WorkingSet.Where(r => !_shortcutTargets.Contains(r.Path)).ToList();
            // Shortcut rows carry no month/marketing of their own: resolve them from the root
            // ancestry (inventory first) so the working set never shows blank metadata.
            var merged = found.Concat(manual.OrderBy(r => r.Sekolah, ForjaRegulerInventory.NaturalOrder))
                .DistinctBy(r => r.Path, StringComparer.OrdinalIgnoreCase).Select(EnrichSession).Take(20).ToList();
            IsRefreshingWorkingSet = true;
            try
            {
                if (!WorkingSet.SequenceEqual(merged))
                {
                    WorkingSet.Clear(); foreach (var row in merged) WorkingSet.Add(row);
                }
                _shortcutTargets = found.Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                SelectedWorkingSchool = WorkingSet.FirstOrDefault(r => r.Path.Equals(selected, StringComparison.OrdinalIgnoreCase));
            }
            finally { IsRefreshingWorkingSet = false; }
            WorkspaceNotice = FormatLocalized("workflowmsg.forja.workspaceCount", "Manage: {0} schools", WorkingSet.Count);
        }
        catch (Exception e) { WorkspaceNotice = string.Format(global::BMachine.UI.Services.LocalizationRuntime.Current?.GetString("workflowmsg.forja.workspaceOutputUnreadable", "Output could not be read; the previous list was kept: {0}") ?? "Output tidak terbaca; daftar lama dipertahankan: {0}", e.Message); }
        finally { _workspaceGate.Release(); }
    }

    public static List<ForjaSchoolRow> ReadOutputShortcuts(string output, Func<string, string?> resolve)
    {
        if (!System.IO.Path.IsPathFullyQualified(output))
            throw new IOException(LocalizationRuntime.Current?.GetString("workflowmsg.forja.outputMustBeAbsolute", "Output path must be absolute") ?? "Output path must be absolute");
        var files = Directory.GetFiles(output); // deliberately throws, unlike inventory's forgiving scanner
        var found = new List<(ForjaSchoolRow Row, DateTime Stamp)>();
        foreach (var file in files.Where(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)))
        {
            var target = resolve(file);
            if (string.IsNullOrWhiteSpace(target) || !System.IO.Path.IsPathFullyQualified(target)) continue;
            var full = System.IO.Path.GetFullPath(target).TrimEnd(System.IO.Path.DirectorySeparatorChar);
            if (!Directory.Exists(full)) continue;
            // Enumerate to distinguish accessible directory from an unreadable target.
            Directory.GetFileSystemEntries(full);
            var info = new FileInfo(file);
            found.Add((new ForjaSchoolRow("", "", System.IO.Path.GetFileNameWithoutExtension(file), full), info.CreationTimeUtc));
        }
        return found.OrderBy(x => x.Stamp).ThenBy(x => x.Row.Sekolah, ForjaRegulerInventory.NaturalOrder)
            .Select(x => x.Row).DistinctBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void ActivateWorkingSchool(ForjaSchoolRow row)
    {
        if (_batch == null || IsRefreshingWorkingSet || _activatingWorkspace) return;
        _activatingWorkspace = true;
        try
        {
            if (!Directory.Exists(row.Path)) throw new IOException(FormatLocalized("workflowmsg.forja.schoolMissing", "School folder not found: {0}", row.Path));
            Directory.GetFileSystemEntries(row.Path);
            var source = ForjaRegulerInventory.ResolvePilihan(row.Path, _batch.ResolveForjaShortcut) ?? row.Path;
            Directory.GetFileSystemEntries(source);
            var output = _shortcutTargets.Contains(row.Path) ? row.Path : ForjaRegulerInventory.PredictOutput(_batch.OutputBasePath, source);
            if (Directory.Exists(output)) Directory.GetFileSystemEntries(output);
            if (_batch.SourceFolders.FirstOrDefault()?.SourcePath != source) _batch.OpenForjaSchool(source, row.Sekolah);
            if (_batch.SourceFolders.FirstOrDefault() is { } root && root.OutputPath != output)
            {
                root.OutputPath = output;
                root.SetupOutputWatcher();
            }
            // Keep shortcut identity rather than replacing it with resolved PILIHAN.
            IsRefreshingWorkingSet = true;
            SelectedWorkingSchool = WorkingSet.FirstOrDefault(r => r.Path.Equals(row.Path, StringComparison.OrdinalIgnoreCase)) ?? row;
            IsRefreshingWorkingSet = false;
            WorkspaceNotice = FormatLocalized("workflowmsg.forja.schoolOpened", "Opened regular folder: {0}", row.Sekolah);
        }
        catch (Exception e) { WorkspaceNotice = string.Format(global::BMachine.UI.Services.LocalizationRuntime.Current?.GetString("workflowmsg.forja.workspaceSchoolNotOpened", "School could not be opened; the previous workspace was kept: {0}") ?? "Sekolah tidak dibuka; workspace lama dipertahankan: {0}", e.Message); }
        finally { IsRefreshingWorkingSet = false; _activatingWorkspace = false; }
    }
}
