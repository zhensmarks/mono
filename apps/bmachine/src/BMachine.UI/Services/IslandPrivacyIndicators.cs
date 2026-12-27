using System;
using Microsoft.Win32;

namespace BMachine.UI.Services;

public sealed record IslandPrivacyUsage(bool MicInUse, bool CamInUse, string? MicApp = null, string? CamApp = null);

/// <summary>
/// Indikator privasi ala Luna Land: baca CapabilityAccessManager ConsentStore untuk
/// mikrofon dan kamera. Sebuah aplikasi dianggap aktif memakai perangkat saat
/// LastUsedTimeStart &gt; 0 dan LastUsedTimeStop == 0.
/// </summary>
public static class IslandPrivacyIndicators
{
    private const string BasePath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

    public static IslandPrivacyUsage Query()
    {
        if (!OperatingSystem.IsWindows()) return new IslandPrivacyUsage(false, false);
        var mic = Scan("microphone");
        var cam = Scan("webcam");
        return new IslandPrivacyUsage(mic is not null, cam is not null, mic, cam);
    }

    public static bool IsActive(long start, long stop) => start > 0 && stop == 0;

    private static string? Scan(string device)
    {
        var candidates = new[]
        {
            BasePath + device + @"\NonPackaged",
            BasePath + device
        };
        foreach (var path in candidates)
        {
            var found = ScanKey(path);
            if (found is not null) return found;
        }
        return null;
    }

    private static string? ScanKey(string path)
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(path);
            if (root is null) return null;
            var direct = CheckKey(root);
            if (direct is not null) return direct;
            foreach (var name in root.GetSubKeyNames())
            {
                if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase)) continue;
                using var child = root.OpenSubKey(name);
                if (child is null) continue;
                var app = CheckKey(child);
                if (app is not null) return app;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            // Registry can be locked while Windows updates the consent store.
        }
        return null;
    }

    private static string? CheckKey(RegistryKey key)
    {
        var start = ReadLong(key, "LastUsedTimeStart");
        var stop = ReadLong(key, "LastUsedTimeStop");
        if (!IsActive(start, stop)) return null;
        var name = key.Name;
        var slash = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));
        var leaf = slash >= 0 ? name[(slash + 1)..] : name;
        var clean = CleanAppName(leaf);
        if (clean.StartsWith("bmachine", StringComparison.OrdinalIgnoreCase)) return null;
        return clean;
    }

    private static long ReadLong(RegistryKey key, string name)
    {
        var value = key.GetValue(name);
        if (value is null) return 0;
        try { return Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture); }
        catch { return 0; }
    }

    private static string CleanAppName(string raw)
    {
        var name = raw.Replace("#", "\\");
        var slash = name.LastIndexOf('\\');
        if (slash >= 0) name = name[(slash + 1)..];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name.Trim();
    }
}
