using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using BMachine.UI.Services;

namespace BMachine.UI.Views;

public sealed record ProfileEditorResult(string Alias, string? AvatarSource);

public partial class InkfolkProfileWindow : Window
{
    private static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        ["hair"] = "Rambut", ["gender"] = "Preset", ["face"] = "Wajah", ["mouth"] = "Ekspresi",
        ["eyes"] = "Mata", ["glasses"] = "Kacamata", ["tone"] = "Warna kulit", ["outfit"] = "Baju",
        ["extra"] = "Aksesori", ["prop"] = "Properti", ["jewelry"] = "Perhiasan", ["earrings"] = "Anting", ["texture"] = "Tekstur"
    };
    private string _avatarFolder = Path.Combine(
        Environment.GetEnvironmentVariable("BMACHINE_APPDATA_ROOT") is { Length: > 0 } root
            ? root : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BMachine"), "Profiles", "Avatars");
    private readonly Dictionary<string, Image> _tiles = new();
    private readonly List<(Button Button, Image Image)> _variants = new();
    private string? _variantBase;
    private (string Base, string Style, string? Background, string Traits, int Scale, int Rotation)? _variantKey;
    private readonly Dictionary<string, Button> _styleButtons = new();
    private readonly SemaphoreSlim _worker = new(1);
    private readonly Dictionary<string, string> _traits = new();
    private readonly Dictionary<string, Dictionary<string, string>> _styleTraits = new();
    private InkfolkPortraitService? _renderer;
    private CancellationTokenSource? _refresh;
    private Func<Task<string?>>? _chooseLegacy;
    private string _style = "folk", _workName = "USER";
    private string? _tileSeed, _pendingPhoto;
    private bool _muting, _seedLinked, _savePortrait, _closed, _saving;

    public InkfolkProfileWindow()
    {
        InitializeComponent();
        SeedBox.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBox.TextProperty || _muting) return;
            _seedLinked = false;
            _variantBase = null;
            ChangePortrait();
        };
        BackgroundBox.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty && !_muting) ChangePortrait(); };
        AliasBox.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBox.TextProperty || _muting) return;
            PreviewName.Text = DisplayName;
            if (_seedLinked)
            {
                _muting = true;
                SeedBox.Text = DisplayName.Length > 128 ? DisplayName[..128] : DisplayName;
                _muting = false;
                Refresh(); // Editing alias alone must not replace a committed avatar.
            }
        };
        ScaleSlider.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) TransformChanged(); };
        RotateSlider.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) TransformChanged(); };
        SizeChanged += (_, _) => SetCompactLayout();
    }

    public void Configure(string workName, string alias, string? avatarSource, Func<Task<string?>>? chooseLegacy = null, string? avatarFolder = null)
    {
        _chooseLegacy = chooseLegacy;
        if (avatarFolder != null) _avatarFolder = avatarFolder;
        _workName = workName;
        _muting = true;
        AliasBox.Text = alias;
        WorkNameBox.Text = workName;
        PreviewName.Text = DisplayName;
        var recipe = InkfolkPortraitService.ReadSaved(avatarSource, _avatarFolder);
        _seedLinked = recipe is null;
        SeedBox.Text = recipe?.Seed ?? DisplayName[..Math.Min(128, DisplayName.Length)];
        if (recipe is not null)
        {
            _style = recipe.Style;
            BackgroundBox.Text = recipe.Background;
            ScaleSlider.Value = recipe.Scale;
            RotateSlider.Value = recipe.Rotation;
            foreach (var (key, value) in recipe.Traits ?? new()) _traits[key] = value;
            foreach (var (style, traits) in recipe.StyleTraits ?? new()) _styleTraits[style] = new(traits);
        }
        _muting = false;
    }

    private string DisplayName => AliasBox.Text?.Trim() is { Length: > 0 } alias ? alias : _workName;
    private string Seed => SeedBox.Text?.Trim() is { Length: > 0 } seed ? seed : DisplayName[..Math.Min(128, DisplayName.Length)];

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        CompactDialogSizing.FitToScreen(this);
        SetCompactLayout();
        Status.Text = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.loading", "Preparing the Inkfolk editor…") ?? "Preparing the Inkfolk editor…";
        ResetButton.IsEnabled = false;
        try
        {
            _renderer = await Task.Run(() => new InkfolkPortraitService());
            if (_closed) return;
            if (!_renderer.Styles.ContainsKey(_style)) _style = "folk";
            foreach (var (id, style) in _renderer.Styles)
            {
                var image = new Image { Width = 34, Height = 34 };
                var button = new Button { Width = 56, Margin = new Thickness(2), Padding = new Thickness(3), Height = double.NaN, MinHeight = 58,
                    HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center };
                Avalonia.Automation.AutomationProperties.SetName(button, style.Name);
                button.Classes.Add("secondary");
                button.Classes.Add("avatarStyle");
                button.Content = new StackPanel { Spacing = 3, Children = { image, new TextBlock { Text = style.Name, FontSize = 11, TextAlignment = TextAlignment.Center } } };
                button.Click += (_, _) => SetStyle(id);
                _tiles[id] = image;
                _styleButtons[id] = button;
                StylePicker.Children.Add(button);
            }
            for (var i = 0; i < 6; i++)
            {
                var index = i;
                var image = new Image { Width = 46, Height = 46 };
                var button = new Button { Width = 58, Height = 58, Margin = new Thickness(0, 0, 6, 6),
                    Padding = new Thickness(0), HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center, Content = image };
                Avalonia.Automation.AutomationProperties.SetName(button, LocalizationRuntime.Current?.Format("miscmsg.inkfolk.seedVariant", index + 1) ?? $"Seed variation {index + 1}");
                button.Click += (_, _) => ApplySeed(VariantSeed(_variantBase ?? Seed, index));
                _variants.Add((button, image));
                VariantPicker.Children.Add(button);
            }
            ShuffleButton.IsEnabled = TransformPane.IsEnabled = ResetButton.IsEnabled = true;
            BuildTraits();
            Refresh();
        }
        catch (Exception) { if (!_closed) Status.Text = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.loadFailed", "The Inkfolk editor could not be loaded. You can still save your alias or photo.") ?? "The Inkfolk editor could not be loaded. You can still save your alias or photo."; }
    }

    private void SetCompactLayout()
    {
        var compact = Bounds.Width is > 0 and < 820;
        EditorBody.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "*,388");
        Grid.SetRow(DetailPane, compact ? 1 : 0);
        Grid.SetColumn(DetailPane, compact ? 0 : 1);
        IdentityGrid.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "*,*");
        Grid.SetRow(AliasPane, compact ? 1 : 0);
        Grid.SetColumn(AliasPane, compact ? 0 : 1);
        PortraitFrame.Width = PortraitFrame.Height = compact ? Math.Clamp(Bounds.Width - 112, 200, 280) : 320;
        TraitsPanel.ItemWidth = compact && Bounds.Width < 408 ? 132 : 176;
    }

    private void OnShuffleSeed(object? sender, RoutedEventArgs e)
    {
        _variantBase = null;
        ApplySeed($"Ink-{Random.Shared.Next(100000, 1000000)}");
    }

    private static string VariantSeed(string seed, int index) => index == 0 ? seed : $"{seed[..Math.Min(126, seed.Length)]}-{index + 1}";

    private void ApplySeed(string seed)
    {
        _muting = true;
        _seedLinked = false;
        SeedBox.Text = seed;
        _muting = false;
        ChangePortrait();
    }

    private void TransformChanged()
    {
        ScaleValue.Text = $"{ScaleSlider.Value:0}%";
        RotateValue.Text = $"{RotateSlider.Value:0}°";
        if (!_muting) ChangePortrait();
    }

    private void SetStyle(string style)
    {
        if (_style != style)
        {
            _styleTraits[_style] = new(_traits);
            var previousTraits = new Dictionary<string, string>(_traits);
            _style = style;
            _traits.Clear();
            // Restore visited styles exactly. First visits inherit only matching option IDs.
            var choices = _styleTraits.TryGetValue(style, out var saved) ? saved : previousTraits;
            foreach (var (key, value) in choices)
                if (_renderer!.Styles[style].Options.TryGetValue(key, out var options) && options.Contains(value))
                    _traits[key] = value;
            BuildTraits();
        }
        ChangePortrait();
    }

    private void BuildTraits()
    {
        var info = _renderer!.Styles[_style];
        TraitsPanel.Children.Clear();
        foreach (var (key, values) in info.Options)
        {
            var options = new[] { "Otomatis" }.Concat(values).ToArray();
            var index = _traits.TryGetValue(key, out var value) ? Array.IndexOf(options, value) : 0;
            if (index < 1) _traits.Remove(key);
            var label = Labels.GetValueOrDefault(key, key);
            var combo = new ComboBox { ItemsSource = options, SelectedIndex = Math.Max(0, index), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
            Avalonia.Automation.AutomationProperties.SetName(combo, label);
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedIndex < 1) _traits.Remove(key); else _traits[key] = options[combo.SelectedIndex];
                ChangePortrait();
            };
            TraitsPanel.Children.Add(new StackPanel { Margin = new Thickness(2, 0, 6, 6), Spacing = 3, Children = { new TextBlock { Text = label }, combo } });
        }
        Palette.Children.Clear();
        foreach (var color in new string?[] { null }.Concat(info.Palette).Append("transparent"))
        {
            var button = new Button { Margin = new Thickness(2), MinWidth = 26, Padding = new Thickness(4),
                Content = color is null ? "Auto" : color == "transparent" ? "Transparan" : new Border { Width = 18, Height = 18, Background = Brush.Parse(color) } };
            Avalonia.Automation.AutomationProperties.SetName(button, color ?? "Latar otomatis");
            button.Classes.Add("secondary");
            button.Click += (_, _) => { SetBackground(color); ChangePortrait(); };
            Palette.Children.Add(button);
        }
        foreach (var (id, button) in _styleButtons)
        {
            button.Classes.Set("secondary", id != _style);
            button.Classes.Set("primary", id == _style);
        }
    }

    private void SetBackground(string? color)
    {
        _muting = true;
        BackgroundBox.Text = color;
        _muting = false;
    }

    private PortraitRecipe CurrentRecipe()
    {
        var bg = BackgroundBox.Text?.Trim();
        var drafts = _styleTraits.ToDictionary(p => p.Key, p => new Dictionary<string, string>(p.Value));
        drafts[_style] = new(_traits);
        return new PortraitRecipe(Seed, _style, new(_traits), string.IsNullOrEmpty(bg) ? null : bg.ToLowerInvariant())
        { StyleTraits = drafts, Scale = (int)ScaleSlider.Value, Rotation = (int)RotateSlider.Value };
    }

    private void ChangePortrait()
    {
        _pendingPhoto = null;
        _savePortrait = true;
        Refresh();
    }

    private async void Refresh()
    {
        _refresh?.Cancel();
        var engine = _renderer;
        if (engine is null || _closed || _saving || _pendingPhoto != null) return;
        using var request = new CancellationTokenSource();
        _refresh = request;
        var token = request.Token;
        var recipe = CurrentRecipe();
        var updateTiles = _tileSeed != recipe.Seed;
        var variantBase = _variantBase ??= recipe.Seed;
        var variantKey = (variantBase, recipe.Style, recipe.Background, System.Text.Json.JsonSerializer.Serialize(recipe.Traits), recipe.Scale, recipe.Rotation);
        var updateVariants = _variantKey != variantKey;
        try
        {
            await Task.Delay(125, token);
            await _worker.WaitAsync(token);
            (byte[] Preview, Dictionary<string, byte[]> Tiles, List<byte[]> Variants) result;
            try
            {
                result = await Task.Run(() =>
                {
                    var preview = engine.RenderPng(recipe, 384);
                    var tiles = new Dictionary<string, byte[]>();
                    if (updateTiles)
                        foreach (var style in engine.Styles.Keys)
                        {
                            token.ThrowIfCancellationRequested();
                            tiles[style] = engine.RenderPng(new PortraitRecipe(recipe.Seed, style, new()), 56);
                        }
                    var variants = new List<byte[]>();
                    if (updateVariants)
                        for (var i = 0; i < 6; i++)
                        {
                            token.ThrowIfCancellationRequested();
                            variants.Add(engine.RenderPng(recipe with { Seed = VariantSeed(variantBase, i) }, 64));
                        }
                    return (preview, tiles, variants);
                }, token);
            }
            finally { _worker.Release(); }
            token.ThrowIfCancellationRequested();
            ReplaceBitmap(Portrait, result.Preview);
            foreach (var (style, png) in result.Tiles) ReplaceBitmap(_tiles[style], png);
            if (updateTiles) _tileSeed = recipe.Seed;
            for (var i = 0; i < result.Variants.Count; i++) ReplaceBitmap(_variants[i].Image, result.Variants[i]);
            if (updateVariants) _variantKey = variantKey;
            for (var i = 0; i < _variants.Count; i++)
            {
                var selected = VariantSeed(variantBase, i) == recipe.Seed;
                _variants[i].Button.Classes.Set("primary", selected);
                _variants[i].Button.Classes.Set("secondary", !selected);
            }
            StyleName.Text = engine.Styles[recipe.Style].Name + " · Inkfolk";
            Status.Text = _savePortrait ? (LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.newAvatarSaved", "The new avatar will be used after you save.") ?? "The new avatar will be used after you save.") : (LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.previewHint", "This is a preview. Choose a style or change an option to update the avatar.") ?? "This is a preview. Choose a style or change an option to update the avatar.");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!token.IsCancellationRequested) Status.Text = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.previewFailed", "Preview failed. Check the name, style options, or #RRGGBB color format.") ?? "Preview failed. Check the name, style options, or #RRGGBB color format."; }
        finally { if (ReferenceEquals(_refresh, request)) _refresh = null; }
    }

    private static void ReplaceBitmap(Image image, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var bitmap = new Bitmap(stream);
        var old = image.Source as Bitmap;
        image.Source = bitmap;
        old?.Dispose();
    }

    private async void OnUpload(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.uploadPhoto", "Upload profile photo") ?? "Upload profile photo", AllowMultiple = false, FileTypeFilter = new[] { FilePickerFileTypes.ImageAll } });
        if (!_closed && files.FirstOrDefault()?.TryGetLocalPath() is { } path) ApplyPhoto("custom:" + path);
    }

    private async void OnPresets(object? sender, RoutedEventArgs e)
    {
        if (_chooseLegacy != null && await _chooseLegacy() is { } source && !_closed) ApplyPhoto(source);
    }

    private void ApplyPhoto(string source)
    {
        try
        {
            Bitmap bitmap;
            if (source.StartsWith("custom:", StringComparison.Ordinal))
            {
                var file = new FileInfo(source[7..]);
                if (file.Length > 8 * 1024 * 1024) { Status.Text = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.photoSizeLimit", "Choose a photo no larger than 8 MB.") ?? "Choose a photo no larger than 8 MB."; return; }
                using var stream = file.OpenRead();
                bitmap = Bitmap.DecodeToWidth(stream, 384);
            }
            else
            {
                using var stream = AssetLoader.Open(new Uri("avares://BMachine.UI/Assets/Avatars/" + source[7..]));
                bitmap = Bitmap.DecodeToWidth(stream, 384);
            }
            _refresh?.Cancel();
            var previous = Portrait.Source as Bitmap;
            Portrait.Source = bitmap;
            previous?.Dispose();
            _pendingPhoto = source;
            StyleName.Text = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.profilePhoto", "Profile photo") ?? "Profile photo";
            Status.Text = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.photoSaved", "This photo will be used after you save.") ?? "This photo will be used after you save.";
        }
        catch (Exception) { Status.Text = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.photoOpenFailed", "The photo could not be opened.") ?? "The photo could not be opened."; }
    }

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_saving) return;
        var alias = AliasBox.Text?.Trim() ?? "";
        try
        {
            _saving = true;
            CommitButton.IsEnabled = false;
            _refresh?.Cancel();
            var source = _pendingPhoto;
            if (source is null && _savePortrait)
            {
                if (_renderer is not { } engine) return;
                var recipe = CurrentRecipe();
                await _worker.WaitAsync();
                byte[] png;
                try { png = await Task.Run(() => engine.RenderPng(recipe, 256)); }
                finally { _worker.Release(); }
                if (_closed) return;
                source = InkfolkPortraitService.Save(recipe, png, _avatarFolder);
            }
            Close(new ProfileEditorResult(alias, source));
        }
        catch (Exception) { Status.Text = LocalizationRuntime.Current?.GetString("miscmsg.inkfolk.saveFailed", "Profile not saved. Check the background color or try again.") ?? "Profile not saved. Check the background color or try again."; }
        finally { _saving = false; CommitButton.IsEnabled = true; }
    }

    private void OnReset(object? sender, RoutedEventArgs e)
    {
        if (_renderer is null) return;
        _traits.Clear();
        _muting = true;
        ScaleSlider.Value = 100;
        RotateSlider.Value = 0;
        _muting = false;
        SetBackground(null);
        BuildTraits();
        ChangePortrait();
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
    protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Avalonia.Input.Key.Escape) { e.Handled = true; Close(); }
    }
    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _refresh?.Cancel();
        foreach (var image in _tiles.Values.Concat(_variants.Select(v => v.Image)).Append(Portrait))
        {
            var bitmap = image.Source as Bitmap;
            image.Source = null;
            bitmap?.Dispose();
        }
        base.OnClosed(e);
    }
}