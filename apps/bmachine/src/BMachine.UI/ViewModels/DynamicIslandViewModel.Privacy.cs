using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

/// <summary>Titik privasi kecil di pill: merah = mikrofon dipakai, hijau = kamera dipakai.</summary>
public partial class DynamicIslandViewModel
{
    [ObservableProperty] private bool _micActive;
    [ObservableProperty] private bool _camActive;
    [ObservableProperty] private string _micApp = "";
    [ObservableProperty] private string _camApp = "";

    public void RefreshPrivacyIndicators()
    {
        var usage = IslandPrivacyIndicators.Query();
        if (MicActive != usage.MicInUse) MicActive = usage.MicInUse;
        if (CamActive != usage.CamInUse) CamActive = usage.CamInUse;
        var mic = usage.MicApp ?? "";
        var cam = usage.CamApp ?? "";
        if (MicApp != mic) MicApp = mic;
        if (CamApp != cam) CamApp = cam;
    }
}
