using BMachine.SDK;

namespace BMachine.Plugin.Buleen;

/// <summary>
/// Plugin BMachine yang menghidupkan island Buleen (overlay pill/panel
/// mengambang di atas taskbar). Logika UI + media sepenuhnya di crate Rust
/// apps/bmachine-plugin-buleen; kelas ini hanya pengelola siklus hidup.
/// </summary>
[PluginInfo("bmachine.buleen", "Buleen", Version = "1.1.0",
    Description = "Island mengambang: jam, musik + lirik, timer fokus, kalender, clipboard, sistem.")]
public sealed class BuleenPlugin : BasePlugin
{
    public override string Id => "bmachine.buleen";
    public override string Name => "Buleen";
    public override string Description => "Island mengambang: jam, musik + lirik, timer fokus, kalender, clipboard, sistem.";
    public override string Version => "1.1.0";
    public override string Icon => "music";

    private string _dbPath = string.Empty;
    private string _pluginsDir = string.Empty;

    public bool IsIslandRunning => BuleenNative.IsRunning;

    protected override void OnInitialize()
    {
        _dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BMachine", "bmachine.db");
        _pluginsDir = Path.Combine(AppContext.BaseDirectory, "extensions", "Buleen");
        Directory.CreateDirectory(_pluginsDir);

        StartIsland();
    }

    protected override void OnShutdown()
    {
        BuleenNative.Stop();
        BuleenNative.Unload();
        Logger?.Info("Buleen island dihentikan.");
    }

    /// <summary>Hidupkan island. Aman dipanggil berulang.</summary>
    public bool StartIsland()
    {
        if (BuleenNative.IsRunning) return true;

        var ok = BuleenNative.Start(_dbPath, _pluginsDir, line =>
        {
            if (!string.IsNullOrWhiteSpace(line)) Logger?.Info($"[buleen] {line}");
        });

        if (ok)
        {
            Logger?.Info($"Buleen island aktif ({BuleenNative.LoadedFrom}).");
        }
        else
        {
            Logger?.Warning($"Buleen island gagal start: {BuleenNative.LastError}");
        }
        return ok;
    }

    /// <summary>Matikan island tanpa membongkar DLL.</summary>
    public void StopIsland()
    {
        BuleenNative.Stop();
        Logger?.Info("Buleen island disembunyikan.");
    }

    public void ToggleIsland()
    {
        if (BuleenNative.IsRunning) StopIsland();
        else StartIsland();
    }

    public override IEnumerable<IMenuEntry> GetMenuEntries()
    {
        yield return new SimpleMenuEntry(
            "buleen.toggle",
            "Buleen: tampil / sembunyi",
            "music",
            50,
            ToggleIsland);

        yield return new SimpleMenuEntry(
            "buleen.restart",
            "Buleen: mulai ulang island",
            "refresh",
            51,
            () =>
            {
                StopIsland();
                StartIsland();
            });
    }
}

internal sealed class SimpleMenuEntry : IMenuEntry
{
    private readonly Action _onClick;

    public SimpleMenuEntry(string id, string title, string icon, int order, Action onClick)
    {
        Id = id;
        Title = title;
        Icon = icon;
        Order = order;
        _onClick = onClick;
    }

    public string Id { get; }
    public string Title { get; }
    public string Icon { get; }
    public int Order { get; }
    public Action OnClick => _onClick;
}
