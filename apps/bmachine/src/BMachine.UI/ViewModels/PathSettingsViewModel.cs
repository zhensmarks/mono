using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BMachine.SDK;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia;
using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.Messaging;
using BMachine.UI.Messages;
using BMachine.Core.Platform;
using System.Linq;


namespace BMachine.UI.ViewModels;

public partial class PathSettingsViewModel : ObservableObject
{
    private static string L(string key, string fallback) => BMachine.UI.Services.LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;
    private static string Format(string key, string fallback, params object?[] args) => BMachine.UI.Services.LocalizationRuntime.Current?.Format(key, args) ?? string.Format(BMachine.UI.Services.LocalizationRuntime.Current?.CurrentLanguage ?? System.Globalization.CultureInfo.GetCultureInfo("en-US"), fallback, args);

    private readonly IDatabase _database;
    private readonly INotificationService _notificationService;
    private readonly IPlatformService _platformService;

    public PathSettingsViewModel(IDatabase database, INotificationService notificationService)
    {
        _database = database;
        _notificationService = notificationService;
        _platformService = PlatformServiceFactory.Get();
        LoadPaths();
    }

    // Design-time constructor
    public PathSettingsViewModel()
    {
        _database = null!;
        _notificationService = null!;
    }

    [ObservableProperty] private string _pathFolderReguler = "";
    [ObservableProperty] private string _folderRegulerNotice = "";

    [RelayCommand]
    private async Task SaveFolderReguler()
    {
        var previous = await _database.GetAsync<string>("Batch.FolderReguler.Active") ?? "";
        var path = PathFolderReguler;
        if (string.IsNullOrWhiteSpace(path) || !await Task.Run(() => Services.ForjaRegulerInventory.IsRoot(path)))
        {
            PathFolderReguler = previous;
            FolderRegulerNotice = L("explorermsg.regularRootInvalid", "This is not a Regular Folder root. It must contain month folders; the previous root remains in use.");
            return;
        }
        try
        {
            await _database.SetAsync("Batch.FolderReguler", JsonSerializer.Serialize(new[] { new { path, locked = false } }));
            await _database.SetAsync("Batch.FolderReguler.Month", "");
            await _database.SetAsync("Batch.FolderReguler.Active", path);
            if (await _database.GetAsync<string>("Batch.FolderReguler.Active") != path) throw new System.IO.IOException("Root read-back mismatch");
            WeakReferenceMessenger.Default.Send(new ForjaRootChangedMessage(path));
            FolderRegulerNotice = L("explorermsg.regularRootApplied", "Regular Folder root applied.");
        }
        catch (Exception e) { PathFolderReguler = previous; FolderRegulerNotice = Format("explorermsg.regularRootSaveFailed", "Could not save the setting; some changes may have been saved: {0}", e.Message); }
    }

    [RelayCommand]
    private async Task BrowseFolderReguler()
    {
        var storage = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;
        if (storage == null) return;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L("explorermsg.regularRootPickerTitle", "Choose the Regular Folder root"), AllowMultiple = false });
        if (folders.Count == 0) return;
        PathFolderReguler = folders[0].Path.LocalPath;
        await SaveFolderReguler();
    }

    [ObservableProperty] private string _pathProfesi = "";
    [ObservableProperty] private string _pathProfesi8R = "";
    [ObservableProperty] private string _pathSporty = "";
    [ObservableProperty] private string _pathManasik10RP = "";
    [ObservableProperty] private string _pathManasik8R = "";
    [ObservableProperty] private string _pathPasFoto = "";
    [ObservableProperty] private string _pathWisuda10RP = "";
    [ObservableProperty] private string _pathWisuda8R = "";
    [ObservableProperty] private string _pathOkeBase = "";
    [ObservableProperty] private string _pathPhotoshop = "";
    [ObservableProperty] private string _pathLocalOutput = "";
    [ObservableProperty] private string _offlineStoragePath = "";

    // Auto-save when user manually types into a TextBox (TwoWay binding)
    partial void OnPathLocalOutputChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.LocalOutput", value); }
    partial void OnPathOkeBaseChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.OkeBase", value); }
    partial void OnPathPhotoshopChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.PhotoshopPath", value); }
    partial void OnPathProfesiChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.Profesi", value); }
    partial void OnPathProfesi8RChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.Profesi8R", value); }
    partial void OnPathSportyChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.Sporty", value); }
    partial void OnPathManasik10RPChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.Manasik10RP", value); }
    partial void OnPathManasik8RChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.Manasik8R", value); }
    partial void OnPathPasFotoChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.PasFoto", value); }
    partial void OnPathWisuda10RPChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.Wisuda10RP", value); }
    partial void OnPathWisuda8RChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Master.Wisuda8R", value); }
    partial void OnOfflineStoragePathChanged(string value) { if (!_isLoadingPaths) _ = PersistPathAsync("Configs.Storage.OfflinePath", value); }

    private async Task PersistPathAsync(string key, string value)
    {
        if (_database == null) return;
        await _database.SetAsync(key, value ?? "");
        WeakReferenceMessenger.Default.Send(new MasterPathsChangedMessage());
    }
    
    [ObservableProperty]
    private ObservableCollection<EditablePathItem> _additionalMasterPaths = new();

    [ObservableProperty]
    private ObservableCollection<EditablePathItem> _additionalPhotoshopPaths = new();

    private bool _isLoadingPaths;

    private async void LoadPaths()
    {
        if (_database == null) return;
        _isLoadingPaths = true;
        try
        {
        PathFolderReguler = await _database.GetAsync<string>("Batch.FolderReguler.Active") ?? "";
        PathProfesi = await _database.GetAsync<string>("Configs.Master.Profesi") ?? "";
        PathProfesi8R = await _database.GetAsync<string>("Configs.Master.Profesi8R") ?? "";
        PathSporty = await _database.GetAsync<string>("Configs.Master.Sporty") ?? "";
        PathManasik10RP = await _database.GetAsync<string>("Configs.Master.Manasik10RP") ?? "";
        PathManasik8R = await _database.GetAsync<string>("Configs.Master.Manasik8R") ?? "";
        PathPasFoto = await _database.GetAsync<string>("Configs.Master.PasFoto") ?? "";
        PathWisuda10RP = await _database.GetAsync<string>("Configs.Master.Wisuda10RP") ?? "";
        PathWisuda8R = await _database.GetAsync<string>("Configs.Master.Wisuda8R") ?? "";
        PathOkeBase = await _database.GetAsync<string>("Configs.Master.OkeBase") ?? "";
        PathLocalOutput = await _database.GetAsync<string>("Configs.Master.LocalOutput") ?? "";

        PathPhotoshop = await _database.GetAsync<string>("Configs.Master.PhotoshopPath") ?? "";

        // Default to Downloads/BMachine_Attachments if empty
        var defaultStorage = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "Downloads", "BMachine_Attachments");
        OfflineStoragePath = await _database.GetAsync<string>("Configs.Storage.OfflinePath") ?? defaultStorage;

        // Load Additional Paths
        var jsonPaths = await _database.GetAsync<string>("Configs.Master.AdditionalPaths");
        if (!string.IsNullOrEmpty(jsonPaths))
        {
            var entries = EditablePathItem.ParseStoredEntries(jsonPaths);
            AdditionalMasterPaths = new ObservableCollection<EditablePathItem>(
                entries.Select(e => new EditablePathItem(e.Path, e.Name) { Color = e.Color, Icon = e.Icon }));
            foreach (var item in AdditionalMasterPaths)
            {
                item.PropertyChanged += async (s, e) =>
                {
                    if (e.PropertyName != nameof(EditablePathItem.IsEditingPath))
                        await SaveAdditionalPaths();
                };
            }
        }

        // Load Additional Photoshop Paths
        var jsonPsPaths = await _database.GetAsync<string>("Configs.Master.PhotoshopPaths");
        if (!string.IsNullOrEmpty(jsonPsPaths))
        {
            var entries = EditablePathItem.ParseStoredPaths(jsonPsPaths);
            AdditionalPhotoshopPaths = new ObservableCollection<EditablePathItem>(entries.Select(e => new EditablePathItem(e.Path, e.Name)));
            foreach (var item in AdditionalPhotoshopPaths)
            {
                item.PropertyChanged += async (s, e) =>
                {
                    if (e.PropertyName != nameof(EditablePathItem.IsEditingPath))
                        await SaveAdditionalPhotoshopPaths();
                };
            }
        }
        
        // Notify any listeners
        WeakReferenceMessenger.Default.Send(new MasterPathsChangedMessage());
        }
        finally { _isLoadingPaths = false; }
    }
    
    [RelayCommand]
    private async Task AddMasterPath()
    {
         var storageProvider = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;
         if (storageProvider == null) return;
         
         var result = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
         {
             Title = L("explorermsg.selectAdditionalMasterFolder", "Select an additional master folder"),
             AllowMultiple = false
         });
         
         if (result != null && result.Count > 0)
         {
             var path = result[0].Path.LocalPath;
             if (!AdditionalMasterPaths.Any(p => p.Path == path))
             {
                 var newItem = new EditablePathItem(path);
                 newItem.PropertyChanged += async (s, e) =>
                 {
                     if (e.PropertyName != nameof(EditablePathItem.IsEditingPath))
                         await SaveAdditionalPaths();
                 };
                 AdditionalMasterPaths.Add(newItem);
                 await SaveAdditionalPaths();
             }
         }
    }

    [RelayCommand]
    private async Task RemoveMasterPath(EditablePathItem item)
    {
        if (item != null && AdditionalMasterPaths.Contains(item))
        {
            AdditionalMasterPaths.Remove(item);
            await SaveAdditionalPaths();
        }
    }

    [RelayCommand]
    private async Task MoveMasterPathUp(EditablePathItem item)
    {
        if (item == null) return;
        int index = AdditionalMasterPaths.IndexOf(item);
        if (index > 0)
        {
            AdditionalMasterPaths.Move(index, index - 1);
            await SaveAdditionalPaths();
        }
    }

    [RelayCommand]
    private async Task MoveMasterPathDown(EditablePathItem item)
    {
        if (item == null) return;
        int index = AdditionalMasterPaths.IndexOf(item);
        if (index >= 0 && index < AdditionalMasterPaths.Count - 1)
        {
            AdditionalMasterPaths.Move(index, index + 1);
            await SaveAdditionalPaths();
        }
    }

    public async Task MoveAdditionalMasterPathAsync(EditablePathItem item, int newIndex)
    {
        var oldIndex = AdditionalMasterPaths.IndexOf(item);
        if (oldIndex < 0 || newIndex < 0 || newIndex >= AdditionalMasterPaths.Count || oldIndex == newIndex)
            return;

        AdditionalMasterPaths.Move(oldIndex, newIndex);
        await SaveAdditionalPaths();
    }

    [RelayCommand]
    private async Task BrowseEditMasterPath(EditablePathItem item)
    {
        if (item == null) return;
        var storageProvider = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;
        if (storageProvider == null) return;
         
        var result = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = L("explorermsg.selectFolder", "Select a folder"),
            AllowMultiple = false
        });
         
        if (result != null && result.Count > 0)
        {
            var oldAutoName = EditablePathItem.GetFolderName(item.Path);
            var newPath = result[0].Path.LocalPath;
            item.Path = newPath;
            if (string.IsNullOrWhiteSpace(item.Name) || item.Name == oldAutoName)
            {
                item.Name = EditablePathItem.GetFolderName(newPath);
            }
            await SaveAdditionalPaths();
        }
    }

    private async Task SaveAdditionalPaths()
    {
        if (_database == null) return;
        var entries = AdditionalMasterPaths.Select(x => new StoredPathEntry
        {
            Path = x.Path,
            Name = !string.IsNullOrWhiteSpace(x.Name) ? x.Name : x.AutoDetectedName,
            Color = x.Color,
            Icon = x.Icon
        }).ToArray();
        var json = JsonSerializer.Serialize(entries);
        await _database.SetAsync("Configs.Master.AdditionalPaths", json);
        
        // Notify listeners (Dashboard/BatchVM) to reload
        WeakReferenceMessenger.Default.Send(new MasterPathsChangedMessage());
    }

    [RelayCommand]
    private async Task AddPhotoshopPath()
    {
         var storageProvider = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;
         if (storageProvider == null) return;
         
         var result = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
         {
             Title = L("explorermsg.selectAdditionalPhotoshopFolder", "Select an additional Photoshop folder"),
             AllowMultiple = false
         });
         
         if (result != null && result.Count > 0)
         {
             var path = result[0].Path.LocalPath;
             if (!AdditionalPhotoshopPaths.Any(p => p.Path == path))
             {
                 var newItem = new EditablePathItem(path);
                 newItem.PropertyChanged += async (s, e) =>
                 {
                     if (e.PropertyName != nameof(EditablePathItem.IsEditingPath))
                         await SaveAdditionalPhotoshopPaths();
                 };
                 AdditionalPhotoshopPaths.Add(newItem);
                 await SaveAdditionalPhotoshopPaths();
             }
         }
    }

    [RelayCommand]
    private async Task RemovePhotoshopPath(EditablePathItem item)
    {
        if (item != null && AdditionalPhotoshopPaths.Contains(item))
        {
            AdditionalPhotoshopPaths.Remove(item);
            await SaveAdditionalPhotoshopPaths();
        }
    }

    [RelayCommand]
    private async Task MovePhotoshopPathUp(EditablePathItem item)
    {
        if (item == null) return;
        int index = AdditionalPhotoshopPaths.IndexOf(item);
        if (index > 0)
        {
            AdditionalPhotoshopPaths.Move(index, index - 1);
            await SaveAdditionalPhotoshopPaths();
        }
    }

    [RelayCommand]
    private async Task MovePhotoshopPathDown(EditablePathItem item)
    {
        if (item == null) return;
        int index = AdditionalPhotoshopPaths.IndexOf(item);
        if (index >= 0 && index < AdditionalPhotoshopPaths.Count - 1)
        {
            AdditionalPhotoshopPaths.Move(index, index + 1);
            await SaveAdditionalPhotoshopPaths();
        }
    }

    [RelayCommand]
    private async Task BrowseEditPhotoshopPath(EditablePathItem item)
    {
        if (item == null) return;
        var storageProvider = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;
        if (storageProvider == null) return;
         
        var result = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = L("explorermsg.selectFolder", "Select a folder"),
            AllowMultiple = false
        });
         
        if (result != null && result.Count > 0)
        {
            var oldAutoName = EditablePathItem.GetFolderName(item.Path);
            var newPath = result[0].Path.LocalPath;
            item.Path = newPath;
            if (string.IsNullOrWhiteSpace(item.Name) || item.Name == oldAutoName)
            {
                item.Name = EditablePathItem.GetFolderName(newPath);
            }
            await SaveAdditionalPhotoshopPaths();
        }
    }

    private async Task SaveAdditionalPhotoshopPaths()
    {
        if (_database == null) return;
        var entries = AdditionalPhotoshopPaths.Select(x => new StoredPathEntry
        {
            Path = x.Path,
            Name = !string.IsNullOrWhiteSpace(x.Name) ? x.Name : x.AutoDetectedName
        }).ToArray();
        var json = JsonSerializer.Serialize(entries);
        await _database.SetAsync("Configs.Master.PhotoshopPaths", json);
        
        WeakReferenceMessenger.Default.Send(new MasterPathsChangedMessage());
    }
    
    [RelayCommand]
    private async Task BrowseFile(string type)
    {
         var storageProvider = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;
         if (storageProvider == null) return;
         string selectedPath = null;

         if (OperatingSystem.IsMacOS() && type == "Photoshop")
         {
             var result = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
             {
                 Title = Format("explorermsg.selectAppBundleFor", "Select an app bundle for {0}", type),
                 AllowMultiple = false
             });
             
             if (result != null && result.Count > 0)
             {
                 selectedPath = result[0].Path.LocalPath;
                 
                 // Auto-correct if user selected the parent folder instead of the .app bundle
                 if (!selectedPath.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                 {
                     var appBundles = System.IO.Directory.GetDirectories(selectedPath, "*.app");
                     if (appBundles.Length > 0)
                     {
                         // Pick the first .app bundle found inside the selected folder
                         // Ideally "Adobe Photoshop 202x.app"
                         selectedPath = appBundles.FirstOrDefault(p => p.Contains("Photoshop")) ?? appBundles[0];
                     }
                 }
             }
         }
         else
         {
             var result = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
             {
                 Title = Format("explorermsg.selectExecutableFor", "Select an executable for {0}", type),
                 AllowMultiple = false,
                 FileTypeFilter = new[] 
                 { 
                     new FilePickerFileType(L("explorermsg.executables", "Executables")) 
                     { 
                         Patterns = new[] { "*.exe", "*.app", "*.sh", "*.py" },
                         AppleUniformTypeIdentifiers = new[] { "com.apple.application-bundle", "public.executable" }
                     },
                     new FilePickerFileType(L("explorermsg.allFiles", "All files")) { Patterns = new[] { "*" } } 
                 }
             });
             
             if (result != null && result.Count > 0)
             {
                 selectedPath = result[0].Path.LocalPath;
             }
         }
         
         if (!string.IsNullOrEmpty(selectedPath))
         {
             if (type == "Photoshop")
             {
                 PathPhotoshop = selectedPath;
                 await _database.SetAsync("Configs.Master.PhotoshopPath", selectedPath);
             }
             _notificationService?.ShowSuccess(Format("explorermsg.pathUpdated", "{0} path updated.", type));
         }
    }

    [RelayCommand]
    private void FixPhotoshopWarning()
    {
        var result = _platformService.SilencePhotoshopWarnings(PathPhotoshop);
        _notificationService?.ShowSuccess(result);
    }

    [RelayCommand]
    private async Task BrowsePath(string key)
    {
        var storageProvider = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;
        if (storageProvider == null) return;

        var result = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = L("explorermsg.selectFolder", "Select a folder"),
            AllowMultiple = false
        });

        if (result == null || result.Count == 0) return;
        var buffer = result[0].Path.LocalPath;
        if (string.IsNullOrEmpty(buffer)) return;

        if (key == "Manasik10RP")
        {
            PathManasik10RP = buffer;
            await _database.SetAsync("Configs.Master.Manasik10RP", buffer);
        }
        else if (key == "Manasik8R")
        {
            PathManasik8R = buffer;
            await _database.SetAsync("Configs.Master.Manasik8R", buffer);
        }
        else if (key == "Wisuda10RP")
        {
            PathWisuda10RP = buffer;
            await _database.SetAsync("Configs.Master.Wisuda10RP", buffer);
        }
        else if (key == "Wisuda8R")
        {
            PathWisuda8R = buffer;
            await _database.SetAsync("Configs.Master.Wisuda8R", buffer);
        }
        else if (key == "Profesi")
        {
            PathProfesi = buffer;
            await _database.SetAsync("Configs.Master.Profesi", buffer);
        }
        else if (key == "Profesi8R")
        {
            PathProfesi8R = buffer;
            await _database.SetAsync("Configs.Master.Profesi8R", buffer);
        }
        else if (key == "Sporty")
        {
            PathSporty = buffer;
            await _database.SetAsync("Configs.Master.Sporty", buffer);
        }
        else if (key == "PasFoto")
        {
            PathPasFoto = buffer;
            await _database.SetAsync("Configs.Master.PasFoto", buffer);
        }
        else if (key == "OkeBase")
        {
            PathOkeBase = buffer;
            await _database.SetAsync("Configs.Master.OkeBase", buffer);
        }
        else if (key == "LocalOutput")
        {
            PathLocalOutput = buffer;
            await _database.SetAsync("Configs.Master.LocalOutput", buffer);
        }
        else if (key == "OfflineStorage")
        {
            OfflineStoragePath = buffer;
            await _database.SetAsync("Configs.Storage.OfflinePath", buffer);
        }

        // Notify listeners to reload paths
        WeakReferenceMessenger.Default.Send(new MasterPathsChangedMessage());
    }

    // Called by TextBox when user manually edits a path field
    [RelayCommand]
    private async Task SaveManualPath(string key)
    {
        string buffer = key switch
        {
            "Manasik10RP"    => PathManasik10RP,
            "Manasik8R"      => PathManasik8R,
            "Wisuda10RP"     => PathWisuda10RP,
            "Wisuda8R"       => PathWisuda8R,
            "Profesi"        => PathProfesi,
            "Profesi8R"      => PathProfesi8R,
            "Sporty"         => PathSporty,
            "PasFoto"        => PathPasFoto,
            "OkeBase"        => PathOkeBase,
            "LocalOutput"    => PathLocalOutput,
            "OfflineStorage" => OfflineStoragePath,
            _                => ""
        };

        string dbKey = key switch
        {
            "Manasik10RP"    => "Configs.Master.Manasik10RP",
            "Manasik8R"      => "Configs.Master.Manasik8R",
            "Wisuda10RP"     => "Configs.Master.Wisuda10RP",
            "Wisuda8R"       => "Configs.Master.Wisuda8R",
            "Profesi"        => "Configs.Master.Profesi",
            "Profesi8R"      => "Configs.Master.Profesi8R",
            "Sporty"         => "Configs.Master.Sporty",
            "PasFoto"        => "Configs.Master.PasFoto",
            "OkeBase"        => "Configs.Master.OkeBase",
            "LocalOutput"    => "Configs.Master.LocalOutput",
            "OfflineStorage" => "Configs.Storage.OfflinePath",
            _                => ""
        };

        if (!string.IsNullOrEmpty(dbKey))
        {
            await _database.SetAsync(dbKey, buffer);
            WeakReferenceMessenger.Default.Send(new MasterPathsChangedMessage());
        }
    }
}
