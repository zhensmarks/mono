using Avalonia.Data.Converters;

namespace BMachine.UI.Controls;

/// <summary>Shared layout values for the expandable Dynamic Island surface.</summary>
public static class IslandLayout
{
    // The home clock shares a 2x2 grid card with the stats row; keep it small enough that it
    // never collides with the stats at any island size.
    public static readonly IValueConverter ClockFontSize =
        new FuncValueConverter<string, double>(size =>
            size == "Compact" ? 25 : size == "Large" ? 34 : 30);
}
