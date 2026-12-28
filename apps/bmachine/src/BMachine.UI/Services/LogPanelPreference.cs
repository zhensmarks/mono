using System.Threading.Tasks;
using BMachine.SDK;

namespace BMachine.UI.Services;

public static class LogPanelPreference
{
    public const string Key = "Dashboard.IsLogPanelOpen";

    public static async Task SaveAsync(IDatabase database, bool open) =>
        await database.SetAsync(Key, open.ToString());

    public static async Task<bool> LoadAsync(IDatabase database)
    {
        if (bool.TryParse(await database.GetAsync<string>(Key), out var open)) return open;
        return bool.TryParse(await database.GetAsync<string>("Configs.Window.LogPanel"), out open) && open;
    }
}
