using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

/// <summary>Satu baris toggle widget di halaman Pengaturan island.</summary>
public sealed partial class IslandWidgetToggle : ObservableObject
{
    private string _labelKey;

    public IslandWidgetToggle(string id, string labelKey)
    {
        Id = id;
        _labelKey = labelKey;
    }

    public string Id { get; }
    public string Label => LocalizationRuntime.Current?.GetString(_labelKey, EnglishLabel) ?? EnglishLabel;
    private string EnglishLabel => Id switch
    {
        "home.clock" => "Clock", "home.media" => "Media", "home.focus" => "Focus and water", "home.schedule" => "Schedule",
        "water.reminder" => "Water reminder", "files.clipboard" => "Clipboard",
        "files.recent" => "Recent files", "media.player" => "Player", "media.lyrics" => "Lyrics",
        "calendar.month" => "Month view", "calendar.today" => "Today", _ => _labelKey
    };
    public void RefreshLabel() => OnPropertyChanged(nameof(Label));
    public System.Action<IslandWidgetToggle>? Changed { get; set; }

    [ObservableProperty] private bool _isVisible = true;

    partial void OnIsVisibleChanged(bool value) => Changed?.Invoke(this);
}
