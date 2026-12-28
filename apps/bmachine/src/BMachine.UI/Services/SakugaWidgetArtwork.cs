namespace BMachine.UI.Services;

/// <summary>Sakuga face artwork only; independent of widget display and surface modes.</summary>
public sealed record SakugaWidgetArtwork(string Id, string Label)
{
    public const string SettingKey = "Settings.Appearance.Sakuga.WidgetArtwork";
    public const string ResourceKey = "SakugaWidgetArtwork";
    public const string Original = "original";
    public const string Katakana = "katakana";
    public const string SpeedLines = "speed-lines";
    public const string Halftone = "halftone";
    public const string Panels = "panels";
    public const string Minimal = "minimal";

    public static IReadOnlyList<SakugaWidgetArtwork> Choices { get; } = Array.AsReadOnly(new[]
    {
        new SakugaWidgetArtwork(Original, "Original"),
        new SakugaWidgetArtwork(Katakana, "Katakana · Fuwa"),
        new SakugaWidgetArtwork(SpeedLines, "Speed Lines"),
        new SakugaWidgetArtwork(Halftone, "Halftone"),
        new SakugaWidgetArtwork(Panels, "Manga Panels"),
        new SakugaWidgetArtwork(Minimal, "Minimal")
    });

    public static SakugaWidgetArtwork Find(string? id) => Choices.FirstOrDefault(x => x.Id == id) ?? Choices[0];
}