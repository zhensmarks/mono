using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

/// <summary>Chip pemilih output audio di halaman Media (pola pengubah output Luna Land).</summary>
public partial class DynamicIslandViewModel
{
    [ObservableProperty] private string _audioOutputLabel = "";
    [ObservableProperty] private bool _hasAudioOutput;

    public bool IsAudioOutputSupported => OperatingSystem.IsWindows();

    public void RefreshAudioOutput()
    {
        if (!IsAudioOutputSupported)
        {
            HasAudioOutput = false;
            AudioOutputLabel = "";
            return;
        }
        var current = AudioOutputService.CurrentDefault();
        if (current is null)
        {
            HasAudioOutput = false;
            AudioOutputLabel = "";
            return;
        }
        HasAudioOutput = true;
        AudioOutputLabel = Shorten(current.Name);
    }

    public void CycleAudioOutput()
    {
        if (!IsAudioOutputSupported) return;
        var switched = AudioOutputService.Cycle();
        if (!string.IsNullOrWhiteSpace(switched))
        {
            HasAudioOutput = true;
            AudioOutputLabel = Shorten(switched);
        }
        else RefreshAudioOutput();
    }

    private static string Shorten(string name)
    {
        var clean = name.Trim();
        return clean.Length <= 18 ? clean : clean[..16].TrimEnd() + "…";
    }
}
