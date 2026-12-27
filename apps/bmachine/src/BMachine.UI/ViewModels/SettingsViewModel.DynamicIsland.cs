using Avalonia;
using BMachine.UI.Messages;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;

namespace BMachine.UI.ViewModels;

public partial class SettingsViewModel
{
    private static readonly string[] DynamicIslandPositions =
    {
        DynamicIslandAppearance.TopCenter,
        DynamicIslandAppearance.TopLeft,
        DynamicIslandAppearance.TopRight,
        DynamicIslandAppearance.BottomCenter
    };

    private static readonly string[] DynamicIslandSizes =
    {
        DynamicIslandAppearance.SizeCompact,
        DynamicIslandAppearance.SizeNormal,
        DynamicIslandAppearance.SizeLarge
    };

    private static readonly string[] DynamicIslandContents =
    {
        DynamicIslandAppearance.ContentMinimal,
        DynamicIslandAppearance.ContentStats,
        DynamicIslandAppearance.ContentFull
    };

    private static readonly string[] DynamicIslandActivationModeOptions =
    {
        DynamicIslandAppearance.InteractionClick,
        DynamicIslandAppearance.InteractionHover
    };

    [ObservableProperty] private bool _isDynamicIslandEnabled = true;
    [ObservableProperty] private int _dynamicIslandPositionIndex;
    [ObservableProperty] private int _dynamicIslandSizeIndex = 1;
    [ObservableProperty] private int _dynamicIslandContentIndex = 1;
    [ObservableProperty] private bool _dynamicIslandAutoHide = true;
    [ObservableProperty] private bool _dynamicIslandFullscreenAutoHide = true;
    [ObservableProperty] private int _dynamicIslandAutoHideDelaySeconds = 3;
    [ObservableProperty] private string _dynamicIslandActivationMode = DynamicIslandAppearance.InteractionHover;
    [ObservableProperty] private double _dynamicIslandOpacity = 1.0;

    public IReadOnlyList<string> DynamicIslandActivationModes => DynamicIslandActivationModeOptions;
    public Task DynamicIslandSettingsChangeTask { get; private set; } = Task.CompletedTask;
    public DynamicIslandViewModel DynamicIslandPreview { get; } = new();

    public double DynamicIslandOpacityPercent
    {
        get => DynamicIslandOpacity * 100;
        set => DynamicIslandOpacity = System.Math.Clamp(value / 100, 0.6, 1.0);
    }

    public string DynamicIslandPositionLabel => DynamicIslandPositions[
        System.Math.Clamp(DynamicIslandPositionIndex, 0, DynamicIslandPositions.Length - 1)] switch
    {
        DynamicIslandAppearance.TopLeft => "Atas kiri",
        DynamicIslandAppearance.TopRight => "Atas kanan",
        DynamicIslandAppearance.BottomCenter => "Bawah tengah",
        _ => "Atas tengah"
    };

    partial void OnIsDynamicIslandEnabledChanged(bool value)
    {
        SyncIslandPreview();
        if (!_isInitializing) PersistDynamicIsland(DynamicIslandAppearance.SettingKey, value.ToString());
    }

    partial void OnDynamicIslandPositionIndexChanged(int value)
    {
        SyncIslandPreview();
        if (!_isInitializing)
            PersistDynamicIsland(DynamicIslandAppearance.PositionKey,
                DynamicIslandPositions[System.Math.Clamp(value, 0, DynamicIslandPositions.Length - 1)]);
    }

    partial void OnDynamicIslandSizeIndexChanged(int value)
    {
        SyncIslandPreview();
        if (!_isInitializing)
            PersistDynamicIsland(DynamicIslandAppearance.SizeKey,
                DynamicIslandSizes[System.Math.Clamp(value, 0, DynamicIslandSizes.Length - 1)]);
    }

    partial void OnDynamicIslandContentIndexChanged(int value)
    {
        SyncIslandPreview();
        if (!_isInitializing)
            PersistDynamicIsland(DynamicIslandAppearance.ContentKey,
                DynamicIslandContents[System.Math.Clamp(value, 0, DynamicIslandContents.Length - 1)]);
    }

    partial void OnDynamicIslandAutoHideChanged(bool value)
    {
        SyncIslandPreview();
        if (!_isInitializing) PersistDynamicIsland(DynamicIslandAppearance.AutoHideKey, value.ToString());
    }

    partial void OnDynamicIslandFullscreenAutoHideChanged(bool value)
    {
        SyncIslandPreview();
        if (!_isInitializing) PersistDynamicIsland(DynamicIslandAppearance.FullscreenAutoHideKey, value.ToString());
    }

    partial void OnDynamicIslandAutoHideDelaySecondsChanged(int value)
    {
        var normalized = DynamicIslandAppearance.NormalizeAutoHideDelay(value);
        if (normalized != value)
        {
            DynamicIslandAutoHideDelaySeconds = normalized;
            return;
        }
        SyncIslandPreview();
        if (!_isInitializing)
            PersistDynamicIsland(DynamicIslandAppearance.AutoHideDelayKey,
                normalized.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    partial void OnDynamicIslandActivationModeChanged(string value)
    {
        var normalized = DynamicIslandAppearance.NormalizeInteractionMode(value);
        if (normalized != value)
        {
            DynamicIslandActivationMode = normalized;
            return;
        }
        SyncIslandPreview();
        if (!_isInitializing) PersistDynamicIsland(DynamicIslandAppearance.InteractionModeKey, normalized);
    }

    partial void OnDynamicIslandOpacityChanged(double value)
    {
        OnPropertyChanged(nameof(DynamicIslandOpacityPercent));
        SyncIslandPreview();
        if (!_isInitializing)
            PersistDynamicIsland(DynamicIslandAppearance.OpacityKey,
                System.Math.Clamp(value, 0.6, 1.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
    }

    private async Task LoadDynamicIslandSettingsAsync()
    {
        if (_database is null) return;
        IsDynamicIslandEnabled = DynamicIslandAppearance.ParseEnabled(
            await _database.GetAsync<string>(DynamicIslandAppearance.SettingKey));
        var position = DynamicIslandAppearance.NormalizePosition(
            await _database.GetAsync<string>(DynamicIslandAppearance.PositionKey));
        DynamicIslandPositionIndex = System.Math.Max(0, System.Array.IndexOf(DynamicIslandPositions, position));
        var size = DynamicIslandAppearance.NormalizeSize(
            await _database.GetAsync<string>(DynamicIslandAppearance.SizeKey));
        DynamicIslandSizeIndex = System.Math.Max(0, System.Array.IndexOf(DynamicIslandSizes, size));
        var content = DynamicIslandAppearance.NormalizeContent(
            await _database.GetAsync<string>(DynamicIslandAppearance.ContentKey));
        DynamicIslandContentIndex = System.Math.Max(0, System.Array.IndexOf(DynamicIslandContents, content));
        var autoHide = await _database.GetAsync<string>(DynamicIslandAppearance.AutoHideKey);
        DynamicIslandAutoHide = autoHide is null || !bool.TryParse(autoHide, out var enabled) || enabled;
        DynamicIslandFullscreenAutoHide = DynamicIslandAppearance.ParseFullscreenAutoHide(
            await _database.GetAsync<string>(DynamicIslandAppearance.FullscreenAutoHideKey));
        DynamicIslandAutoHideDelaySeconds = DynamicIslandAppearance.ParseAutoHideDelay(
            await _database.GetAsync<string>(DynamicIslandAppearance.AutoHideDelayKey));
        DynamicIslandActivationMode = DynamicIslandAppearance.NormalizeInteractionMode(
            await _database.GetAsync<string>(DynamicIslandAppearance.InteractionModeKey));
        DynamicIslandOpacity = DynamicIslandAppearance.ParseOpacity(
            await _database.GetAsync<string>(DynamicIslandAppearance.OpacityKey));
        SyncIslandPreview();
    }

    private void PersistDynamicIsland(string key, string value)
    {
        DynamicIslandSettingsChangeTask = PersistDynamicIslandAsync(key, value);
        WeakReferenceMessenger.Default.Send(new DynamicIslandChangedMessage(key, value));
    }

    private async Task PersistDynamicIslandAsync(string key, string value)
    {
        if (_database is not null) await _database.SetAsync(key, value);
    }

    public void SyncIslandPreview()
    {
        var preview = DynamicIslandPreview;
        preview.IsEnabled = IsDynamicIslandEnabled;
        preview.Position = DynamicIslandPositions[System.Math.Clamp(DynamicIslandPositionIndex, 0, DynamicIslandPositions.Length - 1)];
        preview.Size = DynamicIslandSizes[System.Math.Clamp(DynamicIslandSizeIndex, 0, DynamicIslandSizes.Length - 1)];
        preview.Content = DynamicIslandContents[System.Math.Clamp(DynamicIslandContentIndex, 0, DynamicIslandContents.Length - 1)];
        preview.AutoHide = DynamicIslandAutoHide;
        preview.FullscreenAutoHide = DynamicIslandFullscreenAutoHide;
        preview.AutoHideDelaySeconds = DynamicIslandAppearance.NormalizeAutoHideDelay(DynamicIslandAutoHideDelaySeconds);
        preview.InteractionMode = DynamicIslandAppearance.NormalizeInteractionMode(DynamicIslandActivationMode);
        preview.Opacity = DynamicIslandOpacity;
        preview.IsSakuga = Application.Current?.Resources["SakugaEnabled"] is true;
        preview.UpdateClock(System.DateTime.Now);
        OnPropertyChanged(nameof(DynamicIslandPositionLabel));
    }
}
