using Avalonia;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;
public partial class SettingsViewModel
{
    [ObservableProperty] private string _sakugaActivationCode = "";
    [ObservableProperty] private string _sakugaLicenseStatus = "Sakuga premium — masukkan kode aktivasi";
    public string SakugaMachineId => (_themeService as ThemeService)?.Entitlement.MachineId ?? "Tidak tersedia";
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
    [RelayCommand]
    private async Task ActivateSakugaAsync()
    {
        if (_themeService is not ThemeService service) return;
        string code = SakugaActivationCode;
        SakugaActivationCode = ""; // never redisplay saved codes, including administrator codes
        if (await service.Entitlement.ActivateAsync(code))
        {
            await service.SetApplicationStyleAsync("Sakuga");
            ApplicationStyle = service.ApplicationStyle;
        }
        SakugaLicenseStatus = service.Entitlement.Status;
    }
    private async Task ApplyApplicationStyleAsync(ThemeService service, string value)
    {
        await service.SetApplicationStyleAsync(value);
        if (ApplicationStyle != service.ApplicationStyle) ApplicationStyle = service.ApplicationStyle;
        SakugaLicenseStatus = service.Entitlement.Status;
    }
}
