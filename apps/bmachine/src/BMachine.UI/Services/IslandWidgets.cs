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
        new("home.clock", Home, "islandui.pageGroup.home", "islandui.widgetLabel.clock"),
        new("home.media", Home, "islandui.pageGroup.home", "islandui.widgetLabel.media"),
        new("home.focus", Home, "islandui.pageGroup.home", "islandui.widgetLabel.focusWater"),
        new("home.schedule", Home, "islandui.pageGroup.home", "islandui.widgetLabel.schedule"),

        new("desk.focus", Desk, "islandui.pageGroup.desk", "islandui.widgetLabel.deskFocus"),
        new("desk.water", Desk, "islandui.pageGroup.desk", "islandui.widgetLabel.water"),

        new("files.clipboard", Files, "islandui.pageGroup.files", "islandui.widgetLabel.clipboard"),
        new("files.recent", Files, "islandui.pageGroup.files", "islandui.widgetLabel.recentFiles"),
        new("files.phone", Files, "islandui.pageGroup.files", "islandui.widgetLabel.phoneTransfer"),

        new("media.player", Media, "islandui.pageGroup.media", "islandui.widgetLabel.player"),
        new("media.lyrics", Media, "islandui.pageGroup.media", "islandui.widgetLabel.lyrics"),

        new("calendar.month", Calendar, "islandui.pageGroup.calendar", "islandui.widgetLabel.month"),
        new("calendar.today", Calendar, "islandui.pageGroup.calendar", "islandui.widgetLabel.today")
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
