using Avalonia;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;
public partial class SettingsViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesSakugaPalette))]
    private string _applicationStyle = "Default";

    public IReadOnlyList<string> ApplicationStyles => IsSakugaLicensed
        ? new[] { "Default", "Ink", "Sakuga" }
        : new[] { "Default", "Ink" };
    public bool UsesSakugaPalette => ApplicationStyle == "Sakuga" && IsSakugaLicensed;
    public Task ApplicationStyleChangeTask { get; private set; } = Task.CompletedTask;

    partial void OnApplicationStyleChanged(string value)
    {
        OnPropertyChanged(nameof(UsesSakugaPalette));
        SyncIslandPreview();
        if (!_isInitializing) ApplicationStyleChangeTask = ApplySelectedApplicationStyleAsync(value);
    }

    private async Task ApplySelectedApplicationStyleAsync(string? value)
    {
        if (_themeService is not ThemeService service) return;
        await service.SetApplicationStyleAsync(value);
        UpdateSakugaLicenseState(service);
        if (ApplicationStyle != service.ApplicationStyle) ApplicationStyle = service.ApplicationStyle;
        OnPropertyChanged(nameof(UsesSakugaPalette));
    }

    private async Task InitializeSakugaSettingsAsync()
    {
        if (_themeService is not ThemeService service || _database is null) return;
        UpdateSakugaLicenseState(service);
        SakugaDarkPalette = ApplicationAppearance.NormalizePalette(
            await _database.GetAsync<string>(ApplicationAppearance.SakugaPaletteDarkKey));
        SakugaLightPalette = ApplicationAppearance.NormalizePalette(
            await _database.GetAsync<string>(ApplicationAppearance.SakugaPaletteLightKey));
        SakugaMotion = await _database.GetAsync<string>("Settings.Appearance.Sakuga.Motion") ?? "Lite";
        if (!SakugaMotionModes.Contains(SakugaMotion)) SakugaMotion = "Lite";
        SakugaReducedMotion = await _database.GetAsync<string>("Settings.Appearance.Sakuga.ReducedMotion") == "True";
        SelectedSakugaWidgetArtwork = SakugaWidgetArtwork.Find(
            await _database.GetAsync<string>(SakugaWidgetArtwork.SettingKey));
        var savedStyle = await _database.GetAsync<string>(ApplicationAppearance.SettingKey);
        await service.SetApplicationStyleAsync(savedStyle, persist: false);
        UpdateSakugaLicenseState(service);
        ApplicationStyle = service.ApplicationStyle;
        if (service.ApplicationStyle == "Sakuga")
        {
            await service.SetSakugaPaletteAsync(false, SakugaDarkPalette);
            await service.SetSakugaPaletteAsync(true, SakugaLightPalette);
        }
        if (Application.Current is { } app)
        {
            app.Resources["SakugaMotion"] = SakugaMotion;
            app.Resources["SakugaReducedMotion"] = SakugaReducedMotion;
        }
    }

    [ObservableProperty] private string _sakugaDarkPalette = "Akane · Madder sky";
    [ObservableProperty] private string _sakugaLightPalette = "Akane · Madder sky";
    public IReadOnlyList<string> SakugaPalettes => ApplicationAppearance.SakugaPalettes;
    public Task SakugaPaletteChangeTask { get; private set; } = Task.CompletedTask;

    partial void OnSakugaDarkPaletteChanged(string value)
    {
        if (!_isInitializing && UsesSakugaPalette) SakugaPaletteChangeTask = SaveSakugaPaletteAsync(false, value);
    }
    partial void OnSakugaLightPaletteChanged(string value)
    {
        if (!_isInitializing && UsesSakugaPalette) SakugaPaletteChangeTask = SaveSakugaPaletteAsync(true, value);
    }
    private async Task SaveSakugaPaletteAsync(bool light, string? value)
    {
        if (_themeService is not ThemeService service || !service.Entitlement.IsLicensed) return;
        var selected = ApplicationAppearance.NormalizePalette(value);
        if (light) SakugaLightPalette = selected;
        else SakugaDarkPalette = selected;
        await service.SetSakugaPaletteAsync(light, selected);
    }

    [ObservableProperty] private string _sakugaLicenseStatus = LocalizationRuntime.Current?.GetString(
        "settingsmsg.sakuga.locked", "Sakuga locked — activation required for this PC") ?? "Sakuga locked — activation required for this PC";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ActivateSakugaCommand))]
    private string _sakugaActivationCode = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ApplicationStyles))]
    [NotifyPropertyChangedFor(nameof(IsSakugaLocked))]
    private bool _isSakugaLicensed;
    public bool IsSakugaLocked => !IsSakugaLicensed;

    public IReadOnlyList<SakugaWidgetArtwork> SakugaWidgetArtworkOptions => SakugaWidgetArtwork.Choices;
    [ObservableProperty] private SakugaWidgetArtwork? _selectedSakugaWidgetArtwork = SakugaWidgetArtwork.Choices[0];
    public Task SakugaWidgetArtworkChangeTask { get; private set; } = Task.CompletedTask;

    partial void OnSelectedSakugaWidgetArtworkChanged(SakugaWidgetArtwork? value)
    {
        if (!_isInitializing && value is not null && UsesSakugaPalette && _themeService is ThemeService service)
            SakugaWidgetArtworkChangeTask = service.SetSakugaWidgetArtworkAsync(value.Id);
    }

    private bool CanActivateSakuga() => !string.IsNullOrWhiteSpace(SakugaActivationCode);
    private void UpdateSakugaLicenseState(ThemeService service)
    {
        IsSakugaLicensed = service.Entitlement.IsLicensed;
        SakugaLicenseStatus = service.Entitlement.Status;
    }
    public string SakugaMachineId => SakugaMachineIdentity.Read();
    [RelayCommand(CanExecute = nameof(CanActivateSakuga))]
    private async Task ActivateSakugaAsync()
    {
        if (_themeService is not ThemeService service) return;
        if (await service.Entitlement.ActivateAsync(SakugaActivationCode))
        {
            UpdateSakugaLicenseState(service);
            await service.SetApplicationStyleAsync("Sakuga");
            ApplicationStyle = service.ApplicationStyle;
            SakugaActivationCode = "";
        }
        UpdateSakugaLicenseState(service);
    }
    public string[] SakugaMotionModes { get; } = { "Full", "Lite", "Off" };
    [ObservableProperty] private string _sakugaMotion = "Lite";
    [ObservableProperty] private bool _sakugaReducedMotion;
    public Task SakugaMotionChangeTask { get; private set; } = Task.CompletedTask;
    partial void OnSakugaMotionChanged(string value)
    {
        if (_isInitializing) return;
        SakugaMotionChangeTask = SaveSakugaMotionAsync();
    }
    partial void OnSakugaReducedMotionChanged(bool value)
    {
        if (_isInitializing) return;
        SakugaMotionChangeTask = SaveSakugaMotionAsync();
    }
    private async Task SaveSakugaMotionAsync()
    {
        if (_database is null) return;
        string mode = SakugaMotionModes.Contains(SakugaMotion) ? SakugaMotion : "Lite";
        await _database.SetAsync("Settings.Appearance.Sakuga.Motion", mode);
        await _database.SetAsync("Settings.Appearance.Sakuga.ReducedMotion", SakugaReducedMotion.ToString());
        if (Application.Current is { } app)
        { app.Resources["SakugaMotion"] = mode; app.Resources["SakugaReducedMotion"] = SakugaReducedMotion; }
    }
}
