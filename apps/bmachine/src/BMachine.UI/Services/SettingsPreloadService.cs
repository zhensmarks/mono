using System;
using System.Linq;
using System.Threading.Tasks;
using BMachine.SDK;

namespace BMachine.UI.Services;

/// <summary>
/// Service to preload all application settings during splashscreen (Bootstrapper)
/// This eliminates lazy loading delays and RAM spikes when navigating to Settings
/// </summary>
public class SettingsPreloadService
{
    private readonly IDatabase _database;

    public SettingsPreloadService(IDatabase database)
    {
        _database = database;
    }

    public async Task LoadWidgetAppearanceAsync()
    {
        var pattern = await _database.GetAsync<string>("Settings.Widget.Pattern");
        var surface = await _database.GetAsync<string>("Settings.Widget.Surface");
        if (Avalonia.Application.Current is { } app)
        {
            app.Resources["WidgetPattern"] = NormalizeWidgetPattern(pattern);
            app.Resources["WidgetSurface"] = NormalizeWidgetSurface(surface);
        }
    }
    public static string NormalizeWidgetPattern(string? value) =>
        value is "Doodle" or "Rust Doodle" or "Dots" or "Impulse" or "Seigaiha" or "None" ? value : "Doodle";
    public static string NormalizeWidgetSurface(string? value) =>
        value is "Solid" or "Gradient" or "Glass" or "Outline" or "Gauge" ? value : "Outline";

    public async Task PreloadAllSettingsAsync()
    {
        // All settings keys that are loaded by SettingsViewModel and DashboardViewModel
        var settingsKeys = new[]
        {
            // User Profile
            "User.Name",
            "User.ProfileAlias",
            "User.Avatar",
            
            // Trello Integration
            "Trello.ApiKey",
            "Trello.Token",
            "Trello.IsConnected",
            "Trello.EditingBoardId",
            "Trello.EditingListId",
            "Trello.RevisionBoardId",
            "Trello.RevisionListId",
            "Trello.LateBoardId",
            "Trello.LateListId",
            "Trello.QcBoardId",
            
            // Google Integration
            "Google.CredsPath",
            "Google.SheetId",
            "Google.SheetName",
            "Google.SheetColumn",
            "Google.SheetRow",
            
            // Leaderboard
            "Leaderboard.Range",

            // Panel komentar (ingat show/hide details)
            "Settings.Comment.ShowActivity",
            
            // Theme & Appearance (already loaded by ThemeService, but included for completeness)
            "Settings.Theme",
            "Settings.Appearance.ApplicationStyle",
            "Settings.Accent",
            "Settings.Font",
            "Settings.BorderLight",
            "Settings.BorderDark",
            "Settings.CardBgLight",
            "Settings.CardBgDark",
            "Settings.TermBgLight",
            "Settings.TermBgDark",
            "Settings.Color.Editing",
            "Settings.Color.Revision",
            "Settings.Color.Late",
            "Settings.Color.Points",
            
            // Dashboard Navigation
            "Dashboard.LogPanelWidth",
            "Dashboard.Nav.Width",
            "Dashboard.Nav.Height",
            "Dashboard.Nav.Radius",
            "Dashboard.Nav.FontSize",
            "Dashboard.Nav.Style",
            "Dashboard.Nav.Text",
            "Dashboard.Nav.Text.Batch",
            "Dashboard.Nav.Text.Locker",
            
            // Refresh Intervals
            "Settings.Interval.Editing",
            "Settings.Interval.Revision",
            "Settings.Interval.Late",
            "Settings.Interval.Points",
            
            // Dashboard Visibility
            "Settings.Dash.Batch",
            "Settings.Dash.Lock",
            "Settings.Dash.Point",
            
            // Visual Settings
            "Settings.StatSpeed",
            "Settings.UiDensity",
            "Settings.FloatingWidget",
            "Dashboard.IsFloatingWidgetVisible",
            
            // Background Colors
            "Appearance.Background.Dark",
            "Appearance.Background.Light",
            
            // Window State
            "Configs.Window.Width",
            "Configs.Window.Height",
            "Configs.Window.State",
            "Configs.Window.X",
            "Configs.Window.Y",
            
            // Shortcut Config
            "ShortcutConfig",

            // Explorer / Batch (avoid blocking when opening explorer)
            "Configs.System.ScriptsPath",
            "Configs.Master.LocalOutput",
            "Configs.Explorer.ShortcutNewFolder",
            "Configs.Explorer.ShortcutNewFile",
            "Configs.Explorer.ShortcutFocusSearch",
            "Configs.Explorer.ShortcutDelete",
            "Configs.Explorer.ShortcutNewWindow",
            "Configs.Explorer.ShortcutNewTab",
            "Configs.Explorer.ShortcutCloseTab",
            "Configs.Explorer.ShortcutNavigateUp",
            "Configs.Explorer.ShortcutBack",
            "Configs.Explorer.ShortcutForward",
            "Configs.Explorer.ShortcutRename",
            "Configs.Explorer.ShortcutPermanentDelete",
            "Configs.Explorer.ShortcutFocusSearchBox",
            "Configs.Explorer.ShortcutAddressBar",
            "Configs.Explorer.ShortcutSwitchTab"
        };

        // Satu query untuk semua key; cache DatabaseService dipakai ulang oleh layar Dashboard & Settings.
        if (!string.IsNullOrWhiteSpace(_database.DatabasePath))
        {
            try
            {
                var coreDb = BMachine.Core.Database.DatabaseService.Shared;
                if (string.Equals(coreDb.DatabasePath, _database.DatabasePath, StringComparison.OrdinalIgnoreCase))
                {
                    await coreDb.PreloadKeysAsync(settingsKeys);
                    await coreDb.PreloadSmallKeysAsync();
                    return;
                }
            }
            catch { }
        }

        var loadTasks = settingsKeys.Select(key => _database.GetAsync<string>(key));
        await Task.WhenAll(loadTasks);
        Console.WriteLine($"[SettingsPreloadService] Preloaded {settingsKeys.Length} settings keys");
    }
}
