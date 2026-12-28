using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.Services;

/// <summary>App chrome preference. Explicit pack icons and saved script choices keep their keys.</summary>
public sealed partial class AppIconAppearance : ObservableObject
{
    public const string SettingKey = "Settings.IconPack";
    public static AppIconAppearance Current { get; } = new();

    [ObservableProperty] private string? _pack;

    public void Select(string? id) => Pack = IconService.Catalog.Packs.FirstOrDefault(p => p.Id == id)?.Id
        ?? IconService.Catalog.Packs[0].Id;
}

/// <summary>Resolves an existing chrome glyph by resource identity; unknown or authored glyphs keep their shape.</summary>
public sealed class AppIconPresentationConverter : IMultiValueConverter
{
    private static readonly ConditionalWeakTable<Application, CatalogLookup> Lookups = new();

    // Equivalent actions whose legacy names do not match the canonical catalog name.
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["IconFile"] = "file-text", ["IconPhoto"] = "image", ["IconEdit"] = "edit-3",
        ["IconOpenWindow"] = "external-link", ["IconReload"] = "rotate-cw", ["IconRetry"] = "rotate-cw",
        ["IconBolt"] = "zap", ["IconExtension"] = "puzzle", ["IconDotsVertical"] = "grip-vertical",
        ["IconX2"] = "x", ["IconCheck2"] = "check"
    };

    private sealed class CatalogLookup
    {
        public Dictionary<Geometry, string> Chrome { get; } = new(ReferenceEqualityComparer.Instance);
        public HashSet<Geometry> Baked { get; } = new(ReferenceEqualityComparer.Instance);

        public CatalogLookup(Application app)
        {
            StreamGeometry? Get(string key) => app.TryGetResource(key, null, out var value) ? value as StreamGeometry : null;
            foreach (var name in IconService.Catalog.Names)
            {
                var key = "Icon" + string.Concat(name.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
                if (Get(key) is { } glyph) Chrome.TryAdd(glyph, name);
                // Generated legacy aliases are separate resource instances, with baked outlines too.
                if (Get(name) is { } alias) Baked.Add(alias);
            }
            foreach (var (key, name) in Aliases)
                if (Get(key) is { } glyph) Chrome.TryAdd(glyph, name);
            foreach (var icon in IconService.Catalog.Icons)
                if (Get(icon.Key) is { } glyph) Baked.Add(glyph);
        }
    }

    public sealed record Presentation(Geometry? Geometry, IBrush? Fill, IBrush? Stroke);

    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var glyph = values[0] as Geometry;
        var brush = values[2] as IBrush;
        if (glyph is null || Application.Current is not { } app)
            return new Presentation(glyph, null, brush);

        var lookup = Lookups.GetValue(app, static owner => new CatalogLookup(owner));
        if (lookup.Baked.Contains(glyph))
            return new Presentation(glyph, brush, null);
        if (values[1] is string pack && !(values[3] is Avalonia.Controls.Classes classes && classes.Contains("fixedGlyph"))
            && lookup.Chrome.TryGetValue(glyph, out var name)
            && IconService.Resolve($"RustIcon:{pack}:{name}") is { } themed)
            return new Presentation(themed, brush, null);
        return new Presentation(glyph, null, brush);
    }
}
