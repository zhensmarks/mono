using Avalonia;
using Avalonia.Styling;
using Avalonia.Media;
using BMachine.SDK;
using BMachine.UI.Models;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;

public partial class SettingsViewModel
{
    private bool _appearanceDraftReady;
    private int _savedAppearanceThemeIndex;
    private int _savedAppearanceLanguageIndex;
    private string _savedAppearanceAccentHex = "#3B82F6";
    private string _savedAppearanceApplicationStyle = "Default";
    private bool _savedAppearanceReducedMotion;
    private string _savedAppearancePaletteId = "classic";

    [ObservableProperty] private AppearancePalette _appearanceDraftPalette = AppearancePalette.All[0];
    [ObservableProperty] private int _appearanceDraftThemeIndex = 1;
    [ObservableProperty] private int _appearanceDraftLanguageIndex;
    [ObservableProperty] private string _appearanceDraftAccentHex = "#3B82F6";
    [ObservableProperty] private string _appearanceDraftApplicationStyle = "Default";
    [ObservableProperty] private bool _appearanceDraftReducedMotion;

    public Task AppearanceSaveTask { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<ColorOption> AppearanceAccentSwatches => AccentColors
        .Where(option => option.Hex != "RANDOM" && option.Name != "Custom")
        .ToArray();

    public bool IsAppearanceDraftDirty => _appearanceDraftReady &&
        (AppearanceDraftThemeIndex != _savedAppearanceThemeIndex ||
         AppearanceDraftPalette.Id != _savedAppearancePaletteId ||
         AppearanceDraftLanguageIndex != _savedAppearanceLanguageIndex ||
         !string.Equals(AppearanceDraftAccentHex, _savedAppearanceAccentHex, StringComparison.OrdinalIgnoreCase) ||
         !string.Equals(AppearanceDraftApplicationStyle, _savedAppearanceApplicationStyle, StringComparison.Ordinal) ||
         AppearanceDraftReducedMotion != _savedAppearanceReducedMotion);

    public bool IsAppearanceReducedMotionAvailable => AppearanceDraftApplicationStyle == "Sakuga" && IsSakugaLicensed;

    partial void OnAppearanceDraftPaletteChanged(AppearancePalette value) => NotifyAppearanceDraftState();
    partial void OnAppearanceDraftThemeIndexChanged(int value) => NotifyAppearanceDraftState();
    partial void OnAppearanceDraftLanguageIndexChanged(int value) => NotifyAppearanceDraftState();
    partial void OnAppearanceDraftAccentHexChanged(string value) => NotifyAppearanceDraftState();
    partial void OnAppearanceDraftApplicationStyleChanged(string value)
    {
        OnPropertyChanged(nameof(IsAppearanceReducedMotionAvailable));
        NotifyAppearanceDraftState();
    }
    partial void OnAppearanceDraftReducedMotionChanged(bool value) => NotifyAppearanceDraftState();

    private void NotifyAppearanceDraftState()
    {
        OnPropertyChanged(nameof(IsAppearanceDraftDirty));
        OnPropertyChanged(nameof(IsAppearanceReducedMotionAvailable));
    }

    public void BeginAppearanceDraft()
    {
        _savedAppearanceThemeIndex = SelectedThemeIndex;
        _savedAppearancePaletteId = SelectedAppearancePalette.Id;
        _savedAppearanceLanguageIndex = SelectedLanguageIndex;
        _savedAppearanceAccentHex = GetColorHex(AccentColor, CustomAccentColor);
        _savedAppearanceApplicationStyle = ApplicationStyle;
        _savedAppearanceReducedMotion = SakugaReducedMotion;
        AppearanceDraftThemeIndex = _savedAppearanceThemeIndex;
        AppearanceDraftPalette = SelectedAppearancePalette;
        AppearanceDraftLanguageIndex = _savedAppearanceLanguageIndex;
        AppearanceDraftAccentHex = _savedAppearanceAccentHex;
        AppearanceDraftApplicationStyle = _savedAppearanceApplicationStyle;
        AppearanceDraftReducedMotion = _savedAppearanceReducedMotion;
        _appearanceDraftReady = true;
        NotifyAppearanceDraftState();
    }

    [RelayCommand]
    private void SelectAppearanceTheme(string? value)
    {
        if (!int.TryParse(value, out var index) || index is < 0 or > 2) return;
        AppearanceDraftThemeIndex = index;
    }

    [RelayCommand]
    private void SelectAppearanceAccent(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex) || !AppearanceAccentSwatches.Any(option =>
                string.Equals(option.Hex, hex, StringComparison.OrdinalIgnoreCase))) return;
        AppearanceDraftAccentHex = hex;
    }

    [RelayCommand]
    private void ResetAppearancePreferences()
    {
        AppearanceDraftThemeIndex = 1;
        AppearanceDraftPalette = AppearancePalette.All[0];
        AppearanceDraftLanguageIndex = 0;
        AppearanceDraftAccentHex = ThemeDefaults.Accent;
        AppearanceDraftApplicationStyle = "Default";
        AppearanceDraftReducedMotion = false;
    }

    [RelayCommand]
    private void CancelAppearancePreferences()
    {
        if (!_appearanceDraftReady) BeginAppearanceDraft();
        AppearanceDraftThemeIndex = _savedAppearanceThemeIndex;
        AppearanceDraftPalette = SelectedAppearancePalette;
        AppearanceDraftLanguageIndex = _savedAppearanceLanguageIndex;
        AppearanceDraftAccentHex = _savedAppearanceAccentHex;
        AppearanceDraftApplicationStyle = _savedAppearanceApplicationStyle;
        AppearanceDraftReducedMotion = _savedAppearanceReducedMotion;
        NotifyAppearanceDraftState();
    }

    [RelayCommand]
    private void SaveAppearancePreferences() => AppearanceSaveTask = CommitAppearancePreferencesAsync();

    private async Task CommitAppearancePreferencesAsync()
    {
        if (!_appearanceDraftReady) BeginAppearanceDraft();

        var theme = AppearanceDraftThemeIndex switch
        {
            0 => ThemeVariantType.Light,
            2 => ThemeVariantType.System,
            _ => ThemeVariantType.Dark
        };
        var themeString = theme switch
        {
            ThemeVariantType.System => "System",
            ThemeVariantType.Light => "Light",
            _ => "Dark"
        };
        var paletteChanged = !string.Equals(AppearanceDraftPalette.Id, _savedAppearancePaletteId, StringComparison.Ordinal);
        var accentChanged = !string.Equals(AppearanceDraftAccentHex, _savedAppearanceAccentHex, StringComparison.OrdinalIgnoreCase);
        var priorInitializing = _isInitializing;
        _isInitializing = true;
        try
        {
            SelectedThemeIndex = AppearanceDraftThemeIndex;
            SelectedAppearancePalette = AppearanceDraftPalette;
            IsDarkMode = AppearanceDraftThemeIndex == 1;
            SelectedLanguageIndex = AppearanceDraftLanguageIndex;
            ApplicationStyle = AppearanceDraftApplicationStyle;
            SakugaReducedMotion = AppearanceDraftReducedMotion;
            var matching = AppearanceAccentSwatches.FirstOrDefault(option =>
                string.Equals(option.Hex, AppearanceDraftAccentHex, StringComparison.OrdinalIgnoreCase));
            if (matching is not null) AccentColor = matching;
            if (Color.TryParse(AppearanceDraftAccentHex, out var custom)) CustomAccentColor = custom;
        }
        finally { _isInitializing = priorInitializing; }

        if (_themeService is ThemeService concrete)
            await concrete.SetThemeAsync(theme);
        else
        {
            _themeService?.SetTheme(theme);
            if (_database is not null) await _database.SetAsync("Settings.Theme", themeString);
        }

        if (paletteChanged)
        {
            AppearancePaletteService.Select(AppearanceDraftPalette.Id);
            ApplyAppearancePaletteColors(AppearanceDraftPalette);
            if (_database is not null) await _database.SetAsync(AppearancePaletteService.SettingKey, AppearanceDraftPalette.Id);
        }

        if (accentChanged && ApplicationDraftAccentIsValid())
        {
            _themeService?.SetAccentColor(AppearanceDraftAccentHex);
            if (_database is not null) await _database.SetAsync("Settings.Accent", AppearanceDraftAccentHex);
        }

        if (_languageService is not null)
        {
            var code = AppearanceDraftLanguageIndex == 1 ? "id-ID" : "en-US";
            if (!_languageService.CurrentLanguage.Name.Equals(code, StringComparison.OrdinalIgnoreCase))
                await _languageService.SetLanguageAsync(code);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(Language)));
        }

        if (_themeService is ThemeService styleService &&
            !string.Equals(styleService.ApplicationStyle, AppearanceDraftApplicationStyle, StringComparison.Ordinal))
        {
            ApplicationStyleChangeTask = styleService.SetApplicationStyleAsync(AppearanceDraftApplicationStyle);
            await ApplicationStyleChangeTask;
        }
        else if (_themeService is not ThemeService &&
                 !string.Equals(AppearancePaletteService.CurrentApplicationStyle, AppearanceDraftApplicationStyle, StringComparison.Ordinal))
        {
            AppearancePaletteService.SetApplicationStyle(AppearanceDraftApplicationStyle);
            if (_database is not null) await _database.SetAsync(ApplicationAppearance.SettingKey, AppearanceDraftApplicationStyle);
        }

        if (AppearanceDraftReducedMotion != _savedAppearanceReducedMotion)
        {
            if (_database is not null)
                await _database.SetAsync("Settings.Appearance.Sakuga.ReducedMotion", AppearanceDraftReducedMotion.ToString());
            if (Application.Current is { } app) app.Resources["SakugaReducedMotion"] = AppearanceDraftReducedMotion;
        }

        BeginAppearanceDraft();
        StatusMessage = LocalizationRuntime.Current?.GetString("settingsmsg.appearance.saved", "Appearance preferences saved.") ?? "Appearance preferences saved.";
        IsStatusVisible = true;
    }

    private bool ApplicationDraftAccentIsValid() =>
        AppearanceAccentSwatches.Any(option => string.Equals(option.Hex, AppearanceDraftAccentHex, StringComparison.OrdinalIgnoreCase)) &&
        Avalonia.Media.Color.TryParse(AppearanceDraftAccentHex, out _);
}
