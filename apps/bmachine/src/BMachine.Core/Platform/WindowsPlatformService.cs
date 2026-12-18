using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace BMachine.Core.Platform;

public class WindowsPlatformService : IPlatformService
{
    // Recycle Bin via Shell API (cross-version Windows)
    private const int FO_DELETE = 0x0003;
    private const int FOF_ALLOWUNDO = 0x0040;
    private const int FOF_SILENT = 0x0044; // No progress UI, allow undo

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref ShFileOpStruct lpFileOp);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public int wFunc;
        public string pFrom;
        public string pTo;
        public short fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string lpszProgressTitle;
    }
    public void RevealFileInExplorer(string filePath)
    {
        Process.Start("explorer", $"/select,\"{filePath}\"");
    }

    public void OpenFolder(string folderPath)
    {
        Process.Start("explorer", folderPath);
    }

    public void OpenDateTimeSettings()
    {
        Process.Start(new ProcessStartInfo("ms-settings:dateandtime") { UseShellExecute = true });
    }

    public void OpenUrl(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    public IEnumerable<string> GetPhotoshopSearchPaths()
    {
        return new[]
        {
            @"C:\Program Files\Adobe\Adobe Photoshop 2024\Photoshop.exe",
            @"C:\Program Files\Adobe\Adobe Photoshop 2023\Photoshop.exe",
            @"C:\Program Files\Adobe\Adobe Photoshop 2022\Photoshop.exe",
            @"C:\Program Files\Adobe\Adobe Photoshop 2021\Photoshop.exe",
            @"C:\Program Files\Adobe\Adobe Photoshop 2020\Photoshop.exe"
        };
    }

    public void RunPythonScript(string scriptPath, bool gui)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = scriptPath,
            UseShellExecute = true // Let OS handle .pyw -> pythonw or .py -> python
        };
        Process.Start(startInfo);
    }

    public async Task RunPythonScriptAsync(
        string scriptPath, 
        IEnumerable<string> args, 
        Dictionary<string, string>? envVars = null, 
        Action<string>? onOutput = null, 
        Action<string>? onError = null,
        CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "python", // Assume python is in PATH
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = System.IO.Path.GetDirectoryName(scriptPath) ?? ""
        };

        if (envVars != null)
        {
            foreach (var kvp in envVars)
            {
                startInfo.EnvironmentVariables[kvp.Key] = kvp.Value;
            }
        }
        
        // Ensure UTF-8
        startInfo.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

        // Add script path as first argument (if calling python executable)
        // Wait, current logic in BatchViewModel passes script via `args`? 
        // No, BatchVM calls `RunPythonProcess(args)` where args usually include the script.
        // But here we accept `scriptPath`. So we should prepend it.
        // Wait, `scriptPath` IS the script file.
        // So we run: python "scriptPath" arg1 arg2 ...
        
        // Add script path first
        startInfo.ArgumentList.Add(scriptPath);

        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = startInfo };
        
        process.OutputDataReceived += (s, e) => { if (e.Data != null) onOutput?.Invoke(e.Data); };
        process.ErrorDataReceived += (s, e) => { if (e.Data != null) onError?.Invoke(e.Data); };

        process.Start();
        // Batch python jangan menyaingi Photoshop/editor yang sedang dipakai user.
        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await process.WaitForExitAsync(cancellationToken);
    }

    public void RunJsxInPhotoshop(string jsxPath, string photoshopPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = photoshopPath,
            Arguments = $"-r \"{jsxPath}\"",
            UseShellExecute = false
        };
        Process.Start(startInfo);
    }

    public string GetAppDataDirectory()
    {
        // Dev runs can isolate settings/database without changing daily-use data.
        var appData = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        if (string.IsNullOrWhiteSpace(appData))
            appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var path = System.IO.Path.Combine(appData, "BMachine");
        if (!System.IO.Directory.Exists(path))
        {
            System.IO.Directory.CreateDirectory(path);
        }
        return path;
    }

    public void OpenWithDefaultApp(string fileOrFolderPath)
    {
        Process.Start(new ProcessStartInfo(fileOrFolderPath) { UseShellExecute = true });
    }

    public void OpenWithDialog(string filePath)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "rundll32.exe",
                Arguments = $"shell32.dll,OpenAs_RunDLL \"{filePath}\"",
                UseShellExecute = false
            });
        }
        catch (System.Exception failure){ BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "WindowsPlatformService", "OpenWithDialog", failure); }
    }

    public bool MoveToRecycleBin(string fileOrFolderPath)
    {
        if (string.IsNullOrEmpty(fileOrFolderPath) || (!System.IO.File.Exists(fileOrFolderPath) && !System.IO.Directory.Exists(fileOrFolderPath)))
            return false;
        // Double-null terminated path for SHFileOperation (marshaler adds one \0, we add one)
        var pFrom = fileOrFolderPath + "\0";
        var op = new ShFileOpStruct
        {
            wFunc = FO_DELETE,
            pFrom = pFrom,
            fFlags = FOF_SILENT,
            lpszProgressTitle = ""
        };
        int result = SHFileOperation(ref op);
        return result == 0;
    }

    public string SilencePhotoshopWarnings(string photoshopPath)
    {
        try
        {
            var appdata = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var adobeDir = Path.Combine(appdata, "Adobe");
            if (!Directory.Exists(adobeDir))
                return "Adobe folder not found. Is Photoshop installed?";

            var psFolders = Directory.GetDirectories(adobeDir, "Adobe Photoshop * Settings", SearchOption.TopDirectoryOnly);
            if (psFolders.Length == 0)
                return "Photoshop settings folder not found. Open Photoshop once first.";

            int updated = 0;
            foreach (var folder in psFolders)
            {
                WriteWarnRunningScripts(Path.Combine(folder, "PSUserConfig.txt"));
                updated++;
            }
            return $"Done! Updated {updated} settings folder(s). Restart Photoshop to apply.";
        }
        catch (Exception ex) { return $"Error: {ex.Message}"; }
    }

    public bool IsExecutableValid(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        return File.Exists(path);
    }

    private static void WriteWarnRunningScripts(string configFile)
    {
        const string key = "WarnRunningScripts";
        const string entry = "WarnRunningScripts 0";
        if (File.Exists(configFile))
        {
            var lines = File.ReadAllLines(configFile).ToList();
            int idx = lines.FindIndex(l => l.TrimStart().StartsWith(key, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) lines[idx] = entry; else lines.Add(entry);
            File.WriteAllLines(configFile, lines);
        }
        else
        {
            File.WriteAllText(configFile, entry + Environment.NewLine);
        }
    }
}
