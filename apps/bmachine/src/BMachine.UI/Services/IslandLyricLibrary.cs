using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BMachine.UI.Services;

internal static class IslandLyricLibrary
{
    private const int MaxChars = 256_000;

    public static Task<string?> FindAsync(string? folder, IslandTrack track) => Task.Run(async () =>
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return null;
        var title = Normalize(track.Title);
        var artist = Normalize(track.Artist);
        if (title.Length == 0) return null;
        var files = Directory.EnumerateFiles(folder, "*.lrc", new EnumerationOptions
        {
            RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        }).Take(20_000).Select(path => (path, key: Normalize(Path.GetFileNameWithoutExtension(path))));
        var matches = files.Where(f => f.key == title || (artist.Length > 0 && (f.key == artist + title || f.key == title + artist))).ToArray();
        var exact = matches.Where(f => f.key != title).Take(2).ToArray();
        var fallback = matches.Where(f => f.key == title).Take(2).ToArray();
        var candidate = exact.Length == 1 ? exact[0].path : exact.Length == 0 && fallback.Length == 1 ? fallback[0].path : null;
        if (candidate is null) return null;
        using var reader = new StreamReader(candidate);
        var buffer = new char[MaxChars + 1];
        var count = await reader.ReadBlockAsync(buffer.AsMemory());
        return count <= MaxChars ? new string(buffer, 0, count) : null;
    });

    private static string Normalize(string value)
    {
        var result = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormKC))
            if (char.IsLetterOrDigit(c)) result.Append(char.ToLowerInvariant(c));
        return result.ToString();
    }
}
