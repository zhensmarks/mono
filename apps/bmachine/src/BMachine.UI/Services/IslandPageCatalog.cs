using System;
using System.Collections.Generic;
using System.Linq;

namespace BMachine.UI.Services;

/// <summary>Daftar halaman Dynamic Island dan urutan default. ID adalah kontrak stabil setting.</summary>
public sealed record IslandPageDefinition(string Id, string Route, string Label, string IconKey);

/// <summary>
/// Satu sumber kebenaran untuk route dan pilihan tab Dynamic Island. Hanya ID yang tercantum
/// di katalog yang boleh disimpan/dibuka; route halaman Beranda lama adalah string kosong.
/// </summary>
public static class IslandPageCatalog
{
    public const string SettingKey = "Settings.DynamicIsland.Pages";
    public const string VersionKey = "Settings.DynamicIsland.PagesVersion";
    public const int CurrentVersion = 2;
    private static readonly string[] AddedInV2 = ["water", "transfer"];

    public static IReadOnlyList<IslandPageDefinition> All { get; } = new[]
    {
        new IslandPageDefinition("home", "", "islandui.pageLabel.home", "IconHome"),
        new IslandPageDefinition("desk", "desk", "islandui.pageLabel.desk", "IconClock"),
        new IslandPageDefinition("water", "water", "islandui.pageLabel.water", "IconDroplet"),
        new IslandPageDefinition("files", "files", "islandui.pageLabel.files", "IconFolder"),
        new IslandPageDefinition("transfer", "transfer", "islandui.pageLabel.transfer", "IconWifi"),
        new IslandPageDefinition("media", "media", "islandui.pageLabel.media", "IconMusic"),
        new IslandPageDefinition("calendar", "calendar", "islandui.pageLabel.calendar", "IconCalendar"),
        new IslandPageDefinition("conversation", "conversation", "islandui.pageLabel.conversation", "IconMessage"),
        new IslandPageDefinition("notifs", "notifs", "islandui.pageLabel.notifs", "IconBell"),
        new IslandPageDefinition("settings", "settings", "islandui.pageLabel.settings", "IconSettings")
    };

    public static string[] DefaultPinned { get; } = All.Select(page => page.Id).ToArray();

    private static readonly Dictionary<string, IslandPageDefinition> ById =
        All.ToDictionary(page => page.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>Parse daftar dipisah koma; buang ID tak dikenal/duplikat dan cegah halaman kosong.</summary>
    public static string[] NormalizePinned(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return DefaultPinned.ToArray();

        var result = new List<string>(All.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!ById.TryGetValue(raw, out var page) || !seen.Add(page.Id)) continue;
            result.Add(page.Id);
        }

        return result.Count == 0 ? DefaultPinned.ToArray() : result.ToArray();
    }

    public static string SerializePinned(IEnumerable<string>? pageIds) =>
        string.Join(",", NormalizePinned(pageIds is null ? null : string.Join(",", pageIds)));

    /// <summary>Halaman baru ditambahkan ke tab yang sudah tersimpan satu kali saat versi katalog naik.</summary>
    public static string MigratePinned(string? stored, int storedVersion)
    {
        var normalized = NormalizePinned(stored).ToList();
        if (storedVersion < CurrentVersion && !string.IsNullOrWhiteSpace(stored))
        {
            foreach (var id in AddedInV2)
                if (!normalized.Contains(id, StringComparer.OrdinalIgnoreCase)) normalized.Add(id);
        }
        return string.Join(",", normalized);
    }

    public static string? GetRoute(string? id) =>
        id is not null && ById.TryGetValue(id, out var page) ? page.Route : null;

    public static IslandPageDefinition? Find(string? id) =>
        id is not null && ById.TryGetValue(id, out var page) ? page : null;

    /// <summary>Pindahkan satu halaman dalam urutan pin; halaman di luar daftar tidak ditambahkan.</summary>
    public static string[] MovePinned(IReadOnlyList<string>? current, string? id, int newIndex)
    {
        var ordered = NormalizePinned(current is null ? null : string.Join(",", current)).ToList();
        if (id is null) return ordered.ToArray();
        var oldIndex = ordered.FindIndex(page => string.Equals(page, id, StringComparison.OrdinalIgnoreCase));
        if (oldIndex < 0) return ordered.ToArray();

        var pageId = ordered[oldIndex];
        ordered.RemoveAt(oldIndex);
        ordered.Insert(Math.Clamp(newIndex, 0, ordered.Count), pageId);
        return ordered.ToArray();
    }

    /// <summary>Pastikan halaman aktif tetap dipilih; jika dilepas, gunakan tab valid pertama.</summary>
    public static string GetActiveAfterUnpin(string? activeId, IReadOnlyList<string>? pinned)
    {
        var ordered = NormalizePinned(pinned is null ? null : string.Join(",", pinned));
        return ordered.Contains(activeId ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            ? activeId!
            : ordered[0];
    }
}
