using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using System.Text.Json;

namespace BMachine.UI.Services;

public sealed record IconPack(string Id, string DisplayName);
public sealed class CatalogIcon
{
    public string Key { get; init; } = "";
    public string Pack { get; init; } = "";
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public bool IsFilled { get; init; }
    public bool IsFallback { get; init; }
    public bool IsSelected { get; set; }
    public string DisplayName => $"{Pack} · {Name}" + (IsFallback ? " (Lucide fallback)" : "");
    public StreamGeometry? Geometry => IconService.Resolve(Key);
}
public sealed class RustIconCatalog
{
    public List<string> Names { get; init; } = new();
    public List<IconPack> Packs { get; init; } = new();
    public List<CatalogIcon> Icons { get; init; } = new();
}

/// <summary>Additive catalog. Existing Icon* resources and saved keys are never renamed.</summary>
public static class IconService
{
    private static readonly Lazy<RustIconCatalog> Data = new(() =>
    {
        using var stream = AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Icons/RustIconCatalog.json"));
        return JsonSerializer.Deserialize<RustIconCatalog>(stream) ?? throw new InvalidDataException("Missing Rust icon catalog");
    });
    public static RustIconCatalog Catalog => Data.Value;
    private static readonly Lazy<IReadOnlyList<CatalogIcon>> Legacy = new(() =>
    {
        using var stream = AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Icons/LegacyIconKeys.json"));
        return (JsonSerializer.Deserialize<List<string>>(stream) ?? new())
            .Select(key => new CatalogIcon { Key = key, Name = key, Pack = "legacy" }).ToArray();
    });
    public static IReadOnlyList<CatalogIcon> LegacyIcons => Legacy.Value;
    public static StreamGeometry? Resolve(string? key) =>
        !string.IsNullOrEmpty(key) && Application.Current?.TryGetResource(key, null, out var value) == true
            ? value as StreamGeometry : null;
}
