using Avalonia;
using Avalonia.Media;

namespace BMachine.UI.Services;

/// <summary>Independent application shape/surface style; never changes color mode or user accents.</summary>
public static class ApplicationAppearance
{
    public const string SettingKey = "Settings.Appearance.ApplicationStyle";
    public static string Normalize(string? value) => value is "Ink" or "Sakuga" ? value : "Default";

    public static IReadOnlyDictionary<string, object> SakugaTokens(bool light)
    {
        var tokens = new Dictionary<string, object>(InkTokens(light));
        void Brushes(string color, params string[] keys) { foreach (var key in keys) tokens[key] = SolidColorBrush.Parse(color); }
        string paper = light ? "#F8F2FF" : "#221B30", surface = light ? "#FFF9FF" : "#30243E", ink = light ? "#21142F" : "#F7ECFF";
        Brushes(paper, "AppBackgroundBrush", "BackgroundDarkBrush", "TerminalBackgroundBrush", "BgInputBrush");
        Brushes(surface, "CardBackgroundBrush", "BackgroundBrush", "ComboBoxPopupBackground", "AutoCompleteBoxPopupBackground");
        Brushes(ink, "TextPrimaryBrush", "TerminalTextBrush", "ButtonSecondaryForegroundBrush", "BorderDefaultBrush", "SeparatorBrush", "CardBorderBrush", "ButtonSecondaryBorderBrush", "BorderFocusBrush");
        Brushes(light ? "#E0C8F3" : "#604577", "ButtonSecondaryBackgroundBrush", "SurfaceElevatedBrush", "BgInputHoverBrush", "MenuHoverBrush", "BgHoverBrush");
        Brushes(light ? "#F5B7D8" : "#8A476C", "ButtonSecondaryHoverBrush", "ButtonSecondaryPressedBrush", "MenuSelectedBrush");
        tokens["ApplicationControlOutline"] = new Thickness(2);
        tokens["ApplicationCardOutline"] = new Thickness(2);
        tokens["ApplicationSurfaceShadow"] = BoxShadows.Parse("3 4 0 0 #CC130A1F");
        tokens["AppBackground"] = Color.Parse(paper); tokens["CardBackground"] = Color.Parse(surface); tokens["TextPrimary"] = Color.Parse(ink);
        return tokens;
    }

    public static IReadOnlyDictionary<string, object> InkTokens(bool light)
    {
        var tokens = new Dictionary<string, object>();
        void Brushes(string hex, params string[] keys)
        {
            foreach (var key in keys) tokens[key] = SolidColorBrush.Parse(hex);
        }
        var paper = light ? "#F3F0E8" : "#181918";
        var surface = light ? "#FCFAF4" : "#222421";
        var elevated = light ? "#E9E5DA" : "#2C2F2B";
        var ink = light ? "#252922" : "#EEEDE5";
        var muted = light ? "#62685C" : "#B3B7AA";
        var line = light ? "#777E6C" : "#707767";
        Brushes(paper, "AppBackgroundBrush", "BackgroundDarkBrush", "TerminalBackgroundBrush", "BgInputBrush");
        Brushes(surface, "CardBackgroundBrush", "BackgroundBrush", "ComboBoxPopupBackground", "AutoCompleteBoxPopupBackground", "MenuSelectedBrush");
        Brushes(elevated, "SurfaceElevatedBrush", "BgInputHoverBrush", "ButtonSecondaryBackgroundBrush");
        Brushes(ink, "TextPrimaryBrush", "TerminalTextBrush", "ButtonSecondaryForegroundBrush");
        Brushes(muted, "TextSecondaryBrush", "TextMutedBrush", "TextFaintBrush");
        Brushes(line, "CardBorderBrush", "SeparatorBrush", "BorderDefaultBrush", "BorderSubtleBrush", "ButtonSecondaryBorderBrush", "ComboBoxPopupBorderBrush", "AutoCompleteBoxPopupBorderBrush", "NavigationDividerBrush", "PanelDividerBrush");
        Brushes(light ? "#DCD8CC" : "#393D35", "MenuHoverBrush", "BgHoverBrush", "ButtonSecondaryHoverBrush");
        Brushes(light ? "#CBC6B7" : "#464C40", "ButtonSecondaryPressedBrush", "BorderHoverBrush");
        tokens["AppBackground"] = Color.Parse(paper);
        tokens["CardBackground"] = Color.Parse(surface);
        tokens["TextPrimary"] = Color.Parse(ink);
        tokens["TextSecondary"] = Color.Parse(muted);
        tokens["PopupSurfaceBorder"] = Color.Parse(line);
        foreach (var (key, radius) in new[] { ("RadiusXxs", 1d), ("RadiusXs", 2d), ("RadiusSm", 3d), ("RadiusMd", 4d), ("RadiusLg", 5d), ("RadiusXl", 6d) })
            tokens[key] = new CornerRadius(radius);
        tokens["ApplicationControlOutline"] = new Thickness(1);
        tokens["ApplicationCardOutline"] = new Thickness(2);
        tokens["ApplicationSurfaceShadow"] = new BoxShadows();
        return tokens;
    }
}
