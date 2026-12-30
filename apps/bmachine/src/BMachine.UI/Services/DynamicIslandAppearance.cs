using System;
using System.Collections.Generic;
using System.Linq;

namespace BMachine.UI.Services;

/// <summary>
/// Bentuk dan posisi Dynamic Island. Nilai disimpan sebagai string di DB (KeyValueStore).
/// Ukuran (DIP) dipakai langsung oleh DynamicIslandWindow untuk menyusun pill dan
/// oleh halaman Settings untuk pratinjau, jadi perubahan di sini langsung terlihat dua tempat.
/// </summary>
public sealed class DynamicIslandMetrics
{
    public double CollapsedWidth { get; init; } = 248;
    public double CollapsedHeight { get; init; } = 44;
    // Mengikuti mini-player pill Aeri (src/ui/mini.rs): 216 px saat diam,
    // 394 px saat hover di Windows, dan tinggi tetap 56 px.
    public double MediaPillWidth { get; init; } = 394;
    public double MediaPillRestWidth { get; init; } = 216;
    public double MediaPillHeight { get; init; } = 56;
    public double ExpandedWidth { get; init; } = 456;
    public double ExpandedHeight { get; init; } = 276;
    /// <summary>Faktor skala ukuran island (Compact 0.88, Normal 1.0, Large 1.12).</summary>
    public double Scale { get; init; } = 1.0;
    public double CornerRadius { get; init; } = 18;
    /// <summary>Area klik saat island mode Garis: tepat selebar dan setinggi garis yang terlihat (44 x 4 px), tanpa toleransi ekstra di atas/bawah.</summary>
    public const double LineHeight = 4;
    public const double LineWidth = 44;
    public double TopMargin { get; init; } = 10;
    public double ScreenWidth { get; init; } = 0;
}

public static class DynamicIslandAppearance
{
    public const string SettingKey = "Settings.DynamicIsland.Enabled";
    public const string PositionKey = "Settings.DynamicIsland.Position";
    public const string SizeKey = "Settings.DynamicIsland.Size";
    public const string ContentKey = "Settings.DynamicIsland.Content";
        public const string AutoHideKey = "Settings.DynamicIsland.AutoHide";
        public const string AutoHideDelayKey = "Settings.DynamicIsland.AutoHideDelaySeconds";
    public const string InteractionModeKey = "Settings.DynamicIsland.InteractionMode";
    public const string FullscreenAutoHideKey = "Settings.DynamicIsland.FullscreenAutoHide";
    public const string OpacityKey = "Settings.DynamicIsland.Opacity";

    public const string InteractionHover = "Hover";
    public const string InteractionClick = "Click";
    public const int MinimumAutoHideDelaySeconds = 1;
    public const int MaximumAutoHideDelaySeconds = 15;

    public static string NormalizeInteractionMode(string? value) =>
    value == InteractionClick ? InteractionClick : InteractionHover;

    public static int NormalizeAutoHideDelay(int value) =>
    Math.Clamp(value, MinimumAutoHideDelaySeconds, MaximumAutoHideDelaySeconds);

    public static int ParseAutoHideDelay(string? stored) =>
    int.TryParse(stored, System.Globalization.NumberStyles.Integer,
        System.Globalization.CultureInfo.InvariantCulture, out var value)
        ? NormalizeAutoHideDelay(value)
        : 3;

    public const string TopLeft = "TopLeft";
    public const string TopCenter = "TopCenter";
    public const string TopRight = "TopRight";
    public const string BottomCenter = "BottomCenter";

    public const string SizeCompact = "Compact";
    public const string SizeNormal = "Normal";
    public const string SizeLarge = "Large";

    public const string ContentMinimal = "Minimal";
    public const string ContentStats = "Stats";
    public const string ContentFull = "Full";

    public static IReadOnlyList<string> Positions { get; } = new[]
    {
        TopLeft, TopCenter, TopRight, BottomCenter
    };

    public static IReadOnlyList<string> Sizes { get; } = new[]
    {
        SizeCompact, SizeNormal, SizeLarge
    };

    public static IReadOnlyList<string> Contents { get; } = new[]
    {
        ContentMinimal, ContentStats, ContentFull
    };

    public static string NormalizePosition(string? value) =>
        value is TopLeft or TopCenter or TopRight or BottomCenter ? value : TopCenter;

    public static string NormalizeSize(string? value) =>
        value is SizeCompact or SizeNormal or SizeLarge ? value : SizeNormal;

    public static string NormalizeContent(string? value) =>
        value is ContentMinimal or ContentStats or ContentFull ? value : ContentStats;

    public static bool ParseEnabled(string? stored) =>
        string.IsNullOrWhiteSpace(stored) || !bool.TryParse(stored, out var enabled) || enabled;

    public static bool ParseFullscreenAutoHide(string? stored) =>
        string.IsNullOrWhiteSpace(stored) || !bool.TryParse(stored, out var enabled) || enabled;

    public static double ParseOpacity(string? stored) =>
        double.TryParse(stored, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(value, 0.6, 1.0)
            : 1.0;

    /// <summary>Ukuran dasar (DIP) untuk ukuran pill terpilih. Skala hanya pada segmen ukuran, bukan font 1:1.</summary>
    public static DynamicIslandMetrics Metrics(string? size, double screenWidth = 0)
    {
        var normalized = NormalizeSize(size);
        var scale = normalized switch
        {
            SizeCompact => 0.88,
            SizeLarge => 1.12,
            _ => 1.0
        };
        return new DynamicIslandMetrics
        {
            CollapsedWidth = Math.Round(248 * scale),
            CollapsedHeight = Math.Round(44 * scale),
            MediaPillWidth = Math.Round(394 * scale),
            MediaPillRestWidth = Math.Round(216 * scale),
            MediaPillHeight = Math.Round(56 * scale),
            ExpandedWidth = Math.Round(456 * scale),
            ExpandedHeight = Math.Round(276 * scale),
            Scale = scale,
            CornerRadius = Math.Round(18 * scale),
            TopMargin = normalized == SizeCompact ? 8 : 10,
            ScreenWidth = screenWidth
        };
    }

    /// <summary>Posisi kiri-atas (DIP) pill di dalam WorkArea layar.</summary>
    public static (double X, double Y) Place(string? position, double width, double height,
        double areaX, double areaY, double areaWidth, double areaHeight, double topMargin, bool isLine = false)
    {
        var normalized = NormalizePosition(position);
        var edgeMargin = isLine ? 0 : topMargin;
        var x = normalized switch
        {
            TopLeft => areaX + 16,
            TopRight => areaX + Math.Max(16, areaWidth - width - 16),
            BottomCenter => areaX + Math.Max(16, (areaWidth - width) / 2),
            _ => areaX + Math.Max(16, (areaWidth - width) / 2)
        };
        var y = normalized == BottomCenter
            ? areaY + Math.Max(16, areaHeight - height - 16)
            : areaY + edgeMargin;
        return (Math.Round(x), Math.Round(y));
    }

    public static string DescribePosition(string? position) => NormalizePosition(position) switch
    {
        TopLeft => LocalizationRuntime.Current?.GetString("islandui.position.topLeft", "Top left") ?? "Top left",
        TopRight => LocalizationRuntime.Current?.GetString("islandui.position.topRight", "Top right") ?? "Top right",
        BottomCenter => LocalizationRuntime.Current?.GetString("islandui.position.bottomCenter", "Bottom center") ?? "Bottom center",
        _ => LocalizationRuntime.Current?.GetString("islandui.position.topCenter", "Top center") ?? "Top center"
    };
}
