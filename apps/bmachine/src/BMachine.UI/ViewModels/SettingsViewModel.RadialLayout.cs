using System.IO;
using Avalonia;
using BMachine.UI.Messages;
using BMachine.UI.Models;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;

namespace BMachine.UI.ViewModels;

public sealed record RadialSubmenuParent(string Key, string Name);
public sealed record RadialOuterEditorSlot(string Id, ScriptItem Item, double Angle, double X, double Y, double Size, double Sweep)
{
    public double StartAngle => Angle - Sweep / 2;
}

public partial class SettingsViewModel
{
    private static string RadialActionPath => Path.Combine(AppContext.BaseDirectory, "Scripts", "Action");
    private static List<string> ScriptToolboxFiles() => RadialLayout.ScriptToolboxFiles(Directory.Exists(RadialActionPath)
        ? Directory.EnumerateFiles(RadialActionPath, "*.jsx") : Array.Empty<string>());

    private static string RadialText(string key, string fallback) =>
        LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;

    private static RadialSubmenuParent NoSubmenu =>
        new("", RadialText("settingsradial.parentOnly", "Parent button only"));
    [ObservableProperty] private IReadOnlyList<RadialSubmenuParent> _radialSubmenuParents = new[] { NoSubmenu };
    [ObservableProperty] private RadialSubmenuParent? _selectedRadialSubmenuParent = NoSubmenu;
    [ObservableProperty] private IReadOnlyList<RadialOuterEditorSlot> _radialOuterSlots = Array.Empty<RadialOuterEditorSlot>();
    [ObservableProperty] private string _radialLayoutHint = RadialText("settingsradial.hint.dragParent", "Drag a parent button to change the order.");
    [ObservableProperty] private double _radialSelectionX;
    [ObservableProperty] private double _radialSelectionY;
    [ObservableProperty] private bool _hasRadialSubmenuSelection;
    private OuterDrag? _outerDrag;

    private sealed record OuterDrag(string ParentKey, string SourceId, RadialOuterEditorSlot[] Original)
    {
        public int? TargetIndex { get; set; }
    }

    private static bool HasSubmenu(ScriptItem item) => item.Type == "GRP" ||
        RadialMenuViewModel.IsNativeToolboxScript(item.OriginalName) ||
        RadialMenuViewModel.IsDocActionScript(item.OriginalName, item.Name);

    private void RebuildRadialSubmenuParents()
    {
        var key = SelectedRadialSubmenuParent?.Key;
        RadialSubmenuParents = new[] { NoSubmenu }.Concat(RadialSlots
            .Where(s => s.Script is { } item && HasSubmenu(item))
            .Select(s => new RadialSubmenuParent(s.Script!.OriginalName, s.Script.Name))).ToArray();
        SelectRadialSubmenu(key);
    }

    internal bool SelectRadialSubmenu(string? key)
    {
        var parent = RadialSubmenuParents.FirstOrDefault(p => p.Key == key);
        SelectedRadialSubmenuParent = parent ?? NoSubmenu;
        RefreshRadialOuterSlots();
        return parent != null && parent != NoSubmenu;
    }

    partial void OnSelectedRadialSubmenuParentChanged(RadialSubmenuParent? value) => RefreshRadialOuterSlots();

    private void RefreshRadialOuterSlots()
    {
        _outerDrag = null;
        var key = SelectedRadialSubmenuParent?.Key;
        var owner = RadialSlots.FirstOrDefault(s => key != null && s.Script?.OriginalName == key);
        HasRadialSubmenuSelection = owner?.Script != null;
        if (owner?.Script is not { } script)
        {
            RadialOuterSlots = Array.Empty<RadialOuterEditorSlot>();
            RadialLayoutHint = RadialText("settingsradial.hint.pickSubmenu", "Drag a parent button. Click a group or pick a submenu to see the outer ring.");
            return;
        }

        RadialSelectionX = owner.X + 56;
        RadialSelectionY = owner.Y + 56;
        var choices = RadialLayout.Order(OuterChoices(script), item => item.OriginalName,
            _scriptAliases.GetValueOrDefault(RadialLayout.OrderKey(script.OriginalName))?.SubmenuOrder);
        RadialOuterSlots = choices.Select((item, i) =>
        {
            double angle = RadialLayout.OuterAngle(owner.Angle, i, choices.Length);
            var center = RadialLayout.CenterAt(160, RadialLayout.OuterRadius, angle);
            // Keep markers inside their angular sector when an unusually large catalog is present.
            double size = Math.Min(36, 0.85 * 2 * RadialLayout.OuterRadius * Math.Sin(RadialLayout.OuterStep(choices.Length) * Math.PI / 360));
            return new RadialOuterEditorSlot(item.OriginalName, item, angle,
                center.X - size / 2, center.Y - size / 2, size, RadialLayout.OuterStep(choices.Length));
        }).ToArray();
        RadialLayoutHint = choices.Length switch
        {
            0 => RadialText("settingsradial.hint.emptyOuter", "There is no outer ring right now. DOC options appear when at least two tabs are available."),
            1 => RadialText("settingsradial.hint.singleOuter", "The outer ring holds one item."),
            _ => RadialText("settingsradial.hint.swapOuter", "Drag an outer-ring item onto another to swap positions. Esc cancels."),
        };
    }

    private IEnumerable<ScriptItem> OuterChoices(ScriptItem parent)
    {
        if (parent.Type == "GRP")
        {
            var group = RadialGroups.FirstOrDefault(g => g.Key == parent.OriginalName);
            var files = parent.OriginalName == RadialLayout.ScriptToolboxKey ? ScriptToolboxFiles()
                : group == null ? new List<string>() : RadialLayout.GroupFiles(RadialActionPath, group);
            return files.Select(path =>
            {
                var id = Path.GetFileName(path);
                var alias = _scriptAliases.GetValueOrDefault(id);
                return new ScriptItem { OriginalName = id, Name = RadialLayout.MemberName(id, alias),
                    ShortCode = alias?.Code ?? "", IconKey = alias?.IconKey ?? "" };
            });
        }
        if (RadialMenuViewModel.IsNativeToolboxScript(parent.OriginalName))
            return ToolboxViewModel.CreateModuleCatalog().Where(module => module.IsEnabled).Select(module =>
                new ScriptItem { OriginalName = module.TargetTab.ToString(), Name = module.Name,
                    IconKey = RadialLayout.NativeModuleIcon(module.Icon) });

        var request = WeakReferenceMessenger.Default.Send(new GetDocTabsRequestMessage());
        return request.HasReceivedResponse && request.Response.Count > 1 ? request.Response.Select(tab =>
            new ScriptItem { OriginalName = tab.Id, Name = string.IsNullOrWhiteSpace(tab.Title) ? $"Tab {tab.Number}" : tab.Title,
                ShortCode = tab.Number.ToString() }) : Array.Empty<ScriptItem>();
    }

    internal bool BeginRadialOuterPreview(string sourceId)
    {
        if (SelectedRadialSubmenuParent is not { } parent || RadialOuterSlots.Count < 2 ||
            !RadialOuterSlots.Any(x => x.Id == sourceId)) return false;
        _outerDrag = new OuterDrag(parent.Key, sourceId, RadialOuterSlots.ToArray());
        return true;
    }

    internal void PreviewRadialOuterSwap(int? index)
    {
        if (_outerDrag is not { } drag || drag.TargetIndex == index) return;
        var draft = drag.Original.ToArray();
        var source = Array.FindIndex(draft, s => s.Id == drag.SourceId);
        drag.TargetIndex = index >= 0 && index < draft.Length && index != source ? index : null;
        if (drag.TargetIndex is int target)
        {
            var sourceSlot = draft[source];
            var targetSlot = draft[target];
            // Move contents, not the angular slot geometry.
            draft[source] = sourceSlot with { Id = targetSlot.Id, Item = targetSlot.Item };
            draft[target] = targetSlot with { Id = sourceSlot.Id, Item = sourceSlot.Item };
        }
        RadialOuterSlots = draft;
    }

    internal void CancelRadialOuterPreview()
    {
        if (_outerDrag is not { } drag) return;
        _outerDrag = null;
        RadialOuterSlots = drag.Original;
    }

    internal void CommitRadialOuterPreview()
    {
        if (_outerDrag is not { TargetIndex: int target } drag) { CancelRadialOuterPreview(); return; }
        _outerDrag = null;
        var key = RadialLayout.OrderKey(drag.ParentKey);
        var previous = _scriptAliases.GetValueOrDefault(key);
        var ordered = RadialLayout.Swap(previous?.SubmenuOrder, drag.Original.Select(x => x.Id), drag.SourceId, drag.Original[target].Id);
        _scriptAliases[key] = new ScriptConfig { SubmenuOrder = ordered };
        if (!SaveMetadata())
        {
            if (previous != null) _scriptAliases[key] = previous;
            else _scriptAliases.Remove(key);
            RadialOuterSlots = drag.Original;
            RadialLayoutHint = RadialText("settingsradial.hint.saveFailed", "The order could not be saved. The previous positions were restored.");
        }
    }
}
