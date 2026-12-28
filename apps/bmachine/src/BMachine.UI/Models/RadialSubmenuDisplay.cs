using Avalonia;

namespace BMachine.UI.Models;

/// <summary>
/// Mode tampilan cincin luar (submenu) menu radial. Setting terpisah dari
/// RadialMenuStyle: mengatur apakah segmen luar menampilkan ikon, teks, atau
/// keduanya seperti perilaku lama (Auto).
/// </summary>
public static class RadialSubmenuDisplay
{
    public const string SettingKey = "Settings.Appearance.RadialSubmenuDisplayMode";
    public const string ResourceKey = "RadialSubmenuDisplayMode";

    public const string Auto = "Auto";
    public const string Text = "Text";
    public const string Icon = "Icon";

    public static readonly string[] Modes = { Auto, Text, Icon };

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Auto;
        foreach (var mode in Modes)
        {
            if (string.Equals(mode, value.Trim(), System.StringComparison.OrdinalIgnoreCase))
                return mode;
        }
        return Auto;
    }

    public static bool IsValid(string? value) =>
        value != null && System.Array.Exists(Modes, m => string.Equals(m, value, System.StringComparison.Ordinal));

    /// <summary>Mode aktif dari resource aplikasi; default Auto.</summary>
    public static string Current =>
        Avalonia.Threading.Dispatcher.UIThread.CheckAccess()
            ? Normalize(Application.Current?.Resources[ResourceKey] as string)
            : Auto;
}

/// <summary>Opsi ComboBox Settings untuk mode tampilan cincin luar.</summary>
public sealed record RadialSubmenuDisplayOption(string Value, string Label);
