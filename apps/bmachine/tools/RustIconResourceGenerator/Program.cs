using System.Text.Json;
using System.Xml.Linq;
using SkiaSharp;

var root = Path.GetFullPath(args[0]);
var assets = Path.Combine(root, "src/BMachine.UI/Assets/Icons");
using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(assets, "RustIconCatalog.json")));
XNamespace a = "https://github.com/avaloniaui";
XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
var dictionary = new XElement(a + "ResourceDictionary", new XAttribute("xmlns", a), new XAttribute(XNamespace.Xmlns + "x", x));
dictionary.Add(new XComment(" Generated from committed Rust paths. Outline strokes baked at per-pack widths with round caps/joins so existing PathIcon / StreamGeometry consumers render correctly. Sources and licenses: RustIconCatalog.json. "));
var legacy = XDocument.Load(Path.Combine(root, "src/BMachine.UI/Styles/TablerIcons.axaml"))
    .Descendants(a + "StreamGeometry").Select(e => (string)e.Attribute(x + "Key")!).ToHashSet();
var count = 0;
foreach (var icon in catalog.RootElement.GetProperty("Icons").EnumerateArray())
{
    var name = icon.GetProperty("Name").GetString()!;
    var pack = icon.GetProperty("Pack").GetString()!;
    using var source = SKPath.ParseSvgPathData(icon.GetProperty("Path").GetString());
    if (source is null || source.IsEmpty) throw new InvalidDataException($"Invalid Rust path: {pack}/{name}");
    using var filled = new SKPath();
    // Match compact desktop chrome without changing filled glyphs or the other packs.
    var strokeWidth = pack switch { "hairline" => 1.2f, "lucide" => 1.5f, _ => 1.8f };
    using var paint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = strokeWidth, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    if (icon.GetProperty("IsFilled").GetBoolean()) filled.AddPath(source);
    else if (!paint.GetFillPath(source, filled)) throw new InvalidDataException($"Could not widen {pack}/{name}");
    if (filled.IsEmpty || filled.Bounds.Width <= 0 || filled.Bounds.Height <= 0) throw new InvalidDataException($"Empty geometry: {pack}/{name}");
    var path = filled.ToSvgPathData();
    dictionary.Add(new XElement(a + "StreamGeometry", new XAttribute(x + "Key", icon.GetProperty("Key").GetString()!), path));
    if (pack == "hairline")
    {
        // Rust names and Rust's Icon + PascalCase scripts.json keys are aliases, never replacements of existing keys.
        dictionary.Add(new XElement(a + "StreamGeometry", new XAttribute(x + "Key", name), path));
        var key = "Icon" + string.Concat(name.Split('-').Select(s => char.ToUpperInvariant(s[0]) + s[1..]));
        if (!legacy.Contains(key)) dictionary.Add(new XElement(a + "StreamGeometry", new XAttribute(x + "Key", key), path));
    }
    count++;
}
var file = Path.Combine(root, "src/BMachine.UI/Styles/RustIcons.axaml");
new XDocument(dictionary).Save(file);
Console.WriteLine($"Generated and validated {count} glyphs in {file}; {dictionary.Elements().Count() - count} backward-compatible aliases.");
