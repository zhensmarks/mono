using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BMachine.UI.Services;

public sealed class LyricSyncEntry
{
    [JsonPropertyName("offset")] public double Offset { get; set; }
    [JsonPropertyName("candidate_idx")] public int CandidateIndex { get; set; }
    [JsonPropertyName("updated_at")] public long UpdatedAt { get; set; }
}

/// <summary>
/// Offset lirik per lagu (pola LyricSyncStore Luna Land): disimpan di
/// <c>%APPDATA%\\BMachine\\lyric-sync.json</c> dengan kunci <c>title::artist</c> huruf kecil.
/// Offset dibulatkan 0,1 dtk, dibatasi ±30 dtk, maksimal 200 lagu (yang terlama dibuang).
/// </summary>
public static class LyricSyncStore
{
    /// <summary>Offset global (semua lagu), clamp ±5 dtk seperti Luna Land <c>lyric_global_offset</c>.</summary>
    public const string GlobalOffsetKey = "Settings.DynamicIsland.LyricGlobalOffset";
    public const double GlobalOffsetLimit = 5;

    public static double NormalizeGlobalOffset(double value) =>
        double.IsFinite(value) ? Math.Round(Math.Clamp(value, -GlobalOffsetLimit, GlobalOffsetLimit), 1) : 0;

    private sealed class StoreFile
    {
        [JsonPropertyName("entries")] public Dictionary<string, LyricSyncEntry> Entries { get; set; } = new();
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, LyricSyncEntry> Entries = new(StringComparer.Ordinal);
    private static string? _loadedDirectory;

    /// <summary>Test-only override; null memakai folder data aplikasi.</summary>
    public static string? DataDirectoryOverride { get; set; }

    public static string DataDirectory
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(DataDirectoryOverride)) return DataDirectoryOverride!;
            try { return BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory(); }
            catch { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMachine"); }
        }
    }

    public static string NormalizeKey(string? title, string? artist) =>
        $"{(title ?? "").Trim().ToLowerInvariant()}::{(artist ?? "").Trim().ToLowerInvariant()}";

    public static double GetOffset(string? title, string? artist)
    {
        var key = NormalizeKey(title, artist);
        if (string.IsNullOrWhiteSpace(key.Trim(':'))) return 0;
        lock (Gate)
        {
            EnsureLoaded();
            return Entries.TryGetValue(key, out var entry) ? entry.Offset : 0;
        }
    }

    public static void SetOffset(string? title, string? artist, double offset)
    {
        var key = NormalizeKey(title, artist);
        if (string.IsNullOrWhiteSpace(key.Trim(':'))) return;
        var rounded = Math.Round(Math.Clamp(offset, -30, 30), 1);
        lock (Gate)
        {
            EnsureLoaded();
            var candidateIndex = Entries.TryGetValue(key, out var existing) ? existing.CandidateIndex : 0;
            if (Math.Abs(rounded) < 0.01 && candidateIndex <= 0)
            {
                Entries.Remove(key);
            }
            else
            {
                Entries[key] = new LyricSyncEntry
                {
                    Offset = Math.Abs(rounded) < 0.01 ? 0 : rounded,
                    CandidateIndex = candidateIndex,
                    UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                };
            }
            SaveLocked();
        }
    }

    public static int GetCandidateIndex(string? title, string? artist)
    {
        var key = NormalizeKey(title, artist);
        if (string.IsNullOrWhiteSpace(key.Trim(':'))) return 0;
        lock (Gate)
        {
            EnsureLoaded();
            return Entries.TryGetValue(key, out var entry) ? Math.Max(0, entry.CandidateIndex) : 0;
        }
    }

    public static void SetCandidateIndex(string? title, string? artist, int candidateIndex)
    {
        var key = NormalizeKey(title, artist);
        if (string.IsNullOrWhiteSpace(key.Trim(':'))) return;
        var index = Math.Max(0, candidateIndex);
        lock (Gate)
        {
            EnsureLoaded();
            var offset = Entries.TryGetValue(key, out var existing) ? existing.Offset : 0;
            if (index == 0 && Math.Abs(offset) < 0.01)
            {
                Entries.Remove(key);
            }
            else
            {
                Entries[key] = new LyricSyncEntry
                {
                    Offset = offset,
                    CandidateIndex = index,
                    UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                };
            }
            SaveLocked();
        }
    }

    public static void ResetForTests(string? directory = null)
    {
        lock (Gate)
        {
            Entries.Clear();
            _loadedDirectory = null;
            DataDirectoryOverride = directory;
        }
    }

    private static void EnsureLoaded()
    {
        var dir = DataDirectory;
        if (string.Equals(_loadedDirectory, dir, StringComparison.OrdinalIgnoreCase)) return;
        Entries.Clear();
        _loadedDirectory = dir;
        try
        {
            var path = Path.Combine(dir, "lyric-sync.json");
            if (!File.Exists(path)) return;
            var store = JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path, Encoding.UTF8),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (store?.Entries is null) return;
            foreach (var pair in store.Entries)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null) continue;
                Entries[pair.Key] = pair.Value;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // File rusak/terkunci: mulai dari kosong; offset berikutnya menulis ulang file.
        }
    }

    private static void SaveLocked()
    {
        try
        {
            if (Entries.Count > 200)
            {
                foreach (var stale in Entries.OrderBy(pair => pair.Value.UpdatedAt).Take(Entries.Count - 200).Select(pair => pair.Key).ToArray())
                    Entries.Remove(stale);
            }
            var dir = DataDirectory;
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "lyric-sync.json");
            var tmp = Path.Combine(dir, "lyric-sync.next");
            var data = JsonSerializer.SerializeToUtf8Bytes(new StoreFile { Entries = new Dictionary<string, LyricSyncEntry>(Entries) },
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Offset tetap aktif di memori untuk sesi ini meskipun disk gagal ditulis.
        }
    }
}
