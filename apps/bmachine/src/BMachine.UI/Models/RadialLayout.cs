using Avalonia;
using System.IO;

namespace BMachine.UI.Models;

/// <summary>Geometry, eligible sources, and per-parent order shared by the live wheel and Settings.</summary>
internal static class RadialLayout
{
    internal const int InnerCapacity = 7;
    internal const double InnerRadius = 72;
    internal const double OuterRadius = 128;
    internal const string ScriptToolboxKey = "__tb_group__";
    private static readonly int[] InnerAngles = { 0, 45, 315, 90, 270, 135, 225 };

    internal static double InnerAngle(int index) => InnerAngles[index];
    internal static double OuterStep(int count) => Math.Min(45.0, 360.0 / Math.Max(1, count));
    internal static double OuterAngle(double parent, int index, int count) =>
        ((parent + OuterStep(count) * (index - (count - 1) / 2.0)) % 360.0 + 360.0) % 360.0;

    internal static Point CenterAt(double center, double radius, double angle)
    {
        var radians = (angle - 90) * (Math.PI / 180.0);
        return new Point(center + radius * Math.Cos(radians), center + radius * Math.Sin(radians));
    }

    internal static List<string> ScriptToolboxFiles(IEnumerable<string> actionJsx) => actionJsx
        .Where(p => Path.GetFileName(p).StartsWith("_tb_", StringComparison.OrdinalIgnoreCase))
        .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToList();

    internal static List<string> GroupFiles(string actionPath, RadialGroupConfig group) => group.Members
        .Select(name => Path.Combine(actionPath, name)).Where(File.Exists)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToList();

    internal static string MemberName(string file, ScriptConfig? alias) => !string.IsNullOrWhiteSpace(alias?.Name)
        ? alias.Name : Path.GetFileNameWithoutExtension(file).TrimStart('_').Replace('_', ' ').Trim();

    // Namespaces the radial-only preference from script aliases: Windows filenames cannot contain ':'.
    private const string OrderPrefix = "__radial_submenu__:";
    internal static string OrderKey(string parent) => OrderPrefix + parent.ToLowerInvariant();
    internal static bool IsOrderKey(string key) => key.StartsWith(OrderPrefix, StringComparison.Ordinal);

    internal static T[] Order<T>(IEnumerable<T> items, Func<T, string> identity, IReadOnlyList<string>? saved)
    {
        if (saved == null || saved.Count == 0) return items.ToArray();
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < saved.Count; i++) ranks.TryAdd(saved[i], i);
        return items.OrderBy(x => ranks.GetValueOrDefault(identity(x), int.MaxValue)).ToArray();
    }

    // Preserve unavailable IDs so enabling a module or restoring a DOC tab does not reset its order.
    internal static string[] Swap(IReadOnlyList<string>? saved, IEnumerable<string> visible, string source, string target)
    {
        var all = (saved ?? Array.Empty<string>()).Concat(visible).Distinct(StringComparer.Ordinal).ToArray();
        var from = Array.IndexOf(all, source);
        var to = Array.IndexOf(all, target);
        if (from >= 0 && to >= 0) (all[from], all[to]) = (all[to], all[from]);
        return all;
    }

    internal static string NativeModuleIcon(string icon) => icon switch
    {
        "layers" => "IconLayers", "type" => "IconEdit", "copy" => "IconCopy", _ => "IconGrid"
    };
}
