using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using System.IO;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

public partial class AvatarSelectionViewModel : ObservableObject
{
    private static string AvatarText(string key, string fallback) =>
        LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;

    private static string AvatarFormat(string key, string fallback, params object[] args) =>
        LocalizationRuntime.Current?.Format(key, args) ?? string.Format(fallback, args);

    public class AvatarItem : ObservableObject
    {
        public string Source { get; set; } = ""; // "preset:file.png"
        public Bitmap? Image { get; set; }
        private bool _isSelected;
        public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
        public string DisplayName => Source == "preset:avatar_ink.png" ? "Inkfolk · Default" :
            $"Inkfolk · {Path.GetFileNameWithoutExtension(Source.Replace("preset:", "")).Replace("avatar_", AvatarText("avatar.portraitPrefix", "Portrait ") ?? "Portrait ")}";
    }

    [ObservableProperty]
    private ObservableCollection<AvatarItem> _presets = new();

    [ObservableProperty]
    private AvatarItem? _selectedAvatar;
    
    [ObservableProperty]
    private Bitmap? _previewImage;
    
    // Result
    public string SelectedSource { get; private set; } = "";
    public event Action<string>? OnAvatarSelected;
    public event Action? OnCancel;
    public Func<Task<string?>>? PickCustomImageFunc { get; set; }

    public AvatarSelectionViewModel()
    {
        LoadPresets();
        // Show a real portrait immediately without committing a choice until Save.
        PreviewImage = Presets.FirstOrDefault()?.Image;
    }

    public string PreviewTitle => SelectedAvatar?.DisplayName.Replace("Inkfolk · ", "") ??
        (SelectedSource.StartsWith("custom:") ? AvatarText("avatar.preview.yourPhoto", "Your photo") : AvatarText("avatar.preview.title", "Preview"));
    public string PreviewCaption => SelectedAvatar != null
        ? AvatarText("avatar.preview.selectedPortrait", "Selected portrait")
        : (SelectedSource.StartsWith("custom:")
            ? AvatarText("avatar.preview.customSelected", "Custom image selected.")
            : AvatarText("avatar.preview.choosePortrait", "Choose a portrait from the gallery."));

    partial void OnPreviewImageChanged(Bitmap? value)
    {
        OnPropertyChanged(nameof(PreviewTitle));
        OnPropertyChanged(nameof(PreviewCaption));
    }

    [ObservableProperty] private string _debugStatus = BMachine.UI.Services.LocalizationRuntime.Current?.GetString("miscmsg.avatar.initializing") ?? "Initializing...";
    
    private void LoadPresets()
    {
        DebugStatus = "";
        Presets.Clear();

        // Explicit Inkfolk-only catalog: legacy filenames now hold NEW Ink portraits.
        // Never enumerate arbitrary output folders (they may contain stale presets).
        var filenames = new[] { "avatar_ink.png" }
            .Concat(Enumerable.Range(1, 32).Select(i => $"avatar_{i:D2}.png"));
        var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var filename in filenames)
        {
            var source = $"preset:{filename}";
            if (!sources.Add(source)) continue;
            var uri = new Uri($"avares://BMachine.UI/Assets/Avatars/{filename}");
            try
            {
                if (Avalonia.Platform.AssetLoader.Exists(uri))
                {
                    using var stream = Avalonia.Platform.AssetLoader.Open(uri);
                    Presets.Add(new AvatarItem { Source = source, Image = new Bitmap(stream) });
                }
                else
                {
                    var copy = BMachine.UI.Services.LocalizationRuntime.Current?.FormatWithFallback("miscmsg.avatar.missingPortrait", "Missing bundled Inkfolk portrait: {0}", filename) ?? $"Missing bundled Inkfolk portrait: {filename}";
                    DebugStatus += copy + Environment.NewLine;
                }
            }
            catch (Exception ex)
            {
                var copy = BMachine.UI.Services.LocalizationRuntime.Current?.FormatWithFallback("miscmsg.avatar.loadPortraitFailed", "Error loading Inkfolk portrait {0}: {1}", filename, ex.Message)
                    ?? $"Error loading Inkfolk portrait {filename}: {ex.Message}";
                DebugStatus += copy + Environment.NewLine;
            }
        }
    }

    partial void OnSelectedAvatarChanged(AvatarItem? oldValue, AvatarItem? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null) newValue.IsSelected = true;
    }

    [RelayCommand]
    private void SelectAvatar(AvatarItem item)
    {
        SelectedAvatar = item;
        PreviewImage = item.Image;
        SelectedSource = item.Source;
        OnPropertyChanged(nameof(PreviewTitle));
        OnPropertyChanged(nameof(PreviewCaption));
    }

    [RelayCommand]
    private async Task UploadPhoto()
    {
        if (PickCustomImageFunc == null) return;
        var path = await PickCustomImageFunc();
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try
            {
                using var stream = File.OpenRead(path);
                var bitmap = new Bitmap(stream);
                PreviewImage = bitmap;
                SelectedSource = $"custom:{path}";
                SelectedAvatar = null; // Clear preset selection
                OnPropertyChanged(nameof(PreviewTitle));
                OnPropertyChanged(nameof(PreviewCaption));
            }
            catch {}
        }
    }

    [RelayCommand]
    private void Confirm()
    {
        if (!string.IsNullOrEmpty(SelectedSource))
        {
            OnAvatarSelected?.Invoke(SelectedSource);
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        OnCancel?.Invoke();
    }
}
