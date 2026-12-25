using System;
using System.Collections.Generic;
using System.Linq;

namespace BMachine.UI.Services;

public sealed record IslandWidgetDefinition(string Id, string Page, string PageLabel, string Label);

/// <summary>
/// Widget yang bisa ditampilkan/disembunyikan per halaman Dynamic Island.
/// Disimpan sebagai satu daftar id yang disembunyikan di database setting.
/// </summary>
public static class IslandWidgets
{
    public const string SettingKey = "Settings.DynamicIsland.Widgets";
    public const string Home = "home";
    public const string Desk = "desk";
    public const string Files = "files";
    public const string Media = "media";
    public const string Calendar = "calendar";

    public static readonly IslandWidgetDefinition[] All =
    [
        new("home.clock", Home, "Beranda", "Jam"),
        new("home.media", Home, "Beranda", "Media"),
        new("home.focus", Home, "Beranda", "Fokus+Minum"),
        new("home.schedule", Home, "Beranda", "Jadwal"),

        new("desk.focus", Desk, "Meja", "Fokus Meja"),
        new("desk.water", Desk, "Meja", "Minum"),

        new("files.clipboard", Files, "File", "Clipboard"),
        new("files.recent", Files, "File", "File Terbaru"),

        new("media.player", Media, "Musik", "Pemutar"),
        new("media.lyrics", Media, "Musik", "Lirik"),

        new("calendar.month", Calendar, "Kalender", "Kalender"),
        new("calendar.today", Calendar, "Kalender", "Hari Ini")
    ];

    public static IReadOnlyList<IslandWidgetDefinition> ForPage(string page) =>
        All.Where(w => w.Page == page).ToArray();

    public static HashSet<string> Parse(string? stored)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(stored)) return hidden;
        var known = All.Select(w => w.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var id in stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (known.Contains(id)) hidden.Add(id);
        return hidden;
    }

    public static string Serialize(IEnumerable<string> hidden) =>
        string.Join(",", hidden.OrderBy(id => id, StringComparer.OrdinalIgnoreCase));
}
