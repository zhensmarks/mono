using System.Text;
using System.Text.Json;
using Avalonia.Platform;
using ImageMagick;
using Jint;
using Jint.Native;

namespace BMachine.UI.Services;

public sealed record PortraitRecipe(string Seed, string Style, Dictionary<string, string> Traits, string? Background = null)
{
    public int Scale { get; init; } = 100;
    public int Rotation { get; init; }

    // Optional editor drafts; older recipes still deserialize with only their active traits.
    public Dictionary<string, Dictionary<string, string>>? StyleTraits { get; init; }
}
public sealed record PortraitStyle(string Name, Dictionary<string, string[]> Options, string[] Palette);

/// <summary>Bundled MIT Inkfolk 1.1.0 renderer. No CLR access, web service or external JS process.</summary>
public sealed class InkfolkPortraitService
{
    private static readonly Lazy<string> Source = new(() =>
    {
        using var stream = AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Inkfolk/renderer.js"));
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });
    private readonly Engine _engine = new Engine(options => options
        .TimeoutInterval(TimeSpan.FromSeconds(3)).MaxStatements(500_000).LimitRecursion(64));
    public IReadOnlyDictionary<string, PortraitStyle> Styles { get; }

    public InkfolkPortraitService()
    {
        // Inkfolk uses form encoding to build deterministic SVG IDs; Jint has no browser URL API.
        _engine.Execute("""
            class URLSearchParams {
              constructor(init) { this.fields = new Map(Object.entries(init)); }
              set(key, value) { this.fields.set(key, value); }
              toString() {
                const encode = value => encodeURIComponent(value).replace(/%20/g, '+')
                  .replace(/[!'()~]/g, char => '%' + char.charCodeAt(0).toString(16).toUpperCase());
                return Array.from(this.fields, ([k,v]) => encode(k) + '=' + encode(v)).join('&');
              }
            }
            """);
        _engine.Execute(Source.Value);
        var json = _engine.Evaluate("JSON.stringify(Object.fromEntries(Inkfolk.styleIds.map(id => [id, Inkfolk.getStyle(id)])))").AsString();
        Styles = JsonSerializer.Deserialize<Dictionary<string, PortraitStyle>>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    public string RenderSvg(PortraitRecipe recipe, int size)
    {
        var json = JsonSerializer.Serialize(new { seed = recipe.Seed, style = recipe.Style, traits = recipe.Traits,
            background = recipe.Background, size, scale = Math.Clamp(recipe.Scale, 50, 120), rotate = Math.Clamp(recipe.Rotation, -45, 45), motion = false });
        _engine.SetValue("portraitInput", JsValue.FromObject(_engine, json));
        return _engine.Evaluate("(()=>{const o=JSON.parse(portraitInput); if(o.background===null) delete o.background; return Inkfolk.createAvatar(o)})()").AsString();
    }

    public byte[] RenderPng(PortraitRecipe recipe, int size)
    {
        var svg = RenderSvg(recipe, size);
        using var image = new MagickImage(Encoding.UTF8.GetBytes(svg), new MagickReadSettings { Format = MagickFormat.Svg, BackgroundColor = MagickColors.Transparent });
        if (image.Width != size || image.Height != size)
            throw new InvalidDataException("Inkfolk menghasilkan ukuran gambar yang tidak sesuai.");
        return image.ToByteArray(MagickFormat.Png32);
    }

    public static string Save(PortraitRecipe recipe, byte[] png, string folder)
    {
        Directory.CreateDirectory(folder);
        var pngPath = Path.Combine(folder, $"inkfolk-{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllBytes(pngPath, png);
            File.WriteAllText(Path.ChangeExtension(pngPath, ".json"), JsonSerializer.Serialize(recipe));
            return "custom:" + pngPath;
        }
        catch
        {
            File.Delete(pngPath);
            File.Delete(Path.ChangeExtension(pngPath, ".json"));
            throw;
        }
    }

    public static PortraitRecipe? ReadSaved(string? avatarSource, string folder)
    {
        if (avatarSource?.StartsWith("custom:", StringComparison.Ordinal) != true) return null;
        var path = avatarSource[7..];
        try
        {
            if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)
                || !Path.GetFileName(path).StartsWith("inkfolk-", StringComparison.Ordinal)
                || !File.Exists(path)) return null;
            return JsonSerializer.Deserialize<PortraitRecipe>(File.ReadAllText(Path.ChangeExtension(path, ".json")));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
