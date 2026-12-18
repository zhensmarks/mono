using System.Text.Json;
using BMachine.SDK;
using BMachine.UI.Models;

namespace BMachine.UI.Services;

public sealed class WorkspacePresetService(IDatabase database)
{
    public const string SettingKey = "Settings.Workspace.Preset.Default";
    private static readonly string[] VisibilityNames = ["Batch", "Locker", "Point", "Explorer", "Master", "Doc", "Tone"];

    public async Task SaveAsync(WorkspacePreset preset)
    {
        var json = JsonSerializer.Serialize(new { version = 1, name = "Default", visibility = preset });
        await database.SetAsync(SettingKey, json);
    }

    public async Task<WorkspacePreset?> RestoreAsync()
    {
        var json = await database.GetAsync<string>(SettingKey);
        if (string.IsNullOrWhiteSpace(json) || json.Length > 4096) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!HasExactProperties(root, ["version", "name", "visibility"]) ||
                !root.GetProperty("version").TryGetInt32(out var version) || version != 1 ||
                root.GetProperty("name").ValueKind != JsonValueKind.String ||
                root.GetProperty("name").GetString() != "Default") return null;
            var visibility = root.GetProperty("visibility");
            if (!HasExactProperties(visibility, VisibilityNames)) return null;
            foreach (var property in visibility.EnumerateObject())
                if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            return new WorkspacePreset(
                visibility.GetProperty("Batch").GetBoolean(), visibility.GetProperty("Locker").GetBoolean(),
                visibility.GetProperty("Point").GetBoolean(), visibility.GetProperty("Explorer").GetBoolean(),
                visibility.GetProperty("Master").GetBoolean(), visibility.GetProperty("Doc").GetBoolean(),
                visibility.GetProperty("Tone").GetBoolean());
        }
        catch (JsonException failure) { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "WorkspacePresetService", "RestoreAsync", failure);  return null; }
        catch (InvalidOperationException failure) { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "WorkspacePresetService", "RestoreAsync", failure); return null; }
    }

    private static bool HasExactProperties(JsonElement element, string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) return false;
        var properties = element.EnumerateObject().Select(p => p.Name).ToArray();
        return properties.Length == names.Length && properties.Distinct(StringComparer.Ordinal).Count() == names.Length &&
               properties.All(name => names.Contains(name, StringComparer.Ordinal));
    }
}
