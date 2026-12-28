namespace BMachine.UI.Services;

/// <summary>Explicit, isolated QA startup only; never inferred from an environment variable alone.</summary>
public sealed class QaStartupOptions
{
    private QaStartupOptions(bool enabled) => IsEnabled = enabled;
    public bool IsEnabled { get; }
    public bool ShowActivated => !IsEnabled;
    public bool AllowExternalIntegrations => !IsEnabled;
    public bool CheckForUpdates => !IsEnabled;
    public static QaStartupOptions Production { get; } = new(false);

    /// <summary>Keep QA windows out of Windows' automatic foreground handoff.</summary>
    public (uint style, uint exStyle) GetWindowStyles(uint style, uint exStyle) =>
        (style, IsEnabled ? exStyle | 0x08000000u : exStyle); // WS_EX_NOACTIVATE

    public void ConfigureWindow(Avalonia.Controls.Window window)
    {
        if (!IsEnabled) return;
        window.ShowActivated = false;
        // Avalonia 11.3.22 ShowActivated controls Show(), not OS foreground
        // handoff. Its supported callback reapplies styles before showing
        // and whenever decorations/taskbar properties change.
        Avalonia.Controls.Win32Properties.AddWindowStylesCallback(window, GetWindowStyles);
    }

    public static QaStartupOptions Parse(string[]? args, string? appDataRoot)
    {
        bool requested = args?.Contains("--qa-settings-appearance", StringComparer.Ordinal) == true;
        if (!requested) return Production;
        if (string.IsNullOrWhiteSpace(appDataRoot))
            throw new InvalidOperationException("QA startup requires a nonempty BMACHINE_APPDATA_ROOT.");

        try
        {
            var root = CanonicalRoot(appDataRoot);
            var dailyRoot = CanonicalRoot(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            var dataFolder = CanonicalRoot(Path.Combine(root, "BMachine"));
            var dailyDataFolder = CanonicalRoot(Path.Combine(dailyRoot, "BMachine"));
            if (SamePath(root, dailyRoot) || Overlaps(root, dailyDataFolder) || Overlaps(dataFolder, dailyDataFolder))
                throw new InvalidOperationException("QA startup requires a root isolated from daily BMachine data.");
            return new(true);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or
                                   UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Fail closed without echoing paths or continuing with production settings.
            throw new InvalidOperationException("QA startup could not verify BMACHINE_APPDATA_ROOT isolation.", ex);
        }
    }

    private static string CanonicalRoot(string path)
    {
        // Relative/drive-relative paths, device/UNC aliases, short names and Win32
        // trimmed components cannot be compared reliably with the daily root.
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("QA root must be an unambiguous absolute local path.");
        foreach (var component in path.Replace('\\', '/').Split('/'))
        {
            if (component is "" or "." or "..") continue;
            var deviceName = component.Split('.')[0];
            if (deviceName.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                deviceName.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                deviceName.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                deviceName.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
                (deviceName.Length == 4 &&
                 (deviceName.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                  deviceName.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
                 "123456789¹²³".Contains(deviceName[3])))
                throw new ArgumentException("QA root contains a reserved device name.");
            if (component.EndsWith(' ') || component.EndsWith('.') || component.Contains('~') ||
                component.Any(c => c < ' ' || c is '<' or '>' or '"' or '|' or '?' or '*') ||
                (component.Contains(':') && !(component.Length == 2 && char.IsAsciiLetter(component[0]) && component[1] == ':')))
                throw new ArgumentException("QA root contains an ambiguous path component.");
        }
        var canonical = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        // Read attributes only: reject junction/symlink ancestors and file targets,
        // including an existing BMachine child, rather than following aliases.
        for (var current = canonical; current != null; current = Path.GetDirectoryName(current))
        {
            try
            {
                var attributes = File.GetAttributes(current);
                if ((attributes & FileAttributes.ReparsePoint) != 0 || (attributes & FileAttributes.Directory) == 0)
                    throw new IOException("QA root cannot contain filesystem aliases or files.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return canonical;
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool Overlaps(string left, string right) =>
        SamePath(left, right) || IsChild(left, right) || IsChild(right, left);

    private static bool IsChild(string child, string parent)
    {
        var prefix = Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar;
        return child.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
} 

