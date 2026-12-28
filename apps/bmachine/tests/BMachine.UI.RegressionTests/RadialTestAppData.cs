using System;
using System.IO;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// TEST-ONLY isolation untuk tes yang mengonstruksi RadialMenuViewModel.
///
/// Konstruktor VM memanggil LoadScripts → AddItem/ResolveIcon yang:
/// 1. membaca scripts.json dari AppData sungguhan (dialihkan lewat env proses-global
///    BMACHINE_APPDATA_ROOT, lihat WindowsPlatformService.GetAppDataDirectory), dan
/// 2. menyentuh resource Avalonia via Application.Current.TryGetResource — butuh
///    Application.Current yang hidup DAN UI thread.
///
/// Tanpa isolasi ini tes membaca AppData user sungguhan dan crash di luar UI thread
/// (NullReference di AddItem saat alias punya IconKey; InvalidOperationException
/// "Call from invalid thread" dari StreamGeometry.Parse saat resource dictionary
/// compiled-XAML lazy-load). Helper ini menulis fixture sintetis + alias ber-IconKey
/// supaya jalur icon lookup benar-benar dieksekusi, lalu mengembalikan env di Dispose.
///
/// Env itu proses-global: semua kelas tes yang memutasi/membaca BMACHINE_APPDATA_ROOT
/// harus satu xunit [Collection] agar tidak berjalan paralel (lihat "bm-radial-appdata").
/// </summary>
public sealed class RadialTestAppData : IDisposable
{
    public const string CollectionName = "bm-radial-appdata";

    public string Root { get; }
    private readonly string? _previous;

    private RadialTestAppData(string root, string? previous)
    {
        Root = root;
        _previous = previous;
    }

    public static RadialTestAppData Create()
    {
        var root = Path.Combine(Path.GetTempPath(), "bm-rad-iso-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "BMachine"));

        // Roda membaca .jsx dari BaseDirectory\Scripts\Action (pola yang sama dengan
        // RadialDragBehaviorTests). Nama zz_ unik supaya tidak bentrok seed tes lain.
        var scriptsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "zz_risolate_a.jsx"), "// test fixture radial isolation");
        File.WriteAllText(Path.Combine(scriptsDir, "zz_risolate_b.jsx"), "// test fixture radial isolation");

        // Alias pertama sengaja punya IconKey yang ADA di TablerIcons.axaml supaya
        // AddItem mengeksekusi Application.Current!.TryGetResource di UI thread.
        const string json = @"{
  ""zz_risolate_a.jsx"": { ""Name"": ""RISO A"", ""Code"": ""RA"", ""IconKey"": ""IconGrid"", ""Order"": 0, ""Enabled"": true },
  ""zz_risolate_b.jsx"": { ""Name"": ""RISO B"", ""Code"": ""RB"", ""IconKey"": """", ""Order"": 1, ""Enabled"": true }
}";
        File.WriteAllText(Path.Combine(root, "BMachine", "scripts.json"), json);

        var previous = Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT");
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", root);
        return new RadialTestAppData(root, previous);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("BMACHINE_APPDATA_ROOT", _previous);
        try { Directory.Delete(Root, recursive: true); } catch { /* best effort */ }
    }
}
