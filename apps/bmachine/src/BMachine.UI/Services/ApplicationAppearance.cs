using Avalonia;

using Avalonia.Media;

namespace BMachine.UI.Services;

/// <summary>Independent application shape/surface style; never changes color mode or user accents.</summary>

public sealed class ApplicationAppearance : AvaloniaObject

{

    // A style-only gate: no event handlers, timers or effects are allocated by this property.

    public static readonly AttachedProperty<bool> SakugaActiveProperty =

    AvaloniaProperty.RegisterAttached<ApplicationAppearance, Avalonia.Controls.Control, bool>("SakugaActive");

    public static bool GetSakugaActive(Avalonia.Controls.Control control) => control.GetValue(SakugaActiveProperty);

    public static void SetSakugaActive(Avalonia.Controls.Control control, bool value) => control.SetValue(SakugaActiveProperty, value);

    public const string SettingKey = "Settings.Appearance.ApplicationStyle";

    public static string Normalize(string? value) => value is "Ink" or "Sakuga" ? value : "Default";

    public const string SakugaPaletteDarkKey = "Settings.Appearance.Sakuga.Palette.Dark";

    public const string SakugaPaletteLightKey = "Settings.Appearance.Sakuga.Palette.Light";

    public static IReadOnlyList<string> SakugaPalettes { get; } = Array.AsReadOnly(new[]

    {

"Akane · Madder sky", "Asagi · Shallow sea", "Kogane · Liquid gold",

"Sumire · Wild violet", "Koke · Sunlit moss", "Violet · Original Sakuga"

});

    public static string NormalizePalette(string? name) => name switch

    {

        "Akane · Madder sky" or "Akane" => "Akane · Madder sky",

        "Asagi · Shallow sea" or "Asagi" or "Tide" => "Asagi · Shallow sea",

        "Kogane · Liquid gold" or "Kogane" or "Ember" => "Kogane · Liquid gold",

        "Koke · Sunlit moss" or "Koke" => "Koke · Sunlit moss",

        // The pre-existing Violet palette stays available alongside the newer options.

"Violet · Original Sakuga" or "Violet" or "Legacy Violet" => "Violet · Original Sakuga",
"Sumire · Wild violet" or "Sumire" => "Sumire · Wild violet",

        _ => "Akane · Madder sky"

    };

    private sealed record SakugaPalette(string Dark, string Shade, string Accent, string Light, int ShadeStop, int AccentStop);

    private static SakugaPalette GetSakugaPalette(string? palette) => NormalizePalette(palette) switch
    {
        "Asagi · Shallow sea" => new("#0B1D2E", "#1B5E7A", "#5FB3B3", "#DDF2EE", 38, 72),
        "Kogane · Liquid gold" => new("#221810", "#6B4423", "#D48C2E", "#FBF0C4", 34, 66),
        "Sumire · Wild violet" => new("#141326", "#443C78", "#8E7DBE", "#ECE6F6", 40, 70),
"Koke · Sunlit moss" => new("#0F1A14", "#2F5233", "#7CA94D", "#EAF4C6", 36, 68),
"Violet · Original Sakuga" => new("#0E0E13", "#16161C", "#7C3AED", "#FDFDFB", 35, 68),
_ => new("#1F1124", "#7A1F3D", "#E05A47", "#F7C59F", 35, 68)
    };

    private static LinearGradientBrush CreatePaletteGradient(SakugaPalette palette)

    {

        var brush = new LinearGradientBrush

        {

            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),

            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative)

        };

        var stops = new[]

        {

new GradientStop(Color.Parse(palette.Dark), 0),

new GradientStop(Color.Parse(palette.Shade), palette.ShadeStop / 100d),

new GradientStop(Color.Parse(palette.Accent), palette.AccentStop / 100d),

new GradientStop(Color.Parse(palette.Light), 1)

};

        foreach (var stop in stops) brush.GradientStops.Add(stop);

        return brush;

    }

    public static IReadOnlyDictionary<string, object> SakugaTokens(bool light, string? palette = null)

    {

        // Palette swatches are ordered from base through shade and accent to highlight.

        // This resource layer is Sakuga-only; ordinary themes and user palette stay untouched.

        var colors = GetSakugaPalette(palette);

        var dark = Color.Parse(colors.Dark);

        var shade = Color.Parse(colors.Shade);

        var vivid = Color.Parse(colors.Accent);

        var highlight = Color.Parse(colors.Light);

        var background = light ? Mix(Colors.White, highlight, .50) : dark;

        var paper = light ? Colors.White : Mix(dark, shade, .18);

        var ink = light ? dark : highlight;

        var shadow = shade;

        var muted = light ? Mix(dark, shade, .22) : Mix(highlight, vivid, .34);

        var line = light ? Mix(highlight, dark, .24) : Mix(dark, shade, .48);

        var hover = light ? Mix(background, vivid, .10) : Mix(paper, shade, .52);

        var pressed = light ? Mix(background, vivid, .18) : Mix(paper, shade, .78);

        var accent = light ? shade : vivid;

        var secondary = light ? vivid : shade;

        var primaryInk = ContrastColor(accent);

        var tokens = new Dictionary<string, object>();

        void Brushes(Color color, params string[] keys) { foreach (var key in keys) tokens[key] = new SolidColorBrush(color); }

        Brushes(background, "AppBackgroundBrush", "BackgroundDarkBrush", "TerminalBackgroundBrush");

        Brushes(paper, "CardBackgroundBrush", "BackgroundBrush", "BgInputBrush", "ButtonSecondaryBackgroundBrush", "ComboBoxPopupBackground", "AutoCompleteBoxPopupBackground", "SakugaPaperBrush", "SakugaWidgetSurface");

        Brushes(ink, "TextPrimaryBrush", "TerminalTextBrush", "ButtonSecondaryForegroundBrush", "SakugaInkBrush");

        Brushes(line, "BorderDefaultBrush", "CardBorderBrush", "ButtonSecondaryBorderBrush", "SeparatorBrush", "BorderSubtleBrush", "ComboBoxPopupBorderBrush", "AutoCompleteBoxPopupBorderBrush", "NavigationDividerBrush", "PanelDividerBrush");

        Brushes(muted, "TextSecondaryBrush", "TextMutedBrush", "TextFaintBrush");

        Brushes(shadow, "SakugaShadowBrush");

        Brushes(hover, "SurfaceElevatedBrush", "BgInputHoverBrush", "MenuHoverBrush", "BgHoverBrush", "ButtonSecondaryHoverBrush", "AccentSubtleBrush", "AccentLowOpacityBrush", "BgActiveBrush");

        Brushes(pressed, "ButtonSecondaryPressedBrush", "MenuSelectedBrush", "AccentSubtleHoverBrush");

        Brushes(accent, "AccentColorBrush", "AccentBlueBrush", "PrimaryBrush", "BorderFocusBrush", "BorderHoverBrush", "ButtonPrimaryBackgroundBrush");

        Brushes(Mix(accent, shade, .18), "ButtonPrimaryHoverBrush");

        Brushes(Mix(accent, dark, .14), "ButtonPrimaryPressedBrush");

        Brushes(primaryInk, "ButtonPrimaryForegroundBrush", "TextOnPrimaryBrush");

        Brushes(ContrastColor(vivid), "AccentOrangeBrush");

        tokens["AccentColor"] = tokens["AccentBlue"] = accent;

        tokens["AccentOrange"] = vivid;

        Brushes(dark, "SakugaPaletteBaseBrush");

        Brushes(shade, "SakugaPaletteShadeBrush");

        Brushes(vivid, "SakugaPaletteAccentBrush");

        Brushes(highlight, "SakugaPaletteHighlightBrush");
        tokens["SakugaPaletteGradientBrush"] = CreatePaletteGradient(colors);

        var status = light

        ? new[] { dark, shade, Mix(dark, shade, .40), Mix(dark, vivid, .28) }

        : new[] { highlight, vivid, Mix(vivid, highlight, .34), Mix(shade, highlight, .58) };

        foreach (var (role, color) in new[] { ("Editing", status[0]), ("Revision", status[1]), ("Late", status[2]), ("Points", status[3]) })

        {

            tokens[$"Accent{role}Color"] = color;

            tokens[$"Accent{role}Brush"] = new SolidColorBrush(color);

            tokens[$"Accent{role}LowOpacityBrush"] = new SolidColorBrush(color, .35);

        }

        tokens["AppBackground"] = background;

        tokens["CardBackground"] = paper;

        tokens["TextPrimary"] = ink;

        tokens["TextSecondary"] = muted;

        tokens["PopupSurfaceBorder"] = line;

        // Sakuga keeps its rounded geometry and crisp, zero-blur vector shadow.

        foreach (var (key, radius) in new[] { ("RadiusXxs", 2d), ("RadiusXs", 3d), ("RadiusSm", 4d), ("RadiusMd", 5d), ("RadiusLg", 6d), ("RadiusXl", 6d) })

            tokens[key] = new CornerRadius(radius);

        tokens["ApplicationControlOutline"] = new Thickness(2);

        tokens["ApplicationCardOutline"] = new Thickness(2);

        tokens["ApplicationSurfaceShadow"] = BoxShadows.Parse($"3 4 0 0 {shadow}");

        tokens["SakugaWidgetShadow"] = BoxShadows.Parse($"4 4 0 0 {shadow}");

        tokens["SakugaButtonShadow"] = BoxShadows.Parse($"3 3 0 0 {shadow}");

        tokens["SakugaButtonPressedShadow"] = BoxShadows.Parse($"1 1 0 0 {shadow}");

        return tokens;

    }

    private static Color ContrastColor(Color color)

    {

        var black = ApplicationAppearanceContrast(color, Colors.Black);

        var white = ApplicationAppearanceContrast(color, Colors.White);

        return black >= white ? Colors.Black : Colors.White;

    }

    private static double ApplicationAppearanceContrast(Color a, Color b)

    {

        static double Luminance(Color c)

        {

            static double Linear(byte n) { var s = n / 255d; return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4); }

            return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);

        }

        var x = Luminance(a); var y = Luminance(b);

        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);

    }

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(

    (byte)Math.Round(a.R + (b.R - a.R) * amount),

    (byte)Math.Round(a.G + (b.G - a.G) * amount),

    (byte)Math.Round(a.B + (b.B - a.B) * amount));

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

