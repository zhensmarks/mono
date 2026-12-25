using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.ViewModels;

/// <summary>Satu baris toggle widget di halaman Pengaturan island.</summary>
public sealed partial class IslandWidgetToggle : ObservableObject
{
    public IslandWidgetToggle(string id, string label)
    {
        Id = id;
        Label = label;
    }

    public string Id { get; }
    public string Label { get; }
    public System.Action<IslandWidgetToggle>? Changed { get; set; }

    [ObservableProperty] private bool _isVisible = true;

    partial void OnIsVisibleChanged(bool value) => Changed?.Invoke(this);
}
