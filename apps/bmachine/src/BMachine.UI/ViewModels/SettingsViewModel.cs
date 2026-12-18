using Microsoft.Data.Sqlite;
using BMachine.SDK;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Messaging;
using BMachine.UI.Services;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using System.IO;
using QRCoder;
using BMachine.UI.Messages;
using BMachine.UI.Models;
using Avalonia.Platform.Storage;
using System.Threading.Tasks;


namespace BMachine.UI.ViewModels;

public class ColorOption
{
    public string Name { get; set; } = "";
    public string Hex { get; set; } = "";
    public IBrush? Brush { get; set; }
}

public class TrelloItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
}

public class ScriptOrderItem
{
    public string Key { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

public partial class SettingsViewModel : ObservableObject
{
    private readonly IDatabase? _database;
    private readonly IProcessLogService? _logService;
    public const string SidebarWidthKey = "Settings.Sidebar.Width";
    public const double DefaultSidebarWidth = 282;
    [ObservableProperty] private double _sidebarWidth = DefaultSidebarWidth;
    public Task SidebarWidthSaveTask { get; private set; } = Task.CompletedTask;

    public async Task LoadSidebarWidthAsync()
    {
        var stored = _database == null ? null : await _database.GetAsync<string>(SidebarWidthKey);
        SidebarWidth = double.TryParse(stored, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var width)
            && double.IsFinite(width) && width >= 64 && width <= 420 ? width : DefaultSidebarWidth;
    }

    public Task SaveSidebarWidthAsync()
    {
        var width = double.IsFinite(SidebarWidth) ? Math.Clamp(SidebarWidth, 64, 420) : DefaultSidebarWidth;
        var previous = SidebarWidthSaveTask;
        return SidebarWidthSaveTask = SaveAfterAsync(previous, width);
    }

    private async Task SaveAfterAsync(Task previous, double width)
    {
        await previous;
        if (_database != null) await _database.SetAsync(SidebarWidthKey,
            width.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
    private readonly Action? _navigateBack;
    private readonly IThemeService? _themeService;
    private readonly ILanguageService? _languageService;
    private readonly BMachine.Core.Platform.IPlatformService _platformService;

    
    public ILanguageService? Language => _languageService;
    
    // Mock Data Sources
    [ObservableProperty] private ObservableCollection<TrelloItem> _mockBoards = new();
    [ObservableProperty] private ObservableCollection<TrelloItem> _editingLists = new();
    [ObservableProperty] private ObservableCollection<TrelloItem> _revisionLists = new();
    [ObservableProperty] private ObservableCollection<TrelloItem> _lateLists = new();
    [ObservableProperty] private ObservableCollection<TrelloItem> _accLists = new();
    
    // Script Ordering
    [ObservableProperty] private ObservableCollection<ScriptOrderItem> _scriptOrderList = new();
    [ObservableProperty] private ScriptOrderItem? _selectedScriptItem;

    // Static Cache to persist across navigations
    private static List<TrelloItem>? _staticBoardCache;

    [ObservableProperty]
    private string _userName = "USER"; // Default

    partial void OnUserNameChanged(string value)
    {
        _database?.SetAsync("User.Name", value);
        // Specific message for profile updates
        WeakReferenceMessenger.Default.Send(new ProfileUpdatedMessage(value, AvatarSource));
    }

    [ObservableProperty]
    private Avalonia.Media.Imaging.Bitmap? _avatarImage;

    [ObservableProperty]
    private string _avatarSource = "default"; // "default", "preset:X", "custom:path"

    partial void OnAvatarSourceChanged(string value)
    {
        try
        {
            if (string.IsNullOrEmpty(value) || value == "default")
            {
                AvatarImage = LoadPresetBitmap("avatar_ink.png");
                _database?.SetAsync("User.Avatar", "default");
                WeakReferenceMessenger.Default.Send(new ProfileUpdatedMessage(UserName, "default"));
                return;
            }

            // Save & Notify
            _database?.SetAsync("User.Avatar", value);
            WeakReferenceMessenger.Default.Send(new ProfileUpdatedMessage(UserName, value));

            if (value.StartsWith("preset:"))
            {
                var filename = value.Substring(7);
                // Try avares
                 var assemblyNames = new[] { "BMachine.UI", "BMachine.App", "BMachine" };
                 bool loaded = false;
                 foreach(var asm in assemblyNames)
                 {
                    var uri = new Uri($"avares://{asm}/Assets/Avatars/{filename}");
                    if (Avalonia.Platform.AssetLoader.Exists(uri))
                    {
                        AvatarImage = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(uri));
                        loaded = true;
                        break;
                    }
                 }
                 
                 // Try fallback if not loaded
                 if (!loaded)
                 {
                     var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Avatars", filename);
                     if (File.Exists(path))
                     {
                         using var stream = File.OpenRead(path);
                         AvatarImage = new Avalonia.Media.Imaging.Bitmap(stream);
                     }
                 }
            }
            else if (value.StartsWith("custom:"))
            {
                var path = value.Substring(7);
                if (System.IO.File.Exists(path))
                {
                    using var stream = System.IO.File.OpenRead(path);
                    AvatarImage = new Avalonia.Media.Imaging.Bitmap(stream);
                }
            }
        }
        catch { AvatarImage = null; }
    }

    private static Avalonia.Media.Imaging.Bitmap? LoadPresetBitmap(string filename)
    {
        foreach (var asm in new[] { "BMachine.UI", "BMachine.App", "BMachine" })
        {
            var uri = new Uri($"avares://{asm}/Assets/Avatars/{filename}");
            if (!Avalonia.Platform.AssetLoader.Exists(uri)) continue;
            try { return new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(uri)); }
            catch { }
        }
        return null;
    }

    public event Action? OpenAvatarSelectionRequested;

    [RelayCommand]
    private void OpenAvatarSelection()
    {
        OpenAvatarSelectionRequested?.Invoke();
    }

    [RelayCommand]
    private async Task ExportDatabase()
    {
        if (_database == null) return;

        try
        {
            var topLevel = TopLevel.GetTopLevel(Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop ? desktop.MainWindow : null);
            if (topLevel == null) return;

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Database Backup",
                DefaultExtension = "db",
                SuggestedFileName = $"BMachine_Backup_{DateTime.Now:yyyyMMdd}.db",
                FileTypeChoices = new[] { new FilePickerFileType("SQLite Database") { Patterns = new[] { "*.db" } } }
            });

            if (file != null)
            {
                var sourcePath = _database.DatabasePath;
                
                // Ensure source exists
                if (File.Exists(sourcePath))
                {
                    using (var sourceStream = File.OpenRead(sourcePath))
                    using (var destStream = await file.OpenWriteAsync())
                    {
                        await sourceStream.CopyToAsync(destStream);
                    }
                    StatusMessage = "Database exported successfully!";
                    IsStatusVisible = true;
                }
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Export Failed: {ex.Message}";
            IsStatusVisible = true;
        }
    }

    [RelayCommand]
    private async Task ImportDatabase()
    {
         if (_database == null) return;

        try
        {
            var topLevel = TopLevel.GetTopLevel(Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop ? desktop.MainWindow : null);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import Database Backup",
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("SQLite Database") { Patterns = new[] { "*.db" } } }
            });

            if (files.Count > 0)
            {
                 var file = files[0];
                 var destPath = _database.DatabasePath;
                 
                 // Confirm
                 // Ideally show dialog, but for now we just do it with warning in UI about restart.
                 
                 // We can't easily close DB connection here as it's pooled/managed inside methods.
                 // But we can try to copy over it. Sqlite might lock it.
                 // Force GC to clear pools? Not reliable.
                 // Best effort: Rename old, Copy new.
                 
                 var backupPath = destPath + ".bak";
                 File.Copy(destPath, backupPath, true); // Safety backup
                 
                 try 
                 {
                     SqliteConnection.ClearAllPools(); // Try to release locks
                     
                     using (var sourceStream = await file.OpenReadAsync())
                     using (var destStream = File.Create(destPath))
                     {
                         await sourceStream.CopyToAsync(destStream);
                     }
                     
                     StatusMessage = "Import SUCCESS! Please RESTART App.";
                     IsStatusVisible = true;
                 }
                 catch (IOException)
                 {
                     StatusMessage = "Cannot replace DB. App is using it. Restart and try again immediately.";
                     IsStatusVisible = true;
                     // Restore?
                 }
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Import Failed: {ex.Message}";
            IsStatusVisible = true;
        }
    }

    
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSidebarVisible))]
    [NotifyPropertyChangedFor(nameof(IsContentVisible))]
    private bool _isMobileView = false;
    
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSidebarVisible))]
    [NotifyPropertyChangedFor(nameof(IsContentVisible))]
    private bool _isMobileContentOpen = false; // True if viewing detail in mobile

    public bool IsSidebarVisible => !IsMobileView || !IsMobileContentOpen;
    public bool IsContentVisible => !IsMobileView || IsMobileContentOpen;

    [RelayCommand]
    private void GoBack()
    {
        if (IsMobileView && IsMobileContentOpen)
        {
            IsMobileContentOpen = false;
        }
        else
        {
            _navigateBack?.Invoke();
        }
    }

    [ObservableProperty]
    private double _navButtonWidth = 120;
    partial void OnNavButtonWidthChanged(double value) => SaveAndNotify(value, "Dashboard.Nav.Width");

    [ObservableProperty] private double _navButtonHeight = 40;
    partial void OnNavButtonHeightChanged(double value) => SaveAndNotify(value, "Dashboard.Nav.Height");

    [ObservableProperty] private double _navCornerRadius = 20;
    partial void OnNavCornerRadiusChanged(double value) => SaveAndNotify(value, "Dashboard.Nav.Radius");

    [ObservableProperty] private double _navFontSize = 14;
    partial void OnNavFontSizeChanged(double value) => SaveAndNotify(value, "Dashboard.Nav.FontSize");

    [ObservableProperty] private double _logNavButtonHeight = 40;
    partial void OnLogNavButtonHeightChanged(double value) => SaveAndNotify(value, "LogPanel.Nav.Height");

    [ObservableProperty] private double _logNavFontSize = 14;
    partial void OnLogNavFontSizeChanged(double value) => SaveAndNotify(value, "LogPanel.Nav.FontSize");

    [ObservableProperty] private int _navStyleIndex = 0; // 0=Icon, 1=Text
    partial void OnNavStyleIndexChanged(int value) => SaveAndNotify(value, "Dashboard.Nav.Style");

    [ObservableProperty] private string _navCustomText = "Dashboard";
    partial void OnNavCustomTextChanged(string value) 
    {
        _database?.SetAsync("Dashboard.Nav.Text", value);
        WeakReferenceMessenger.Default.Send(new NavSettingsChangedMessage());
    }

    private void SaveAndNotify(double value, string key)
    {
        _database?.SetAsync(key, value.ToString());
        WeakReferenceMessenger.Default.Send(new NavSettingsChangedMessage());
    }

    private async Task LoadNavSettings()
    {
        if (_database is null) return;

        var w = await _database.GetAsync<string>("Dashboard.Nav.Width");
        if (double.TryParse(w, out double dW)) NavButtonWidth = dW;

        var h = await _database.GetAsync<string>("Dashboard.Nav.Height");
        if (double.TryParse(h, out double dH)) NavButtonHeight = dH;

        var r = await _database.GetAsync<string>("Dashboard.Nav.Radius");
        if (double.TryParse(r, out double dR)) NavCornerRadius = dR;
        
        var f = await _database.GetAsync<string>("Dashboard.Nav.FontSize");
        if (double.TryParse(f, out double dF)) NavFontSize = dF;

        var logH = await _database.GetAsync<string>("LogPanel.Nav.Height");
        if (double.TryParse(logH, out double dLogH)) LogNavButtonHeight = dLogH;

        var logF = await _database.GetAsync<string>("LogPanel.Nav.FontSize");
        if (double.TryParse(logF, out double dLogF)) LogNavFontSize = dLogF;

        var s = await _database.GetAsync<string>("Dashboard.Nav.Style");
        if (int.TryParse(s, out int dS)) NavStyleIndex = dS;

        var t = await _database.GetAsync<string>("Dashboard.Nav.Text");
        if (!string.IsNullOrEmpty(t)) NavCustomText = t;
    }

    private async Task LoadUserProfileAsync()
    {
        if (_database == null) return;
        
        var name = await _database.GetAsync<string>("User.Name");
        // Only overwrite if DB has value. If DB is empty, default "Agency Team" remains (from field init).
        // But if we want to SAVE the default to DB, we can do it here.
        if (!string.IsNullOrEmpty(name))
        {
            UserName = name;
        }
        else
        {
             // Verify if we should save default?
             // User said "dibuat default jika saat di publish".
             // If we set UserName = "Agency Team" again it triggers save.
             // Let's ensure it matches field default.
             if (string.IsNullOrEmpty(UserName)) UserName = "USER";
        }
        
        var avatar = await _database.GetAsync<string>("User.Avatar");
        if (!string.IsNullOrEmpty(avatar))
        {
            AvatarSource = avatar;
        }
    }

    [ObservableProperty] private string _settingsSearchQuery = "";

    partial void OnSettingsSearchQueryChanged(string value)
    {
        OnPropertyChanged(nameof(IsGeneralVisible));
        OnPropertyChanged(nameof(IsAppearanceVisible));
        OnPropertyChanged(nameof(IsAccountVisible));
        OnPropertyChanged(nameof(IsExtensionsVisible));
        OnPropertyChanged(nameof(IsScriptsManagerVisible));
        OnPropertyChanged(nameof(IsPathsVisible));
        OnPropertyChanged(nameof(IsAboutVisible));
    }

    private bool SettingsMatches(string keywords)
    {
        var query = SettingsSearchQuery.Trim();
        return query.Length == 0 || keywords.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsGeneralVisible => SettingsMatches("General Umum Language Profile Shortcut Filter Data Dashboard");
    public bool IsAppearanceVisible => SettingsMatches("Appearance Tampilan Theme Warna Color Widget Density Animation");
    public bool IsAccountVisible => SettingsMatches("Account Akun Trello Google Board Refresh Integration");
    public bool IsExtensionsVisible => SettingsMatches("Extensions Plugin Addon Dynamic Island Buleen");
    public bool IsScriptsManagerVisible => SettingsMatches("Script Manager Skrip Action Master Radial Menu");
    public bool IsPathsVisible => SettingsMatches("Paths Path Folder Lokasi");
    public bool IsAboutVisible => SettingsMatches("About Info Update Version GitHub");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGeneralSelected))]
    [NotifyPropertyChangedFor(nameof(IsAppearanceSelected))]
    [NotifyPropertyChangedFor(nameof(IsAccountSelected))]
    [NotifyPropertyChangedFor(nameof(IsNotificationsSelected))]
    [NotifyPropertyChangedFor(nameof(IsScriptsManagerSelected))]
    [NotifyPropertyChangedFor(nameof(IsPathsSelected))]
    [NotifyPropertyChangedFor(nameof(IsAboutSelected))] 
    private int _selectedMenuIndex = 0;
    
    partial void OnSelectedMenuIndexChanged(int value)
    {
        // Navigation Logic
        OnPropertyChanged(nameof(IsGeneralSelected));
        OnPropertyChanged(nameof(IsAppearanceSelected));
        OnPropertyChanged(nameof(IsAccountSelected));
        OnPropertyChanged(nameof(IsNotificationsSelected));
        OnPropertyChanged(nameof(IsScriptsManagerSelected)); // New
        // OnPropertyChanged(nameof(IsScriptsManagerSelected)); // Removed duplicate/wrong name
        OnPropertyChanged(nameof(IsPathsSelected));
        OnPropertyChanged(nameof(IsAboutSelected));
        
        // Lazy Load Logic
        if (value == 2 && IsTrelloConnected) // 2 = Account
        {
             // Trigger Trello Refresh if connected
             // We fire and forget here or use a command if needed, but async void via event handler pattern is okay-ish in partial methods, 
             // but better to wrap in Task.Run or safe invoke.
             _ = RefreshTrelloData();
        }
        
        if (value == 4) // 4 = Scripts Manager
        {
             LoadScriptOrder();
        }
    }
    
    public bool IsGeneralSelected => SelectedMenuIndex == 0;
    public bool IsAppearanceSelected => SelectedMenuIndex == 1;
    public bool IsAccountSelected => SelectedMenuIndex == 2;
    public bool IsNotificationsSelected => SelectedMenuIndex == 3;
    public bool IsScriptsManagerSelected => SelectedMenuIndex == 4; // New
    // Let's keep it simple. Index 4 matched UI.
    // The previous code had "Scripts" at 4. I changed UI to "Script Manager" at 4.
    // "Shortcuts" (was Scripts?) is now likely 5 or removed?
    // Let's look at UI again.
    public bool IsPathsSelected => SelectedMenuIndex == 5;
    public bool IsAboutSelected => SelectedMenuIndex == 6; // About Tab

    // Sub-ViewModels
    public PathSettingsViewModel? PathSettingsVM { get; private set; }
    public ExplorerSettingsViewModel? ExplorerSettingsVM { get; private set; }

    public IReadOnlyList<IconPack> IconPackOptions => IconService.Catalog.Packs;

    [ObservableProperty] private IconPack? _selectedIconPackOption;

    partial void OnSelectedIconPackOptionChanged(IconPack? value)
    {
        if (!_isInitializing && value != null)
            _database?.SetAsync("Settings.IconPack", value.Id);
        RaiseIconPackProperties();
    }

    private StreamGeometry? PackIcon(string name)
    {
        var pack = SelectedIconPackOption?.Id ?? "hairline";
        return IconService.Resolve($"RustIcon:{pack}:{name}")
            ?? IconService.Resolve($"RustIcon:lucide:{name}")
            ?? IconService.Resolve($"RustIcon:hairline:{name}");
    }

    public StreamGeometry? SidebarIconGeneral => PackIcon("settings");
    public StreamGeometry? SidebarIconAppearance => PackIcon("sun");
    public StreamGeometry? SidebarIconAccount => PackIcon("grid");
    public StreamGeometry? SidebarIconExtensions => PackIcon("puzzle");
    public StreamGeometry? SidebarIconScriptManager => PackIcon("zap");
    public StreamGeometry? SidebarIconPaths => PackIcon("folder-open");
    public StreamGeometry? SidebarIconAbout => PackIcon("info");
    public StreamGeometry? PreviewIconHome => PackIcon("home");
    public StreamGeometry? PreviewIconSettings => PackIcon("settings");
    public StreamGeometry? PreviewIconSearch => PackIcon("search");
    public StreamGeometry? PreviewIconBell => PackIcon("bell");

    private void RaiseIconPackProperties()
    {
        OnPropertyChanged(nameof(SidebarIconGeneral));
        OnPropertyChanged(nameof(SidebarIconAppearance));
        OnPropertyChanged(nameof(SidebarIconAccount));
        OnPropertyChanged(nameof(SidebarIconExtensions));
        OnPropertyChanged(nameof(SidebarIconScriptManager));
        OnPropertyChanged(nameof(SidebarIconPaths));
        OnPropertyChanged(nameof(SidebarIconAbout));
        OnPropertyChanged(nameof(PreviewIconHome));
        OnPropertyChanged(nameof(PreviewIconSettings));
        OnPropertyChanged(nameof(PreviewIconSearch));
        OnPropertyChanged(nameof(PreviewIconBell));
    }

    public IReadOnlyList<AppearancePalette> AppearancePalettes => AppearancePalette.All;

    [ObservableProperty]
    private AppearancePalette _selectedAppearancePalette = AppearancePalette.All[0];

    partial void OnSelectedAppearancePaletteChanged(AppearancePalette value)
    {
        if (_isInitializing) return;
        AppearancePaletteService.Select(value.Id);
        _database?.SetAsync(AppearancePaletteService.SettingKey, value.Id);
        // Preset ikut mensinkronkan field Appearance yang editable (bg + accent + widget),
        // biar langsung terlihat di panel dan bisa di-override user setelahnya.
        ApplyAppearancePaletteColors(value);
    }

    /// <summary>Mensinkronkan appearance panel ke nilai bawaan template terpilih; classic = bawaan aplikasi.</summary>
    private void ApplyAppearancePaletteColors(AppearancePalette p)
    {
        if (_themeService == null) return;
        var isClassic = p.Id == "classic";
        var accent = isClassic ? ThemeDefaults.Accent : p.Primary;
        var darkBg = isClassic ? ThemeDefaults.DarkBackground : p.Background;
        var lightBg = isClassic ? ThemeDefaults.LightBackground : p.LightBackground;
        var editing = isClassic ? ThemeDefaults.WidgetEditing : p.WidgetEditing;
        var revision = isClassic ? ThemeDefaults.WidgetRevision : p.WidgetRevision;
        var late = isClassic ? ThemeDefaults.WidgetLate : p.WidgetLate;
        var points = isClassic ? ThemeDefaults.WidgetPoints : p.WidgetPoints;

        _themeService.SetWidgetColor("Accent", accent);
        _themeService.SetWidgetColor("Editing", editing);
        _themeService.SetWidgetColor("Revision", revision);
        _themeService.SetWidgetColor("Late", late);
        _themeService.SetWidgetColor("Points", points);
        DarkBackgroundColor = darkBg;
        LightBackgroundColor = lightBg;

        // Bawaan template bukan preset picker -> pindahkan 5 picker ke "Custom" + isi hex-nya.
        // Assign CustomXxx memicu ApplyWidgetColors (menulis format 8-digit ke DB),
        // jadi tulis nilai record 6-digit terakhir supaya format DB konsisten dengan record.
        var customOption = WidgetColorOptions.First(x => x.Name == "Custom");
        EditingColor = customOption;
        RevisionColor = customOption;
        LateColor = customOption;
        PointsColor = customOption;
        AccentColor = customOption;
        CustomEditingColor = Color.Parse(editing);
        CustomRevisionColor = Color.Parse(revision);
        CustomLateColor = Color.Parse(late);
        CustomPointsColor = Color.Parse(points);
        CustomAccentColor = Color.Parse(accent);

        _database?.SetAsync("Settings.Accent", accent);
        _database?.SetAsync("Settings.Color.Editing", editing);
        _database?.SetAsync("Settings.Color.Revision", revision);
        _database?.SetAsync("Settings.Color.Late", late);
        _database?.SetAsync("Settings.Color.Points", points);
        _database?.SetAsync("Appearance.Background.Dark", darkBg);
        _database?.SetAsync("Appearance.Background.Light", lightBg);
    }

    /// <summary>Reset seluruh Appearance ke nilai bawaan TEMPLATE TERPILIH (bukan bawaan app).</summary>
    [RelayCommand]
    private void ResetDefaultAppearance()
    {
        if (_themeService == null) return;
        // Hapus custom manual user, lalu terapkan bawaan template aktif.
        BMachine.UI.Services.AppearancePaletteService.ClearManual();
        var p = SelectedAppearancePalette; // template yang aktif sekarang
        ApplyAppearancePaletteColors(p);
        StatusMessage = $"Appearance di-reset ke bawaan template {p.Name}.";
        IsStatusVisible = true;
        _ = HideStatusAfterAsync();
    }

    private async Task HideStatusAfterAsync()
    {
        await Task.Delay(2000);
        IsStatusVisible = false;
    }

    // Theme Settings
    // Theme Settings
    [ObservableProperty]
    private int _selectedThemeIndex = 0; // 0=Light, 1=Dark, 2=System

    
    [ObservableProperty] private int _selectedDensityIndex = 1; // 0=Compact, 1=Normal, 2=Comfortable

    partial void OnSelectedDensityIndexChanged(int value)
    {
        if (_isInitializing) return;
        var density = value switch { 0 => Services.UiDensity.Compact, 2 => Services.UiDensity.Comfortable, _ => Services.UiDensity.Normal };
        Services.UiDensityService.Apply(density);
        _ = _database?.SetAsync(Services.UiDensityService.SettingKey, density.ToString());
    }
    partial void OnSelectedThemeIndexChanged(int value)
    {
        // Sync legacy IsDarkMode dari index (tanpa efek samping saat load).
        IsDarkMode = value == 1;
        if (_isInitializing) return;
        if (value == 2) UpdateTheme(false, true); // System
        else UpdateTheme(value == 1, false); // 0=Light, 1=Dark
    }
    
    [ObservableProperty]
    private bool _isDarkMode = true; // Default Dark
    
    partial void OnIsDarkModeChanged(bool value)
    {
        // Sync radio "Light/Dark" dengan SelectedThemeIndex.
        // _isInitializing aktif → tidak panggil UpdateTheme, hanya set state.
        if (value)
        {
            if (SelectedThemeIndex != 1) SelectedThemeIndex = 1;
        }
        else
        {
            if (SelectedThemeIndex != 0) SelectedThemeIndex = 0;
        }
    }
    
    private void UpdateTheme(bool isDark, bool isSystem = false)
    {
        // 1. Update Avalonia Theme
        if (Application.Current != null)
        {
            if (isSystem) Application.Current.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Default;
            else Application.Current.RequestedThemeVariant = isDark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        }
        
        // 2. Persist
        string themeVal = isSystem ? "System" : (isDark ? "Dark" : "Light");
        _database?.SetAsync("Settings.Theme", themeVal);
        
        // 3. Notify Service
        _themeService?.SetTheme(isSystem ? ThemeVariantType.System : (isDark ? ThemeVariantType.Dark : ThemeVariantType.Light));
    }
    
    [ObservableProperty] private string _darkBackgroundColor = "#1C1C1C"; // Default Dark
    [ObservableProperty] private string _lightBackgroundColor = "#F5F5F5"; // Default Light
    
    [ObservableProperty] private IBrush? _darkBackgroundBrush;
    [ObservableProperty] private IBrush? _lightBackgroundBrush;

    partial void OnDarkBackgroundColorChanged(string value)
    {
        try 
        { 
            var brush = Brush.Parse(value);
            DarkBackgroundBrush = brush;
            // Immediate preview. Broadcast only on user action, not during DB load (load-time
            // messages would pin the default bg on top of the template layer).
            if (!_isInitializing)
                CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new ThemeSettingsChangedMessage(value, LightBackgroundColor));
        } 
        catch { }
    }
    
    partial void OnLightBackgroundColorChanged(string value)
    {
        try 
        { 
            var brush = Brush.Parse(value);
            LightBackgroundBrush = brush;
            if (!_isInitializing)
                CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new ThemeSettingsChangedMessage(DarkBackgroundColor, value));
        } 
        catch { }
    }
    
    
    [ObservableProperty]
    private Color _customLightBorderColor = Color.Parse("#E5E7EB");

    [ObservableProperty]
    private Color _customDarkBorderColor = Color.Parse("#333333");

    partial void OnCustomLightBorderColorChanged(Color value)
    {
        if (_themeService == null) return;
        _themeService.SetBorderColor(value.ToString(), false);
    }

    partial void OnCustomDarkBorderColorChanged(Color value)
    {
        if (_themeService == null) return;
        _themeService.SetBorderColor(value.ToString(), true);
    }

    [ObservableProperty] private Color _customDarkBackgroundColor = Color.Parse("#1C1C1C");
    [ObservableProperty] private Color _customLightBackgroundColor = Color.Parse("#F5F5F5");

    partial void OnCustomDarkBackgroundColorChanged(Color value)
    {
        if (_isInitializing) return;
        DarkBackgroundColor = value.ToString(); 
    }

    partial void OnCustomLightBackgroundColorChanged(Color value)
    {
        if (_isInitializing) return;
        LightBackgroundColor = value.ToString();
    }



    [ObservableProperty]
    private ObservableCollection<ColorOption> _accentColors = new();
    
    [ObservableProperty]
    private int _selectedLanguageIndex = 0; // 0=English, 1=Indonesian
    
    [ObservableProperty]
    private bool _isFloatingWidgetEnabled = true;

    // Orb props removed


    [RelayCommand]
    private void SyncSystemTime()
    {
        try
        {
            // Open Windows Date & Time Settings
            _platformService.OpenDateTimeSettings();
        }
        catch 
        {
            StatusMessage = "Failed to open settings";
            IsStatusVisible = true;
        }
    }

    // ...

    // Integrations (Account)
    // [ObservableProperty] private string _trelloApiKey = ""; // Removed, defined above with Command
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SmartTrelloButtonText))]
    private string _trelloToken = "";
    [ObservableProperty] private string _googleCredsPath = "";
    [ObservableProperty] private string _googleSheetId = "";
    [ObservableProperty] private string _sheetName = "";
    [ObservableProperty] private string _sheetColumn = "";
    [ObservableProperty] private string _sheetRow = "";
    
    // Spreadsheet Config
    [ObservableProperty] private string _spreadsheetSheetName = "";
    [ObservableProperty] private string _spreadsheetRange = "";
    
    partial void OnSpreadsheetSheetNameChanged(string value) => _database?.SetAsync("Spreadsheet.SheetName", value);
    partial void OnSpreadsheetRangeChanged(string value) => _database?.SetAsync("Spreadsheet.Range", value);

    // Leaderboard
    [ObservableProperty] private string _leaderboardRange = "";
    [ObservableProperty] private string _leaderboardMonthlyRange = "";
    
    // Trello Config
    [ObservableProperty] private string _editingBoardId = "";
    [ObservableProperty] private string _editingListId = "";
    [ObservableProperty] private string _revisionBoardId = "";
    [ObservableProperty] private string _revisionListId = "";
    [ObservableProperty] private string _lateBoardId = "";
    [ObservableProperty] private string _lateListId = "";
    [ObservableProperty] private string _qcBoardId = ""; // QC Board for Auto-Move logic
    [ObservableProperty] private string _accBoardId = "";
    [ObservableProperty] private string _accListId = "";
    
    // --- Object-Based Properties for AutoCompleteBox ---
    [ObservableProperty] private TrelloItem? _selectedEditingBoard;
    [ObservableProperty] private TrelloItem? _selectedEditingList;
    [ObservableProperty] private TrelloItem? _selectedRevisionBoard;
    [ObservableProperty] private TrelloItem? _selectedRevisionList;
    [ObservableProperty] private TrelloItem? _selectedLateBoard;
    [ObservableProperty] private TrelloItem? _selectedLateList;
    [ObservableProperty] private TrelloItem? _selectedQcBoard;
    [ObservableProperty] private TrelloItem? _selectedAccBoard;
    [ObservableProperty] private TrelloItem? _selectedAccList;

    async partial void OnSelectedEditingBoardChanged(TrelloItem? value)
    {
        if (value == null) return;
        EditingBoardId = value.Id;
        if (_database != null) await _database.SetAsync("Trello.EditingBoardId", value.Id);
        await FetchListsAsync(value.Id, EditingLists);
    }

    async partial void OnSelectedRevisionBoardChanged(TrelloItem? value)
    {
        if (value == null) return;
        RevisionBoardId = value.Id;
        if (_database != null) await _database.SetAsync("Trello.RevisionBoardId", value.Id);
        await FetchListsAsync(value.Id, RevisionLists);
    }

    async partial void OnSelectedLateBoardChanged(TrelloItem? value)
    {
        if (value == null) return;
        LateBoardId = value.Id;
        if (_database != null) await _database.SetAsync("Trello.LateBoardId", value.Id);
        await FetchListsAsync(value.Id, LateLists);
    }

    async partial void OnSelectedAccBoardChanged(TrelloItem? value)
    {
        if (value == null) return;
        AccBoardId = value.Id;
        if (_database != null) await _database.SetAsync("Trello.AccBoardId", value.Id);
        await FetchListsAsync(value.Id, AccLists);
    }

    async partial void OnSelectedQcBoardChanged(TrelloItem? value)
    {
        if (value == null) return;
        QcBoardId = value.Id;
        if (_database != null) await _database.SetAsync("Trello.QcBoardId", value.Id);
    }

    partial void OnSelectedEditingListChanged(TrelloItem? value)
    {
         if (value == null) return;
         EditingListId = value.Id;
         _database?.SetAsync("Trello.EditingListId", value.Id);
    }

    partial void OnSelectedRevisionListChanged(TrelloItem? value)
    {
         if (value == null) return;
         RevisionListId = value.Id;
         _database?.SetAsync("Trello.RevisionListId", value.Id);
    }

    partial void OnSelectedLateListChanged(TrelloItem? value)
    {
         if (value == null) return;
         LateListId = value.Id;
         _database?.SetAsync("Trello.LateListId", value.Id);
    }

    partial void OnSelectedAccListChanged(TrelloItem? value)
    {
         if (value == null) return;
         AccListId = value.Id;
         _database?.SetAsync("Trello.AccListId", value.Id);
    }
    partial void OnLeaderboardRangeChanged(string value) => _database?.SetAsync("Leaderboard.Range", value);
    partial void OnLeaderboardMonthlyRangeChanged(string value) => _database?.SetAsync("Leaderboard.MonthlyRange", value);
    // ---------------------------------------------------

    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private bool _isStatusVisible = false;

    // --- Manual Refresh Interval (Seconds) ---
    [ObservableProperty] private int _editingRefreshSeconds = 60;
    partial void OnEditingRefreshSecondsChanged(int value) => SaveAndNotifyInterval("Settings.Interval.Editing", value);

    [ObservableProperty] private int _revisionRefreshSeconds = 60;
    partial void OnRevisionRefreshSecondsChanged(int value) => SaveAndNotifyInterval("Settings.Interval.Revision", value);

    [ObservableProperty] private int _lateRefreshSeconds = 60;
    partial void OnLateRefreshSecondsChanged(int value) => SaveAndNotifyInterval("Settings.Interval.Late", value);

    [ObservableProperty] private int _pointsRefreshSeconds = 60;
    partial void OnPointsRefreshSecondsChanged(int value) => SaveAndNotifyInterval("Settings.Interval.Points", value);

    private void SaveAndNotifyInterval(string key, int value)
    {
         if (_isInitializing) return;
         _database?.SetAsync(key, value.ToString());
         // Notify Dashboard to update logic
         CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new RefreshDashboardMessage());
    }

    // --- Dashboard Visibility Toggles ---

    [ObservableProperty] private bool _isBatchVisible = true;
    [ObservableProperty] private bool _isFolderLockVisible = true;
    [ObservableProperty] private bool _isPointVisible = true; // For Point/GSheet
    [ObservableProperty] private bool _isOutputExplorerVisible = true; // For Output Explorer nav tab
    [ObservableProperty] private bool _isMasterTabEnabled = true;
    [ObservableProperty] private bool _isDocTabEnabled = true;
    [ObservableProperty] private bool _isToneTabEnabled = true;



    partial void OnIsBatchVisibleChanged(bool value) => SaveAndNotifyDashboard("Settings.Dash.Batch", value);
    partial void OnIsFolderLockVisibleChanged(bool value) => SaveAndNotifyDashboard("Settings.Dash.Lock", value);
    partial void OnIsPointVisibleChanged(bool value) => SaveAndNotifyDashboard("Settings.Dash.Point", value);
    partial void OnIsOutputExplorerVisibleChanged(bool value) => SaveAndNotifyDashboard("Settings.Dash.Explorer", value);
    partial void OnIsMasterTabEnabledChanged(bool value) => SaveAndNotifyDashboard("Settings.Panel.Master", value);
    partial void OnIsDocTabEnabledChanged(bool value) => SaveAndNotifyDashboard("Settings.Panel.Doc", value);
    partial void OnIsToneTabEnabledChanged(bool value) => SaveAndNotifyDashboard("Settings.Panel.Tone", value);

    private void SaveAndNotifyDashboard(string key, bool value)
    {
        if (_isInitializing || _isApplyingWorkspace) return;
        _database?.SetAsync(key, value.ToString());
        
        // Notify Dashboard via Messenger
        CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new BMachine.UI.Messages.SettingsChangedMessage(key, value.ToString()));
        
        // Also send general update just in case
        CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new Messages.DashboardVisibilityChangedMessage());
    }

    private WorkspacePreset CaptureWorkspace() => new(IsBatchVisible, IsFolderLockVisible, IsPointVisible,
        IsOutputExplorerVisible, IsMasterTabEnabled, IsDocTabEnabled, IsToneTabEnabled);

    [RelayCommand]
    private Task SaveWorkspacePreset() => RunWorkspaceOperation(async database =>
    {
        await new WorkspacePresetService(database).SaveAsync(CaptureWorkspace());
        StatusMessage = "Workspace preset Default saved (visibility only).";
    });

    [RelayCommand]
    private Task RestoreWorkspacePreset() => RunWorkspaceOperation(async database =>
    {
        var preset = await new WorkspacePresetService(database).RestoreAsync();
        if (preset == null)
        {
            StatusMessage = "Workspace preset Default is missing or invalid; nothing changed.";
            return;
        }
        await ApplyWorkspaceAsync(database, preset);
        StatusMessage = "Workspace preset Default restored.";
    });

    [RelayCommand]
    private Task ResetWorkspace() => RunWorkspaceOperation(async database =>
    {
        await ApplyWorkspaceAsync(database, WorkspacePreset.Default);
        StatusMessage = "Workspace reset: all seven sections visible. Saved preset kept.";
    });

    private async Task RunWorkspaceOperation(Func<IDatabase, Task> operation)
    {
        await _workspaceGate.WaitAsync();
        try
        {
            await InitializationTask;
            if (_database == null) StatusMessage = "Workspace storage unavailable.";
            else await operation(_database);
        }
        catch (Exception ex) { StatusMessage = $"Workspace operation failed: {ex.Message}"; }
        finally
        {
            IsStatusVisible = true;
            _workspaceGate.Release();
        }
    }

    private async Task ApplyWorkspaceAsync(IDatabase database, WorkspacePreset preset)
    {
        // Persist explicitly and await all writes before publishing the new UI state.
        // Do not trigger the legacy fire-and-forget toggle callbacks during apply.
        var values = new (string Key, bool Value)[]
        {
            ("Settings.Dash.Batch", preset.Batch), ("Settings.Dash.Lock", preset.Locker),
            ("Settings.Dash.Point", preset.Point), ("Settings.Dash.Explorer", preset.Explorer),
            ("Settings.Panel.Master", preset.Master), ("Settings.Panel.Doc", preset.Doc),
            ("Settings.Panel.Tone", preset.Tone)
        };
        foreach (var (key, value) in values) await database.SetAsync(key, value.ToString());
        _isApplyingWorkspace = true;
        try
        {
            IsBatchVisible = preset.Batch;
            IsFolderLockVisible = preset.Locker;
            IsPointVisible = preset.Point;
            IsOutputExplorerVisible = preset.Explorer;
            IsMasterTabEnabled = preset.Master;
            IsDocTabEnabled = preset.Doc;
            IsToneTabEnabled = preset.Tone;
        }
        finally { _isApplyingWorkspace = false; }
        foreach (var (key, value) in values)
            WeakReferenceMessenger.Default.Send(new SettingsChangedMessage(key, value.ToString()));
        WeakReferenceMessenger.Default.Send(new DashboardVisibilityChangedMessage());
    }

    // Google Sheet Dropdown Options
    public ObservableCollection<string> SheetColumns { get; } = new();
    public ObservableCollection<string> SheetRows { get; } = new();

    // --- Folder Locker Setup (Temporarily Disabled) ---
    [ObservableProperty] private bool _isLockerConfigured;
    
    [ObservableProperty] private bool _isStartupAnimationEnabled = true;
    
    [ObservableProperty] 
    private int _selectedStatSpeedIndex = 2; // 0=Mati, 1=Slow, 2=Normal, 3=Fast
    
    partial void OnSelectedStatSpeedIndexChanged(int value)
    {
         // Persist immediately or just notify?
         // Let's notify Dashboard to update live
         CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new RefreshDashboardMessage());
    }
    
    // --- End Folder Locker Setup ---

    [ObservableProperty]
    private string _batchFileFilter = "";

    partial void OnBatchFileFilterChanged(string value)
    {
        if (_isInitializing) return;
        _database?.SetAsync("Settings.Batch.Filter", value);
        UpdateBatchFilter(value);
    }

    private void UpdateBatchFilter(string filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            BatchNodeItem.AllowedExtensions = null;
        }
        else
        {
            var exts = filter.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                             .Select(x => x.Trim().ToLower())
                             .Select(x => x.StartsWith(".") ? x : "." + x) // Ensure starts with .
                             .ToHashSet();
            BatchNodeItem.AllowedExtensions = exts;
        }
    }

    public SettingsViewModel() 
    {
        UserName = "Preview User";
        InitializeAppearanceOptions();
        
        IsLockerConfigured = BMachine.Core.Security.FolderLockerConfig.Load().IsConfigured;
        _platformService = BMachine.Core.Platform.PlatformServiceFactory.Get();
    }






    public SettingsViewModel(
        IDatabase database, 
        Action navigateBack, 
        ILanguageService? languageService = null, 
        INotificationService? notificationService = null,
        BMachine.Core.Platform.IPlatformService? platformService = null,
        ThemeService? themeService = null,
        IProcessLogService? logService = null)
    {
        _database = database;
        _logService = logService;
        _navigateBack = navigateBack;
        _themeService = themeService ?? new ThemeService(database); 
        _languageService = languageService; // Fixed duplication
        _platformService = platformService ?? BMachine.Core.Platform.PlatformServiceFactory.Get();

        // Initialize Path Settings VM
        PathSettingsVM = new PathSettingsViewModel(database, notificationService!);
        ExplorerSettingsVM = new ExplorerSettingsViewModel(database);

        if (_languageService != null)
        {
            SelectedLanguageIndex = _languageService.CurrentLanguage.Name.StartsWith("id") ? 1 : 0;
        }
        
        MockBoards = new ObservableCollection<TrelloItem>();
        EditingLists = new ObservableCollection<TrelloItem>();
        RevisionLists = new ObservableCollection<TrelloItem>();
        LateLists = new ObservableCollection<TrelloItem>();
        AccLists = new ObservableCollection<TrelloItem>();
        
        InitializeAppearanceOptions();
        InitializeWidgetColors();
        InitializeSheetOptions(); // Initialize Google Sheet Options
        
        // _isInitializing = true; // Implicitly true from field init
        
        InitializationTask = LoadSettings();
        _ = LoadNavSettings();
        _ = LoadUserProfileAsync();
        _ = LoadAllScriptsAsync();
        
        // Shortcut
        WeakReferenceMessenger.Default.Register<TriggerRecordedMessage>(this, (r, m) =>
        {
             if (r is SettingsViewModel vm) vm.OnShortcutRecorded(m);
        });
        _ = LoadShortcutConfigAsync();
    }

    private void InitializeSheetOptions()
    {
        // Columns A-Z
        SheetColumns.Clear();
        for (char c = 'A'; c <= 'Z'; c++)
        {
            SheetColumns.Add(c.ToString());
        }
        // Extended Columns AA-AZ (Optional, maybe just A-Z is enough for now as per "dropdown" request which usually implies simple set)
        
        // Rows 1-100
        SheetRows.Clear();
        for (int i = 1; i <= 100; i++)
        {
            SheetRows.Add(i.ToString());
        }
    }
    
    public Task InitializationTask { get; private set; } = Task.CompletedTask;
    private bool _isInitializing = true;
    private bool _isApplyingWorkspace;
    private readonly System.Threading.SemaphoreSlim _workspaceGate = new(1, 1);
    
    // --- Widget Colors (Advanced) ---
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(IsEditingCustom))]
    private ColorOption? _editingColor;
    
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(IsRevisionCustom))]
    private ColorOption? _revisionColor;
    
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(IsLateCustom))]
    private ColorOption? _lateColor;
    
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(IsPointsCustom))]
    private ColorOption? _pointsColor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAccentCustom))]
    private ColorOption? _accentColor;
    
    public bool IsEditingCustom => EditingColor?.Name == "Custom";
    public bool IsRevisionCustom => RevisionColor?.Name == "Custom";
    public bool IsLateCustom => LateColor?.Name == "Custom";
    public bool IsPointsCustom => PointsColor?.Name == "Custom";
    public bool IsAccentCustom => AccentColor?.Name == "Custom";
    
    
    // Orb Removed
    // [ObservableProperty] private Color _customOrbColor = Color.Parse("#3b82f6");
    
    // Custom Color Pickers (Visible if "Custom" is selected for that widget)
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(CustomEditingHex))]
    private Color _customEditingColor = Colors.Blue;
    
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(CustomRevisionHex))]
    private Color _customRevisionColor = Colors.Orange;
    
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(CustomLateHex))]
    private Color _customLateColor = Colors.Red;
    
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(CustomPointsHex))]
    private Color _customPointsColor = Colors.Green;

    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(CustomAccentHex))]
    private Color _customAccentColor = Color.Parse("#3b82f6");

    public string[] ApplicationStyles { get; } = { "Default", "Ink", "Sakuga" }; 
    [ObservableProperty] private string _applicationStyle = "Default";
    public Task ApplicationStyleChangeTask { get; private set; } = Task.CompletedTask;
    partial void OnApplicationStyleChanged(string value)
    {
        if (_isInitializing) return;
        if (_themeService is ThemeService service)
            ApplicationStyleChangeTask = ApplyApplicationStyleAsync(service, value);
    }

    public string[] MenuStyles { get; } = { "Default", "Ink", "Compact" };
    [ObservableProperty] private string _profileFlyoutStyle = "Default";
    partial void OnProfileFlyoutStyleChanged(string value) => SetMenuStyle(nameof(ProfileFlyoutStyle), value);
    [ObservableProperty] private string _radialMenuStyle = "Default";
    partial void OnRadialMenuStyleChanged(string value) => SetMenuStyle(nameof(RadialMenuStyle), value);

    private void SetMenuStyle(string key, string value)
    {
        if (!Array.Exists(MenuStyles, option => option == value)) return;
        if (Application.Current is { } app) app.Resources[key] = value;
        _database?.SetAsync("Settings.Appearance." + key, value);
    }

    public IReadOnlyList<RadialSubmenuDisplayOption> RadialSubmenuDisplayOptions { get; } = new[]
    {
        new RadialSubmenuDisplayOption(RadialSubmenuDisplay.Auto, "Otomatis (seperti sekarang)"),
        new RadialSubmenuDisplayOption(RadialSubmenuDisplay.Text, "Hanya teks"),
        new RadialSubmenuDisplayOption(RadialSubmenuDisplay.Icon, "Hanya ikon")
    };

    [ObservableProperty] private RadialSubmenuDisplayOption? _selectedRadialSubmenuDisplayOption;
    partial void OnSelectedRadialSubmenuDisplayOptionChanged(RadialSubmenuDisplayOption? value)
    {
        var mode = RadialSubmenuDisplay.Normalize(value?.Value);
        if (value is not null && value.Value != mode)
            SelectedRadialSubmenuDisplayOption = RadialSubmenuDisplayOptions[0];
        if (Application.Current is { } app) app.Resources[RadialSubmenuDisplay.ResourceKey] = mode;
        _database?.SetAsync(RadialSubmenuDisplay.SettingKey, mode);
        WeakReferenceMessenger.Default.Send(new Messages.RadialSubmenuDisplayChangedMessage(mode));
    }

    public string[] WidgetPatterns { get; } = { "Doodle", "Rust Doodle", "Dots", "Impulse", "Seigaiha", "None" };
    public string[] WidgetSurfaces { get; } = { "Solid", "Gradient", "Glass", "Outline", "Gauge" };
    [ObservableProperty] private string _widgetPattern = "Doodle";
    [ObservableProperty] private string _widgetSurface = "Outline";

    partial void OnWidgetPatternChanged(string value) => SetWidgetAppearance("Pattern", value, WidgetPatterns);
    partial void OnWidgetSurfaceChanged(string value) => SetWidgetAppearance("Surface", value, WidgetSurfaces);

    private void SetWidgetAppearance(string key, string value, string[] options)
    {
        if (!System.Array.Exists(options, option => option == value)) return;
        if (Application.Current is { } app) app.Resources["Widget" + key] = value;
        _database?.SetAsync("Settings.Widget." + key, value);
    }

    partial void OnCustomEditingColorChanged(Color value) => ApplyWidgetColors();
    partial void OnCustomRevisionColorChanged(Color value) => ApplyWidgetColors();
    partial void OnCustomLateColorChanged(Color value) => ApplyWidgetColors();
    partial void OnCustomPointsColorChanged(Color value) => ApplyWidgetColors();
    partial void OnCustomAccentColorChanged(Color value) => ApplyWidgetColors();

    [ObservableProperty]
    private ObservableCollection<ColorOption> _widgetColorOptions;


    partial void OnEditingColorChanged(ColorOption? value) 
    {
        OnPropertyChanged(nameof(IsEditingCustom));
        ApplyWidgetColors();
    }
    partial void OnRevisionColorChanged(ColorOption? value)
    {
        OnPropertyChanged(nameof(IsRevisionCustom));
        ApplyWidgetColors();
    }
    partial void OnAccentColorChanged(ColorOption? value)
    {
        OnPropertyChanged(nameof(IsAccentCustom));
        ApplyWidgetColors();
    }
    partial void OnLateColorChanged(ColorOption? value)
    {
        OnPropertyChanged(nameof(IsLateCustom));
        ApplyWidgetColors();
    }
    partial void OnPointsColorChanged(ColorOption? value)
    {
        OnPropertyChanged(nameof(IsPointsCustom));
        ApplyWidgetColors();
    }


    private void ApplyWidgetColors()
    {
        if (_isInitializing || _themeService == null) return;
        
        // Editing
        var editHex = GetColorHex(EditingColor, CustomEditingColor);
        _themeService.SetWidgetColor("Editing", editHex);
        _database?.SetAsync("Settings.Color.Editing", editHex);
        
        // Revision
        var revHex = GetColorHex(RevisionColor, CustomRevisionColor);
        _themeService.SetWidgetColor("Revision", revHex);
        _database?.SetAsync("Settings.Color.Revision", revHex);
        
        // Late
        var lateHex = GetColorHex(LateColor, CustomLateColor);
        _themeService.SetWidgetColor("Late", lateHex);
        _database?.SetAsync("Settings.Color.Late", lateHex);
        
        // Points
        var ptsHex = GetColorHex(PointsColor, CustomPointsColor);
        _themeService.SetWidgetColor("Points", ptsHex);
        _database?.SetAsync("Settings.Color.Points", ptsHex);
        
        // Orb Removed
        // var orbHex = GetColorHex(OrbColor, CustomOrbColor);
        // _themeService.SetWidgetColor("Orb", orbHex);
        // _database?.SetAsync("Settings.Color.Orb", orbHex);

        // Accent (Global)
        var accentHex = GetColorHex(AccentColor, CustomAccentColor);
        _themeService.SetWidgetColor("Accent", accentHex);
        _database?.SetAsync("Settings.Accent", accentHex);
    }

    /// <summary>
    /// Updates properties and ThemeService without saving to DB.
    /// Used during initialization to prevent overwriting settings.
    /// </summary>
    private void SyncThemeOnly()
    {
        if (_themeService == null) return;

         // Editing
        var editHex = GetColorHex(EditingColor, CustomEditingColor);
        _themeService.SetWidgetColor("Editing", editHex);
        
        // Revision
        var revHex = GetColorHex(RevisionColor, CustomRevisionColor);
        _themeService.SetWidgetColor("Revision", revHex);
        
        // Late
        var lateHex = GetColorHex(LateColor, CustomLateColor);
        _themeService.SetWidgetColor("Late", lateHex);
        
        // Points
        var ptsHex = GetColorHex(PointsColor, CustomPointsColor);
        _themeService.SetWidgetColor("Points", ptsHex);
        
        // Orb Removed
        // var orbHex = GetColorHex(OrbColor, CustomOrbColor);
        // _themeService.SetWidgetColor("Orb", orbHex);

        // Accent
        var accentHex = GetColorHex(AccentColor, CustomAccentColor);
        _themeService.SetWidgetColor("Accent", accentHex);

        // --- Sync Additional Colors ---
        
        // Border
        _themeService.SetBorderColor(CustomDarkBorderColor.ToString(), true, saveToDb: false);
        _themeService.SetBorderColor(CustomLightBorderColor.ToString(), false, saveToDb: false);
        
    }
    


    // Legacy Helper overload removal or keep if needed?
    // The existing code calls GetColorHex(EditingColor, CustomEditingColor) where CustomEditingColor WAS string in old code
    // but IS Color in new code.
    // Wait, the "SaveProfile" method calls GetColorHex(EditingColor, CustomEditingHex) -> CustomEditingHex IS string wrapper property.
    // To avoid breaking SaveProfile, I should overload or update SaveProfile.
    // Let's UPDATE the helper signature and fix usage in SaveProfile later or relies on the fact that CustomEditingHex wraps CustomEditingColor?
    // No, I changed _customEditingColor to Color.
    // SaveProfile calls GetColorHex(EditingColor, CustomEditingColor).
    // So the signature above IS correct for the new property type.
    
    // --- Update System (mode lokal / LAN) ---
    [ObservableProperty] private string _currentVersion = "8.3.0";
    [ObservableProperty] private bool _isUpdateAvailable = false;
    [ObservableProperty] private string _latestVersion = "";
    [ObservableProperty] private string _updateReleaseNotes = "";
    [ObservableProperty] private string _updateDownloadUrl = "";
    [ObservableProperty] private bool _isCheckingUpdate = false;
    [ObservableProperty] private string _updateStatusText = "Belum diperiksa pada sesi ini.";

    /// <summary>Folder share tempat manifest.json + payload update diletakkan.</summary>
    [ObservableProperty] private string _updateFolderPath = LocalUpdateService.DefaultFolder;

    /// <summary>Catatan rilis versi pendek (satu baris = satu poin).</summary>
    [ObservableProperty] private string _updateNotesText = "";

    [ObservableProperty] private bool _isApplyingUpdate = false;

    private UpdateInfo? _lastUpdateInfo;

    partial void OnUpdateFolderPathChanged(string value)
    {
        if (_isInitializing || _database == null) return;

        var clean = (value ?? "").Trim();

        // Path ini dikunci untuk user: kalau dikosongkan atau diisi path relatif/sampah,
        // balikkan sendiri ke default server NAS supaya sumber update tidak pernah hilang.
        if (clean.Length == 0 || !Path.IsPathRooted(clean))
        {
            UpdateFolderPath = LocalUpdateService.DefaultFolder;
            UpdateStatusText = "Path folder update tidak valid, dipakai default server NAS.";
            return;
        }

        _ = _database.SetAsync("Update.LocalPath", clean);
    }

    /// <summary>Kembalikan folder update ke default server NAS (mis. setelah isinya diubah user).</summary>
    [RelayCommand]
    private async Task ResetUpdateFolderPath()
    {
        UpdateFolderPath = LocalUpdateService.ResolveFolder(null);

        if (_database != null)
            await _database.SetAsync("Update.LocalPath", UpdateFolderPath);

        UpdateStatusText = "Folder update dikembalikan ke default server NAS.";
    }

    [RelayCommand]
    private async Task CheckForUpdates()
    {
        IsCheckingUpdate = true;
        UpdateStatusText = "Memeriksa folder update...";

        try
        {
            var (info, status) = await LocalUpdateService.CheckAsync(UpdateFolderPath, true);

            _lastUpdateInfo = info;
            CurrentVersion = info.CurrentVersion;
            LatestVersion = info.LatestVersion;
            IsUpdateAvailable = info.IsUpdateAvailable;
            UpdateReleaseNotes = info.NotesText;
            UpdateNotesText = info.NotesText;
            UpdateDownloadUrl = info.DownloadUrl;

            UpdateStatusText = status;

            // Notify Main Window (via Message)
            if (IsUpdateAvailable)
            {
                WeakReferenceMessenger.Default.Send(new UpdateAvailableMessage(info));
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText = "Gagal memeriksa update.";
            Console.WriteLine($"Update check failed: {ex.Message}");
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    /// <summary>Terapkan update lokal: salin payload ke folder instalasi lalu restart.</summary>
    [RelayCommand]
    private async Task ApplyUpdate()
    {
        if (_lastUpdateInfo == null || !_lastUpdateInfo.IsUpdateAvailable) return;

        IsApplyingUpdate = true;
        try
        {
            var result = await LocalUpdateService.ApplyAsync(_lastUpdateInfo);
            UpdateStatusText = result.Message;
        }
        finally
        {
            IsApplyingUpdate = false;
        }
    }

    [RelayCommand]
    private void OpenDownloadPage()
    {
        if (!string.IsNullOrEmpty(UpdateDownloadUrl))
        {
            OpenUrl(UpdateDownloadUrl);
        }
        else
        {
            // Fallback to releases page
            OpenUrl("https://github.com/zhensmarks/BMachine.v2/releases");
        }
    }

    [RelayCommand]
    private void GetTrelloApiKey()
    {
        // Opens Trello Power-Up / API Key generation page
        OpenUrl("https://trello.com/power-ups/admin");
    }
    
    [RelayCommand]
    private void GetTrelloToken()
    {
        if (string.IsNullOrEmpty(TrelloApiKey))
        {
             // StatusMessage = "Please enter API Key first"; 
             // IsStatusVisible = true;
             // But maybe we can guide them? For now, just open guide.
             OpenUrl("https://trello.com/app-key"); 
             return;
        }
        
        // Direct Token Generation URL (same format as list_trello)
        var url = $"https://trello.com/1/authorize?expiration=30days&name=BMachine%20Task%20Panel&scope=read,write&response_type=token&key={Uri.EscapeDataString(TrelloApiKey)}";
        OpenUrl(url);
    }
    
    [RelayCommand]
    private async Task SmartTrelloAction()
    {
        // Smart button: Get Token -> Connect -> Disconnect
        if (IsTrelloConnected)
        {
            // Disconnect
            await ToggleTrelloConnection();
        }
        else if (string.IsNullOrEmpty(TrelloToken))
        {
            // Get Token
            GetTrelloToken();
        }
        else
        {
            // Connect
            await ToggleTrelloConnection();
        }
    }
    
    [RelayCommand]
    private void OpenUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return;

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true
            });
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "OpenUrl", failure); }
    }
    
    private void UpdateActionScriptPagination()
    {
        for (int i = 0; i < ActionScripts.Count; i++)
        {
            ActionScripts[i].IsPage2Start = (i == 7);
        }
    }

    // --- End Update System ---

    public string CustomEditingHex
    {
        get => CustomEditingColor.ToString();
        set { if (Color.TryParse(value, out Color c)) CustomEditingColor = c; }
    }
    public string CustomRevisionHex
    {
        get => CustomRevisionColor.ToString();
        set { if (Color.TryParse(value, out Color c)) CustomRevisionColor = c; }
    }
    public string CustomLateHex
    {
        get => CustomLateColor.ToString();
        set { if (Color.TryParse(value, out Color c)) CustomLateColor = c; }
    }
    public string CustomPointsHex
    {
        get => CustomPointsColor.ToString();
        set { if (Color.TryParse(value, out Color c)) CustomPointsColor = c; }
    }
    public string CustomAccentHex
    {
        get => CustomAccentColor.ToString();
        set { if (Color.TryParse(value, out Color c)) CustomAccentColor = c; }
    }
    // Orb Event Handlers Removed

    private void InitializeWidgetColors()
    {
        WidgetColorOptions = new ObservableCollection<ColorOption>(AccentColors);
        // Add "Custom" option
        WidgetColorOptions.Add(new ColorOption { Name = "Custom", Hex = "CUSTOM", Brush = new SolidColorBrush(Colors.White) });
        
        // Default Selections
        EditingColor = WidgetColorOptions[0]; // Blue
        RevisionColor = WidgetColorOptions[1]; // Orange
        LateColor = WidgetColorOptions[1]; // Orange
        PointsColor = WidgetColorOptions[1]; // Orange
        // OrbColor = WidgetColorOptions[0]; // Blue -> Removed
        AccentColor = WidgetColorOptions[0]; // Blue
        
        // Ensure defaults are set to trigger initial update
        SyncThemeOnly();
    }

    private void InitializeAppearanceOptions()
    {
        AccentColors = new ObservableCollection<ColorOption>
        {
            new() { Name = "Blue", Hex = "#3b82f6", Brush = SolidColorBrush.Parse("#3b82f6") },
            new() { Name = "Orange", Hex = "#f97316", Brush = SolidColorBrush.Parse("#f97316") },
            new() { Name = "Green", Hex = "#10b981", Brush = SolidColorBrush.Parse("#10b981") },
            new() { Name = "Purple", Hex = "#8b5cf6", Brush = SolidColorBrush.Parse("#8b5cf6") },
            new() { Name = "Red", Hex = "#ef4444", Brush = SolidColorBrush.Parse("#ef4444") },
            new() { Name = "Random/Campur", Hex = "RANDOM", Brush = new SolidColorBrush(Colors.Gray) } 
        };
        // SelectedAccentColor = AccentColors[0]; // Legacy
    }

    private async Task LoadSettings()
    {
        _isInitializing = true;
        try 
        {
            if (_database == null) return;
            await LoadSidebarWidthAsync();
            var name = await _database.GetAsync<string>("User.Name");
            UserName = name ?? "USER";

            // --- Mode update lokal (LAN) ---
                        CurrentVersion = LocalUpdateService.GetCurrentVersion();
                        UpdateFolderPath = LocalUpdateService.ResolveFolder(await _database.GetAsync<string>("Update.LocalPath"));
            
            // Load Animation Setting
            var animStr = await _database.GetAsync<string>("Settings.StartupAnim");
            IsStartupAnimationEnabled = string.IsNullOrEmpty(animStr) || bool.Parse(animStr); // Default True
            
            // Load Stat Speed
            SakugaMotion = await _database.GetAsync<string>("Settings.Appearance.Sakuga.Motion") ?? "Lite";
            SakugaReducedMotion = await _database.GetAsync<string>("Settings.Appearance.Sakuga.ReducedMotion") == "True";
            if (_themeService is ThemeService styleService)
            {
                await styleService.SetApplicationStyleAsync(await _database.GetAsync<string>(ApplicationAppearance.SettingKey), false);
                ApplicationStyle = styleService.ApplicationStyle;
                SakugaLicenseStatus = styleService.Entitlement.Status;
            }
            ProfileFlyoutStyle = await _database.GetAsync<string>("Settings.Appearance.ProfileFlyoutStyle") ?? "Default";
            RadialMenuStyle = await _database.GetAsync<string>("Settings.Appearance.RadialMenuStyle") ?? "Default";
            var submenuDisplay = RadialSubmenuDisplay.Normalize(
                await _database.GetAsync<string>(RadialSubmenuDisplay.SettingKey));
            SelectedRadialSubmenuDisplayOption = RadialSubmenuDisplayOptions.FirstOrDefault(o => o.Value == submenuDisplay)
                ?? RadialSubmenuDisplayOptions[0];
            WidgetPattern = SettingsPreloadService.NormalizeWidgetPattern(await _database.GetAsync<string>("Settings.Widget.Pattern"));
            WidgetSurface = SettingsPreloadService.NormalizeWidgetSurface(await _database.GetAsync<string>("Settings.Widget.Surface"));
            var speedStr = await _database.GetAsync<string>("Settings.StatSpeed");
            if (int.TryParse(speedStr, out int speedIdx)) SelectedStatSpeedIndex = speedIdx;
            
            var densityStr = await _database.GetAsync<string>(Services.UiDensityService.SettingKey);
            SelectedDensityIndex = Services.UiDensityService.Parse(densityStr) switch { Services.UiDensity.Compact => 0, Services.UiDensity.Comfortable => 2, _ => 1 };
            var iconPackId = await _database.GetAsync<string>("Settings.IconPack");
            SelectedIconPackOption = IconPackOptions.FirstOrDefault(pack => pack.Id == iconPackId) ?? IconPackOptions.FirstOrDefault();

            SelectedAppearancePalette = AppearancePalette.Find(await _database.GetAsync<string>(AppearancePaletteService.SettingKey));

            // Load Theme
            var themeStr = await _database.GetAsync<string>("Settings.Theme");
            // "Light", "Dark", "System"
            var themeIdx = themeStr switch
            {
                "Light" => 0,
                "System" => 2,
                _ => 1
            };
            // Set IsDarkMode DULU (tanpa trigger UpdateTheme karena _isInitializing masih true),
            // lalu SelectedThemeIndex. IsDarkMode = index==1, jadi radio "Light" tidak
            // muncul tercentang saat tema tersimpan Dark (bug sinkron lama).
            IsDarkMode = themeIdx == 1;
            SelectedThemeIndex = themeIdx;
            
            // Load Interval Removed (Granular Seconds used now)
            
            // Load Dashboard Toggles
            IsBatchVisible = bool.Parse(await _database.GetAsync<string>("Settings.Dash.Batch") ?? "True");
            IsFolderLockVisible = bool.Parse(await _database.GetAsync<string>("Settings.Dash.Lock") ?? "True");
            IsPointVisible = bool.Parse(await _database.GetAsync<string>("Settings.Dash.Point") ?? "True");
            IsOutputExplorerVisible = bool.Parse(await _database.GetAsync<string>("Settings.Dash.Explorer") ?? "True");
            IsMasterTabEnabled = bool.Parse(await _database.GetAsync<string>("Settings.Panel.Master") ?? "True");
            IsDocTabEnabled = bool.Parse(await _database.GetAsync<string>("Settings.Panel.Doc") ?? "True");
            IsToneTabEnabled = bool.Parse(await _database.GetAsync<string>("Settings.Panel.Tone") ?? "True");
            
            // Load Batch Filter
            var filter = await _database.GetAsync<string>("Settings.Batch.Filter");
            BatchFileFilter = filter ?? "";
            UpdateBatchFilter(BatchFileFilter);

            // Load Background Colors
            var darkBg = await _database.GetAsync<string>("Appearance.Background.Dark");
            if (!string.IsNullOrEmpty(darkBg)) 
            {
                DarkBackgroundColor = darkBg;
                if(Color.TryParse(darkBg, out var c)) CustomDarkBackgroundColor = c;
            }
            else DarkBackgroundColor = "#1C1C1C"; // Trigger default brush
            
            var lightBg = await _database.GetAsync<string>("Appearance.Background.Light");
            if (!string.IsNullOrEmpty(lightBg)) 
            {
                LightBackgroundColor = lightBg;
                if(Color.TryParse(lightBg, out var c)) CustomLightBackgroundColor = c;
            }
            else LightBackgroundColor = "#F5F5F5"; // Trigger default brush
            

            // Ensure brushes are set if they werent triggered by change (e.g. initial load might not trigger if value same)
            // Actually ObservableProperty logic triggers if value changes. If default is same, it might not.
            if (DarkBackgroundBrush == null) OnDarkBackgroundColorChanged(DarkBackgroundColor);
            if (LightBackgroundBrush == null) OnLightBackgroundColorChanged(LightBackgroundColor);
            
            // Broadcast initial theme settings
            CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new ThemeSettingsChangedMessage(DarkBackgroundColor, LightBackgroundColor));
            
            // Load Border Colors
            var borderLight = await _database.GetAsync<string>("Settings.BorderLight");
            if (!string.IsNullOrEmpty(borderLight) && Color.TryParse(borderLight, out var bl)) 
                CustomLightBorderColor = bl;
                
            var borderDark = await _database.GetAsync<string>("Settings.BorderDark");
            if (!string.IsNullOrEmpty(borderDark) && Color.TryParse(borderDark, out var bd)) 
                CustomDarkBorderColor = bd;

            
            // Load Floating Widget
            var fwEnabled = await _database.GetAsync<string>("Settings.FloatingWidget") ?? "True";
            IsFloatingWidgetEnabled = bool.Parse(fwEnabled);

             var orbBtnW = await _database.GetAsync<string>("Settings.Orb.ButtonWidth");
            // if (double.TryParse(orbBtnW, out double obw)) OrbButtonWidth = obw; // Removed
            
            var orbBtnH = await _database.GetAsync<string>("Settings.Orb.ButtonHeight");
            // if (double.TryParse(orbBtnH, out double obh)) OrbButtonHeight = obh; // Removed
            
            // Allow time for ViewModel to bind, then broadcast initial state
            // (Actually FloatingWidgetViewModel should read form DB too, but message sync prevents drift)
            CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new FloatingWidgetMessage(IsFloatingWidgetEnabled));

            // --- Load Widget Colors ---
            await LoadWidgetColorAsync("Settings.Color.Editing", c => EditingColor = c, hex => CustomEditingColor = Color.Parse(hex));
            await LoadWidgetColorAsync("Settings.Color.Revision", c => RevisionColor = c, hex => CustomRevisionColor = Color.Parse(hex));
            await LoadWidgetColorAsync("Settings.Color.Late", c => LateColor = c, hex => CustomLateColor = Color.Parse(hex));
            await LoadWidgetColorAsync("Settings.Color.Points", c => PointsColor = c, hex => CustomPointsColor = Color.Parse(hex));
            // Orb Removed
            
            // Load Orb Speed
            // Load Orb Speed/Breath -> Removed

            // --------------------------

            // Load Integrations
            try
            {
                var storedKey = await _database.GetAsync<string>("Trello.ApiKey");
                TrelloApiKey = !string.IsNullOrEmpty(storedKey) ? storedKey : string.Empty;
                TrelloToken = await _database.GetAsync<string>("Trello.Token") ?? "";
                TrelloCredentialStatus = "Trello credentials are protected by the OS credential vault.";
            }
            catch (Exception ex)
            { BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "LoadSettings", ex);
                TrelloApiKey = "";
                TrelloToken = "";
                TrelloCredentialStatus = "Could not access the OS credential vault. Unlock or enable it to use Trello.";
                System.Diagnostics.Debug.WriteLine($"[TrelloCredentialStore] {ex.GetType().Name}");
            }
            
            var trelloConnStr = await _database.GetAsync<string>("Trello.IsConnected");
            IsTrelloConnected = trelloConnStr == "True";

            GoogleCredsPath = await _database.GetAsync<string>("Google.CredsPath") ?? "";
            GoogleSheetId = await _database.GetAsync<string>("Google.SheetId") ?? "";
            SheetName = await _database.GetAsync<string>("Google.SheetName") ?? "";
            SheetColumn = await _database.GetAsync<string>("Google.SheetColumn") ?? "";
            SheetRow = await _database.GetAsync<string>("Google.SheetRow") ?? "";

            SpreadsheetSheetName = await _database.GetAsync<string>("Spreadsheet.SheetName") ?? "";
            SpreadsheetRange = await _database.GetAsync<string>("Spreadsheet.Range") ?? "";

            var lbRange = await _database.GetAsync<string>("Leaderboard.Range");
            if (!string.IsNullOrEmpty(lbRange)) LeaderboardRange = lbRange;
            
            var lbMonthly = await _database.GetAsync<string>("Leaderboard.MonthlyRange");
            if (!string.IsNullOrEmpty(lbMonthly)) LeaderboardMonthlyRange = lbMonthly;
            
            if (IsTrelloConnected && !string.IsNullOrEmpty(TrelloApiKey) && !string.IsNullOrEmpty(TrelloToken))
            {
                 // Static Cache Logic
                 if (_staticBoardCache != null && _staticBoardCache.Count > 0)
                 {
                     MockBoards = new ObservableCollection<TrelloItem>(_staticBoardCache);
                     // Console.WriteLine("Loaded Boards from Cache!");
                 }
                 else
                 {
                     // Restore async fetch to ensure MockBoards are populated 
                     // This prevents EditingBoardId binding from wiping the setting if the list is empty
                     // We await this now to ensure list is populated BEFORE final init check if possible,
                     // OR at least ensure we don't wipe stuff.
                     // Since LoadSettings is async void, awaiting here is fine.
                     try 
                     {
                        await RefreshTrelloData(true);
                     }
                     catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "LoadSettings", failure); /* ignore connection errors */ }
                 }
            }

            EditingBoardId = await _database.GetAsync<string>("Trello.EditingBoardId") ?? "";
            RevisionBoardId = await _database.GetAsync<string>("Trello.RevisionBoardId") ?? "";
            LateBoardId = await _database.GetAsync<string>("Trello.LateBoardId") ?? "";
            QcBoardId = await _database.GetAsync<string>("Trello.QcBoardId") ?? ""; 
            AccBoardId = await _database.GetAsync<string>("Trello.AccBoardId") ?? ""; 
            
            if (IsTrelloConnected)
            {
                if (!string.IsNullOrEmpty(EditingBoardId)) await FetchListsAsync(EditingBoardId, EditingLists);
                if (!string.IsNullOrEmpty(RevisionBoardId)) await FetchListsAsync(RevisionBoardId, RevisionLists);
                if (!string.IsNullOrEmpty(LateBoardId)) await FetchListsAsync(LateBoardId, LateLists);
                if (!string.IsNullOrEmpty(AccBoardId)) await FetchListsAsync(AccBoardId, AccLists);
            }


            EditingListId = await _database.GetAsync<string>("Trello.EditingListId") ?? "";
            RevisionListId = await _database.GetAsync<string>("Trello.RevisionListId") ?? "";
            LateListId = await _database.GetAsync<string>("Trello.LateListId") ?? "";
            AccListId = await _database.GetAsync<string>("Trello.AccListId") ?? "";

            // Sync Objects from IDs
            if (IsTrelloConnected)
            {
                SelectedEditingBoard = MockBoards.FirstOrDefault(b => b.Id == EditingBoardId);
                SelectedRevisionBoard = MockBoards.FirstOrDefault(b => b.Id == RevisionBoardId);
                SelectedLateBoard = MockBoards.FirstOrDefault(b => b.Id == LateBoardId);
                SelectedQcBoard = MockBoards.FirstOrDefault(b => b.Id == QcBoardId);
                SelectedAccBoard = MockBoards.FirstOrDefault(b => b.Id == AccBoardId);

                // Wait lists pop
                SelectedEditingList = EditingLists.FirstOrDefault(l => l.Id == EditingListId);
                SelectedRevisionList = RevisionLists.FirstOrDefault(l => l.Id == RevisionListId);
                SelectedLateList = LateLists.FirstOrDefault(l => l.Id == LateListId);
                SelectedAccList = AccLists.FirstOrDefault(l => l.Id == AccListId);
            }
            
            await LoadWidgetColorAsync("Settings.Color.Revision", c => RevisionColor = c, hex => CustomRevisionColor = Color.Parse(hex));
            await LoadWidgetColorAsync("Settings.Color.Late", c => LateColor = c, hex => CustomLateColor = Color.Parse(hex));
            await LoadWidgetColorAsync("Settings.Color.Points", c => PointsColor = c, hex => CustomPointsColor = Color.Parse(hex));
            await LoadWidgetColorAsync("Settings.Accent", c => AccentColor = c, hex => CustomAccentColor = Color.Parse(hex));
            
            // Load Intervals (Seconds)
            EditingRefreshSeconds = int.Parse(await _database.GetAsync<string>("Settings.Interval.Editing") ?? "60");
            RevisionRefreshSeconds = int.Parse(await _database.GetAsync<string>("Settings.Interval.Revision") ?? "60");
            LateRefreshSeconds = int.Parse(await _database.GetAsync<string>("Settings.Interval.Late") ?? "60");
            PointsRefreshSeconds = int.Parse(await _database.GetAsync<string>("Settings.Interval.Points") ?? "60");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading settings: {ex.Message}");
        }
        finally
        {
            _isInitializing = false;
            SyncThemeOnly();
            AppearancePaletteService.Select(SelectedAppearancePalette.Id);
            _ = LoadExtensionsAsync();
        }
    }

    private async Task LoadWidgetColorAsync(string key, Action<ColorOption> setOption, Action<string> setCustomHex)
    {
        if (_database == null) return;
        try
        {
            var hex = await _database.GetAsync<string>(key);
            if (string.IsNullOrEmpty(hex)) return;
    
            // Check if it matches a preset
            var preset = WidgetColorOptions.FirstOrDefault(x => x.Hex.Equals(hex, StringComparison.OrdinalIgnoreCase));
            if (preset != null)
            {
                setOption(preset);
            }
            else
            {
                // Must be custom
                try { setCustomHex(hex); } catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "LoadWidgetColorAsync", failure);}
                setOption(WidgetColorOptions.First(x => x.Name == "Custom"));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading widget color {key}: {ex.Message}");
        }
    }
    
    private string GetColorHex(ColorOption? option, Color custom)
    {
        if (option == null) return "#3b82f6"; // Default Blue
        if (option.Name == "Custom") return $"#{custom.A:X2}{custom.R:X2}{custom.G:X2}{custom.B:X2}";
        return option.Hex;
    }
    
    // ------------------------------------
    
    // --- Extensions Logic ---
    [ObservableProperty] private ObservableCollection<ExtensionItem> _extensions = new();
    public bool IsExtensionsEmpty => Extensions.Count == 0;

    public async Task LoadExtensionsAsync()
    {
        Extensions.Clear();
        var pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins");
        if (!Directory.Exists(pluginsDir)) Directory.CreateDirectory(pluginsDir);

        var files = Directory.GetFiles(pluginsDir, "*.dll");
        foreach (var file in files)
        {
             var name = Path.GetFileNameWithoutExtension(file);
             var item = new ExtensionItem
             {
                 Name = name,
                 FullPath = file,
                 IsEnabled = true,
                 Description = "External Extension",
                 Author = "Unknown",
                 Version = "1.0",
                 ToggleAction = (i) => ToggleExtension(i),
                 DeleteAction = (i) => DeleteExtension(i)
             };
             Extensions.Add(item);
        }
        
        var disabledFiles = Directory.GetFiles(pluginsDir, "*.dll.disabled");
        foreach (var file in disabledFiles)
        {
             var realName = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(file));
             var item = new ExtensionItem
             {
                 Name = realName,
                 FullPath = file,
                 IsEnabled = false,
                 Description = "External Extension (Disabled)",
                 Author = "Unknown",
                 Version = "1.0",
                 ToggleAction = (i) => ToggleExtension(i),
                 DeleteAction = (i) => DeleteExtension(i)
             };
             Extensions.Add(item);
        }

        var islandPath = Path.Combine(AppContext.BaseDirectory, "extensions", "BMachine.Plugin.Buleen.dll");
        if (File.Exists(islandPath))
        {
            Extensions.Add(new ExtensionItem
            {
                Name = "Dynamic Island (Buleen)",
                Description = "Aktif / nonaktif langsung tanpa restart aplikasi.",
                FullPath = islandPath,
                IsEnabled = !File.Exists(islandPath + ".off"),
                IsBuiltIn = true,
                ToggleAction = ToggleExtension
            });
        }
        OnPropertyChanged(nameof(IsExtensionsEmpty));
    }

    [RelayCommand]
    private async Task AddExtension()
    {
         var topLevel = TopLevel.GetTopLevel(Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d ? d.MainWindow : null);
         if (topLevel == null) return;
         
         var files = await topLevel.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
         {
             Title = "Select Extension DLL",
             AllowMultiple = false,
             FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("DLL") { Patterns = new[] { "*.dll" } } }
         });
         
         if (files.Count > 0)
         {
             var source = files[0].Path.LocalPath;
             var dest = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", Path.GetFileName(source));
             if (!Directory.Exists(Path.GetDirectoryName(dest))) Directory.CreateDirectory(Path.GetDirectoryName(dest));
             
             File.Copy(source, dest, true);
             await LoadExtensionsAsync();
             
             StatusMessage = "Extension Added!";
             IsStatusVisible = true;
             await Task.Delay(2000);
             IsStatusVisible = false;
         }
    }

    private void ToggleExtension(ExtensionItem item)
    {
        try
        {
            if (item.IsEnabled)
            {
                // Enable: marker dihapus / rename .disabled -> .dll, lalu muat live.
                if (item.IsBuiltIn)
                {
                    var marker = item.FullPath + ".off";
                    if (File.Exists(marker)) File.Delete(marker);
                }
                else if (item.FullPath.EndsWith(".disabled"))
                {
                    var newPath = item.FullPath.Substring(0, item.FullPath.Length - 9);
                    if (File.Exists(newPath)) File.Delete(newPath);
                    File.Move(item.FullPath, newPath);
                    item.FullPath = newPath;
                }
                _ = LoadExtensionLiveAsync(item);
            }
            else
            {
                // Disable: unload dulu dari runtime (sebelum rename untuk extension eksternal),
                // lalu tandai agar tetap nonaktif saat BMachine dibuka berikutnya.
                var dllPath = item.FullPath.EndsWith(".disabled")
                    ? item.FullPath.Substring(0, item.FullPath.Length - 9)
                    : item.FullPath;
                var unloaded = BMachine.UI.Services.Bootstrapper.PluginManager?.UnloadPluginBySource(dllPath) == true;

                if (item.IsBuiltIn)
                {
                    File.WriteAllText(item.FullPath + ".off", "");
                }
                else if (!item.FullPath.EndsWith(".disabled"))
                {
                    var newPath = item.FullPath + ".disabled";
                    if (File.Exists(newPath)) File.Delete(newPath);
                    File.Move(item.FullPath, newPath);
                    item.FullPath = newPath;
                }
                ShowExtensionStatus(item.Name + (unloaded ? " dinonaktifkan." : " dinonaktifkan (tidak sedang berjalan)."));
            }
        }
        catch (Exception ex) 
        {
            Console.WriteLine($"Error toggling extension: {ex.Message}");
            // Revert UI if failed (simple visual revert)
            item.IsEnabled = !item.IsEnabled;
            ShowExtensionStatus("Gagal menerapkan extension: " + ex.Message);
        }
    }

    private void ShowExtensionStatus(string message)
    {
        StatusMessage = message;
        IsStatusVisible = true;
        _ = HideStatusAfterAsync();
    }

    private async Task LoadExtensionLiveAsync(ExtensionItem item)
    {
        try
        {
            var manager = BMachine.UI.Services.Bootstrapper.PluginManager;
            if (manager == null) return;
            if (manager.FindPluginBySource(item.FullPath) != null)
            {
                ShowExtensionStatus(item.Name + " aktif.");
                return;
            }
            var plugin = await manager.LoadPluginFromDllAsync(item.FullPath);
            ShowExtensionStatus(plugin != null
                ? item.Name + " aktif."
                : item.Name + " gagal dimuat.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error enabling extension: {ex.Message}");
            item.IsEnabled = false;
            ShowExtensionStatus("Gagal mengaktifkan extension: " + ex.Message);
        }
    }
    
    private void DeleteExtension(ExtensionItem item)
    {
         try
         {
             if (File.Exists(item.FullPath)) File.Delete(item.FullPath);
             Extensions.Remove(item);
             OnPropertyChanged(nameof(IsExtensionsEmpty));
         }
         catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "DeleteExtension", failure);}
    }

    public partial class ExtensionItem : ObservableObject
    {
        [ObservableProperty] private string _name = "";
        [ObservableProperty] private string _description = "";
        [ObservableProperty] private string _version = "";
        [ObservableProperty] private string _author = "";
        [ObservableProperty] private bool _isEnabled;
        public bool IsBuiltIn { get; init; }
        public string FullPath { get; set; } = "";
        
        public Action<ExtensionItem>? ToggleAction { get; set; }
        public Action<ExtensionItem>? DeleteAction { get; set; }
        
        [RelayCommand]
        private void Toggle() => ToggleAction?.Invoke(this);
        
        [RelayCommand]
        private void Delete() => DeleteAction?.Invoke(this);
    }
        


    private bool _isRefreshingTrello;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TrelloButtonText))]
    [NotifyPropertyChangedFor(nameof(SmartTrelloButtonText))]
    private bool _isTrelloConnected;

    public string TrelloButtonText => IsTrelloConnected ? "Disconnect" : "Connect";
    
    // Smart button: Get Token -> Connect -> Disconnect
    public string SmartTrelloButtonText
    {
        get
        {
            if (IsTrelloConnected) return "Disconnect";
            if (string.IsNullOrEmpty(TrelloToken)) return "Get Token";
            return "Connect";
        }
    }

    [RelayCommand]
    private async Task ToggleTrelloConnection()
    {
        if (IsTrelloConnected)
        {
            // Disconnect
            IsTrelloConnected = false;
            
            // Clear Lists
            EditingLists.Clear();
            RevisionLists.Clear();
            LateLists.Clear();
            AccLists.Clear();
            
            // Reset Selections
            EditingBoardId = ""; EditingListId = "";
            RevisionBoardId = ""; RevisionListId = "";
            LateBoardId = ""; LateListId = "";
            QcBoardId = "";
            AccBoardId = ""; AccListId = "";
            
            SelectedEditingBoard = null; SelectedEditingList = null;
            SelectedRevisionBoard = null; SelectedRevisionList = null;
            SelectedLateBoard = null; SelectedLateList = null;
            SelectedQcBoard = null;
            SelectedAccBoard = null; SelectedAccList = null;
            
            StatusMessage = "Disconnected";
            IsStatusVisible = true;
            
            // Save state immediately
            if (_database != null)
            {
                try
                {
                    await _database.SetAsync("Trello.IsConnected", "False");
                    await _database.SetAsync("Trello.EditingBoardId", "");
                    await _database.SetAsync("Trello.EditingListId", "");
                    await _database.SetAsync("Trello.RevisionBoardId", "");
                    await _database.SetAsync("Trello.RevisionListId", "");
                    await _database.SetAsync("Trello.LateBoardId", "");
                    await _database.SetAsync("Trello.LateListId", "");
                    await _database.SetAsync("Trello.QcBoardId", "");
                    await _database.SetAsync("Trello.AccBoardId", "");
                    await _database.SetAsync("Trello.AccListId", "");
                }
                catch (Exception ex)
                { BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "ToggleTrelloConnection", ex);
                    System.Diagnostics.Debug.WriteLine($"Trello disconnect-state save failed: {ex.GetType().Name}");
                }
            }
        }
        else
        {
            // Connect
            if (string.IsNullOrEmpty(TrelloApiKey) || string.IsNullOrEmpty(TrelloToken))
            {
                StatusMessage = "Enter API Key & Token!";
                IsStatusVisible = true;
                await Task.Delay(2000);
                IsStatusVisible = false;
                return;
            }

            StatusMessage = "Connecting...";
            IsStatusVisible = true;
            
            IsTrelloConnected = true;
            if (_database != null) await _database.SetAsync("Trello.IsConnected", "True");
            
            await RefreshTrelloData();
            StatusMessage = "Connected!";
        }
        
        await Task.Delay(2000);
        IsStatusVisible = false;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTrelloKeyMissing))]
    [NotifyPropertyChangedFor(nameof(IsTrelloKeyProvided))]
    private string _trelloApiKey = ""; // Manual Input

    [ObservableProperty] private string _trelloCredentialStatus = "";
    private CancellationTokenSource? _trelloCredentialSave;

    public bool IsTrelloKeyMissing => string.IsNullOrEmpty(TrelloApiKey);
    public bool IsTrelloKeyProvided => !string.IsNullOrEmpty(TrelloApiKey);

    partial void OnTrelloApiKeyChanged(string value) => ScheduleTrelloCredentialSave();
    partial void OnTrelloTokenChanged(string value) => ScheduleTrelloCredentialSave();

    private void ScheduleTrelloCredentialSave()
    {
        if (_database is null || _isInitializing) return;
        var next = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _trelloCredentialSave, next);
        previous?.Cancel();
        _ = SaveTrelloCredentialsAfterTypingAsync(next);
    }

    private async Task SaveTrelloCredentialsAfterTypingAsync(CancellationTokenSource save)
    {
        try
        {
            await Task.Delay(500, save.Token);
            await _database!.SetAsync("Trello.ApiKey", TrelloApiKey);
                        await _database.SetAsync("Trello.Token", TrelloToken);
                        BMachine.UI.Services.TrelloRequestSecurity.SetCachedCredentials(TrelloApiKey, TrelloToken);
                        TrelloCredentialStatus = "Trello credentials are protected by the OS credential vault.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        { BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "SaveTrelloCredentialsAfterTypingAsync", ex);
            TrelloCredentialStatus = "Could not access the OS credential vault. Unlock or enable it, then save again.";
            System.Diagnostics.Debug.WriteLine($"[TrelloCredentialStore] {ex.GetType().Name}");
        }
        finally
        {
            Interlocked.CompareExchange(ref _trelloCredentialSave, null, save);
            save.Dispose();
        }
    }

    [RelayCommand]
    private void OpenTrelloAdmin()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://trello.com/power-ups/admin/",
                UseShellExecute = true
            });
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "OpenTrelloAdmin", failure); }
    }

    [RelayCommand]
    private async Task RefreshTrelloData(bool silent = false)
    {
        if (string.IsNullOrEmpty(TrelloApiKey) || string.IsNullOrEmpty(TrelloToken))
        {
            if (!silent)
            {
                StatusMessage = "Isi API Key & Token dulu!";
                IsStatusVisible = true;
                await Task.Delay(2000);
                IsStatusVisible = false;
            }
            return;
        }

        if (!silent)
        {
            StatusMessage = "Connecting to Trello...";
            IsStatusVisible = true;
        }
        
        _isRefreshingTrello = true;

        try
        {
            using var client = BMachine.UI.Services.TrelloRequestSecurity.CreateApiClient(TrelloApiKey, TrelloToken);
            var boardsUrl = $"https://api.trello.com/1/members/me/boards?fields=name,id";
            var response = await client.GetStringAsync(boardsUrl);
            
            using var doc = System.Text.Json.JsonDocument.Parse(response);
            var root = doc.RootElement;

            if (root.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                var tempList = new ObservableCollection<TrelloItem>();
                
                // Keep the items in the existing list if possible? 
                // No, better to just create fresh. 
                // However, we want to construct the list fully before assigning to property 
                // so the View sees the swap atomically.
                
                var boardList = new List<TrelloItem>();
                foreach (var element in root.EnumerateArray())
                {
                    boardList.Add(new TrelloItem 
                    { 
                        Id = element.GetProperty("id").GetString() ?? "", 
                        Name = element.GetProperty("name").GetString() ?? "" 
                    });
                }
                
                // Update Cache
                _staticBoardCache = new List<TrelloItem>(boardList);
                
                // Atomic Update to View
                // Must be on UI thread if bound
                Avalonia.Threading.Dispatcher.UIThread.Post(() => 
                {
                    MockBoards = new ObservableCollection<TrelloItem>(boardList);
                });
            }
            
            // Re-fetch lists if boards are selected
            if (!silent) StatusMessage = "Boards Loaded!";
        }
        catch (Exception ex)
        { BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "RefreshTrelloData", ex);
            System.Diagnostics.Debug.WriteLine($"Trello board fetch failed: {ex.GetType().Name}");
            if (!silent) StatusMessage = "Koneksi Gagal!";
        }
        finally
        {
            _isRefreshingTrello = false;
        }
        
        if (!silent)
        {
            await Task.Delay(2000);
            IsStatusVisible = false;
        }
    }

    partial void OnEditingBoardIdChanged(string value) 
    {
        if (_isRefreshingTrello) return;
        _ = FetchListsAsync(value, EditingLists);
        if (!_isInitializing) _database?.SetAsync("Trello.EditingBoardId", value);
    } 
    partial void OnRevisionBoardIdChanged(string value) 
    {
        if (_isRefreshingTrello) return;
        _ = FetchListsAsync(value, RevisionLists);
        if (!_isInitializing) _database?.SetAsync("Trello.RevisionBoardId", value);
    }
    partial void OnLateBoardIdChanged(string value) 
    {
        if (_isRefreshingTrello) return;
        _ = FetchListsAsync(value, LateLists);
        if (!_isInitializing) _database?.SetAsync("Trello.LateBoardId", value);
    }
    partial void OnQcBoardIdChanged(string value) 
    {
        if (_isRefreshingTrello || _isInitializing) return;
        _database?.SetAsync("Trello.QcBoardId", value);
    }

    partial void OnEditingListIdChanged(string value)
    {
        if (_isRefreshingTrello || _isInitializing) return;
        _database?.SetAsync("Trello.EditingListId", value);
    }
    partial void OnRevisionListIdChanged(string value)
    {
        if (_isRefreshingTrello || _isInitializing) return;
        _database?.SetAsync("Trello.RevisionListId", value);
    }
    partial void OnLateListIdChanged(string value)
    {
        if (_isRefreshingTrello || _isInitializing) return;
        _database?.SetAsync("Trello.LateListId", value);
    }

    private async Task FetchListsAsync(string boardId, ObservableCollection<TrelloItem> targetCollection)
    {
        if (string.IsNullOrEmpty(boardId) || string.IsNullOrEmpty(TrelloApiKey) || string.IsNullOrEmpty(TrelloToken)) return;

        try
        {
            using var client = BMachine.UI.Services.TrelloRequestSecurity.CreateApiClient(TrelloApiKey, TrelloToken);
            var listsUrl = $"https://api.trello.com/1/boards/{boardId}/lists?fields=name,id";
            var response = await client.GetStringAsync(listsUrl);

            using var doc = System.Text.Json.JsonDocument.Parse(response);
            var root = doc.RootElement;
            
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
            {
                targetCollection.Clear();
                if (root.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (var element in root.EnumerateArray())
                    {
                        targetCollection.Add(new TrelloItem 
                        { 
                            Id = element.GetProperty("id").GetString() ?? "", 
                            Name = element.GetProperty("name").GetString() ?? "" 
                        });
                    }
                }
            });
        }
        catch (Exception ex) 
        { BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "FetchListsAsync", ex);
            System.Diagnostics.Debug.WriteLine($"Trello list fetch failed: {ex.GetType().Name}");
        }
    }
    
    private async Task RefreshTrelloData()
    {
        if (string.IsNullOrEmpty(TrelloApiKey) || string.IsNullOrEmpty(TrelloToken)) return;

        try
        {
            // Fetch boards
            using var client = BMachine.UI.Services.TrelloRequestSecurity.CreateApiClient(TrelloApiKey, TrelloToken);
            var boardsUrl = $"https://api.trello.com/1/members/me/boards?fields=name,id";
            var response = await client.GetStringAsync(boardsUrl);

            using var doc = System.Text.Json.JsonDocument.Parse(response);
            var root = doc.RootElement;
            
            var boards = new List<TrelloItem>();
            if (root.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var element in root.EnumerateArray())
                {
                    boards.Add(new TrelloItem 
                    { 
                        Id = element.GetProperty("id").GetString() ?? "", 
                        Name = element.GetProperty("name").GetString() ?? "" 
                    });
                }
            }

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
            {
                MockBoards.Clear();
                foreach (var board in boards)
                {
                    MockBoards.Add(board);
                }

                // Set selected boards based on saved IDs (this will trigger OnSelectedXXXBoardChanged)
                SelectedEditingBoard = MockBoards.FirstOrDefault(b => b.Id == EditingBoardId);
                SelectedRevisionBoard = MockBoards.FirstOrDefault(b => b.Id == RevisionBoardId);
                SelectedLateBoard = MockBoards.FirstOrDefault(b => b.Id == LateBoardId);
                SelectedQcBoard = MockBoards.FirstOrDefault(b => b.Id == QcBoardId);

                // Also fetch and set selected lists
                if (SelectedEditingBoard != null)
                {
                    _ = FetchListsAsync(SelectedEditingBoard.Id, EditingLists).ContinueWith(async _ =>
                    {
                        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            SelectedEditingList = EditingLists.FirstOrDefault(l => l.Id == EditingListId);
                        });
                    });
                }
                if (SelectedRevisionBoard != null)
                {
                    _ = FetchListsAsync(SelectedRevisionBoard.Id, RevisionLists).ContinueWith(async _ =>
                    {
                        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            SelectedRevisionList = RevisionLists.FirstOrDefault(l => l.Id == RevisionListId);
                        });
                    });
                }
                if (SelectedLateBoard != null)
                {
                    _ = FetchListsAsync(SelectedLateBoard.Id, LateLists).ContinueWith(async _ =>
                    {
                        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            SelectedLateList = LateLists.FirstOrDefault(l => l.Id == LateListId);
                        });
                    });
                }
            });
        }
        catch (Exception ex) 
        { BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "RefreshTrelloData", ex);
            System.Diagnostics.Debug.WriteLine($"Trello refresh failed: {ex.GetType().Name}");
        }
    }
    
    partial void OnSelectedLanguageIndexChanged(int value)
    {
        if (_languageService == null) return;
        var code = value == 1 ? "id-ID" : "en-US";
        _ = SetLanguageAndRefresh(code);
    }
    
    private async Task SetLanguageAndRefresh(string code)
    {
        if (_languageService == null) return;
        await _languageService.SetLanguageAsync(code);
        
        Avalonia.Threading.Dispatcher.UIThread.Post(() => 
        {
            OnPropertyChanged(nameof(Language));
            OnPropertyChanged(nameof(AccentColors)); 
        });
    }





    partial void OnIsFloatingWidgetEnabledChanged(bool value)
    {
         if (_database == null) return;
         _ = _database.SetAsync("Settings.FloatingWidget", value.ToString());
         CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new FloatingWidgetMessage(value));
    }

    [RelayCommand]
    private async Task SaveProfile()
    {
        if (_database == null) return;
        StatusMessage = "Saving...";
        IsStatusVisible = true;
        
        try 
        {
            await _database.SetAsync("User.Name", UserName);
            if (!string.IsNullOrEmpty(AvatarSource))
            {
                await _database.SetAsync("User.Avatar", AvatarSource);
            }
            await _database.SetAsync("Settings.StartupAnim", IsStartupAnimationEnabled.ToString());
            await _database.SetAsync("Settings.StatSpeed", SelectedStatSpeedIndex.ToString());
            
            await _database.SetAsync("Trello.ApiKey", TrelloApiKey);
                        await _database.SetAsync("Trello.Token", TrelloToken);
                        BMachine.UI.Services.TrelloRequestSecurity.SetCachedCredentials(TrelloApiKey, TrelloToken);
                        await _database.SetAsync("Trello.IsConnected", IsTrelloConnected.ToString());
            await _database.SetAsync("Google.CredsPath", GoogleCredsPath);
            await _database.SetAsync("Google.SheetId", GoogleSheetId);
            await _database.SetAsync("Google.SheetName", SheetName);
            await _database.SetAsync("Google.SheetColumn", SheetColumn);
            await _database.SetAsync("Google.SheetRow", SheetRow);
            await _database.SetAsync("Leaderboard.Range", LeaderboardRange);
            await _database.SetAsync("Leaderboard.MonthlyRange", LeaderboardMonthlyRange);
            
            await _database.SetAsync("Trello.EditingBoardId", EditingBoardId);
            await _database.SetAsync("Trello.EditingListId", EditingListId);
            await _database.SetAsync("Trello.RevisionBoardId", RevisionBoardId);
            await _database.SetAsync("Trello.RevisionListId", RevisionListId);
            await _database.SetAsync("Trello.LateBoardId", LateBoardId);
            await _database.SetAsync("Trello.LateListId", LateListId);
            await _database.SetAsync("Trello.QcBoardId", QcBoardId);
            
            string themeVal = "Dark";
            if (SelectedThemeIndex == 0) themeVal = "Light";
            else if (SelectedThemeIndex == 2) themeVal = "System";
            
            await _database.SetAsync("Settings.Theme", themeVal);
            if (AccentColor != null)
                await _database.SetAsync("Settings.Accent", GetColorHex(AccentColor, CustomAccentColor));
            
            // Save Background Colors
            await _database.SetAsync("Appearance.Background.Dark", DarkBackgroundColor);
            await _database.SetAsync("Appearance.Background.Light", LightBackgroundColor);
            
            // Notify Theme Change
             CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new ThemeSettingsChangedMessage(DarkBackgroundColor, LightBackgroundColor));
             
             // Notify Profile Change
             CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new ProfileUpdatedMessage(UserName, AvatarSource));
            
            // --- Save Widget Colors ---
            await _database.SetAsync("Settings.Color.Editing", GetColorHex(EditingColor, CustomEditingColor));
            await _database.SetAsync("Settings.Color.Revision", GetColorHex(RevisionColor, CustomRevisionColor));
            await _database.SetAsync("Settings.Color.Late", GetColorHex(LateColor, CustomLateColor));
            await _database.SetAsync("Settings.Color.Points", GetColorHex(PointsColor, CustomPointsColor));
            
            // Notify Dashboard (We'll use a specific message)
            CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new RefreshDashboardMessage());
            // --------------------------
            
            StatusMessage = "Settings Saved!";
        }
        catch (Exception ex)
        {
             StatusMessage = "Error Saving!";
             Console.WriteLine($"Save Error: {ex.Message}");
        }

        await Task.Delay(2000);
        IsStatusVisible = false;
    }



    // --- Script Manager Logic ---
    
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsScriptsManagerSelected))]
    private int _selectedScriptTabIndex = 0; // 0=Master, 1=Action, 2=Others

    // Duplicate removed
    


    [ObservableProperty] private ObservableCollection<ScriptItem> _masterScripts = new();
    [ObservableProperty] private ObservableCollection<ScriptItem> _actionScripts = new();
    [ObservableProperty] private ObservableCollection<ScriptItem> _otherScripts = new();

    // Script Tab Selection (Master vs Action)
    [ObservableProperty] private bool _isScriptMasterSelected = true;
    [ObservableProperty] private bool _isScriptActionSelected = false;
    // Mode edit radial: true = panel SLOT DETAILS terbuka (layout kiri-kanan).
    // false = radial menu tampil di TENGAH (tampilan awal). Esc / tombol tutup
    // memanggil CloseSlotDetails untuk kembali ke tengah.
    [ObservableProperty] private bool _isSlotDetailsOpen = false;
    
    // Radial Editor Properties
    [ObservableProperty] private int _radialEditorPage = 0; // 0 = Page 1, 1 = Page 2
    [ObservableProperty] private ObservableCollection<RadialSlotViewModel> _radialSlots = new();
    [ObservableProperty] private RadialSlotViewModel? _selectedRadialSlot;

    /// <summary>Daftar grup custom radial (disimpan di __groups__.json, folder AppData).</summary>

    public bool HasItemsOnPage2 => ActionScripts.Any(x => _scriptAliases.ContainsKey(x.OriginalName) && _scriptAliases[x.OriginalName].Order >= 8);

    private string _groupsPath => System.IO.Path.Combine(
        BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory(), "__groups__.json");

    private void LoadRadialGroups()
    {
        RadialGroups.Clear();
        try
        {
            var path = _groupsPath;
            if (System.IO.File.Exists(path))
            {
                var json = System.IO.File.ReadAllText(path);
                var list = System.Text.Json.JsonSerializer.Deserialize<List<BMachine.UI.Models.RadialGroupConfig>>(json);
                if (list != null)
                    foreach (var g in list) RadialGroups.Add(g);
            }
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "LoadRadialGroups", failure); }
    }

    private void SaveRadialGroups()
    {
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(RadialGroups.ToList(),
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            System.IO.File.WriteAllText(_groupsPath, json);
            WeakReferenceMessenger.Default.Send(new BMachine.UI.Messages.ScriptOrderChangedMessage());
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "SaveRadialGroups", failure); }
    }

    // --- Grup custom: property binding untuk panel XAML ---
    [ObservableProperty] private ObservableCollection<BMachine.UI.Models.RadialGroupConfig> _radialGroups = new();
    [ObservableProperty] private BMachine.UI.Models.RadialGroupConfig? _selectedRadialGroup;
    [ObservableProperty] private string _newGroupName = "";
    [ObservableProperty] private ObservableCollection<string> _allActionScriptNames = new();
    [ObservableProperty] private string _groupMemberPick = "";

    [RelayCommand]
    private void AddRadialGroup()
    {
        var name = (NewGroupName ?? "").Trim().ToUpper();
        if (string.IsNullOrWhiteSpace(name)) name = "GRUP";
        var nextOrder = RadialGroups.Count == 0 ? 100 : RadialGroups.Max(g => g.Order) + 1;
        var key = $"grp_{DateTime.Now:yyyyMMdd_HHmmss}";
        var group = new BMachine.UI.Models.RadialGroupConfig
        {
            Key = key,
            Name = name,
            Order = nextOrder
        };
        RadialGroups.Add(group);
        SelectedRadialGroup = group;
        NewGroupName = "";
        SaveRadialGroups();
        RebuildRadialSlots();
    }

    [RelayCommand]
    private void RemoveRadialGroup()
    {
        if (SelectedRadialGroup == null) return;
        RadialGroups.Remove(SelectedRadialGroup);
        SelectedRadialGroup = null;
        SaveRadialGroups();
        RebuildRadialSlots();
    }

    /// <summary>Hapus grup custom berdasarkan key (dipanggil tombol "Hapus" di kartu grup panel XAML).</summary>
    [RelayCommand]
    private void RemoveRadialGroupByKey(object? key)
    {
        if (key is not string k || string.IsNullOrWhiteSpace(k)) return;

        if (k == "__tb_group__")
        {
            SetTbGroupEnabled(false);
            return;
        }

        var group = RadialGroups.FirstOrDefault(g => string.Equals(g.Key, k, StringComparison.OrdinalIgnoreCase));
        if (group == null) return;
        RadialGroups.Remove(group);
        if (_scriptAliases.ContainsKey(group.Key))
        {
            _scriptAliases.Remove(group.Key);
            SaveMetadata();
        }
        if (SelectedRadialGroup == group) SelectedRadialGroup = null;
        SaveRadialGroups();
        RebuildRadialSlots();
    }

    [RelayCommand]
    private void ClearGroupMembers(object? group)
    {
        if (group is not BMachine.UI.Models.RadialGroupConfig g) return;
        g.Members.Clear();
        SaveRadialGroups();
        RebuildRadialSlots();
    }

    [RelayCommand]
    private void RemoveGroupMember(object? parameter)
    {
        if (parameter is not (BMachine.UI.Models.RadialGroupConfig g, string f)) return;
        g.Members.RemoveAll(m => string.Equals(m, f, StringComparison.OrdinalIgnoreCase));
        SaveRadialGroups();
        RebuildRadialSlots();
    }

    public void SetTbGroupEnabled(bool enabled)
    {
        if (_scriptAliases.TryGetValue("__tb_group__", out var c))
            c.Enabled = enabled;
        else
            _scriptAliases["__tb_group__"] = new ScriptConfig { Enabled = enabled };
        SaveMetadata();
        RebuildRadialSlots();
    }

    /// <summary>
    /// Semua grup yang bisa dikelola dari panel XAML: grup custom + grup bawaan TOOLBOX.
    /// Item TOOLBOX dibuat sebagai RadialGroupConfig khusus (Key="__tb_group__") supaya
    /// tombol Kosongkan/Hapus di kartu grup bekerja untuknya juga (hapus = dinonaktifkan).
    /// </summary>
    [ObservableProperty] private ObservableCollection<BMachine.UI.Models.RadialGroupConfig> _allRadialGroupItems = new();

    /// <summary>Ulangi isi AllRadialGroupItems setiap kali RadialGroups berubah atau RebuildRadialSlots dipanggil.</summary>
    private void RebuildAllRadialGroupItems()
    {
        AllRadialGroupItems.Clear();
        LoadGroupMemberCandidates();   // isi ComboBox "pilih file anggota" dengan isi Scripts/Action
        // TOOLBOX bawaan selalu ada di posisi pertama bila enabled
        var tbConfig = _scriptAliases.TryGetValue("__tb_group__", out var c) ? c : new ScriptConfig();
        if (tbConfig.Enabled)
        {
            var tb = RadialGroups.FirstOrDefault(g => g.Key == "__tb_group__");
            if (tb == null)
            {
                var tbFiles = ActionScripts
                    .Where(s => s.OriginalName.Contains("_tb_", StringComparison.OrdinalIgnoreCase))
                    .Select(s => s.OriginalName)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                tb = new BMachine.UI.Models.RadialGroupConfig
                {
                    Key = "__tb_group__",
                    Name = string.IsNullOrWhiteSpace(tbConfig.Name) ? "TOOLBOX" : tbConfig.Name,
                    Code = string.IsNullOrWhiteSpace(tbConfig.Code) ? "TB" : tbConfig.Code,
                    IconKey = string.IsNullOrWhiteSpace(tbConfig.IconKey) ? "IconGrid" : tbConfig.IconKey,
                    Order = tbConfig.Order,
                    Members = tbFiles
                };
            }
            AllRadialGroupItems.Add(tb);
        }

        foreach (var g in RadialGroups)
            AllRadialGroupItems.Add(g);

        // Baris edit anggota (nama/kode/ikon) untuk tiap kartu grup.
        foreach (var g in AllRadialGroupItems)
            BuildMemberItems(g);
    }

    /// <summary>
    /// Bangun ulang baris edit anggota satu grup: satu ScriptItem per file anggota,
    /// nilainya dari metadata scripts.json (fallback: nama file tanpa prefix "_").
    /// Simpan dari panel memakai jalur yang sama dengan daftar Action — jadi nama/ikon
    /// anggota grup bisa diubah walaupun file-nya berprefix "_" (tidak masuk ActionScripts).
    /// </summary>
    private void BuildMemberItems(BMachine.UI.Models.RadialGroupConfig group)
    {
        group.MemberItems.Clear();

        foreach (var fn in group.Members)
        {
            _scriptAliases.TryGetValue(fn, out var cfg);
            var fallback = System.IO.Path.GetFileNameWithoutExtension(fn).TrimStart('_').Replace('_', ' ').Trim();

            var item = new ScriptItem
            {
                OriginalName = fn,
                Name = string.IsNullOrWhiteSpace(cfg?.Name) ? fallback : cfg!.Name,
                ShortCode = cfg?.Code ?? "",
                IconKey = cfg?.IconKey ?? "",
                Type = "MEMBER",
                PickIconFunc = PickIconAsync,
                PickSelectedIconFunc = PickIconAsync
            };

            item.OnSaveRequested += (newName, newCode, newIcon) =>
            {
                if (string.IsNullOrWhiteSpace(newName)) return;

                var order = _scriptAliases.TryGetValue(item.OriginalName, out var existing) ? existing.Order : 9999;
                var enabled = existing?.Enabled ?? true;
                _scriptAliases[item.OriginalName] = new ScriptConfig
                {
                    Name = newName,
                    Code = newCode,
                    IconKey = newIcon,
                    Order = order,
                    Enabled = enabled
                };
                item.Name = newName;
                item.ShortCode = newCode;
                item.IconKey = newIcon;

                SaveMetadata();
                RebuildRadialSlots();
            };

            group.MemberItems.Add(item);
        }
    }

    [RelayCommand]
    private void LoadGroupMemberCandidates()
    {
        AllActionScriptNames.Clear();
        try
        {
            var actionDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action");
            if (System.IO.Directory.Exists(actionDir))
            {
                foreach (var f in System.IO.Directory.GetFiles(actionDir, "*.jsx"))
                    AllActionScriptNames.Add(System.IO.Path.GetFileName(f));
                foreach (var f in System.IO.Directory.GetFiles(actionDir, "*.pyw"))
                    AllActionScriptNames.Add(System.IO.Path.GetFileName(f));
            }
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "LoadGroupMemberCandidates", failure); }
    }

    [RelayCommand]
    private void AddGroupMemberToSelected(object? parameter = null)
    {
        if (string.IsNullOrWhiteSpace(GroupMemberPick)) return;
        var g = parameter as BMachine.UI.Models.RadialGroupConfig ?? SelectedRadialGroup;
        if (g == null) return;
        if (g.Members.Any(m => string.Equals(m, GroupMemberPick, StringComparison.OrdinalIgnoreCase)))
        {
            GroupMemberPick = "";
            return;
        }
        g.Members.Add(GroupMemberPick);
        GroupMemberPick = "";
        SaveRadialGroups();
        RebuildRadialSlots();
    }

    /// <summary>Pasang/dicopot anggota grup custom lewat XAML (CommandParameter = (grup, namaFile)).</summary>
    public void AddGroupMember(object? parameter)
    {
        if (parameter is (BMachine.UI.Models.RadialGroupConfig g, string f))
        {
            if (string.IsNullOrWhiteSpace(f)) return;
            if (g.Members.Any(m => string.Equals(m, f, StringComparison.OrdinalIgnoreCase))) return;
            g.Members.Add(f);
            SaveRadialGroups();
            RebuildRadialSlots();
        }
        else if (parameter is BMachine.UI.Models.RadialGroupConfig groupConfig)
        {
            AddGroupMemberToSelected(groupConfig);
        }
    }

    /// <summary>
    /// Impor file script dari luar ke grup terpilih: salin ke Scripts/Action lalu
    /// jadikan anggota grup. File anggota hanya muncul di cincin luar grup —
    /// tidak ikut tampil di roda utama (diliput grup), jadi "khusus grup" itu.
    /// </summary>
    [RelayCommand]
    private async Task ImportGroupMember(object? parameter)
    {
        var g = parameter as BMachine.UI.Models.RadialGroupConfig ?? SelectedRadialGroup;
        if (g == null || PickScriptFileFunc == null) return;

        var sourceFile = await PickScriptFileFunc();
        if (string.IsNullOrEmpty(sourceFile)) return;

        var targetDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action");
        if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);

        var name = Path.GetFileName(sourceFile);
        var dest = Path.Combine(targetDir, name);
        try
        {
            if (!string.Equals(sourceFile, dest, StringComparison.OrdinalIgnoreCase))
                File.Copy(sourceFile, dest, true);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Gagal impor: {ex.Message}";
            IsStatusVisible = true;
            return;
        }

        if (!g.Members.Any(m => string.Equals(m, name, StringComparison.OrdinalIgnoreCase)))
            g.Members.Add(name);

        SaveRadialGroups();
        await LoadAllScriptsAsync();
        RebuildRadialSlots();

        StatusMessage = $"Script '{name}' ditambahkan ke grup {g.Name}";
        IsStatusVisible = true;
    }


    /// <summary>Isi daftar untuk ComboBox "Pilih file anggota grup": semua skrip Action yang ada.</summary>
    public ObservableCollection<string> GetGroupMemberCandidates()
    {
        var list = new ObservableCollection<string>();
        try
        {
            var actionDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action");
            if (System.IO.Directory.Exists(actionDir))
            {
                foreach (var f in System.IO.Directory.GetFiles(actionDir, "*.jsx"))
                    list.Add(System.IO.Path.GetFileName(f));
                foreach (var f in System.IO.Directory.GetFiles(actionDir, "*.pyw"))
                    list.Add(System.IO.Path.GetFileName(f));
            }
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "GetGroupMemberCandidates", failure); }
        return list;
    }

    [RelayCommand]
    public void SwitchToScriptMaster()
    {
        IsScriptMasterSelected = true;
        IsScriptActionSelected = false;
    }

    [RelayCommand]
    public void SwitchToScriptAction()
    {
        IsScriptMasterSelected = false;
        IsScriptActionSelected = true;
        RebuildRadialSlots();
    }
    
    [RelayCommand]
    private void SwitchToRadialPage1()
    {
        RadialEditorPage = 0;
        RebuildRadialSlots();
        SelectedRadialSlot = null;
        IsSlotDetailsOpen = false;
    }

    [RelayCommand]
    private void SwitchToRadialPage2()
    {
        RadialEditorPage = 1;
        RebuildRadialSlots();
        SelectedRadialSlot = null;
        IsSlotDetailsOpen = false;
    }
    
    [RelayCommand]
    private void SelectRadialSlot(RadialSlotViewModel slot)
    {
        if (slot.IsNavigationReserved) return;
        
        if (SelectedRadialSlot != null) SelectedRadialSlot.IsSelected = false;
        SelectedRadialSlot = slot;
        if (SelectedRadialSlot != null) SelectedRadialSlot.IsSelected = true;
        // Mode edit: panel SLOT DETAILS dibuka (tampilan kiri-kanan). Menutupnya
        // lewat Esc / tombol tutup mengembalikan radial menu ke tengah.
        IsSlotDetailsOpen = true;
    }

    [RelayCommand]
    private void CloseSlotDetails()
    {
        if (SelectedRadialSlot != null)
        {
            SelectedRadialSlot.IsSelected = false;
            SelectedRadialSlot = null;
        }
        IsSlotDetailsOpen = false;
    }
    
    [RelayCommand]
    private async Task AddScriptToRadialSlot(RadialSlotViewModel slot)
    {
        if (PickScriptFileFunc == null || slot.IsNavigationReserved) return;
        
        var sourceFile = await PickScriptFileFunc();
        if (string.IsNullOrEmpty(sourceFile)) return;
        
        var targetDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action");
        if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);
        var dest = Path.Combine(targetDir, Path.GetFileName(sourceFile));
        try
        {
             File.Copy(sourceFile, dest, true);
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "AddScriptToRadialSlot", failure); } // Ignore if already exists
        
        // We need to reload scripts and force this specific script to the correct order.
        var filename = Path.GetFileName(dest);
        
        // Temporarily save to alias config so when it reloads, it takes this order.
        if (!_scriptAliases.ContainsKey(filename))
        {
            _scriptAliases[filename] = new ScriptConfig { Name = Path.GetFileNameWithoutExtension(filename), Code = "", Order = slot.AbsoluteIndex };
        }
        else
        {
            _scriptAliases[filename].Order = slot.AbsoluteIndex;
        }
        SaveMetadata();
        
        await LoadAllScriptsAsync();
        RebuildRadialSlots();
        
        // Auto-select the newly added slot
        var newlyAdded = RadialSlots.FirstOrDefault(s => s.AbsoluteIndex == slot.AbsoluteIndex);
        if (newlyAdded != null && !newlyAdded.IsEmpty)
        {
            SelectRadialSlot(newlyAdded);
        }
    }
    
    [RelayCommand]
    private async Task MoveRadialSlotUp(RadialSlotViewModel slot)
    {
        if (slot.Script == null) return;
        
        // Normalize first so all orders are unique
        NormalizeAllOrders();
        
        var scripts = BuildMergedRadialOrder();
        int index = scripts.IndexOf(slot.Script);
        if (index > 0)
        {
            var prev = scripts[index - 1];
            int temp = _scriptAliases[slot.Script.OriginalName].Order;
            _scriptAliases[slot.Script.OriginalName].Order = _scriptAliases[prev.OriginalName].Order;
            _scriptAliases[prev.OriginalName].Order = temp;
            SaveMetadata();
            RebuildRadialSlots();
            
            var reselect = RadialSlots.FirstOrDefault(s => s.Script?.OriginalName == slot.Script.OriginalName);
            if (reselect != null) SelectRadialSlot(reselect);
        }
    }

    [RelayCommand]
    private async Task MoveRadialSlotDown(RadialSlotViewModel slot)
    {
        if (slot.Script == null) return;
        
        // Normalize first so all orders are unique
        NormalizeAllOrders();
        
        var scripts = BuildMergedRadialOrder();
        int index = scripts.IndexOf(slot.Script);
        if (index >= 0 && index < scripts.Count - 1)
        {
            var next = scripts[index + 1];
            int temp = _scriptAliases[slot.Script.OriginalName].Order;
            _scriptAliases[slot.Script.OriginalName].Order = _scriptAliases[next.OriginalName].Order;
            _scriptAliases[next.OriginalName].Order = temp;
            SaveMetadata();
            RebuildRadialSlots();
            
            var reselect = RadialSlots.FirstOrDefault(s => s.Script?.OriginalName == slot.Script.OriginalName);
            if (reselect != null) SelectRadialSlot(reselect);
        }
    }

    [RelayCommand]
    private void RemoveFromRadialSlot(RadialSlotViewModel? slot = null)
    {
        slot ??= SelectedRadialSlot;
        if (slot?.Script == null) return;
        var original = slot.Script.OriginalName;

        // Grup custom (key "grp_..."): hapus dari daftar grup, bukan metadata alias.
        if (original.StartsWith("grp_", StringComparison.OrdinalIgnoreCase))
        {
            var group = RadialGroups.FirstOrDefault(g => string.Equals(g.Key, original, StringComparison.OrdinalIgnoreCase));
            if (group != null)
            {
                RadialGroups.Remove(group);
                SaveRadialGroups();
            }
            if (_scriptAliases.ContainsKey(original))
            {
                _scriptAliases.Remove(original);
                SaveMetadata();
            }
        }
        else if (original == "__tb_group__")
        {
            SetTbGroupEnabled(false);
        }
        else
        {
            // Item biasa: nonaktifkan (sembunyikan dari radial menu)
            if (_scriptAliases.TryGetValue(original, out var cfg))
            {
                cfg.Enabled = false;
            }
            else
            {
                _scriptAliases[original] = new ScriptConfig
                {
                    Name = slot.Script.Name,
                    Code = slot.Script.ShortCode,
                    IconKey = slot.Script.IconKey,
                    Order = 9999,
                    Enabled = false
                };
            }
            SaveMetadata();
        }

        SelectedRadialSlot = null;
        IsSlotDetailsOpen = false;
        RebuildRadialSlots();
    }


    /// <summary>Normalize all Action script orders to unique sequential integers, then swap two slots.</summary>
    public void SwapRadialSlots(RadialSlotViewModel slotA, RadialSlotViewModel slotB)
    {
        if (slotA.Script == null || slotB.Script == null) return;

        // Step 1: Normalize all scripts to unique sequential orders first
        NormalizeAllOrders();

        // Step 2: Swap A and B order values (menggunakan Order, tidak bergantung
        //         posisi di list gabungan, jadi aman untuk slot grup/normal).
        var orderA = _scriptAliases[slotA.Script.OriginalName].Order;
        var orderB = _scriptAliases[slotB.Script.OriginalName].Order;
        _scriptAliases[slotA.Script.OriginalName].Order = orderB;
        _scriptAliases[slotB.Script.OriginalName].Order = orderA;

        SaveMetadata();
        RebuildRadialSlots();
    }

    private Dictionary<string, int>? _radialDragSnapshot;

    public void BeginRadialPreview()
    {
        // JANGAN menormalkan urutan di sini. Normalisasi saat drag mulai memarkir ulang item yang
        // tidak tampil di roda, sehingga roda terlihat "mengurut" sendiri begitu item dipegang.
        _radialDragSnapshot = _scriptAliases.ToDictionary(kv => kv.Key, kv => kv.Value.Order);
    }

    /// <summary>
    /// Live preview drag: TUKAR posisi item sumber dengan item target pada URUTAN YANG SEDANG
    /// TAMPIL, bukan dengan menukar angka Order. Nilai Order milik user bisa kembar (tie-break
    /// nama), jadi menukar angka bisa tidak mengubah apa pun atau justru mengacak item lain —
    /// itu yang membuat user melihat "jadi mengurut lagi aneh". Item lain tidak disentuh.
    /// Kalau slot tujuan kosong barulah dipindah (insert), karena tidak ada pasangan tukar.
    /// </summary>
    public void PreviewRadialSwap(RadialSlotViewModel source, RadialSlotViewModel? target)
    {
        if (_radialDragSnapshot == null || source.Script == null) return;

        RestoreRadialSnapshot();

        if (target != null && !target.IsNavigationReserved)
        {
            if (target.Script == null)
            {
                ApplyRadialMove(source.Script, target.AbsoluteIndex);
            }
            else
            {
                var sequence = BuildMergedRadialOrder();
                int sourceAt = sequence.FindIndex(s => string.Equals(s.OriginalName, source.Script.OriginalName, StringComparison.OrdinalIgnoreCase));
                int targetAt = sequence.FindIndex(s => string.Equals(s.OriginalName, target.Script.OriginalName, StringComparison.OrdinalIgnoreCase));
                if (sourceAt >= 0 && targetAt >= 0 && sourceAt != targetAt)
                {
                    (sequence[sourceAt], sequence[targetAt]) = (sequence[targetAt], sequence[sourceAt]);
                    WriteOrdersFromDisplay(sequence);
                }
            }
        }

        UpdateRadialPositions();
    }

    /// <summary>Kembalikan nilai Order seperti sebelum drag; alias baru hasil preview dibuang.</summary>
    private void RestoreRadialSnapshot()
    {
        if (_radialDragSnapshot == null) return;

        foreach (var key in _scriptAliases.Keys.ToList())
            if (!_radialDragSnapshot.ContainsKey(key)) _scriptAliases.Remove(key);

        foreach (var kv in _radialDragSnapshot)
            if (_scriptAliases.TryGetValue(kv.Key, out var cfg)) cfg.Order = kv.Value;
    }

    /// <summary>
    /// Tulis nomor urut mengikuti urutan yang SEDANG TAMPIL (0..n-1), lalu parkir item di luar roda
    /// mulai 10000 DENGAN URUTAN RELATIF TETAP. Tanpa "tetap" ini, item di halaman lain ikut
    /// teracak setiap kali drag (keluhan: "jadi mengurut lagi aneh").
    /// </summary>
    private void WriteOrdersFromDisplay(List<ScriptItem> displayed)
    {
        for (int i = 0; i < displayed.Count; i++)
            EnsureAlias(displayed[i]).Order = i;

        var inRing = new HashSet<string>(displayed.Select(d => d.OriginalName), StringComparer.OrdinalIgnoreCase);
        int parked = 10000;
        foreach (var kv in _scriptAliases
                     .OrderBy(kv => kv.Value.Order)
                     .ThenBy(kv => kv.Value.Name, StringComparer.OrdinalIgnoreCase)
                     .ToList())
        {
            if (inRing.Contains(kv.Key)) continue;
            kv.Value.Order = parked++;
        }
    }

    private ScriptConfig EnsureAlias(ScriptItem item)
    {
        if (_scriptAliases.TryGetValue(item.OriginalName, out var cfg)) return cfg;
        cfg = new ScriptConfig { Name = item.Name, Code = item.ShortCode, IconKey = item.IconKey, Order = 9999 };
        _scriptAliases[item.OriginalName] = cfg;
        return cfg;
    }

    private void UpdateRadialPositions()
    {
        var sorted = BuildMergedRadialOrder();
        int startIndex = RadialEditorPage * 7;
        foreach (var slot in RadialSlots)
        {
            if (slot.IsNavigationReserved) continue;
            slot.Script = slot.AbsoluteIndex < sorted.Count ? sorted[slot.AbsoluteIndex] : null;
        }
    }

    public void CommitRadialPreview()
    {
        if (_radialDragSnapshot == null) return;
        _radialDragSnapshot = null;
        SaveMetadata();
        RebuildRadialSlots();
    }

    public void CancelRadialPreview()
    {
        if (_radialDragSnapshot == null) return;
        RestoreRadialSnapshot();
        _radialDragSnapshot = null;
        RebuildRadialSlots();
    }

    private void ApplyRadialMove(ScriptItem script, int targetIndex)
    {
        var ordered = BuildMergedRadialOrder();
        ordered.Remove(script);
        ordered.Insert(Math.Clamp(targetIndex, 0, ordered.Count), script);
        WriteOrdersFromDisplay(ordered);
    }

    /// <summary>Urutan "skrip biasa + grup" yang sama persis dipakai RebuildRadialSlots,
    /// dipakai drag/preview supaya indeks slot cocok dengan item yang tampil di roda.</summary>
    private List<ScriptItem> BuildMergedRadialOrder()
    {
        var raw = ActionScripts.ToList();
        var virtualItems = new List<ScriptItem>();
        LoadRadialGroups();
        foreach (var g in RadialGroups)
            virtualItems.Add(BuildCustomGroupItem(g));

        // Grup bawaan TOOLBOX selalu jadi item virtual (bisa di-pindah via
        // metadata "__tb_group__", atau dinonaktifkan lewat panel kelola grup).
        virtualItems.Add(BuildTbGroupItem());

        var groupMemberNames = new HashSet<string>(
            RadialGroups.SelectMany(g => g.Members), StringComparer.OrdinalIgnoreCase);

        var filtered = raw
            .Where(s => !s.OriginalName.Contains("_tb_", StringComparison.OrdinalIgnoreCase)
                 && !s.OriginalName.Equals("TOOLBOX.jsx", StringComparison.OrdinalIgnoreCase)
                 && !groupMemberNames.Contains(s.OriginalName)
                 && (!_scriptAliases.TryGetValue(s.OriginalName, out var c) || c.Enabled))
            .ToList();

        var combined = new List<ScriptItem>();
        combined.AddRange(filtered);
        combined.AddRange(virtualItems);
        combined = combined.Where(s => s.Type != "GRP_DISABLED").ToList();
        int Ord(ScriptItem s) => _scriptAliases.TryGetValue(s.OriginalName, out var c) ? c.Order : 9999;
        return combined.OrderBy(Ord).ThenBy(s => s.Name).ToList();
    }

    private ScriptItem BuildTbGroupItem()
    {
        var tbConfig = _scriptAliases.TryGetValue("__tb_group__", out var c) ? c : new ScriptConfig();
        // Kalau user menonaktifkan grup TOOLBOX lewat panel kelola (Enabled=false),
        // item tetap dibuat (supaya metadata alias-nya ada untuk NormalizeAllOrders)
        // tapi ditandai sehingga RebuildRadialSlots bisa menyaringnya keluar roda.
        return new ScriptItem
        {
            Name = string.IsNullOrWhiteSpace(tbConfig.Name) ? "TOOLBOX" : tbConfig.Name,
            ShortCode = string.IsNullOrWhiteSpace(tbConfig.Code) ? "TB" : tbConfig.Code,
            IconKey = string.IsNullOrWhiteSpace(tbConfig.IconKey) ? "IconGrid" : tbConfig.IconKey,
            OriginalName = "__tb_group__",
            FullPath = "",
            Type = tbConfig.Enabled ? "GRP" : "GRP_DISABLED"
        };
    }

    private static ScriptItem BuildCustomGroupItem(BMachine.UI.Models.RadialGroupConfig g) => new()
    {
        Name = g.Name,
        ShortCode = string.IsNullOrWhiteSpace(g.Code) ? BMachine.UI.Models.RadialMenuItem.GenerateShortName(g.Name) : g.Code,
        IconKey = string.IsNullOrWhiteSpace(g.IconKey) ? "IconGrid" : g.IconKey,
        OriginalName = g.Key,
        FullPath = "",
        Type = "GRP"
    };
    /// <summary>Assign explicit unique sequential order values to all action items (script biasa +
    /// grup TOOLBOX + grup custom) based on current merged sort order.</summary>
    private void NormalizeAllOrders()
    {
        WriteOrdersFromDisplay(BuildMergedRadialOrder());
    }

    private void RebuildRadialSlots()
    {
        RadialSlots.Clear();
        
        // SATU SUMBER URUTAN: BuildMergedRadialOrder() — fungsi yang sama dipakai drag
        // (PreviewRadialMove/ApplyRadialMove) dan oleh roda live. Kalau di sini ada filter
        // sendiri, item yang di-hide (Enabled=false) tetap tampil di pengaturan padahal di roda
        // live sudah hilang, dan indeks slot untuk drag jadi tidak cocok sehingga item/grup
        // tidak bisa dipindah ke posisi yang dituju.
        var sortedScripts = BuildMergedRadialOrder();

        RebuildAllRadialGroupItems();

        bool hasPage2 = sortedScripts.Count > 7;
        
        // =========================================================
        // EXACT copy of RadialMenuViewModel's ArrangeItems logic
        // Canvas = 200x200, Center = (100,100), ItemRadius = 72, ButtonSize = 36
        // packedAngles: scripts fill in this order (0=North, 45=NE, 315=NW, 90=E, 270=W, 135=SE, 225=SW)
        // Navigation is ALWAYS at angle 180 (South)
        // =========================================================
        const double cx = 100.0;
        const double cy = 100.0;
        const double itemRadius = 72.0;
        const double btnHalf = 18.0; // half of ButtonSize(36)
        int[] packedAngles = new[] { 0, 45, 315, 90, 270, 135, 225 };
        
        int startIndex = RadialEditorPage * 7;
        
        // Add the 7 script slots
        for (int i = 0; i < 7; i++)
        {
            int globalIndex = startIndex + i;
            double angleDeg = packedAngles[i];
            
            // Convert "0=Top" clockwise to standard trig (same as RadialMenuViewModel)
            double trigAngleRad = (angleDeg - 90) * (Math.PI / 180.0);
            double x = cx + itemRadius * Math.Cos(trigAngleRad) - btnHalf;
            double y = cy + itemRadius * Math.Sin(trigAngleRad) - btnHalf;
            
            var slot = new RadialSlotViewModel
            {
                SlotIndex = i,
                AbsoluteIndex = globalIndex,
                PageIndex = RadialEditorPage,
                Angle = angleDeg,
                X = x,
                Y = y
            };
            
            if (globalIndex < sortedScripts.Count)
            {
                slot.Script = sortedScripts[globalIndex];
            }
            
            RadialSlots.Add(slot);
        }
        
        // Navigation Slot — always at angle 180 (South)
        double navTrigRad = (180 - 90) * (Math.PI / 180.0);
        double navX = cx + itemRadius * Math.Cos(navTrigRad) - btnHalf;
        double navY = cy + itemRadius * Math.Sin(navTrigRad) - btnHalf;
        
        var navSlot = new RadialSlotViewModel
        {
            SlotIndex = 7,
            AbsoluteIndex = -1,
            PageIndex = RadialEditorPage,
            Angle = 180,
            X = navX,
            Y = navY,
            IsNavigationReserved = true
        };
        
        if (RadialEditorPage == 0 && hasPage2)
            navSlot.NavigationLabel = "MORE";
        else if (RadialEditorPage == 1)
            navSlot.NavigationLabel = "BACK";
        else
            navSlot.NavigationLabel = ""; // Dead zone when only 1 page
        
        RadialSlots.Add(navSlot);
        
        // Re-select previously selected slot
        if (SelectedRadialSlot != null && SelectedRadialSlot.Script != null)
        {
            var matching = RadialSlots.FirstOrDefault(s => s.Script?.OriginalName == SelectedRadialSlot.Script.OriginalName);
            if (matching != null) SelectRadialSlot(matching);
        }
    }
    
    // File Picker for Scripts
    public Func<Task<string?>>? PickScriptFileFunc { get; set; }

    // Metadata for Aliases
    private Dictionary<string, ScriptConfig> _scriptAliases = new();
    private string _metadataPath => Path.Combine(BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory(), "scripts.json");

    private void LoadMetadata()
    {
        try
        {
            var folder = Path.GetDirectoryName(_metadataPath);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }
            
            if (!File.Exists(_metadataPath))
            {
                var defaultPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "scripts.json");
                if (File.Exists(defaultPath))
                {
                    File.Copy(defaultPath, _metadataPath);
                }
            }

            if (File.Exists(_metadataPath))
            {
                var json = File.ReadAllText(_metadataPath);
                
                // Try Parse New Format
                try 
                {
                    _scriptAliases = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, ScriptConfig>>(json) ?? new();
                }
                catch
                {
                    // Fallback: Migration from Old Format (Dictionary<string, string>)
                    var oldAliases = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    _scriptAliases = new Dictionary<string, ScriptConfig>();
                    if (oldAliases != null)
                    {
                        foreach(var kvp in oldAliases)
                        {
                            _scriptAliases[kvp.Key] = new ScriptConfig 
                            { 
                                Name = kvp.Value, 
                                Code = kvp.Value.Length <= 4 ? kvp.Value.ToUpper() : kvp.Value.Substring(0, Math.Min(3, kvp.Value.Length)).ToUpper()
                            };
                        }
                        SaveMetadata(); // Save immmediately in new format
                    }
                }
            }
        }
        catch { _scriptAliases = new(); }
    }

    private void SaveMetadata()
    {
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(_scriptAliases, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_metadataPath, json);
            
            // Notify Floating Widget to Refresh (Use Messenger or just rely on file)
            WeakReferenceMessenger.Default.Send(new RefreshScriptsMessage());
            WeakReferenceMessenger.Default.Send(new ScriptOrderChangedMessage());
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "SaveMetadata", failure); }
    }

    private readonly System.Threading.SemaphoreSlim _scriptLoadGate = new(1, 1);

    public async Task LoadAllScriptsAsync()
    {
        await _scriptLoadGate.WaitAsync();
        try 
        {
            await Task.Run(LoadMetadata);
            
            // Note: We should probably run these sequentially if they share state or parallel if independent.
            // But updating UI needs to be sync.
            
            await LoadScriptsForAsync(MasterScripts, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Master"), "*.py;*.pyw");
            
            // Action Scripts: Load .jsx and .pyw from "Scripts/Action"
            await LoadScriptsForAsync(ActionScripts, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action"), "*.jsx;*.pyw");
            await LoadScriptsForAsync(ActionScripts, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts"), "*.pyw", append: true);
            
            // Sort ActionItems and mark pagination (Page 1 vs Page 2 for Radial Menu)
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                var sortedAction = ActionScripts.OrderBy(x => _scriptAliases.ContainsKey(x.OriginalName) ? _scriptAliases[x.OriginalName].Order : 9999).ThenBy(x => x.Name).ToList();
                ActionScripts.Clear();
                foreach (var item in sortedAction) ActionScripts.Add(item);
                UpdateActionScriptPagination();
            });

            await LoadScriptsForAsync(OtherScripts, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Others"), "*.*");
            
            // Internal Pixelcut/GDrive Logic (Memory only, fast enough, but needs UI thread if accessing Collection)
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
            {
                AddInternalScripts();
                RebuildRadialSlots();
            });
        }
        finally { _scriptLoadGate.Release(); }
    }

    private void AddInternalScripts()
    {
        // Add Pixelcut Extension as internal entry if not exists or re-add logic
        // For simplicity, we assume OtherScripts is populated and we insert at top.
        // But since LoadScriptsForAsync cleared/appended, we need to ensure insertions happen correctly.
        // If append=false cleared it, we represent.
        
        // Wait, LoadScriptsForAsync calls Clear() if !append.
        // So OtherScripts is likely fresh.
        
        var pixelcutConfig = _scriptAliases.ContainsKey("INTERNAL_PIXELCUT_EXTENSION") 
            ? _scriptAliases["INTERNAL_PIXELCUT_EXTENSION"] 
            : new ScriptConfig { Name = "Pixelcut Extension", Code = "PXL" };
            
        var pixelcutItem = new ScriptItem
        {
            Name = pixelcutConfig.Name,
            ShortCode = pixelcutConfig.Code,
            OriginalName = "INTERNAL_PIXELCUT_EXTENSION",
            FullPath = "INTERNAL_PIXELCUT_EXTENSION",
            Type = "EXT"
        };
        pixelcutItem.OnSaveRequested += (newName, newCode, newIcon) =>
        {
            if (!string.IsNullOrWhiteSpace(newName))
            {
                _scriptAliases["INTERNAL_PIXELCUT_EXTENSION"] = new ScriptConfig { Name = newName, Code = newCode, IconKey = newIcon };
                pixelcutItem.Name = newName;
                pixelcutItem.ShortCode = newCode;
                pixelcutItem.IconKey = newIcon;
                SaveMetadata();
            }
        };
        
        // Remove existing if any (unlikely after clear)
        // OtherScripts.Insert(0, pixelcutItem); 

        // Add GDrive Extension as internal entry
        var gdriveConfig = _scriptAliases.ContainsKey("INTERNAL_GDRIVE_EXTENSION") 
            ? _scriptAliases["INTERNAL_GDRIVE_EXTENSION"] 
            : new ScriptConfig { Name = "GDrive Uploader", Code = "GDR" };

        var gdriveItem = new ScriptItem
        {
            Name = gdriveConfig.Name,
            ShortCode = gdriveConfig.Code,
            OriginalName = "INTERNAL_GDRIVE_EXTENSION",
            FullPath = "INTERNAL_GDRIVE_EXTENSION",
            Type = "EXT"
        };
        gdriveItem.OnSaveRequested += (newName, newCode, newIcon) =>
        {
            if (!string.IsNullOrWhiteSpace(newName))
            {
                _scriptAliases["INTERNAL_GDRIVE_EXTENSION"] = new ScriptConfig { Name = newName, Code = newCode, IconKey = newIcon };
                gdriveItem.Name = newName;
                gdriveItem.ShortCode = newCode;
                gdriveItem.IconKey = newIcon;
                SaveMetadata();
            }
        };
        
        // Insert Internal items at Top
        OtherScripts.Insert(0, pixelcutItem);
        OtherScripts.Insert(1, gdriveItem);
    }
            




    private async Task LoadScriptsForAsync(ObservableCollection<ScriptItem> collection, string path, string pattern, bool append = false)
    {
        if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        
        var tempList = new List<(ScriptItem Item, int Order)>();
        
        var patterns = pattern.Split(';');
        foreach(var p in patterns)
        {
            var files = Directory.GetFiles(path, p);
            foreach (var f in files)
            {
                var filename = Path.GetFileName(f);
                // Skip underscore-prefixed files (same as RadialMenuViewModel)
                if (filename.StartsWith("_")) continue;
                var config = _scriptAliases.ContainsKey(filename) 
                    ? _scriptAliases[filename] 
                    : new ScriptConfig { Name = Path.GetFileNameWithoutExtension(filename), Code = "", Order = 9999 }; 
                
                var item = new ScriptItem 
                { 
                    Name = config.Name,
                    ShortCode = config.Code,
                    IconKey = config.IconKey, 
                    OriginalName = filename,
                    FullPath = f,
                    Type = Path.GetExtension(f).TrimStart('.').ToUpper(),
                    PickIconFunc = PickIconAsync,
                    PickSelectedIconFunc = PickIconAsync,
                    IsShownInBatch = config.Enabled
                };
                
                item.OnSaveRequested += (newName, newCode, newIcon) => 
                {
                    if (!string.IsNullOrWhiteSpace(newName))
                    {
                        var currentOrder = _scriptAliases.ContainsKey(item.OriginalName) ? _scriptAliases[item.OriginalName].Order : 0;
                        // Enabled (status ikon mata di MASTER SCRIPT) harus ikut terbawa;
                        // tanpa ini, mengganti nama skrip akan memunculkannya lagi di tab BATCH.
                        var currentEnabled = !_scriptAliases.ContainsKey(item.OriginalName) || _scriptAliases[item.OriginalName].Enabled;
                        var newConfig = new ScriptConfig { 
                            Name = newName, 
                            Code = newCode, 
                            IconKey = newIcon,
                            Order = currentOrder,
                            Enabled = currentEnabled 
                        };
                        _scriptAliases[item.OriginalName] = newConfig;
                        item.Name = newName; item.ShortCode = newCode; item.IconKey = newIcon;
                        SaveMetadata();
                        RebuildRadialSlots();
                    }
                };
                
                tempList.Add((item, config.Order));
            }
        }

        var sortedList = tempList.OrderBy(x => x.Order).ThenBy(x => x.Item.Name).ToList();

        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
        {
            if (!append) collection.Clear();
            foreach(var item in sortedList) collection.Add(item.Item);
        });
    }

    private Task<string?> PickIconAsync() => PickIconAsync(null);

    private async Task<string?> PickIconAsync(string? selectedKey)
    {
        var topLevel = TopLevel.GetTopLevel(
             Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop 
             ? desktop.MainWindow : null);
             
        if (topLevel is not Window owner) return null;

        var picker = new BMachine.UI.Views.IconPickerWindow(selectedKey);
        var result = await picker.ShowDialog<string?>(owner);
        
        return result;
    }

    public void MoveScript(ScriptItem item, int newIndex, bool isMaster)
    {
        var collection = isMaster ? MasterScripts : ActionScripts;
        var oldIndex = collection.IndexOf(item);
        
        if (oldIndex < 0 || oldIndex == newIndex) return;

        collection.Move(oldIndex, newIndex);

        // Update Orders for ALL items in this collection
        for (int i = 0; i < collection.Count; i++)
        {
            var script = collection[i];
            
            // Get existing or create new config
            var config = _scriptAliases.ContainsKey(script.OriginalName) ? _scriptAliases[script.OriginalName] : new ScriptConfig();
            config.Name = script.Name; // Ensure sync
            config.Code = script.ShortCode; // Ensure sync
            config.IconKey = script.IconKey; // Ensure sync
            config.Order = i; // 0-based index is the new order

            _scriptAliases[script.OriginalName] = config;
        }

        if (!isMaster)
        {
            UpdateActionScriptPagination();
        }

        SaveMetadata();
    }

    /// <summary>
    /// Ikon mata di daftar MASTER SCRIPT: tentukan apakah skrip master muncul sebagai
    /// tombol di tab BATCH. Tersimpan sebagai "enabled" di scripts.json (key = nama file),
    /// dan langsung dikirim ke BatchViewModel lewat ScriptOrderChangedMessage supaya
    /// baris tombol di-build ulang tanpa perlu restart aplikasi.
    /// </summary>
    [RelayCommand]
    private void ToggleBatchVisibility(ScriptItem? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.OriginalName)) return;

        bool shown = !item.IsShownInBatch;
        item.IsShownInBatch = shown;

        var cfg = _scriptAliases.TryGetValue(item.OriginalName, out var existing)
            ? existing
            : new ScriptConfig
            {
                Name = item.Name,
                Code = item.ShortCode,
                IconKey = item.IconKey,
                Order = 9999
            };
        cfg.Enabled = shown;
        _scriptAliases[item.OriginalName] = cfg;

        SaveMetadata();   // tulis scripts.json + beri tahu BatchViewModel

        StatusMessage = shown
            ? $"{item.Name} ditampilkan di tab BATCH."
            : $"{item.Name} disembunyikan dari tab BATCH.";
        IsStatusVisible = true;
    }

    [RelayCommand]
    private async Task AddScript(string type)
    {
        if (PickScriptFileFunc == null) return;
        
        var sourceFile = await PickScriptFileFunc();
        if (string.IsNullOrEmpty(sourceFile)) return;
        
        string targetSubDir = type switch 
        {
            "Master" => "Master",
            "Action" => "Action",
            _ => "Others"
        };
        
        var targetDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", targetSubDir);
        if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);
        
        var dest = Path.Combine(targetDir, Path.GetFileName(sourceFile));
        try
        {
             File.Copy(sourceFile, dest, true);
             _ = LoadAllScriptsAsync(); // Refresh
             StatusMessage = $"{type} Script Added!";
             IsStatusVisible = true;
             await Task.Delay(2000);
             IsStatusVisible = false;
        }
        catch(Exception ex)
        {
            StatusMessage = "Error Adding Script";
            Console.WriteLine(ex.Message);
        }
    }

    [RelayCommand]
    private void DeleteScript(ScriptItem item)
    {
        try
        {
            if (File.Exists(item.FullPath))
            {
                File.Delete(item.FullPath);
                // Also remove alias
                if (_scriptAliases.ContainsKey(item.OriginalName))
                {
                    _scriptAliases.Remove(item.OriginalName);
                    SaveMetadata();
                }
                _ = LoadAllScriptsAsync();
            }
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error deleting script: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ReloadScript(ScriptItem item)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(
                Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop 
                ? desktop.MainWindow : null);
            if (topLevel == null) return;

            var result = await topLevel.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = $"Select new file to replace {item.Name}",
                AllowMultiple = false,
                FileTypeFilter = new[] { 
                    new Avalonia.Platform.Storage.FilePickerFileType("All Files") { Patterns = new[] { "*.*" } }
                }
            });

            if (result?.Count > 0)
            {
                var newFilePath = result[0].Path.LocalPath;
                
                // Copy new file to replace old one
                File.Copy(newFilePath, item.FullPath, overwrite: true);
                
                // Refresh the list to show updated file
                _ = LoadAllScriptsAsync();
                
                Console.WriteLine($"Script '{item.Name}' reloaded successfully");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error reloading script: {ex.Message}");
        }
    }

    // --- SCRIPT ORDERING LOGIC ---
    [ObservableProperty] private ObservableCollection<ScriptOrderItem> _masterScriptOrderList = new();
    [ObservableProperty] private ObservableCollection<ScriptOrderItem> _actionScriptOrderList = new();
    [ObservableProperty] private ScriptOrderItem? _selectedMasterScriptItem;
    [ObservableProperty] private ScriptOrderItem? _selectedActionScriptItem;

    public void LoadScriptOrder()
    {
        try
        {
            // Baca dari AppData (sumber yang sama dengan alias/metadata). File di folder
            // instalasi hanya dipakai sekali untuk menanam bawaan: folder itu ditimpa
            // payload update, jadi urutan/nama hasil atur user TIDAK boleh disimpan di sana.
            var path = _metadataPath;
            if (!File.Exists(path))
            {
                var seed = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "scripts.json");
                if (File.Exists(seed))
                {
                    var folder = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
                    File.Copy(seed, path);
                }
            }

            var masterList = new List<ScriptOrderItem>();
            var actionList = new List<ScriptOrderItem>();
            // Key yang sudah dikenal di scripts.json (AppData). Skrip yang datang lewat update
            // belum tentu ada di situ, jadi harus ditambahkan supaya tetap bisa diatur urutannya.
            var knownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            // Files check helper
            bool IsMaster(string key) => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Master", key));

            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                
                 // Load Dictionary (New Format)
                Dictionary<string, ScriptConfig> dict;
                try 
                {
                     dict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, ScriptConfig>>(json) ?? new();
                }
                catch
                {
                     dict = new(); // Should have been migrated by LoadMetadata, but safe fallback
                }

                // Load Raw Order
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var orderedKeys = doc.RootElement.EnumerateObject().Select(p => p.Name).ToList();
                
                foreach(var key in orderedKeys)
                {
                    var config = dict.ContainsKey(key) ? dict[key] : new ScriptConfig { Name = key, Code = "" };
                    var item = new ScriptOrderItem 
                    { 
                        Key = key, 
                        DisplayName = config.Name 
                    };
                    knownKeys.Add(key);
                    
                    if (IsMaster(key)) masterList.Add(item);
                    else actionList.Add(item); 
                }
            }

            // Lengkapi dengan file yang ada di disk tapi belum tercatat (skrip baru dari update).
            void AppendMissing(string dir, string pattern, List<ScriptOrderItem> target)
            {
                try
                {
                    if (!Directory.Exists(dir)) return;
                    foreach (var file in Directory.GetFiles(dir, pattern).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    {
                        var fileName = Path.GetFileName(file);
                        if (fileName.StartsWith("_")) continue;      // helper internal, sama seperti baris tombol
                        if (!knownKeys.Add(fileName)) continue;
                        target.Add(new ScriptOrderItem
                        {
                            Key = fileName,
                            DisplayName = Path.GetFileNameWithoutExtension(fileName)
                        });
                    }
                }
                catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "AppendMissing", failure); }
            }

            var scriptsRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts");
            AppendMissing(Path.Combine(scriptsRoot, "Master"), "*.py", masterList);
            AppendMissing(Path.Combine(scriptsRoot, "Action"), "*.*", actionList);
            
            MasterScriptOrderList = new ObservableCollection<ScriptOrderItem>(masterList);
            ActionScriptOrderList = new ObservableCollection<ScriptOrderItem>(actionList);
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "LoadScriptOrder", failure); }
    }

    [RelayCommand]
    private void MoveMasterUp()
    {
        if (SelectedMasterScriptItem == null) return;
        var index = MasterScriptOrderList.IndexOf(SelectedMasterScriptItem);
        if (index > 0)
        {
            MasterScriptOrderList.Move(index, index - 1);
            SaveScriptOrder();
        }
    }

    [RelayCommand]
    private void MoveMasterDown()
    {
        if (SelectedMasterScriptItem == null) return;
        var index = MasterScriptOrderList.IndexOf(SelectedMasterScriptItem);
        if (index < MasterScriptOrderList.Count - 1)
        {
            MasterScriptOrderList.Move(index, index + 1);
            SaveScriptOrder();
        }
    }

    [RelayCommand]
    private void MoveActionUp()
    {
        if (SelectedActionScriptItem == null) return;
        var index = ActionScriptOrderList.IndexOf(SelectedActionScriptItem);
        if (index > 0)
        {
            ActionScriptOrderList.Move(index, index - 1);
            SaveScriptOrder();
        }
    }

    [RelayCommand]
    private void MoveActionDown()
    {
        if (SelectedActionScriptItem == null) return;
        var index = ActionScriptOrderList.IndexOf(SelectedActionScriptItem);
        if (index < ActionScriptOrderList.Count - 1)
        {
            ActionScriptOrderList.Move(index, index + 1);
            SaveScriptOrder();
        }
    }

    private void SaveScriptOrder()
    {
        try
        {
            // WAJIB AppData, bukan folder instalasi: payload update menimpa Scripts\scripts.json
            // dan itu yang dulu bikin urutan/tata letak user balik ke bawaan setiap update.
            var path = _metadataPath;
            
            // Reconstruct Dictionary while preserving order
            // We need to merge Master and Action lists, AND preserve any existing config (ShortCodes)
            // But _scriptAliases holds the truth for ShortCodes.
            
            var newDict = new Dictionary<string, ScriptConfig>();
            
             // Helper to get existing config or create default
            ScriptConfig GetConfig(string key, string displayName)
            {
                if (_scriptAliases.ContainsKey(key))
                {
                    var existing = _scriptAliases[key];
                    existing.Name = displayName; // Update name from order list if changed (though they should sync)
                    return existing;
                }
                return new ScriptConfig { Name = displayName, Code = "" };
            }

            foreach(var item in MasterScriptOrderList) 
                newDict[item.Key] = GetConfig(item.Key, item.DisplayName);
                
            foreach(var item in ActionScriptOrderList) 
                newDict[item.Key] = GetConfig(item.Key, item.DisplayName);
            
            var options = new System.Text.Json.JsonSerializerOptions { WriteIndented = true };
            var json = System.Text.Json.JsonSerializer.Serialize(newDict, options);
            File.WriteAllText(path, json);
            
            // Update local memory cache
            _scriptAliases = newDict;
            
            WeakReferenceMessenger.Default.Send(new Messages.ScriptOrderChangedMessage());
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "SaveScriptOrder", failure); }
    }

    public void MoveMasterScript(ScriptOrderItem item, int newIndex)
    {
        if (item == null || newIndex < 0 || newIndex >= MasterScriptOrderList.Count) return;
        var oldIndex = MasterScriptOrderList.IndexOf(item);
        if (oldIndex < 0 || oldIndex == newIndex) return;

        MasterScriptOrderList.Move(oldIndex, newIndex);
        SaveScriptOrder();
    }

    public void MoveActionScript(ScriptOrderItem item, int newIndex)
    {
        if (item == null || newIndex < 0 || newIndex >= ActionScriptOrderList.Count) return;
        var oldIndex = ActionScriptOrderList.IndexOf(item);
        if (oldIndex < 0 || oldIndex == newIndex) return;

        ActionScriptOrderList.Move(oldIndex, newIndex);
        SaveScriptOrder();
    }

    // --- Customizable Shortcut ---
    [ObservableProperty]
    private TriggerConfig _currentShortcut = new TriggerConfig(); // Default Shift+Middle

    [ObservableProperty]
    private bool _isRecordingShortcut;

    [RelayCommand]
    private void StartRecordingShortcut()
    {
        IsRecordingShortcut = true;
        WeakReferenceMessenger.Default.Send(new SetRecordingModeMessage(true));
    }

    [RelayCommand]
    private void CancelRecordingShortcut()
    {
        IsRecordingShortcut = false;
        WeakReferenceMessenger.Default.Send(new SetRecordingModeMessage(false));
    }

    public void OnShortcutRecorded(TriggerRecordedMessage msg)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => OnShortcutRecorded(msg));
            return;
        }
        CurrentShortcut = msg.Value;
        IsRecordingShortcut = false;
        SaveShortcutConfig();
    }
    
    private void SaveShortcutConfig()
    {
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(CurrentShortcut);
            var saveTask = _database?.SetAsync("ShortcutConfig", json);
            if (saveTask != null) _ = ObserveShortcutSaveFailureAsync(saveTask);
            WeakReferenceMessenger.Default.Send(new UpdateTriggerConfigMessage(CurrentShortcut));
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "ERROR", "SettingsViewModel", "SaveShortcutConfig", failure);}
    }
    
    private async Task ObserveShortcutSaveFailureAsync(Task saveTask)
    {
        try
        {
            await saveTask.ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            FailureLog.TryWrite(_logService, "ERROR", nameof(SettingsViewModel), "SaveShortcutConfig", exception);
        }
    }

    private async Task LoadShortcutConfigAsync()
    {
        if (_database is null) return;

        try
        {
            var json = await _database.GetAsync<string>("ShortcutConfig");
            if (!string.IsNullOrEmpty(json))
            {
                var config = System.Text.Json.JsonSerializer.Deserialize<TriggerConfig>(json);
                if (config != null)
                {
                    CurrentShortcut = config;
                    WeakReferenceMessenger.Default.Send(new UpdateTriggerConfigMessage(CurrentShortcut));
                }
            }
        }
        catch (System.Exception failure){ BMachine.UI.Services.FailureLog.TryWrite(_logService, "WARNING", "SettingsViewModel", "LoadShortcutConfigAsync", failure);}
    }
}
public partial class ScriptItem : ObservableObject
{
    [ObservableProperty] private string _name = ""; // Display Name
    [ObservableProperty] private string _shortCode = ""; // Short Code (NEW)
    [ObservableProperty] private string _iconKey = ""; // Icon Key (NEW)
    [ObservableProperty] private string _originalName = ""; // Real Filename
    [ObservableProperty] private string _fullPath = "";
    [ObservableProperty] private string _type = "";
    
    // Pagination synced with Radial Menu
    [ObservableProperty] private bool _isPage2Start;
    
    // External Picker Function
    public Func<Task<string?>>? PickIconFunc { get; set; }
    public Func<string?, Task<string?>>? PickSelectedIconFunc { get; set; }
    
    // Ikon mata di daftar MASTER SCRIPT: tampil atau tidak di tab BATCH.
    // Nilainya disimpan sebagai "enabled" di scripts.json (key = nama file).
    [ObservableProperty] private bool _isShownInBatch = true;

    // Editing Logic
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _editName = "";
    [ObservableProperty] private string _editShortCode = "";
    [ObservableProperty] private string _editIconKey = "";
    
    // Action: (Name, Code, IconKey)
    public event Action<string, string, string>? OnSaveRequested;

    public StreamGeometry? IconGeometry 
    {
        get
        {
            if (!string.IsNullOrEmpty(IconKey) && Application.Current!.TryGetResource(IconKey, null, out var res) && res is StreamGeometry geom)
                return geom;
            return null; 
        }
    }
    
    public StreamGeometry? EditIconGeometry 
    {
        get
        {
            if (!string.IsNullOrEmpty(EditIconKey) && Application.Current!.TryGetResource(EditIconKey, null, out var res) && res is StreamGeometry geom)
                return geom;
            return null; 
        }
    }

    /// <summary>
    /// Kode untuk pratinjau radial menu (preview). Singkatan auto-jadi kalau
    /// ShortCode kosong (logika sama dengan GenerateShortName di RadialMenuItem),
    /// supaya tombol preview tidak pernah terlihat kosong/transparan.
    /// </summary>
    public string DisplayCode
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(ShortCode))
                return ShortCode;
            return string.IsNullOrWhiteSpace(Name) ? "" : RadialMenuItem.GenerateShortName(Name);
        }
    }

    partial void OnIconKeyChanged(string value) => OnPropertyChanged(nameof(IconGeometry));
    partial void OnEditIconKeyChanged(string value) => OnPropertyChanged(nameof(EditIconGeometry));

    // Preview radial menu harus ikut berubah saat nama/kode edit (DisplayCode)
    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayCode));
    partial void OnShortCodeChanged(string value) => OnPropertyChanged(nameof(DisplayCode));

    [RelayCommand]
    private void ToggleEdit()
    {
        if (IsEditing)
        {
            // Cancel
            IsEditing = false;
        }
        else
        {
            // Start
            EditName = Name;
            EditShortCode = ShortCode;
            EditIconKey = IconKey;
            IsEditing = true;
        }
    }
    
    [RelayCommand]
    private async Task PickIcon()
    {
        if (PickSelectedIconFunc != null || PickIconFunc != null)
        {
            var key = PickSelectedIconFunc != null ? await PickSelectedIconFunc(EditIconKey) : await PickIconFunc!();
            if (key != null) // If null (cancel), do nothing
            {
                EditIconKey = key; // Empty string clears it
            }
        }
    }
    
    [RelayCommand]
    private void SaveRename()
    {
        OnSaveRequested?.Invoke(EditName, EditShortCode, EditIconKey);
        IsEditing = false;
    }
}
