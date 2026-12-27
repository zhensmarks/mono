using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

/// <summary>Opsi tab Island yang dapat dipin dan diurutkan user.</summary>
public sealed partial class IslandPageChoice : ObservableObject
{
    public IslandPageChoice(IslandPageDefinition definition, bool isPinned, int order)
    {
        Definition = definition;
        _isPinned = isPinned;
        _order = order;
    }

    public IslandPageDefinition Definition { get; }
    public string Id => Definition.Id;
    public string Route => Definition.Route;
    public string Label => LocalizationRuntime.Current?.GetString(Definition.Label, EnglishLabel) ?? EnglishLabel;

    private string EnglishLabel => Id switch
    {
        "home" => "Home", "desk" => "Focus", "water" => "Water", "files" => "Files", "transfer" => "Transfer", "media" => "Media",
        "calendar" => "Calendar", "conversation" => "Quick Notes", "notifs" => "Notifications",
        "settings" => "Settings", _ => Definition.Label
    };

    public void RefreshLabel() => OnPropertyChanged(nameof(Label));
    public string IconKey => Definition.IconKey;

    [ObservableProperty] private bool _isPinned;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private int _order;

    /// <summary>Diberi oleh DynamicIslandViewModel agar perubahan checkbox tersimpan satu sumber.</summary>
    public Action<IslandPageChoice>? Changed { get; set; }

    partial void OnIsPinnedChanged(bool value) => Changed?.Invoke(this);
    partial void OnOrderChanged(int value) => Changed?.Invoke(this);
}
