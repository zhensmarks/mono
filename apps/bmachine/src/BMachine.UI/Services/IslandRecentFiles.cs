using System;

namespace BMachine.UI.Services;

/// <summary>Filter file sementara browser agar daftar file terbaru di Dynamic Island tidak menampilkan unduhan setengah jadi.</summary>
public static class IslandRecentFiles
{
    public static bool ShouldInclude(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        return !fileName.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase)
            && !fileName.EndsWith(".part", StringComparison.OrdinalIgnoreCase);
    }
}
