using CommunityToolkit.Mvvm.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Globalization;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using BMachine.SDK;
using CommunityToolkit.Mvvm.Messaging;
using BMachine.UI.Messages;
using BMachine.UI.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

/// <summary>
/// ViewModel for the Batch Master feature - manages source folders and output paths for batch processing.
/// </summary>
    public partial class BatchViewModel : ObservableObject, IRecipient<FolderDeletedMessage>, IRecipient<OpenMasterBrowserMessage>, IRecipient<MasterPathsChangedMessage>, IRecipient<BatchAddFoldersMessage>, IRecipient<MasterBrowserSyncFromExplorerMessage>
    {
        private static string WorkflowText(string key, string fallback, params object[] args)
        {
            var language = LocalizationRuntime.Current;
            var text = language?.GetString(key, fallback) ?? fallback;
            if (args.Length == 0) return text;
            return string.Format(language?.CurrentLanguage ?? CultureInfo.GetCultureInfo("en-US"), text, args);
        }

        // Count-specific copy uses WorkflowPluralFormat so one/other wording stays locale-aware.
        private static string WorkflowCountText(string key, long count, string oneFallback, string otherFallback)
        {
            var language = LocalizationRuntime.Current;
            if (language is not null) return language.FormatCount(key, count);
            var fallback = count == 1 ? oneFallback : otherFallback;
            return string.Format(CultureInfo.GetCultureInfo("en-US"), fallback, count);
        }

        private static string WorkflowPluralFormat(string key, long count, string oneFallback, string otherFallback, params object[] args)
        {
            var language = LocalizationRuntime.Current;
            var category = language?.CurrentLanguage.Name == "id-ID" ? "other" : count == 1 ? "one" : "other";
            var localizedKey = $"{key}.{category}";
            var fallback = count == 1 ? oneFallback : otherFallback;
            if (language is not null) return language.Format(localizedKey, args);
            return string.Format(CultureInfo.GetCultureInfo("en-US"), fallback, args);
        }

        private readonly IDatabase? _database;
        private readonly Services.IProcessLogService? _logService;
        private readonly BMachine.Core.Platform.IPlatformService _platformService;

        /// <summary>
        /// Collection of source folder items dropped by the user.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasFolders))]
        [NotifyPropertyChangedFor(nameof(ShowDropZone))]
        private ObservableCollection<BatchFolderRoot> _sourceFolders = new();
        
        // Store current process to kill it later
        private Process? _currentProcess;
    
        public BatchViewModel(IDatabase? database, Services.IProcessLogService? logService, BMachine.Core.Platform.IPlatformService? platformService = null)
        {
            _database = database;
            _logService = logService;
            _platformService = platformService ?? BMachine.Core.Platform.PlatformServiceFactory.Get();
            if (database != null) Regular = new ForjaRegulerViewModel(database, this);

            // Initial doc tab + keep the event subscribed for lifetime.
            // Tab pertama langsung ditandai aktif: chip 1 harus ter-highlight
            // walau panel DOC cuma punya satu tab.
            var initialDocTab = new DocTabItem { IsActive = true };
            DocTabs.Add(initialDocTab);
            _loadedDocTab = initialDocTab;
            ActiveDocTab = initialDocTab;
            DocTabs.CollectionChanged += (s, e) => OnDocTabsCollectionChanged(e);

            // Tab TONE (adjustment layer Photoshop) - simpan > kirim ulang.
            ToneTabs.Add(new ToneTabItem { Title = "Tone" });
            ActiveToneTab = ToneTabs[0];
            ToneTabs.CollectionChanged += (s, e) => OnToneTabsCollectionChanged();
            _ = LoadToneDataAsync();

            // Register for Stop Message
            WeakReferenceMessenger.Default.Register<StopProcessMessage>(this, (r, m) =>
            {
                if (m.Value) KillProcess();
            });
    
            // Register for Script Order Updates
            WeakReferenceMessenger.Default.Register<ScriptOrderChangedMessage>(this, (r, m) =>
            {
                _ = LoadScriptsAsync();
            });

            // Register for Folder Deleted Message
            WeakReferenceMessenger.Default.Register<FolderDeletedMessage>(this);
    
            _ = LoadOutputBasePathAsync();
            _ = LoadDocDataAsync();
            _ = LoadFolderTemplatesAsync();
            
            // Ensure HasFolders updates when items are added/removed
            SourceFolders.CollectionChanged += (s, e) =>
            {
                if (e.NewItems is not null)
                {
                    foreach (var r in e.NewItems)
                    {
                        if (r is BatchFolderRoot root) HookRootForTree(root);
                    }
                }
                OnPropertyChanged(nameof(HasFolders));
                OnPropertyChanged(nameof(ShowDropZone));
                UpdateRootRowVisibility();
            };
    


            // Register Master Browser Messages
            WeakReferenceMessenger.Default.Register<OpenMasterBrowserMessage>(this);
            WeakReferenceMessenger.Default.Register<MasterPathsChangedMessage>(this);
            WeakReferenceMessenger.Default.Register<BatchAddFoldersMessage>(this);
            WeakReferenceMessenger.Default.Register<MasterBrowserSyncFromExplorerMessage>(this);

                        // Radial menu submenu: daftar tab DOC + penulisan doc_info.json per tab.
                        // Guard HasReceivedResponse supaya BatchViewModel ganda (dashboard
                        // dibuat ulang) tidak bikin Reply() dobel.
                        WeakReferenceMessenger.Default.Register<GetDocTabsRequestMessage>(this, (r, m) =>
                        {
                            if (m.HasReceivedResponse) return;
                            m.Reply(BuildDocTabSnapshots());
                        });
                        WeakReferenceMessenger.Default.Register<PrepareDocSendRequestMessage>(this, (r, m) =>
                        {
                            if (m.HasReceivedResponse) return;
                            m.Reply(PrepareDocSend(m.TabId));
                        });
                    }

        public void Receive(MasterBrowserSyncFromExplorerMessage message)
        {
            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                AddFolderAndSelect(message.FolderPath);
            });
        }

        public void Receive(OpenMasterBrowserMessage message)
        {
            // Activating this will trigger OnSelectedBatchItemChanged
            SelectedBatchItem = message.TargetNode;
        }

        /// <summary>Keep the Master browser target aligned with the source/output row that was clicked.</summary>
        public void SelectBatchItemFromTree(object? item, bool isOutputSide)
        {
            SelectedBatchItem = item;
            if (isOutputSide && item is BatchFolderRoot root)
            {
                MasterBrowserTargetPath = root.OutputPath;
                MasterBrowserTargetName = string.IsNullOrWhiteSpace(root.OutputPath)
                    ? root.OutputHeader
                    : Path.GetFileName(Path.TrimEndingDirectorySeparator(root.OutputPath));
                _currentTargetNode = root.OutputRoot;
            }
        }

        public void Receive(MasterPathsChangedMessage message)
        {
            // Reload master files if browser is open, or if we are in Master/Photoshop mode
            if (IsMasterBrowserOpenLeft || IsMasterBrowserOpenRight || IsMasterVisible || IsPhotoshopVisible)
            {
                _ = LoadMasterNodes();
                _ = LoadPhotoshopNodes();
            }
        }

        public void Receive(FolderDeletedMessage message)
        {
            // Simple approach: Refresh all roots to reflect changes
            // Since we deleted a folder, the tree needs to be rebuilt or the item removed.
            // If the deleted item was a Root, we remove it.
            // If it was a child, Refreshing the root should clear it.
            
            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
            {
                // Check if the deleted item is one of the roots
                var rootMatch = SourceFolders.FirstOrDefault(x => x.SourcePath == message.Value.FullPath);
                if (rootMatch != null)
                {
                    SourceFolders.Remove(rootMatch);
                    UpdateRootRowVisibility();
                }
                else
                {
                    // It's a subfolder, so we refresh all roots
                    Refresh();
                }
            });
        }

        public void Receive(BatchAddFoldersMessage message)
        {
            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () => 
            {
                AddFolders(message.Value);
                
                if (!string.IsNullOrEmpty(message.ScriptToSelect))
                {
                    // Try to find and select the script
                    var script = MasterScriptOptions.FirstOrDefault(x => x.OriginalName != null && x.OriginalName.Equals(message.ScriptToSelect, StringComparison.OrdinalIgnoreCase));
                    if (script != null)
                    {
                        SelectedMasterScript = script.Path;
                        SelectedMasterOption = script;
                        SelectedActivityMode = 0; // Switch to Console view to show log output
                        await ExecuteMaster(); // Auto-execute
                    }
                }
            });
        }

    private void KillProcess()
    {
        try 
        {
            if (_currentProcess != null && !_currentProcess.HasExited)
            {
                _currentProcess.Kill(true); // Kill process tree (wrapper + python)
                _logService?.AddLog("[WARNING] Proses dihentikan oleh User.");
                _currentProcess = null;
            }
            IsProcessing = false;
        }
        catch (Exception ex)
        {
             System.Diagnostics.Debug.WriteLine($"Error killing process: {ex.Message}");
        }
    }

    /// <summary>
    /// Output base path from Settings (Configs.Master.LocalOutput).
    /// </summary>
    [ObservableProperty]
    private string _outputBasePath = "";

    /// <summary>
    /// Whether there are folders in the list.
    /// </summary>
    public bool HasFolders => SourceFolders.Count > 0;

    /// <summary>
    /// Whether to show the drop zone (inverse of HasFolders).
    /// </summary>
    public bool ShowDropZone => !HasFolders;

    /// <summary>
    /// Add folders from drag-drop operation.
    /// </summary>
    public void AddFolders(string[] paths)
    {
        // 1. Dispose existing items to clean up watchers
        if (SourceFolders != null)
        {
            foreach (var item in SourceFolders)
            {
                try { item.Dispose(); } catch {}
            }
        }

        // 2. Create new list safely
        var newCollection = new ObservableCollection<BatchFolderRoot>();

        foreach (var path in paths)
        {
            try 
            {
                var effectivePath = path;
                if (effectivePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    var target = ResolveShortcutTarget(effectivePath);
                    if (!string.IsNullOrEmpty(target) && Directory.Exists(target))
                    {
                        effectivePath = target;
                    }
                    else
                    {
                        continue; // Invalid shortcut or not a directory
                    }
                }

                if (Directory.Exists(effectivePath))
                {
                    // Ensure path doesn't have trailing slash for consistent name extraction
                    effectivePath = effectivePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    var folderName = Path.GetFileName(effectivePath);
                    
                    // Smart Path Prediction
                    var relativePath = GetRelativePathFromMonth(effectivePath);
                    
                    // If folder is "PILIHAN", we point Output to its parent (Project Folder)
                    if (Services.ForjaRegulerInventory.IsPilihanName(folderName))
                    {
                        relativePath = relativePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        relativePath = Path.GetDirectoryName(relativePath) ?? relativePath;
                    }

                    var outputPath = string.IsNullOrEmpty(OutputBasePath) 
                        ? "" 
                        : Path.Combine(OutputBasePath, relativePath);

                    var parentName = new DirectoryInfo(effectivePath).Parent?.Name ?? "";
                    string displayName; 
                    string outputHeader; 
                    
                    if (Services.ForjaRegulerInventory.IsPilihanName(folderName))
                    {
                        // Label source = label output (tanpa prefix "...\") agar sejajar dengan kolom OUTPUT
                        displayName = parentName;
                        outputHeader = parentName;
                    }
                    else
                    {
                        displayName = folderName;
                        outputHeader = folderName;
                    }

                    var item = new BatchFolderRoot
                    {
                        SourcePath = effectivePath,
                        FolderName = folderName,
                        DisplayName = displayName, 
                        OutputHeader = outputHeader,
                        OutputPath = outputPath,
                    };
                    
                    // Populate Source Root
                    item.RefreshSource();

                    // Populate Output Root
                    item.SetupOutputWatcher();

                    newCollection.Add(item);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error processing path {path}: {ex.Message}");
            }
        }

        // 3. Atomic Assignment on UI Thread
        SourceFolders = newCollection;

        Regular?.SynchronizeBatchSource(newCollection.FirstOrDefault());

        // Koleksi baru = subscription CollectionChanged lama hilang, jadi update manual.
        _hookedRoots.Clear();
        foreach (var root in newCollection) HookRootForTree(root);

        if (SelectedBatchItem is not BatchFolderRoot current || !newCollection.Contains(current))
        {
            SelectedBatchItem = newCollection.FirstOrDefault();
        }

        OnPropertyChanged(nameof(SourceFolders));
        OnPropertyChanged(nameof(HasFolders));
        OnPropertyChanged(nameof(ShowDropZone));
        UpdateRootRowVisibility();
    }

    private void AddFolderAndSelect(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        
        var effectivePath = path;
        if (effectivePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var target = ResolveShortcutTarget(effectivePath);
            if (!string.IsNullOrEmpty(target) && Directory.Exists(target))
            {
                effectivePath = target;
            }
            else
            {
                return; // Invalid shortcut or not a directory
            }
        }

        if (!Directory.Exists(effectivePath)) return;
        
        effectivePath = effectivePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var folderName = Path.GetFileName(effectivePath);
        var relativePath = GetRelativePathFromMonth(effectivePath);
        if (Services.ForjaRegulerInventory.IsPilihanName(folderName))
        {
            relativePath = relativePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            relativePath = Path.GetDirectoryName(relativePath) ?? relativePath;
        }
        var outputPath = string.IsNullOrEmpty(OutputBasePath) ? "" : Path.Combine(OutputBasePath, relativePath);
        var parentName = new DirectoryInfo(effectivePath).Parent?.Name ?? "";
        string displayName, outputHeader;
        if (Services.ForjaRegulerInventory.IsPilihanName(folderName))
        {
            // Label source = label output (tanpa prefix "...\") agar sejajar dengan kolom OUTPUT
            displayName = parentName;
            outputHeader = parentName;
        }
        else
        {
            displayName = folderName;
            outputHeader = folderName;
        }
        var item = new BatchFolderRoot
        {
            SourcePath = effectivePath,
            FolderName = folderName,
            DisplayName = displayName,
            OutputHeader = outputHeader,
            OutputPath = outputPath,
        };
        item.RefreshSource();
        item.SetupOutputWatcher();
        SourceFolders.Add(item);
        SelectedBatchItem = item;
        UpdateRootRowVisibility();
        SelectedActivityMode = 1;
        _ = LoadMasterNodes();
    }

    /// <summary>
    /// Refresh output folders - check if they exist after script execution.
    /// </summary>
    /// <summary>
    /// Refresh source and output folders.
    /// </summary>
    [RelayCommand]
    private void Refresh()
    {
        foreach (var item in SourceFolders)
        {
            item.RefreshSource();
            item.RefreshOutput();
        }
    }

    [RelayCommand]
    private Task RefreshMaster() => LoadMasterNodes(MasterSearchText);

    /// <summary>
    /// Mimics the 'get_relative_path_from_month' logic from Python scripts.
    /// Scans up the directory tree for a pattern like "02 AGUSTUS 2025".
    /// </summary>
    private string GetRelativePathFromMonth(string path)
    {
        try
        {
            var dir = new DirectoryInfo(path);
            var parts = new System.Collections.Generic.List<string>();
            var current = dir;
            bool monthFound = false;

            // Regex for "DD MONTH YYYY" (e.g., 02 AGUSTUS 2025)
            // Python: ^\d{2}\s+\w+\s+\d{4}$
            var regex = new System.Text.RegularExpressions.Regex(@"^\d{2}\s+\w+\s+\d{4}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            // Walk up to find the month folder
            // We walk up at most 5 levels to avoid infinite loops or going too far
            var temp = dir;
            for (int i = 0; i < 5; i++)
            {
                if (temp == null) break;
                if (regex.IsMatch(temp.Name))
                {
                    monthFound = true;
                    // Found the root.
                    // Now we need the relative path from this Month folder (inclusive) down to 'path'
                     // Actually, the script includes the month folder itself in the structure.
                     // The logic is: OutputBase + Month/Sub/Target
                     break;
                }
                temp = temp.Parent;
            }

            if (monthFound && temp != null)
            {
                // Calculate relative path from temp (Month Folder) to dir (Source)
                // We want: MonthFolder\Sub\Source
                return Path.GetRelativePath(temp.Parent!.FullName, path);
            }
        }
        catch { }

        // Fallback: Just use the folder name (or mimic script parent fallback if strict)
        // Script fallback: os.path.basename(os.path.dirname(pilihan_path)) -> strict parent name?
        // Let's stick to FolderName for safety to avoid dumping into root.
        return Path.GetFileName(path);
    }

    /// <summary>
    /// Clear all folders and return to drop zone state.
    /// </summary>
    [RelayCommand]
    private void Clear()
    {
        foreach (var root in SourceFolders) root.Dispose();
        SourceFolders.Clear();
        Regular?.SynchronizeBatchSource(null);
        UpdateRootRowVisibility();
        OnPropertyChanged(nameof(HasFolders));
        OnPropertyChanged(nameof(ShowDropZone));
    }

    /// <summary>
    /// Remove a specific folder item.
    /// </summary>
    [RelayCommand]
    private void RemoveFolder(BatchFolderRoot item)
    {
        if (SourceFolders.Contains(item))
        {
            SourceFolders.Remove(item);
            UpdateRootRowVisibility();
            OnPropertyChanged(nameof(HasFolders));
            OnPropertyChanged(nameof(ShowDropZone));
        }
    }

    /// <summary>
    /// Get the first output path for script execution.
    /// </summary>
    public string? GetFirstOutputPath() => SourceFolders.FirstOrDefault()?.OutputPath;

    // --- MASTER FILE BROWSER LOGIC ---

    [ObservableProperty] private bool _isMasterBrowserOpenLeft;
    [ObservableProperty] private bool _isMasterBrowserOpenRight;
    [ObservableProperty] private string _masterBrowserTargetName = "";
    [ObservableProperty] private string _masterBrowserTargetPath = "";
    [ObservableProperty] private string _masterSearchText = "";
    [ObservableProperty] private ObservableCollection<MasterNode> _masterNodes = new(); 
    // Flat list of every leaf PSD/PSB file across all master roots, used by the
    // 2-column thumbnail grid in the Log Panel MASTER tab.
    [ObservableProperty] private ObservableCollection<MasterNode> _masterThumbnailNodes = new();
    [ObservableProperty] private ObservableCollection<MasterNode> _photoshopNodes = new();

    // Side Panel Modes
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(IsConsoleVisible))]
    [NotifyPropertyChangedFor(nameof(IsMasterVisible))]
    [NotifyPropertyChangedFor(nameof(IsPhotoshopVisible))]
    [NotifyPropertyChangedFor(nameof(IsDocVisible))]
    [NotifyPropertyChangedFor(nameof(IsDocVisibleInline))]
    [NotifyPropertyChangedFor(nameof(IsToneVisible))]
    [NotifyPropertyChangedFor(nameof(IsSearchVisible))]
    [NotifyPropertyChangedFor(nameof(IsStatusVisible))]
    private int _selectedActivityMode = 0; // 0=Console, 1=Master, 2=Photoshop, 3=Doc, 4=Tone

    public bool IsConsoleVisible => SelectedActivityMode == 0;
    public bool IsMasterVisible => SelectedActivityMode == 1;
    public bool IsPhotoshopVisible => SelectedActivityMode == 2;
    public bool IsDocVisible => DocPanelStatePolicy.IsVisibleInPanel(SelectedActivityMode, IsDocFloating);
    public bool IsDocVisibleInline => IsDocVisible;
    /// <summary>Mode 4 = tab TONE (adjustment layer Photoshop).</summary>
    public bool IsToneVisible => SelectedActivityMode == DocPanelStatePolicy.ToneActivityMode && !IsToneFloating;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsToneVisible))]
    private bool _isToneFloating;

    [ObservableProperty]
    private bool _isBatchFloating;

    private int _lastNonDocActivityMode;
    private int? _activityModeToRestoreAfterFloatingDoc;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDocVisible))]
    [NotifyPropertyChangedFor(nameof(IsDocVisibleInline))]
    private bool _isDocFloating;

    [RelayCommand]
    private void ToggleDocFloating()
    {
        var next = DocPanelStatePolicy.ToggleFloating(
            IsDocFloating,
            SelectedActivityMode,
            _lastNonDocActivityMode,
            _activityModeToRestoreAfterFloatingDoc);

        _activityModeToRestoreAfterFloatingDoc = next.ActivityModeToRestore;
        IsDocFloating = next.IsFloating;
        SelectedActivityMode = next.SelectedActivityMode;
        WeakReferenceMessenger.Default.Send(new DocFloatingChangedMessage(next.IsFloating));
    }

    public async Task SaveFloatingDocBounds(int x, int y, double width, double height)
    {
        if (_database == null) return;
        try
        {
            await _database.SetAsync("Settings.DocFloating.X", x.ToString());
            await _database.SetAsync("Settings.DocFloating.Y", y.ToString());
            await _database.SetAsync("Settings.DocFloating.Width", width.ToString(CultureInfo.InvariantCulture));
            await _database.SetAsync("Settings.DocFloating.Height", height.ToString(CultureInfo.InvariantCulture));
        }
        catch { }
    }

    public async Task<(int X, int Y, double Width, double Height)?> GetFloatingDocBounds()
    {
        if (_database == null) return null;
        try
        {
            var xStr = await _database.GetAsync<string>("Settings.DocFloating.X");
            var yStr = await _database.GetAsync<string>("Settings.DocFloating.Y");
            var wStr = await _database.GetAsync<string>("Settings.DocFloating.Width");
            var hStr = await _database.GetAsync<string>("Settings.DocFloating.Height");

            if (int.TryParse(xStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) &&
                int.TryParse(yStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int y) &&
                double.TryParse(wStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double w) &&
                double.TryParse(hStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double h))
            {
                return (x, y, w, h);
            }
        }
        catch { }
        return null;
    }
    
    public bool IsSearchVisible => SelectedActivityMode == 1 || SelectedActivityMode == 2;
    public bool IsStatusVisible => SelectedActivityMode == 0 || SelectedActivityMode == 1;

    partial void OnSelectedActivityModeChanged(int value)
    {
        if (value >= 0 && value < DocPanelStatePolicy.DocActivityMode)
            _lastNonDocActivityMode = value;

        if (value == 1) _ = LoadMasterNodes();
        if (value == 2) _ = LoadPhotoshopNodes();
    }

    /// <summary>
    /// Display label for the MASTER status bar target. Falls back to "TARGET"
    /// when no batch folder has been selected yet.
    /// </summary>
    public string MasterBrowserTargetDisplay =>
        string.IsNullOrWhiteSpace(MasterBrowserTargetName) ? "TARGET" : MasterBrowserTargetName;

    partial void OnMasterBrowserTargetNameChanged(string value)
    {
        OnPropertyChanged(nameof(MasterBrowserTargetDisplay));
    }
    // --- DOC TAB PROPERTIES ---
    [ObservableProperty] private string _schoolName = "";
    [ObservableProperty] private string _schoolAddress = "";
    [ObservableProperty] private string _schoolLogoPath = "";
    [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _schoolLogoImage;

    [ObservableProperty] private string _schoolLogoPath2 = "";
    [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _schoolLogoImage2;
    [ObservableProperty] private bool _isSecondLogoVisible = false;
    // --- DOC REPLACE SOURCES ---------------------------------------------
    // Placeholder texts that SEND-TEXT.jsx searches for in the active PSD.
    // One source per line (multi-line). Exposed so the user can match whatever
    // name/address text their template actually uses, instead of hardcoded
    // strings baked into the Photoshop script.
    public const string DefaultNameSources = "TK DELAPAN MATA AIR";
    public const string DefaultAddressSources =
        "JL. SARI ENDAH NO. 7AGEGERKALONG HILIR BANDUNG\n" +
        "JL. SARI ENDAH NO. 7A GEGERKALONG HILIR BANDUNG";

    [ObservableProperty] private string _nameSources = DefaultNameSources;
    [ObservableProperty] private string _addressSources = DefaultAddressSources;

    partial void OnNameSourcesChanged(string value) => SaveDocDataAsync();
    partial void OnAddressSourcesChanged(string value) => SaveDocDataAsync();

    // --- DOC TABS ----------------------------------------------------
    // Each Doc tab = one reusable redaksi draft (name/address/logos).
    // Only the ACTIVE tab drives ExportDocJsonAsync, so SEND-TEXT / SEND-LOGO
    // (which read doc_info.json) always pick up the active tab's contents.
    public partial class DocTabItem : ObservableObject
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        [ObservableProperty] private string _title = WorkflowText("workflowmsg.batch.docTabDefault", "Editorial");
        /// <summary>Nomor urut yang ditampilkan di chip (1, 2, 3, ...).</summary>
        [ObservableProperty] private int _number = 1;
        [ObservableProperty] private string _name = "";
        [ObservableProperty] private string _address = "";
        [ObservableProperty] private string _logoPath = "";
        [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _logoImage;
        [ObservableProperty] private string _logoPath2 = "";
        [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _logoImage2;
        [ObservableProperty] private bool _showSecondLogo = false;
        /// <summary>Highlight chip aktif. Dipakai binding Classes.docTabActive supaya
        /// status aktif tidak bergantung pada timing pembuatan container.</summary>
        [ObservableProperty] private bool _isActive;

        public string NumberText => Number.ToString(CultureInfo.InvariantCulture);

        public string TabTooltip
        {
            get
            {
                var head = $"{Title} (tab {Number})";
                if (!string.IsNullOrWhiteSpace(Name)) return $"{head}\n{Name}";
                return $"{head}\n(masih kosong)";
            }
        }

        partial void OnNumberChanged(int value) => OnPropertyChanged(nameof(NumberText));
        partial void OnNameChanged(string value) => OnPropertyChanged(nameof(TabTooltip));
        partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(TabTooltip));
    }

    [ObservableProperty] private ObservableCollection<DocTabItem> _docTabs = new();
    [ObservableProperty] private DocTabItem? _activeDocTab;

    /// <summary>Tab yang isinya sedang dimuat ke field datar (SchoolName, dst).
    /// Dipakai untuk menyimpan balik isi field ke tab yang benar saat pindah tab.</summary>
    private DocTabItem? _loadedDocTab;
    private bool _switchingDocTab;
    /// <summary>True saat koleksi tab sedang dibangun ulang dari restore; auto-select
    /// ditahan supaya tab tidak "memilih sendiri" di tengah proses.</summary>
    private bool _isRestoringDocTabs;

    private void OnDocTabsCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (var t in e.NewItems.OfType<DocTabItem>())
                t.PropertyChanged += OnDocTabChanged;
        }
        if (e.OldItems is not null)
        {
            foreach (var t in e.OldItems.OfType<DocTabItem>())
                t.PropertyChanged -= OnDocTabChanged;
        }
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var t in DocTabs) t.PropertyChanged -= OnDocTabChanged;
            foreach (var t in DocTabs) t.PropertyChanged += OnDocTabChanged;
        }

        // Kalau tab yang sedang terpakai dihapus, pilih tab pengganti.
        // Saat restore, pemilihan ditahan: restore memanggil LoadDocTab sendiri
        // di akhir, jadi jangan memilih tab di tengah pembangunan koleksi.
        if (!_isRestoringDocTabs)
        {
            if (_loadedDocTab != null && !DocTabs.Contains(_loadedDocTab))
                LoadDocTab(DocTabs.Count > 0 ? DocTabs[0] : null);
            else if (DocTabs.Count == 0)
                LoadDocTab(null);
        }

        OnPropertyChanged(nameof(HasMultipleDocTabs));
        RenumberDocTabs();
    }

    /// <summary>Nomor chip selalu rapat 1..N walau ada tab yang dihapus.</summary>
    private void RenumberDocTabs()
    {
        for (var i = 0; i < DocTabs.Count; i++)
        {
            if (DocTabs[i].Number != i + 1)
                DocTabs[i].Number = i + 1;
        }
    }

    public bool HasMultipleDocTabs => DocTabs.Count > 1;

    private static Avalonia.Media.Imaging.Bitmap? TryLoadBitmap(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            using var fs = File.OpenRead(path);
            return new Avalonia.Media.Imaging.Bitmap(fs);
        }
        catch { return null; }
    }

    private DocTabItem? AcceptedDocTab() => _loadedDocTab ?? ActiveDocTab
        ?? (DocTabs.Count > 0 ? DocTabs[0] : null);

    /// <summary>Perubahan dari dalam tab (mis. nama diubah lewat kode lain).</summary>
    private void OnDocTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_switchingDocTab) return;
        if (sender is not DocTabItem t) return;
        if (!ReferenceEquals(t, _loadedDocTab)) return;

        _switchingDocTab = true;
        try
        {
            switch (e.PropertyName)
            {
                case nameof(DocTabItem.Name): SchoolName = t.Name; break;
                case nameof(DocTabItem.Address): SchoolAddress = t.Address; break;
                case nameof(DocTabItem.LogoPath): SchoolLogoPath = t.LogoPath; break;
                case nameof(DocTabItem.LogoImage): SchoolLogoImage = t.LogoImage; break;
                case nameof(DocTabItem.LogoPath2): SchoolLogoPath2 = t.LogoPath2; break;
                case nameof(DocTabItem.LogoImage2): SchoolLogoImage2 = t.LogoImage2; break;
                case nameof(DocTabItem.ShowSecondLogo): IsSecondLogoVisible = t.ShowSecondLogo; break;
            }
        }
        finally
        {
            _switchingDocTab = false;
        }
    }

    /// <summary>
    /// Muat satu tab ke field datar. Isi field yang sekarang disimpan lebih dulu
    /// ke tab yang sedang dimuat (_loadedDocTab), supaya tiap tab punya draf sendiri.
    /// </summary>
    private void ApplyDocTabActiveFlags(DocTabItem? active)
    {
        foreach (var t in DocTabs)
        {
            var isActive = ReferenceEquals(t, active);
            if (t.IsActive != isActive) t.IsActive = isActive;
        }
    }

    private void LoadDocTab(DocTabItem? target)
    {
        if (ReferenceEquals(target, _loadedDocTab) && target != null)
        {
            // Klik chip yang sudah aktif: jangan muat ulang (tidak "loncat"),
            // cukup rapikan flag highlight supaya tab tunggal tetap ter-highlight.
            ApplyDocTabActiveFlags(target);
            return;
        }

        _switchingDocTab = true;
        try
        {
            // 1. Simpan isi field ke tab yang ditinggalkan.
            if (_loadedDocTab != null)
            {
                _loadedDocTab.Name = SchoolName;
                _loadedDocTab.Address = SchoolAddress;
                _loadedDocTab.LogoPath = SchoolLogoPath;
                _loadedDocTab.LogoPath2 = SchoolLogoPath2;
                _loadedDocTab.ShowSecondLogo = IsSecondLogoVisible;
                _loadedDocTab.LogoImage = SchoolLogoImage;
                _loadedDocTab.LogoImage2 = SchoolLogoImage2;
            }

            // 2. Muat tab tujuan (tab baru = semua kosong).
            _loadedDocTab = target;
            ActiveDocTab = target;
            ApplyDocTabActiveFlags(target);

            SchoolName = target?.Name ?? "";
            SchoolAddress = target?.Address ?? "";
            SchoolLogoPath = target?.LogoPath ?? "";
            SchoolLogoPath2 = target?.LogoPath2 ?? "";
            IsSecondLogoVisible = target?.ShowSecondLogo ?? false;
            SchoolLogoImage = target?.LogoImage;
            SchoolLogoImage2 = target?.LogoImage2;
        }
        finally
        {
            _switchingDocTab = false;
        }

        // doc_info.json harus langsung mencerminkan tab aktif supaya SEND-TEXT /
        // SEND-LOGO tidak memakai isi tab sebelumnya saat diklik cepat.
        _ = ExportDocJsonAsync();
        QueueDocSave();
    }

    partial void OnActiveDocTabChanged(DocTabItem? value)
    {
        // Aktivasi selalu lewat LoadDocTab(); ini hanya jaring pengaman.
        if (!_switchingDocTab && !ReferenceEquals(value, _loadedDocTab))
            LoadDocTab(value);
    }

    /// <summary>Simpan tertunda: hindari menulis DB/JSON berulang saat pindah tab cepat.</summary>
    private Avalonia.Threading.DispatcherTimer? _docSaveDebounce;
    private void QueueDocSave()
    {
        _docSaveDebounce?.Stop();
        _docSaveDebounce ??= new Avalonia.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _docSaveDebounce.Tick -= OnDocSaveDebounceTick;
        _docSaveDebounce.Tick += OnDocSaveDebounceTick;
        _docSaveDebounce.Start();
    }

    private void OnDocSaveDebounceTick(object? sender, EventArgs e)
    {
        _docSaveDebounce?.Stop();
        SaveDocDataAsync();
    }

    [RelayCommand]
    private void AddDocTab()
    {
        // Tab baru selalu kosong; draf tab lama sudah disimpan oleh LoadDocTab.
        var tab = new DocTabItem { Title = WorkflowText("workflowmsg.batch.docTabNumbered", "Editorial {0}", DocTabs.Count + 1) };
        DocTabs.Add(tab);
        LoadDocTab(tab);
    }

    [RelayCommand]
    private void CloseDocTab(object? parameter)
    {
        var target = parameter as DocTabItem ?? ActiveDocTab;
        if (target == null) return;

        // Sisakan minimal satu tab.
        if (DocTabs.Count <= 1) return;

        var index = DocTabs.IndexOf(target);
        var wasActive = ReferenceEquals(target, _loadedDocTab);

        if (wasActive)
        {
            // Jangan simpan balik isi field ke tab yang akan dihapus.
            _loadedDocTab = null;
        }

        DocTabs.Remove(target);
        target.LogoImage = null;
        target.LogoImage2 = null;

        if (wasActive && DocTabs.Count > 0)
        {
            var next = DocTabs[Math.Min(Math.Max(index, 0), DocTabs.Count - 1)];
            LoadDocTab(next);
        }
        else
        {
            QueueDocSave();
        }
    }

    [RelayCommand]
    private void SetActiveDocTab(object? parameter)
    {
        if (parameter is DocTabItem t)
            LoadDocTab(t);
    }

    // --- TONE TABS ----------------------------------------------------
    // Tab TONE menyimpan ADJUSTMENT LAYER dari dokumen Photoshop (jumlah &
    // urutan dipertahankan) lalu mengirimnya kembali:
    //   PASTE TONE -> _TONE_GET.jsx  (layer aktif -> tone_cache.psd + tone_capture.json)
    //   SEND TONE  -> _TONE_SEND.jsx (cache PSD -> salin layer ke dokumen aktif)
    // Disimpan di DB key "Tone.Tabs" (per tab: id, judul, daftar layer).
    public partial class ToneLayerItem : ObservableObject
    {
        [ObservableProperty] private string _name = "Adjustment";
        [ObservableProperty] private string _kindLabel = "Adjustment";
        [ObservableProperty] private string _typeChar = "";
        [ObservableProperty] private string _typeStr = "";
        [ObservableProperty] private bool _visible = true;
        [ObservableProperty] private double _opacity = 100;
        [ObservableProperty] private string _modeChar = "Nrml";
        [ObservableProperty] private string _modeStr = "normal";
        [ObservableProperty] private bool _grouped;
        [ObservableProperty] private int _depth;
        [ObservableProperty] private string _settingsHex = "";
        [ObservableProperty] private int _index = 1;

        /// <summary>Posisi layer di cache PSD (0 = paling bawah). Dipakai SEND
        /// supaya layer yang sudah di-X tidak ikut terkirim.</summary>
        [ObservableProperty] private int _cacheIndex = -1;

        public string IndexText => Index.ToString(CultureInfo.InvariantCulture);

        /// <summary>Baris kedua di daftar: jenis adjustment + opacity.</summary>
        public string MetaText =>
            $"{KindLabel} · {Math.Round(Opacity).ToString(CultureInfo.InvariantCulture)}%";

        partial void OnIndexChanged(int value) => OnPropertyChanged(nameof(IndexText));
        partial void OnKindLabelChanged(string value) => OnPropertyChanged(nameof(MetaText));
        partial void OnOpacityChanged(double value) => OnPropertyChanged(nameof(MetaText));
    }

    public partial class ToneTabItem : ObservableObject
    {
        public ToneTabItem()
        {
            Layers.CollectionChanged += (_, _) => RefreshCounters();
            if (LocalizationRuntime.Current is { } language)
            {
                var weak = new WeakReference<ToneTabItem>(this);
                PropertyChangedEventHandler? handler = null;
                handler = (sender, _) =>
                {
                    if (weak.TryGetTarget(out var item))
                        item.OnPropertyChanged(nameof(TabTooltip));
                    else if (sender is INotifyPropertyChanged source && handler is not null)
                        source.PropertyChanged -= handler;
                };
                language.PropertyChanged += handler;
            }
        }

        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        [ObservableProperty] private string _title = "Tone";
        [ObservableProperty] private int _number = 1;
        [ObservableProperty] private int _layerCount;
        [ObservableProperty] private string _summaryText = "kosong";

        public ObservableCollection<ToneLayerItem> Layers { get; } = new();

        public string NumberText => Number.ToString(CultureInfo.InvariantCulture);

        public string TabTooltip
        {
            get
            {
                var head = WorkflowText("workflowmsg.batch.toneTabTooltipHeader", "{0} (Tone {1})", Title, Number);
                if (Layers.Count == 0)
                    return WorkflowText("workflowmsg.batch.toneTabTooltipEmpty", "{0}\n(empty)", head);
                var names = Layers.Take(6).Select(l => l.Name);
                var layerCount = WorkflowPluralFormat("workflowmsg.batch.toneTabTooltipLayers", Layers.Count,
                    "{0} adjustment layer", "{0} adjustment layers", Layers.Count);
                var more = Layers.Count > 6
                    ? WorkflowText("workflowmsg.batch.toneTabTooltipMore", "\n+{0} more", Layers.Count - 6)
                    : "";
                return $"{head}\n{layerCount}\n" + string.Join("\n", names) + more;
            }
        }

        private void RefreshCounters()
        {
            LayerCount = Layers.Count;
            SummaryText = LayerCount == 0 ? "kosong" : $"{LayerCount} layer";
            for (var i = 0; i < Layers.Count; i++)
            {
                if (Layers[i].Index != i + 1) Layers[i].Index = i + 1;
            }
            OnPropertyChanged(nameof(TabTooltip));
        }

        partial void OnNumberChanged(int value) => OnPropertyChanged(nameof(NumberText));
        partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(TabTooltip));
        partial void OnLayerCountChanged(int value) => OnPropertyChanged(nameof(TabTooltip));
    }

    [ObservableProperty] private ObservableCollection<ToneTabItem> _toneTabs = new();
    [ObservableProperty] private ToneTabItem? _activeToneTab;
    [ObservableProperty] private string _toneStatusText = WorkflowText("workflowmsg.batch.toneEmpty", "No tone data yet.");

    public bool HasToneLayers => ActiveToneTab is { Layers.Count: > 0 };

    private bool _isLoadingTone;

    partial void OnActiveToneTabChanged(ToneTabItem? oldValue, ToneTabItem? newValue)
    {
        if (oldValue != null) oldValue.Layers.CollectionChanged -= OnActiveToneLayersChanged;
        if (newValue != null) newValue.Layers.CollectionChanged += OnActiveToneLayersChanged;
        RefreshToneState();
    }

    private void OnActiveToneLayersChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshToneState();

    private void RefreshToneState()
    {
        OnPropertyChanged(nameof(HasToneLayers));
        ToneStatusText = ActiveToneTab switch
        {
            null => WorkflowText("workflowmsg.batch.toneEmpty", "No tone data yet."),
            { Layers.Count: 0 } => WorkflowText("workflowmsg.batch.toneEmptyPrompt", "No adjustment layers yet. Select Paste Tone to capture them from Photoshop."),
            var t => WorkflowCountText("workflowmsg.batch.toneLayerCount", t.Layers.Count,
                "{0} adjustment layer ready to send.", "{0} adjustment layers ready to send.")
        };
    }

    private void OnToneTabsCollectionChanged()
    {
        for (var i = 0; i < ToneTabs.Count; i++)
        {
            if (ToneTabs[i].Number != i + 1) ToneTabs[i].Number = i + 1;
        }

        if (ActiveToneTab == null || !ToneTabs.Contains(ActiveToneTab))
            ActiveToneTab = ToneTabs.Count > 0 ? ToneTabs[0] : null;

        RefreshToneState();
    }

    [RelayCommand]
    private void AddToneTab()
    {
        var tab = new ToneTabItem { Title = $"Tone {ToneTabs.Count + 1}" };
        ToneTabs.Add(tab);
        ActiveToneTab = tab;
        SaveToneDataAsync();
    }

    [RelayCommand]
    private void SetActiveToneTab(object? parameter)
    {
        if (parameter is ToneTabItem t) ActiveToneTab = t;
    }

    [RelayCommand]
    private void CloseToneTab(object? parameter)
    {
        var target = parameter as ToneTabItem ?? ActiveToneTab;
        if (target == null || ToneTabs.Count <= 1) return;

        var index = ToneTabs.IndexOf(target);
        ToneTabs.Remove(target);
        if (ReferenceEquals(target, ActiveToneTab))
            ActiveToneTab = ToneTabs.Count > 0 ? ToneTabs[Math.Min(Math.Max(index, 0), ToneTabs.Count - 1)] : null;
        SaveToneDataAsync();
    }

    [RelayCommand]
    private void ClearTone()
    {
        ActiveToneTab?.Layers.Clear();
        // Hapus juga cache PSD + daftar simpan: tab TONE kosong berarti tidak
        // ada tone yang tersimpan.
        try
        {
            var cachePsd = Path.Combine(ToneFolder(), "tone_cache.psd");
            if (File.Exists(cachePsd)) File.Delete(cachePsd);
        }
        catch (Exception ex) { Debug.WriteLine($"Error ClearTone cache: {ex.Message}"); }
        WriteToneKeepFile();
        RefreshToneState();
        SaveToneDataAsync();
    }

    [RelayCommand]
    private void RemoveToneLayer(object? parameter)
    {
        if (ActiveToneTab == null || parameter is not ToneLayerItem layer) return;
        ActiveToneTab.Layers.Remove(layer);
        // Daftar di tab TONE adalah sumber kebenaran SEND: layer yang di-X
        // tidak boleh ikut terkirim lagi.
        WriteToneKeepFile();
        SaveToneDataAsync();
    }

    /// <summary>
    /// Tulis tone_keep.json = indeks layer di cache PSD yang masih ada di tab
    /// TONE. _TONE_SEND.jsx hanya menyalin layer dengan indeks tersebut.
    /// Daftar kosong berarti tidak ada yang dikirim.
    /// </summary>
    private void WriteToneKeepFile()
    {
        try
        {
            var tab = ActiveToneTab;
            var indices = new List<int>();
            if (tab != null)
            {
                foreach (var l in tab.Layers)
                    if (l.CacheIndex >= 0) indices.Add(l.CacheIndex);

                // Data lama (sebelum cacheIndex ada): pakai urutan tampil,
                // atas->bawah dibalik jadi bawah->atas.
                if (indices.Count == 0 && tab.Layers.Count > 0)
                    for (var i = 0; i < tab.Layers.Count; i++) indices.Add(tab.Layers.Count - 1 - i);
            }

            var json = "{\"indices\":[" + string.Join(",", indices) + "]}";
            File.WriteAllText(Path.Combine(ToneFolder(), "tone_keep.json"), json, new System.Text.UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error WriteToneKeepFile: {ex.Message}");
        }
    }

    /// <summary>Path skrip .jsx di folder Scripts/Action (output build atau cwd).</summary>
    private static string? ResolveActionScript(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "Scripts", "Action", fileName)
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Path exe Photoshop: setting di DB dulu, lalu deteksi folder instalasi
    /// Adobe. null = tidak ditemukan, dan pemanggil TIDAK boleh memanggil
    /// RunJsxInPhotoshop: Process.Start("photoshop") melempar Win32Exception
    /// yang bocor ke dispatcher dan mematikan aplikasi.
    /// </summary>
    private async Task<string?> ResolvePhotoshopExeAsync()
    {
        if (_database != null)
        {
            var dbPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath");
            if (!string.IsNullOrWhiteSpace(dbPath) && File.Exists(dbPath)) return dbPath;
        }

        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Adobe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Adobe")
        };

        foreach (var root in roots)
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                var found = Directory.GetDirectories(root, "Adobe Photoshop*")
                    .Select(dir => Path.Combine(dir, "Photoshop.exe"))
                    .Where(File.Exists)
                    .OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (found.Count > 0) return found[0];
            }
            catch { }
        }

        return null;
    }

    private static string ToneFolder()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMachine.v2");
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// PASTE TONE: jalankan _TONE_GET.jsx lalu baca tone_capture.json dan isi
    /// tab tone aktif (menggantikan isi lama; urutan atas->bawah dipertahankan).
    /// </summary>
    [RelayCommand]
    private async Task PasteTone()
    {
        // AsyncRelayCommand meneruskan exception ke dispatcher = aplikasi mati.
        // Semua kegagalan TONE harus berhenti di sini sebagai pesan status.
        try
        {
            await PasteToneCoreAsync();
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] PASTE TONE gagal: {ex.Message}");
            ToneStatusText = WorkflowText("workflowmsg.batch.pasteToneFailed", "PASTE TONE failed: {0}", ex.Message);
        }
    }

    private async Task PasteToneCoreAsync()
    {
        var tab = ActiveToneTab;
        if (tab == null) return;

        if (!Process.GetProcessesByName("Photoshop").Any())
        {
            _logService?.AddLog("[WARNING] Photoshop tidak berjalan. Tidak bisa mengambil tone.");
            ToneStatusText = WorkflowText("workflowmsg.batch.photoshopClosed", "Photoshop is not running.");
            return;
        }

        var photoshopExe = await ResolvePhotoshopExeAsync();
        if (photoshopExe == null)
        {
            _logService?.AddLog("[ERROR] Exe Photoshop tidak ditemukan. Atur di Settings > Paths.");
            ToneStatusText = WorkflowText("workflowmsg.batch.photoshopMissing", "Photoshop executable not found. Check Settings > Paths.");
            return;
        }

        var scriptPath = ResolveActionScript("_TONE_GET.jsx");
        if (scriptPath == null)
        {
            _logService?.AddLog("[ERROR] Script _TONE_GET.jsx tidak ditemukan.");
            ToneStatusText = WorkflowText("workflowmsg.batch.toneScriptMissing", "Required Photoshop script not found: {0}", "_TONE_GET.jsx");
            return;
        }

        var capturePath = Path.Combine(ToneFolder(), "tone_capture.json");
        try { if (File.Exists(capturePath)) File.Delete(capturePath); } catch { }

        ToneStatusText = WorkflowText("workflowmsg.batch.toneLoading", "Reading tone from Photoshop…");
        try
        {
            _platformService.RunJsxInPhotoshop(scriptPath, photoshopExe);
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Gagal menjalankan Photoshop: {ex.Message}");
            ToneStatusText = WorkflowText("workflowmsg.batch.toneLaunchFailed", "Could not start Photoshop: {0}", ex.Message);
            return;
        }

        string? json = null;
        var layers = new List<ToneLayerItem>();
        var error = "";
        var source = "";
        var mode = "";

        // Photoshop butuh waktu menulis file: coba parse berulang (maks ~8 detik).
        for (var attempt = 0; attempt < 40; attempt++)
        {
            await Task.Delay(200);
            if (!File.Exists(capturePath)) continue;

            string text;
            try { text = await File.ReadAllTextAsync(capturePath); }
            catch { continue; }
            if (string.IsNullOrWhiteSpace(text)) continue;

            try
            {
                (layers, error, source, mode) = ParseToneCapture(text);
                json = text;
                break; // JSON valid -> selesai (walau tidak ada layer)
            }
            catch
            {
                json = null; // file masih setengah tertulis
            }
        }

        if (json == null)
        {
            _logService?.AddLog("[WARNING] Tone tidak terbaca. Pastikan dokumen aktif di Photoshop terbuka.");
            ToneStatusText = WorkflowText("workflowmsg.batch.toneReadFailed", "Could not read tone from Photoshop. Make sure a document is open.");
            return;
        }

        try { File.Delete(capturePath); } catch { }

        if (!string.IsNullOrEmpty(error))
        {
            var msg = error switch
            {
                "no-document" => WorkflowText("workflowmsg.batch.toneNoDocument", "No document is open in Photoshop."),
                "no-layer" or "no-adjustment" or "no-adjustment-key" => WorkflowText("workflowmsg.batch.toneNoUsableLayers", "The active document has no layers that can be captured."),
                _ when error.StartsWith("cache-create-failed", StringComparison.Ordinal) => WorkflowText("workflowmsg.batch.toneCacheCreateFailed", "Could not create the TONE cache: {0}", error),
                _ when error.StartsWith("cache-save-failed", StringComparison.Ordinal) => WorkflowText("workflowmsg.batch.toneCacheSaveFailed", "Could not save the TONE cache: {0}", error),
                _ => WorkflowText("workflowmsg.batch.toneReadFailureDetails", "Photoshop could not read the layers: {0}", error)
            };
            _logService?.AddLog($"[WARNING] {msg}");
            ToneStatusText = msg;
            return;
        }

        tab.Layers.Clear();
        foreach (var l in layers) tab.Layers.Add(l);
        WriteToneKeepFile();
        RefreshToneState();

        if (layers.Count == 0)
        {
            _logService?.AddLog("[WARNING] " + WorkflowText("workflowmsg.batch.toneNoLayers", "No adjustment layers were captured."));
            ToneStatusText = WorkflowText("workflowmsg.batch.toneNoLayers", "No adjustment layers were captured.");
        }
        else
        {
            var label = string.IsNullOrWhiteSpace(source)
                ? WorkflowText("workflowmsg.batch.activeDocument", "the active document")
                : source;
            var scope = mode == "selection"
                ? WorkflowText("workflowmsg.batch.toneScope.selection", "selected layers")
                : WorkflowText("workflowmsg.batch.toneScope.all", "all layers");
            var captured = WorkflowText("workflowmsg.batch.toneCaptured", "Captured {0} {1} from {2}.", layers.Count, scope, label);
            _logService?.AddLog("[INFO] " + captured);
            ToneStatusText = captured;
        }

        SaveToneDataAsync();
    }

    /// <summary>
    /// SEND TONE: jalankan _TONE_SEND.jsx yang menyalin adjustment layer dari
    /// cache PSD internal ke dokumen aktif (jumlah, urutan & setingan sama).
    /// </summary>
    [RelayCommand]
    private async Task SendTone()
    {
        // Lihat PasteTone: jangan biarkan exception sampai ke dispatcher.
        try
        {
            await SendToneCoreAsync();
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] SEND TONE gagal: {ex.Message}");
            ToneStatusText = WorkflowText("workflowmsg.batch.sendToneFailed", "SEND TONE failed: {0}", ex.Message);
        }
    }

    private async Task SendToneCoreAsync()
    {
        var tab = ActiveToneTab;
        if (tab == null || tab.Layers.Count == 0)
        {
            _logService?.AddLog("[WARNING] Tab TONE masih kosong. Tekan PASTE TONE dulu.");
            ToneStatusText = WorkflowText("workflowmsg.batch.toneTabEmpty", "The TONE tab is empty. Select Paste Tone first.");
            return;
        }

        if (!Process.GetProcessesByName("Photoshop").Any())
        {
            _logService?.AddLog("[WARNING] Photoshop tidak berjalan. Tidak bisa mengirim tone.");
            ToneStatusText = WorkflowText("workflowmsg.batch.photoshopClosed", "Photoshop is not running.");
            return;
        }

        var photoshopExe = await ResolvePhotoshopExeAsync();
        if (photoshopExe == null)
        {
            _logService?.AddLog("[ERROR] Exe Photoshop tidak ditemukan. Atur di Settings > Paths.");
            ToneStatusText = WorkflowText("workflowmsg.batch.photoshopMissing", "Photoshop executable not found. Check Settings > Paths.");
            return;
        }

        var scriptPath = ResolveActionScript("_TONE_SEND.jsx");
        if (scriptPath == null)
        {
            _logService?.AddLog("[ERROR] Script _TONE_SEND.jsx tidak ditemukan.");
            ToneStatusText = WorkflowText("workflowmsg.batch.toneScriptMissing", "Required Photoshop script not found: {0}", "_TONE_SEND.jsx");
            return;
        }

        // _TONE_SEND.jsx menyalin layer dari cache PSD internal
        // (%APPDATA%\BMachine.v2\tone_cache.psd) ke dokumen aktif, dibatasi
        // tone_keep.json (layer yang masih ada di tab TONE).
        WriteToneKeepFile();
        var resultPath = Path.Combine(ToneFolder(), "tone_send.json");
        try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { }

        ToneStatusText = WorkflowText("workflowmsg.batch.toneSending", "Sending tone to Photoshop…");
        try
        {
            _platformService.RunJsxInPhotoshop(scriptPath, photoshopExe);
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Gagal menjalankan Photoshop: {ex.Message}");
            ToneStatusText = WorkflowText("workflowmsg.batch.toneLaunchFailed", "Could not start Photoshop: {0}", ex.Message);
            return;
        }

        string? sendJson = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            await Task.Delay(200);
            if (!File.Exists(resultPath)) continue;
            try
            {
                var text = await File.ReadAllTextAsync(resultPath);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    sendJson = text;
                    break;
                }
            }
            catch { }
        }

        try { File.Delete(resultPath); } catch { }

        if (sendJson == null)
        {
            _logService?.AddLog("[WARNING] SEND TONE: hasil dari Photoshop tidak terbaca.");
            ToneStatusText = WorkflowText("workflowmsg.batch.toneSendResultUnreadable", "Could not read the SEND TONE result. Check the active Photoshop document.");
            return;
        }

        string sendError = "", sendTarget = "";
        int applied = 0, total = 0;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(sendJson);
            var root = doc.RootElement;
            sendError = GetString(root, "error");
            sendTarget = GetString(root, "target");
            applied = (int)GetDouble(root, "applied", 0);
            total = (int)GetDouble(root, "total", 0);
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[WARNING] SEND TONE: JSON tidak valid ({ex.Message}).");
            ToneStatusText = WorkflowText("workflowmsg.batch.toneResultInvalid", "The SEND TONE result is invalid.");
            return;
        }

        if (!string.IsNullOrEmpty(sendError))
        {
            var msg = sendError switch
            {
                "no-document" => WorkflowText("workflowmsg.batch.toneNoDocument", "No document is open in Photoshop."),
                "no-cache" => WorkflowText("workflowmsg.batch.toneNoCache", "No TONE cache is available. Select Paste Tone first."),
                "cache-empty" => WorkflowText("workflowmsg.batch.toneCacheEmpty", "The TONE cache contains no layers."),
                "keep-empty" => WorkflowText("workflowmsg.batch.toneKeepEmpty", "All layers have been removed from the TONE tab."),
                _ when sendError.StartsWith("cache-open-failed", StringComparison.Ordinal) => WorkflowText("workflowmsg.batch.toneCacheOpenFailed", "Could not open the TONE cache: {0}", sendError),
                _ => WorkflowText("workflowmsg.batch.sendToneFailureDetails", "SEND TONE failed: {0}", sendError)
            };
            _logService?.AddLog($"[WARNING] {msg}");
            ToneStatusText = msg;
            return;
        }

        var targetLabel = string.IsNullOrWhiteSpace(sendTarget)
            ? WorkflowText("workflowmsg.batch.activeDocument", "the active document")
            : sendTarget;
        var result = applied == total
            ? WorkflowPluralFormat("workflowmsg.batch.toneSentComplete", applied,
                "Sent {0} layer to {1}.", "Sent {0} layers to {1}.", applied, targetLabel)
            : WorkflowPluralFormat("workflowmsg.batch.toneSentPartial", applied,
                "Sent {0} of {1} layers to {2}.", "Sent {0} of {1} layers to {2}.", applied, total, targetLabel);
        _logService?.AddLog("[INFO] " + result);
        ToneStatusText = result;
    }

    private static string JsonEscape(string? value)
    {
        return (value ?? "")
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r", " ")
            .Replace("\n", " ");
    }

    private static string HexEncode(string? value)
    {
        var s = value ?? "";
        var sb = new System.Text.StringBuilder(s.Length * 2);
        foreach (var ch in s) sb.Append(((int)ch).ToString("x2", CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    private static string HexDecode(string? hex)
    {
        if (string.IsNullOrEmpty(hex)) return "";
        var sb = new System.Text.StringBuilder(hex.Length / 2);
        for (var i = 0; i + 1 < hex.Length; i += 2)
        {
            if (int.TryParse(hex.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                sb.Append((char)code);
        }
        return sb.ToString();
    }

    /// <summary>Baca tone_capture.json (metadata layer hasil PASTE TONE).</summary>
    private static (List<ToneLayerItem> Layers, string Error, string Source, string Mode) ParseToneCapture(string json)
    {
        var result = new List<ToneLayerItem>();
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;

        var error = root.TryGetProperty("error", out var errEl) && errEl.ValueKind == System.Text.Json.JsonValueKind.String
            ? errEl.GetString() ?? ""
            : "";
        var source = root.TryGetProperty("source", out var srcEl) && srcEl.ValueKind == System.Text.Json.JsonValueKind.String
            ? srcEl.GetString() ?? ""
            : "";
        var mode = root.TryGetProperty("mode", out var modeEl) && modeEl.ValueKind == System.Text.Json.JsonValueKind.String
            ? modeEl.GetString() ?? ""
            : "";

        if (root.TryGetProperty("layers", out var layersEl) && layersEl.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var el in layersEl.EnumerateArray())
            {
                var layer = new ToneLayerItem
                {
                    Name = HexDecode(GetString(el, "nameHex")),
                    KindLabel = GetString(el, "kind") is { Length: > 0 } kind ? kind : "Adjustment",
                    TypeChar = GetString(el, "typeChar"),
                    TypeStr = GetString(el, "typeStr"),
                    Visible = GetBool(el, "visible", true),
                    Opacity = GetDouble(el, "opacity", 100),
                    ModeChar = GetString(el, "modeChar") is { Length: > 0 } mc ? mc : "Nrml",
                    ModeStr = GetString(el, "modeStr") is { Length: > 0 } ms ? ms : "normal",
                    Grouped = GetBool(el, "grouped", false),
                    Depth = (int)GetDouble(el, "depth", 0),
                    SettingsHex = GetString(el, "settings"),
                    CacheIndex = (int)GetDouble(el, "cacheIndex", result.Count)
                };
                if (string.IsNullOrWhiteSpace(layer.Name)) layer.Name = layer.KindLabel;
                result.Add(layer);
            }
        }

        return (result, error, source, mode);
    }

    private static string GetString(System.Text.Json.JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.String
            ? p.GetString() ?? ""
            : "";

    private static bool GetBool(System.Text.Json.JsonElement el, string name, bool fallback) =>
        el.TryGetProperty(name, out var p) && p.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False
            ? p.GetBoolean()
            : fallback;

    private static double GetDouble(System.Text.Json.JsonElement el, string name, double fallback) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number
            ? p.GetDouble()
            : fallback;

    // --- TONE PERSISTENCE ---------------------------------------------
    public sealed class ToneLayerDto
    {
        public string? Name { get; set; }
        public string? Kind { get; set; }
        public string? TypeChar { get; set; }
        public string? TypeStr { get; set; }
        public bool Visible { get; set; } = true;
        public double Opacity { get; set; } = 100;
        public string? ModeChar { get; set; }
        public string? ModeStr { get; set; }
        public bool Grouped { get; set; }
        public int Depth { get; set; }
        public string? Settings { get; set; }
        public int CacheIndex { get; set; } = -1;
    }

    public sealed class ToneTabDto
    {
        public string? Id { get; set; }
        public string? Title { get; set; }
        public List<ToneLayerDto>? Layers { get; set; }
    }

    private string ToneTabsToJson()
    {
        var dto = ToneTabs.Select(t => new ToneTabDto
        {
            Id = t.Id,
            Title = t.Title,
            Layers = t.Layers.Select(l => new ToneLayerDto
            {
                Name = l.Name,
                Kind = l.KindLabel,
                TypeChar = l.TypeChar,
                TypeStr = l.TypeStr,
                Visible = l.Visible,
                Opacity = l.Opacity,
                ModeChar = l.ModeChar,
                ModeStr = l.ModeStr,
                Grouped = l.Grouped,
                Depth = l.Depth,
                Settings = l.SettingsHex,
                CacheIndex = l.CacheIndex
            }).ToList()
        }).ToList();

        return System.Text.Json.JsonSerializer.Serialize(dto);
    }

    private static List<ToneTabItem> LoadToneTabsFromJson(string? json)
    {
        var result = new List<ToneTabItem>();
        if (string.IsNullOrWhiteSpace(json)) return result;

        try
        {
            var dto = System.Text.Json.JsonSerializer.Deserialize<List<ToneTabDto>>(json);
            if (dto == null) return result;

            foreach (var t in dto)
            {
                var tab = new ToneTabItem
                {
                    Id = string.IsNullOrWhiteSpace(t.Id) ? Guid.NewGuid().ToString("N") : t.Id!,
                    Title = string.IsNullOrWhiteSpace(t.Title) ? "Tone" : t.Title!
                };

                foreach (var l in t.Layers ?? new List<ToneLayerDto>())
                {
                    tab.Layers.Add(new ToneLayerItem
                    {
                        Name = string.IsNullOrWhiteSpace(l.Name) ? (l.Kind ?? "Adjustment") : l.Name!,
                        KindLabel = string.IsNullOrWhiteSpace(l.Kind) ? "Adjustment" : l.Kind!,
                        TypeChar = l.TypeChar ?? "",
                        TypeStr = l.TypeStr ?? "",
                        Visible = l.Visible,
                        Opacity = l.Opacity,
                        ModeChar = string.IsNullOrWhiteSpace(l.ModeChar) ? "Nrml" : l.ModeChar!,
                        ModeStr = string.IsNullOrWhiteSpace(l.ModeStr) ? "normal" : l.ModeStr!,
                        Grouped = l.Grouped,
                        Depth = l.Depth,
                        SettingsHex = l.Settings ?? "",
                        CacheIndex = l.CacheIndex
                    });
                }

                result.Add(tab);
            }
        }
        catch { /* JSON rusak -> mulai dari tab kosong */ }

        return result;
    }

    public async Task LoadToneDataAsync()
    {
        if (_database == null) return;

        _isLoadingTone = true;
        try
        {
            var json = await _database.GetAsync<string>("Tone.Tabs");
            var restored = LoadToneTabsFromJson(json);

            ToneTabs.Clear();
            foreach (var t in restored) ToneTabs.Add(t);
            if (ToneTabs.Count == 0) ToneTabs.Add(new ToneTabItem { Title = "Tone" });

            ActiveToneTab = ToneTabs[0];
        }
        finally
        {
            _isLoadingTone = false;
        }

        RefreshToneState();
    }

    private async void SaveToneDataAsync()
    {
        if (_database == null || _isLoadingTone) return;
        try
        {
            await _database.SetAsync("Tone.Tabs", ToneTabsToJson());
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error SaveToneDataAsync: {ex.Message}");
        }
    }

    partial void OnSchoolNameChanged(string value)
    {
        if (_switchingDocTab) return;
        if (_loadedDocTab != null && _loadedDocTab.Name != value) _loadedDocTab.Name = value;
        QueueDocSave();
    }
    partial void OnSchoolAddressChanged(string value)
    {
        if (_switchingDocTab) return;
        if (_loadedDocTab != null && _loadedDocTab.Address != value) _loadedDocTab.Address = value;
        QueueDocSave();
    }
    partial void OnSchoolLogoPathChanged(string value)
    {
        if (_switchingDocTab) return;
        if (_loadedDocTab != null)
        {
            _loadedDocTab.LogoPath = value;
            _loadedDocTab.LogoImage = SchoolLogoImage;
        }
        QueueDocSave();
    }
    partial void OnSchoolLogoPath2Changed(string value)
    {
        if (_switchingDocTab) return;
        if (_loadedDocTab != null)
        {
            _loadedDocTab.LogoPath2 = value;
            _loadedDocTab.LogoImage2 = SchoolLogoImage2;
        }
        QueueDocSave();
    }

    private bool _isSavingDoc;
    private bool _docSavePending;
    private bool _isLoadingDoc;
    private async void SaveDocDataAsync()
    {
        if (_database == null || _isLoadingDoc) return;
        if (_isSavingDoc)
        {
            // Ada penyimpanan berjalan: ulangi setelah selesai agar tidak hilang.
            _docSavePending = true;
            return;
        }
        _isSavingDoc = true;
        try 
        {
            await Task.Delay(300);
            await _database.SetAsync("Doc.SchoolName", SchoolName);
            await _database.SetAsync("Doc.SchoolAddress", SchoolAddress);
            await _database.SetAsync("Doc.SchoolLogoPath", SchoolLogoPath);
            await _database.SetAsync("Doc.SchoolLogoPath2", SchoolLogoPath2);
            await _database.SetAsync("Doc.NameSources", NameSources);
            await _database.SetAsync("Doc.AddressSources", AddressSources);
            await _database.SetAsync("Doc.Tabs", DocTabsToJson());
            await ExportDocJsonAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error SaveDocDataAsync: {ex.Message}");
        }
        finally 
        {
            _isSavingDoc = false;
            if (_docSavePending)
            {
                _docSavePending = false;
                SaveDocDataAsync();
            }
        }
    }

    /// <summary>Fire-and-forget export used on tab switch (no DB debounce wait).</summary>
    private void ExportDocJsonNowAsync()
    {
        _ = ExportDocJsonAsync();
    }

    private string DocTabsToJson()
    {
        var list = DocTabs.Select(t => new
        {
            t.Id,
            t.Title,
            name = t.Name,
            address = t.Address,
            logoPath = t.LogoPath,
            logoPath2 = t.LogoPath2,
            showSecondLogo = t.ShowSecondLogo
        });
        return System.Text.Json.JsonSerializer.Serialize(list);
    }

    private DocTabItem? FindTabById(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return DocTabs.FirstOrDefault(t => t.Id == id);
    }

    private async Task ExportDocJsonAsync()
        {
            try
            {
                WriteDocInfoJson(SchoolName, SchoolAddress, SchoolLogoPath, SchoolLogoPath2);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error ExportDocJsonAsync: {ex.Message}");
            }
            await Task.CompletedTask;
        }

        /// <summary>
        /// Snapshot ringan tab DOC untuk submenu radial (id, nomor, judul).
        /// </summary>
        private IReadOnlyList<Messages.DocTabSnapshot> BuildDocTabSnapshots() =>
            DocTabs.Select(t => new Messages.DocTabSnapshot(t.Id, t.Number, t.Title)).ToList();

        /// <summary>
        /// Tulis doc_info.json dari tab DOC tertentu TANPA mengubah tab aktif di UI.
        /// Dipakai radial menu saat user memilih tab pada submenu SEND-TEXT /
        /// SEND-LOGO. Field datar (SchoolName, dst.) selalu disinkronkan ke
        /// _loadedDocTab saat diedit, jadi isi setiap DocTabItem sudah fresh.
        /// </summary>
        private bool PrepareDocSend(string tabId)
        {
            var tab = FindTabById(tabId);
            if (tab == null) return false;
            try
            {
                WriteDocInfoJson(tab.Name, tab.Address, tab.LogoPath, tab.LogoPath2);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error PrepareDocSend: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Penulis tunggal doc_info.json (data per tab + sumber teks global).
        /// Sync & kecil: aman dipanggil dari UI thread maupun dari wrapper async.
        /// </summary>
        private void WriteDocInfoJson(string? nameRaw, string? addressRaw, string? logoRaw, string? logo2Raw)
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var folder = Path.Combine(appData, "BMachine.v2");
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

            var jsonPath = Path.Combine(folder, "doc_info.json");
            var name = nameRaw?.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "") ?? "";
            var address = addressRaw?.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "") ?? "";
            var logo = logoRaw?.Replace("\\", "\\\\").Replace("\"", "\\\"") ?? "";
            var logo2 = logo2Raw?.Replace("\\", "\\\\").Replace("\"", "\\\"") ?? "";

            var nameSourcesJson = BuildJsonStringArray(NameSources);
            var addressSourcesJson = BuildJsonStringArray(AddressSources);

            var json = $"{{\n  \"name\": \"{name}\",\n  \"address\": \"{address}\",\n  \"nameSources\": {nameSourcesJson},\n  \"addressSources\": {addressSourcesJson},\n  \"logo\": \"{logo}\",\n  \"logo2\": \"{logo2}\"\n}}";
            File.WriteAllText(jsonPath, json);
        }

    /// <summary>
    /// Splits a multi-line string into trimmed, non-empty lines and serializes
    /// them as a JSON string array. Used for the DOC replace-source lists.
    /// </summary>
    private static string BuildJsonStringArray(string? multiLine)
    {
        var lines = (multiLine ?? "")
            .Replace("\r\n", "\n")
            .Replace("\r", "\n")
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0);

        var escaped = lines.Select(l =>
            "\"" + l.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"");

        return "[" + string.Join(", ", escaped) + "]";
    }


    public async Task LoadDocDataAsync()
    {
        if (_database == null) return;
        _isLoadingDoc = true;
        try
        {
            // Restore persisted tab set first.
            var tabsJson = await _database.GetAsync<string>("Doc.Tabs");
            var restored = LoadDocTabsFromJson(tabsJson);

            _isRestoringDocTabs = true;
            DocTabs.Clear();
            foreach (var t in restored)
                DocTabs.Add(t);
            if (DocTabs.Count == 0)
                DocTabs.Add(new DocTabItem());

            var legacyTab = DocTabs[0];

            // Migrasi/perbaikan: nilai datar lama (Doc.SchoolName, dst) dipakai
            // HANYA untuk mengisi tab pertama yang masih kosong. Kalau dipakai
            // tanpa syarat, isi tab pertama bisa tertimpa tab aktif terakhir.
            var legacyName = await _database.GetAsync<string>("Doc.SchoolName") ?? "";
            var legacyAddress = await _database.GetAsync<string>("Doc.SchoolAddress") ?? "";
            if (string.IsNullOrEmpty(legacyTab.Name) && !string.IsNullOrEmpty(legacyName))
                legacyTab.Name = legacyName;
            if (string.IsNullOrEmpty(legacyTab.Address) && !string.IsNullOrEmpty(legacyAddress))
                legacyTab.Address = legacyAddress;

            var nameSources = await _database.GetAsync<string>("Doc.NameSources");
            if (!string.IsNullOrEmpty(nameSources)) NameSources = nameSources;

            var addressSources = await _database.GetAsync<string>("Doc.AddressSources");
            if (!string.IsNullOrEmpty(addressSources)) AddressSources = addressSources;

            var logoPath = await _database.GetAsync<string>("Doc.SchoolLogoPath") ?? "";
            if (string.IsNullOrEmpty(legacyTab.LogoPath) && !string.IsNullOrEmpty(logoPath) && File.Exists(logoPath))
            {
                try 
                {
                    legacyTab.LogoPath = logoPath;
                    using var fs = File.OpenRead(logoPath);
                    legacyTab.LogoImage = new Avalonia.Media.Imaging.Bitmap(fs);
                } 
                catch 
                {
                    legacyTab.LogoPath = "";
                    legacyTab.LogoImage = null;
                }
            }

            var logoPath2 = await _database.GetAsync<string>("Doc.SchoolLogoPath2") ?? "";
            if (string.IsNullOrEmpty(legacyTab.LogoPath2) && !string.IsNullOrEmpty(logoPath2) && File.Exists(logoPath2))
            {
                try 
                {
                    legacyTab.LogoPath2 = logoPath2;
                    using var fs2 = File.OpenRead(logoPath2);
                    legacyTab.LogoImage2 = new Avalonia.Media.Imaging.Bitmap(fs2);
                } 
                catch 
                {
                    legacyTab.LogoPath2 = "";
                    legacyTab.LogoImage2 = null;
                }
            }

            // Muat tab hasil restore ke field datar.
            _loadedDocTab = null; // paksa LoadDocTab memuat isi tab, bukan menyimpan balik
            LoadDocTab(legacyTab);
        }
        finally
        {
            _isRestoringDocTabs = false;
            _isLoadingDoc = false;
        }

        // Export data so Photoshop script can immediately use it
        await ExportDocJsonAsync();
    }

    private List<DocTabItem> LoadDocTabsFromJson(string? json)
    {
        var result = new List<DocTabItem>();
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) return result;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var tab = new DocTabItem
                {
                    Id = el.TryGetProperty("Id", out var idProp) && idProp.ValueKind == System.Text.Json.JsonValueKind.String && !string.IsNullOrWhiteSpace(idProp.GetString())
                        ? idProp.GetString()!
                        : Guid.NewGuid().ToString("N"),
                    // DocTabsToJson menulis "Title" (PascalCase); "title" (huruf kecil) dipertahankan
                    // untuk kompatibilitas data lama. Tanpa ini judul tab selalu reset
                    // ke "Redaksi" setiap restart dan submenu radial kehilangan teks tab.
                    Title = (el.TryGetProperty("Title", out var t) || el.TryGetProperty("title", out t))
                            && t.ValueKind == System.Text.Json.JsonValueKind.String
                        ? t.GetString() ?? ""
                        : WorkflowText("workflowmsg.batch.docTabDefault", "Editorial"),
                    Name = el.TryGetProperty("name", out var n) && n.ValueKind == System.Text.Json.JsonValueKind.String ? n.GetString() ?? "" : "",
                    Address = el.TryGetProperty("address", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.String ? a.GetString() ?? "" : "",
                    LogoPath = el.TryGetProperty("logoPath", out var l) && l.ValueKind == System.Text.Json.JsonValueKind.String ? l.GetString() ?? "" : "",
                    LogoPath2 = el.TryGetProperty("logoPath2", out var l2) && l2.ValueKind == System.Text.Json.JsonValueKind.String ? l2.GetString() ?? "" : "",
                    ShowSecondLogo = el.TryGetProperty("showSecondLogo", out var s) && s.ValueKind == System.Text.Json.JsonValueKind.True && s.GetBoolean()
                };
                tab.LogoImage = TryLoadBitmap(tab.LogoPath);
                tab.LogoImage2 = TryLoadBitmap(tab.LogoPath2);
                result.Add(tab);
            }
        }
        catch { /* corrupt JSON -> fresh tab */ }
        return result;
    }

    [RelayCommand]
    private void ResetDoc(string? slot)
    {
        // Hanya tab AKTIF yang dikosongkan; tab lain tetap utuh.
        _switchingDocTab = true;
        try
        {
            SchoolName = "";
            SchoolAddress = "";
            SchoolLogoPath = "";
            SchoolLogoPath2 = "";
            IsSecondLogoVisible = false;
            SchoolLogoImage = null;
            SchoolLogoImage2 = null;
        }
        finally
        {
            _switchingDocTab = false;
        }

        if (_loadedDocTab != null)
        {
            _loadedDocTab.Name = "";
            _loadedDocTab.Address = "";
            _loadedDocTab.LogoPath = "";
            _loadedDocTab.LogoPath2 = "";
            _loadedDocTab.ShowSecondLogo = false;
            _loadedDocTab.LogoImage = null;
            _loadedDocTab.LogoImage2 = null;
        }

        SaveDocDataAsync();
        ExportDocJsonNowAsync();
    }

    [RelayCommand]
    private void ToggleSecondLogo()
    {
        IsSecondLogoVisible = !IsSecondLogoVisible;
    }

    [RelayCommand]
    private async Task CopySchoolName() => await CopyTextToClipboard(SchoolName);

    [RelayCommand]
    private async Task CopySchoolAddress() => await CopyTextToClipboard(SchoolAddress);

    [RelayCommand]
    private async Task PasteTextFromPS(string field)
    {
        // 1. Cek apakah Photoshop sedang berjalan
        if (!System.Diagnostics.Process.GetProcessesByName("Photoshop").Any())
        {
            _logService?.AddLog("[WARNING] Photoshop tidak berjalan. Tidak bisa mengambil teks.");
            return;
        }

        var tempTxt = Path.Combine(Path.GetTempPath(), $"ps_text_{Guid.NewGuid()}.txt");
        var jsxScript = $@"
try {{
    if (app.documents.length > 0 && app.activeDocument.activeLayer.kind === LayerKind.TEXT) {{
        var txt = app.activeDocument.activeLayer.textItem.contents;
        var f = new File('{tempTxt.Replace("\\", "/")}');
        f.open('w');
        f.encoding = 'UTF-8';
        f.write(txt);
        f.close();
    }}
}} catch(e) {{}}";
        
        var tempJsx = Path.Combine(Path.GetTempPath(), $"ps_get_text_{Guid.NewGuid()}.jsx");
        await File.WriteAllTextAsync(tempJsx, jsxScript);
        
        var photoshopExePath = "photoshop";
        if (_database != null)
        {
            var dbPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath");
            if (!string.IsNullOrEmpty(dbPath)) photoshopExePath = dbPath;
        }
        
        if (_platformService != null)
        {
            _platformService.RunJsxInPhotoshop(tempJsx, photoshopExePath);
            
            for (int i = 0; i < 15; i++)
            {
                await Task.Delay(200);
                if (File.Exists(tempTxt))
                {
                    await Task.Delay(50);
                    var txt = await File.ReadAllTextAsync(tempTxt);
                    if (field == "name") SchoolName = txt.Trim();
                    else if (field == "address") SchoolAddress = txt.Trim();
                    
                    _logService?.AddLog($"[INFO] Teks berhasil di-paste dari Photoshop ({(field == "name" ? "Nama" : "Alamat")})");
                    try { File.Delete(tempTxt); } catch {}
                    try { File.Delete(tempJsx); } catch {}
                    return;
                }
            }
        }
        
        _logService?.AddLog("[WARNING] Gagal mengambil teks. Pastikan layer teks di Photoshop sedang aktif/terpilih.");
        try { File.Delete(tempJsx); } catch {}
    }

    [RelayCommand]
    private async Task CopySchoolLogo(string? slot)
    {
        var targetSlot = slot ?? "1";
        var path = targetSlot == "2" ? SchoolLogoPath2 : SchoolLogoPath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        
        try
        {
            // Use PowerShell to copy image to Windows clipboard natively
            var escapedPath = path.Replace("'", "''");
            var psScript = $"Add-Type -AssemblyName System.Windows.Forms; Add-Type -AssemblyName System.Drawing; " +
                           $"$img = [System.Drawing.Image]::FromFile('{escapedPath}'); " +
                           $"[System.Windows.Forms.Clipboard]::SetImage($img); " +
                           $"$img.Dispose()";
            
            var process = new System.Diagnostics.Process();
            process.StartInfo.FileName = "powershell";
            process.StartInfo.Arguments = $"-NoProfile -NonInteractive -Command \"{psScript}\"";
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.CreateNoWindow = true;
            process.StartInfo.RedirectStandardError = true;
            process.Start();
            await process.WaitForExitAsync();
            process.Dispose();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error CopySchoolLogo: {ex.Message}");
        }
    }

    private async Task CopyTextToClipboard(string text)
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (desktop.MainWindow?.Clipboard != null && !string.IsNullOrEmpty(text))
            {
                await desktop.MainWindow.Clipboard.SetTextAsync(text);
            }
        }
    }

    [RelayCommand]
    private async Task PasteLogo(string? slot)
    {
        var targetSlot = slot ?? "1";
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = desktop.MainWindow;
            if (window?.Clipboard == null) 
            {
                _logService?.AddLog("[WARNING] Clipboard tidak tersedia.");
                return;
            }

            try
            {
                var formats = await window.Clipboard.GetFormatsAsync();
                System.Diagnostics.Debug.WriteLine($"[PasteLogo] Clipboard formats: {string.Join(", ", formats)}");
                
                // 1. Coba format Files (copy file dari Explorer)
                if (formats.Contains(Avalonia.Input.DataFormats.Files))
                {
                    var data = await window.Clipboard.GetDataAsync(Avalonia.Input.DataFormats.Files);
                    if (data is IEnumerable<Avalonia.Platform.Storage.IStorageItem> storageItems)
                    {
                        var firstFile = storageItems.FirstOrDefault();
                        if (firstFile != null && firstFile.Path.LocalPath != null)
                        {
                            var ext = Path.GetExtension(firstFile.Path.LocalPath).ToLower();
                            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".webp" || ext == ".gif")
                            {
                                await ProcessLogoFile(firstFile.Path.LocalPath, targetSlot);
                                _logService?.AddLog($"[INFO] Logo di-paste dari file: {Path.GetFileName(firstFile.Path.LocalPath)}");
                                return;
                            }
                        }
                    }
                }
                
                // 2. Coba format gambar langsung (copy gambar dari browser/Paint/dll)
                string[] imageFormats = { "PNG", "image/png", "JPEG", "image/jpeg", "public.png", "public.jpeg", 
                                          "Bitmap", "DeviceIndependentBitmap", "System.Drawing.Bitmap",
                                          "Avalonia.Media.Imaging.Bitmap", "CF_DIB" };
                foreach (var format in imageFormats)
                {
                    if (formats.Contains(format))
                    {
                        var data = await window.Clipboard.GetDataAsync(format);
                        if (data is byte[] bytes && bytes.Length > 0)
                        {
                            var tempFile = Path.Combine(Path.GetTempPath(), $"paste_{Guid.NewGuid()}.png");
                            await File.WriteAllBytesAsync(tempFile, bytes);
                            await ProcessLogoFile(tempFile, targetSlot);
                            _logService?.AddLog($"[INFO] Logo di-paste dari clipboard (format: {format})");
                            return;
                        }
                        if (data is Avalonia.Media.Imaging.Bitmap bitmap)
                        {
                            var tempFile = Path.Combine(Path.GetTempPath(), $"paste_{Guid.NewGuid()}.png");
                            bitmap.Save(tempFile);
                            await ProcessLogoFile(tempFile, targetSlot);
                            _logService?.AddLog("[INFO] Logo di-paste dari clipboard (Bitmap)");
                            return;
                        }
                    }
                }

                // 3. Coba format Text (path file di clipboard)
                if (formats.Contains(Avalonia.Input.DataFormats.Text))
                {
                    var text = await window.Clipboard.GetTextAsync();
                    if (!string.IsNullOrEmpty(text) && File.Exists(text))
                    {
                        var ext = Path.GetExtension(text).ToLower();
                        if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".webp" || ext == ".gif")
                        {
                            await ProcessLogoFile(text, targetSlot);
                            _logService?.AddLog($"[INFO] Logo di-paste dari path: {Path.GetFileName(text)}");
                            return;
                        }
                    }
                }

                // 3.5 Fallback Khusus Photoshop (JSX) - Sangat efektif jika gambar di-copy dari layer Photoshop
                if (System.Diagnostics.Process.GetProcessesByName("Photoshop").Any())
                {
                    System.Diagnostics.Debug.WriteLine("[PasteLogo] Mencoba mendapatkan gambar via Photoshop JSX...");
                    var tempPsExport = Path.Combine(Path.GetTempPath(), $"ps_export_{Guid.NewGuid()}.png");
                    var jsxScript = $@"
try {{
    var tempFile = new File('{tempPsExport.Replace("\\", "/")}');
    var doc = app.documents.add(UnitValue(3000,""px""), UnitValue(3000,""px""), 72, ""temp_paste"", NewDocumentMode.RGB, DocumentFill.TRANSPARENT);
    doc.paste();
    try {{ doc.revealAll(); }} catch(e) {{}}
    doc.trim(TrimType.TRANSPARENT);
    var opts = new PNGSaveOptions();
    doc.saveAs(tempFile, opts, true);
    doc.close(SaveOptions.DONOTSAVECHANGES);
}} catch(e) {{}}";
                    var tempJsx = Path.Combine(Path.GetTempPath(), $"ps_paste_{Guid.NewGuid()}.jsx");
                    await File.WriteAllTextAsync(tempJsx, jsxScript);
                    
                    var photoshopExePath = "photoshop";
                    if (_database != null)
                    {
                        var dbPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath");
                        if (!string.IsNullOrEmpty(dbPath)) photoshopExePath = dbPath;
                    }
                    
                    if (_platformService != null)
                    {
                        _platformService.RunJsxInPhotoshop(tempJsx, photoshopExePath);
                        
                        // Wait up to 2.5 seconds for Photoshop to save the file
                        for(int i = 0; i < 10; i++)
                        {
                            await Task.Delay(250);
                            if (File.Exists(tempPsExport))
                            {
                                await Task.Delay(100); // Give it a tiny bit of time to finish writing
                                await ProcessLogoFile(tempPsExport, targetSlot);
                                _logService?.AddLog("[INFO] Logo di-paste langsung dari Photoshop (JSX)");
                                try { File.Delete(tempJsx); } catch {}
                                return;
                            }
                        }
                    }
                    try { File.Delete(tempJsx); } catch {}
                }

                // 4. Fallback: gunakan PowerShell untuk mengambil gambar dari native Windows clipboard (WPF untuk transparansi)
                System.Diagnostics.Debug.WriteLine("[PasteLogo] Avalonia clipboard tidak menemukan gambar, mencoba PowerShell fallback...");
                var tempPsFile = Path.Combine(Path.GetTempPath(), $"paste_{Guid.NewGuid()}.png");
                var psScript = $@"
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase
$img = [System.Windows.Clipboard]::GetImage()
if ($img -ne $null) {{
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($img))
    $fs = New-Object System.IO.FileStream('{tempPsFile.Replace("'", "''")}', [System.IO.FileMode]::Create)
    $encoder.Save($fs)
    $fs.Close()
    Write-Output 'OK'
}} else {{
    $files = [System.Windows.Clipboard]::GetFileDropList()
    if ($files.Count -gt 0) {{
        $f = $files[0]
        $ext = [System.IO.Path]::GetExtension($f).ToLower()
        if ($ext -eq '.png' -or $ext -eq '.jpg' -or $ext -eq '.jpeg' -or $ext -eq '.bmp') {{
            Copy-Item $f '{tempPsFile.Replace("'", "''")}'
            Write-Output 'OK'
        }}
    }}
}}";
                var process = new System.Diagnostics.Process();
                process.StartInfo.FileName = "powershell";
                process.StartInfo.Arguments = $"-STA -NoProfile -NonInteractive -Command \"{psScript.Replace("\"", "\\\"")}\"";
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.CreateNoWindow = true;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.RedirectStandardError = true;
                process.Start();
                var psOutput = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();
                process.Dispose();

                if (psOutput.Trim() == "OK" && File.Exists(tempPsFile))
                {
                    await ProcessLogoFile(tempPsFile, targetSlot);
                    _logService?.AddLog("[INFO] Logo di-paste via PowerShell fallback");
                    return;
                }

                _logService?.AddLog("[WARNING] Tidak ada gambar ditemukan di clipboard. Coba copy gambar terlebih dahulu.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PasteLogo] Error: {ex.Message}");
                _logService?.AddLog($"[ERROR] Paste logo gagal: {ex.Message}");
            }
        }
    }

    [RelayCommand]
    private async Task SendLogoToPhotoshop(string? slot)
    {
        var targetSlot = slot ?? "1";
        var path = targetSlot == "2" ? SchoolLogoPath2 : SchoolLogoPath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            _logService?.AddLog($"[WARNING] No valid logo selected in slot {targetSlot} to send to Photoshop.");
            return;
        }

        try
        {
            // Pastikan doc_info.json sudah mencerminkan tab aktif sebelum
            // Photoshop membaca path-nya.
            await ExportDocJsonAsync();

            var tempPath = Path.Combine(Path.GetTempPath(), "bmachine_place_target.txt");
            await File.WriteAllTextAsync(tempPath, path);

            var scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action", "_place_on_layer.jsx");
            if (!File.Exists(scriptPath)) 
            {
                scriptPath = Path.Combine(Directory.GetCurrentDirectory(), "Scripts", "Action", "_place_on_layer.jsx"); 
            }

            if (File.Exists(scriptPath))
            {
                var photoshopPath = "photoshop";
                if (_database != null)
                {
                    var dbPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath");
                    if (!string.IsNullOrEmpty(dbPath)) photoshopPath = dbPath;
                }

                _platformService.RunJsxInPhotoshop(scriptPath, photoshopPath);
                _logService?.AddLog("[INFO] Logo sent to Photoshop.");
            }
            else
            {
                 _logService?.AddLog("[ERROR] Script _place_on_layer.jsx not found.");
            }
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Failed to send logo to Photoshop: {ex.Message}");
        }
    }

    public async Task ProcessLogoFile(string sourcePath, string slot = "1")
    {
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var folder = Path.Combine(appData, "BMachine.v2", "DocAssets");
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

            var ext = Path.GetExtension(sourcePath);

            // Nama file HARUS unik per tab. Kalau memakai nama tetap
            // (school_logo.png), logo tab lain akan menimpa file yang sama
            // sehingga tab 1 bisa mengirim logo milik tab 2.
            var tabKey = _loadedDocTab?.Id ?? "default";
            var destName = slot == "2"
                ? $"tab_{tabKey}_logo2{ext}"
                : $"tab_{tabKey}_logo1{ext}";
            var destPath = Path.Combine(folder, destName);

            File.Copy(sourcePath, destPath, true);

            using var fs = File.OpenRead(destPath);
            if (slot == "2")
            {
                SchoolLogoPath2 = destPath;
                SchoolLogoImage2 = new Avalonia.Media.Imaging.Bitmap(fs);
            }
            else
            {
                SchoolLogoPath = destPath;
                SchoolLogoImage = new Avalonia.Media.Imaging.Bitmap(fs);
            }

            // The active doc tab must always hold the current logo paths so
            // switching back to it restores the logos on the chip.
            var activeTab = AcceptedDocTab();
            if (activeTab != null)
            {
                activeTab.LogoPath = SchoolLogoPath;
                activeTab.LogoPath2 = SchoolLogoPath2;
            }

            SaveDocDataAsync();
            // Tulis doc_info.json segera: kalau user langsung klik "Kirim",
            // SEND-LOGO harus memakai path logo tab yang sedang aktif.
            _ = ExportDocJsonAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error copying logo: {ex.Message}");
        }
    }
    
    // Copy Feedback
    [ObservableProperty] private string _copyStatusText = "";
    [ObservableProperty] private bool _isCopying;

    private BatchNodeItem? _currentTargetNode;

    private Avalonia.Threading.DispatcherTimer? _masterSearchDebounce;

    partial void OnMasterSearchTextChanged(string value)
    {
        // Debounce: every keystroke previously triggered a full synchronous-ish
        // reload of the master tree (LoadMasterNodes), which was the main source of
        // lag while typing. Coalesce rapid keystrokes into a single reload.
        _masterSearchDebounce?.Stop();
        _masterSearchDebounce ??= new Avalonia.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _masterSearchDebounce.Tick -= OnMasterSearchDebounceTick;
        _masterSearchDebounce.Tick += OnMasterSearchDebounceTick;
        _masterSearchDebounce.Start();
    }

    private void OnMasterSearchDebounceTick(object? sender, EventArgs e)
    {
        _masterSearchDebounce?.Stop();
        ApplyMasterFilter(MasterSearchText);
    }

    private void ApplyMasterFilter(string filter)
    {
        // Simple reload logic for now to handle search filtering
        // Ideally we filter the existing tree visually, but reloading is safer for correctness
        _ = LoadMasterNodes(filter);
    }

    private async Task LoadMasterNodes(string filter = "")
    {
        System.Diagnostics.Debug.WriteLine($"[MasterGrid] LoadMasterNodes called filter='{filter}' IsMasterVisible={IsMasterVisible}");
        if (IsBusy) return;
        IsBusy = true;
        BusyMessage = WorkflowText("workflowmsg.batch.loadingMaster", "Loading Master Browser…");

        try
        {
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => MasterNodes.Clear());

            var pathEntries = new List<(string Path, string Name, string Color, string Icon)>();
            
            // 1. Get Additional Paths from Settings
            if (_database != null)
            {
                var json = await _database.GetAsync<string>("Configs.Master.AdditionalPaths");
                if (!string.IsNullOrEmpty(json))
                {
                    foreach (var e in EditablePathItem.ParseStoredEntries(json))
                        pathEntries.Add((e.Path, e.Name, e.Color, e.Icon));
                }
            }

            // 1.5. Include Main Master Path (no custom colour/icon -> defaults)
            if (!string.IsNullOrEmpty(MasterTemplatePath) && Directory.Exists(MasterTemplatePath))
            {
                pathEntries.Add((MasterTemplatePath, EditablePathItem.GetFolderName(MasterTemplatePath), "", ""));
            }

            // 2. Linear Scan (Top-Level Only)
            var nodes = await Task.Run(() => 
            {
                var result = new List<MasterNode>();
                
                foreach (var (path, customName, color, icon) in pathEntries)
                {
                    if (Directory.Exists(path))
                    {
                        var rootName = !string.IsNullOrWhiteSpace(customName) ? customName : Path.GetFileName(path);
                        if (string.IsNullOrEmpty(rootName)) rootName = path;

                        bool nameMatches = string.IsNullOrEmpty(filter) || rootName.Contains(filter, StringComparison.OrdinalIgnoreCase);

                        // If not matching by name, check contents
                        List<MasterNode> matchingChildren = new();
                        if (!string.IsNullOrEmpty(filter) && !nameMatches)
                        {
                            matchingChildren = ScanDirectory(path, filter).ToList();
                        }

                        // Add if name matches OR has content
                        if (string.IsNullOrEmpty(filter) || nameMatches || matchingChildren.Any())
                        {
                            string childFilter = nameMatches ? "" : filter;
                            var rootNode = new MasterNode(path, true, (p) => ScanDirectory(p, childFilter), customDisplayName: rootName)
                            {
                                IsRoot = true,
                                NodeColorHex = color ?? "",
                                NodeIconKey = icon ?? ""
                            };
                            
                            if (matchingChildren.Any())
                            {
                                rootNode.SetChildren(matchingChildren);
                                rootNode.IsExpanded = true;
                            }
                            else if (!string.IsNullOrEmpty(filter) && nameMatches)
                            {
                                rootNode.IsExpanded = true;
                            }
                            
                            result.Add(rootNode);
                        }
                    }
                }
                return result;
            });

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
            {
                MasterNodes.Clear();
                // NOTE: Do NOT populate MasterThumbnailNodes here. The view binds the
                // TreeView directly to MasterNodes and lazily expands children on demand;
                // MasterThumbnailNodes is not referenced by any view. Walking every leaf
                // via EnumerateLeaves() forced a full recursive disk scan on the UI thread
                // (loading all children of every folder), which caused the MASTER tab lag.
                foreach (var node in nodes)
                {
                    MasterNodes.Add(node);
                }
                System.Diagnostics.Debug.WriteLine($"[MasterGrid] roots={nodes.Count}");
            });
        }
        finally
        {
            IsBusy = false;
            BusyMessage = "";
        }
    }

    private async Task LoadPhotoshopNodes(string filter = "")
    {
        if (IsBusy) return;
        IsBusy = true;
        BusyMessage = WorkflowText("workflowmsg.batch.loadingPhotoshop", "Loading Photoshop Browser…");

        try
        {
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => PhotoshopNodes.Clear());
            var pathEntries = new List<(string Path, string Name)>();
            
            // USE NEW SETTING KEY: Configs.Master.PhotoshopPaths
            if (_database != null)
            {
                var json = await _database.GetAsync<string>("Configs.Master.PhotoshopPaths");
                if (!string.IsNullOrEmpty(json))
                {
                    pathEntries.AddRange(EditablePathItem.ParseStoredPaths(json));
                }
            }
            
            // Also include global Photoshop Path if not empty and not already added
            var globalPsPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath");
            if (!string.IsNullOrEmpty(globalPsPath) && Directory.Exists(globalPsPath) && !pathEntries.Any(e => e.Path == globalPsPath))
            {
                pathEntries.Add((globalPsPath, EditablePathItem.GetFolderName(globalPsPath)));
            }

            var nodes = await Task.Run(() => 
            {
                var result = new List<MasterNode>();
                foreach (var (path, customName) in pathEntries)
                {
                    if (Directory.Exists(path))
                    {
                        var rootName = !string.IsNullOrWhiteSpace(customName) ? customName : Path.GetFileName(path);
                        if (string.IsNullOrEmpty(rootName)) rootName = path;

                        bool nameMatches = string.IsNullOrEmpty(filter) || rootName.Contains(filter, StringComparison.OrdinalIgnoreCase);
                        
                        List<MasterNode> matchingChildren = new();
                        if (!string.IsNullOrEmpty(filter) && !nameMatches)
                        {
                            matchingChildren = ScanDirectoryImages(path, filter).ToList();
                        }

                        if (string.IsNullOrEmpty(filter) || nameMatches || matchingChildren.Any())
                        {
                            string childFilter = nameMatches ? "" : filter;
                            var rootNode = new MasterNode(path, true, (p) => ScanDirectoryImages(p, childFilter), customDisplayName: rootName);
                            
                            if (matchingChildren.Any())
                            {
                                rootNode.SetChildren(matchingChildren);
                                rootNode.IsExpanded = true;
                            }
                            else if (!string.IsNullOrEmpty(filter) && nameMatches)
                            {
                                rootNode.IsExpanded = true;
                            }

                            result.Add(rootNode);
                        }
                    }
                }
                return result;
            });

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
            {
                foreach (var node in nodes) PhotoshopNodes.Add(node);
            });
        }
        finally
        {
            IsBusy = false;
            BusyMessage = "";
        }
    }

    private IEnumerable<MasterNode> ScanDirectoryImages(string path, string filter)
    {
        var results = new List<MasterNode>();
        
        try
        {
            var opts = new EnumerationOptions { IgnoreInaccessible = true };
            
            // 1. Directories — natural sort so "2" comes before "10"
            foreach (var d in Directory.EnumerateDirectories(path, "*", opts)
                .OrderBy(Path.GetFileName, NaturalSortComparer.Instance))
            {
                if (string.IsNullOrEmpty(filter))
                {
                    // No Filter: Standard Lazy Load
                    var subNode = new MasterNode(d, true, (p) => ScanDirectoryImages(p, filter));
                    results.Add(subNode);
                }
                else
                {
                    // Filter: Recursive Logic
                    var dName = Path.GetFileName(d);
                    bool nameMatches = !string.IsNullOrEmpty(dName) && dName.Contains(filter, StringComparison.OrdinalIgnoreCase);
                    
                    List<MasterNode> children = new();
                    if (!nameMatches)
                    {
                        children = ScanDirectoryImages(d, filter).ToList();
                    }

                    if (nameMatches || children.Any())
                    {
                        string childFilter = nameMatches ? "" : filter;
                        var subNode = new MasterNode(d, true, (p) => ScanDirectoryImages(p, childFilter));
                        
                        if (children.Any())
                        {
                            subNode.SetChildren(children);
                            subNode.IsExpanded = true;
                        }
                        
                        results.Add(subNode);
                    }
                }
            }
            
            // 2. Files — natural sort
            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp", ".tiff", ".tif" };
            var files = Directory.EnumerateFiles(path, "*.*", opts)
                .Where(f => extensions.Contains(Path.GetExtension(f)))
                .OrderBy(Path.GetFileName, NaturalSortComparer.Instance);
                
            foreach (var f in files)
            {
                var fName = Path.GetFileName(f);
                bool matches = string.IsNullOrEmpty(filter) || fName.Contains(filter, StringComparison.OrdinalIgnoreCase);
                
                if (matches)
                {
                    results.Add(new MasterNode(f, false));
                }
            }
        }
        catch {}

        return results;
    }


    // Recursive Scanner
    // Recursive Scanner (Now supports Lazy Loading return IEnumerable)
    private IEnumerable<MasterNode> ScanDirectory(string path, string filter)
    {
        var results = new List<MasterNode>();
        
        try
        {
            var opts = new EnumerationOptions { IgnoreInaccessible = true };
            
            // Subdirectories — natural sort so "2" comes before "10"
            foreach (var d in Directory.EnumerateDirectories(path, "*", opts)
                .OrderBy(Path.GetFileName, NaturalSortComparer.Instance))
            {
                if (string.IsNullOrEmpty(filter))
                {
                    // Standard
                    var subNode = new MasterNode(d, true, (p) => ScanDirectory(p, filter));
                    results.Add(subNode);
                }
                else
                {
                    // Filter Mode
                    var dName = Path.GetFileName(d);
                    bool nameMatches = !string.IsNullOrEmpty(dName) && dName.Contains(filter, StringComparison.OrdinalIgnoreCase);
                    
                    List<MasterNode> children = new();
                    if (!nameMatches)
                    {
                        children = ScanDirectory(d, filter).ToList();
                    }
                    
                    if (nameMatches || children.Any())
                    {
                        string childFilter = nameMatches ? "" : filter;
                        var subNode = new MasterNode(d, true, (p) => ScanDirectory(p, childFilter));
                        
                        if (children.Any())
                        {
                            subNode.SetChildren(children);
                            subNode.IsExpanded = true;
                        }
                        results.Add(subNode);
                    }
                }
            }
            
            // Files (.psd, .psb) — natural sort
            var files = Directory.EnumerateFiles(path, "*.*", opts)
                .Where(f => f.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".psb", StringComparison.OrdinalIgnoreCase))
                .OrderBy(Path.GetFileName, NaturalSortComparer.Instance);
                
            foreach (var f in files)
            {
                var fName = Path.GetFileName(f);
                
                bool matches = string.IsNullOrEmpty(filter) || fName.Contains(filter, StringComparison.OrdinalIgnoreCase);
                
                if (matches)
                {
                    var node = new MasterNode(f, false)
                    {
                        ThumbnailSourcePath = Services.ThumbnailCacheService.ResolvePairJpg(f)
                    };
                    results.Add(node);
                }
            }
        }
        catch {}

        return results;
    }




        [ObservableProperty]
        private object? _selectedBatchItem;

        /// <summary>Root yang sudah di-hook PropertyChanged-nya (biar tidak dobel subscribe).</summary>
        private readonly System.Collections.Generic.HashSet<BatchFolderRoot> _hookedRoots = new();

        /// <summary>
        /// Isi tree kolom SOURCE. Kalau cuma satu source, baris root tidak ditampilkan
        /// dan isi foldernya langsung jadi baris teratas (nama folder sudah ada di header).
        /// </summary>
        public System.Collections.IEnumerable SourceTreeItems => BuildTreeItems(r => r.SourceRoot?.Children);

        /// <summary>Isi tree kolom OUTPUT / MASTER.</summary>
        public System.Collections.IEnumerable OutputTreeItems => BuildTreeItems(r => r.OutputRoot?.Children);

        /// <summary>True kalau folder output belum ada (dipakai chip "(pending)" di header).</summary>
        public bool IsOutputPending => SourceFolders.Count == 1 && SourceFolders[0]?.OutputRoot is null;

        private System.Collections.IEnumerable BuildTreeItems(System.Func<BatchFolderRoot, System.Collections.IEnumerable?> childrenSelector)
        {
            if (SourceFolders.Count == 1)
            {
                return childrenSelector(SourceFolders[0]) ?? System.Linq.Enumerable.Empty<BatchNodeItem>();
            }
            return SourceFolders;
        }

        /// <summary>Pantau root supaya tree ikut update saat folder source/output di-rescan.</summary>
        private void HookRootForTree(BatchFolderRoot root)
        {
            if (!_hookedRoots.Add(root)) return;
            root.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(BatchFolderRoot.SourceRoot) or nameof(BatchFolderRoot.OutputRoot))
                {
                    NotifyTreeItemsChanged();
                }
            };
        }

        private void NotifyTreeItemsChanged()
        {
            OnPropertyChanged(nameof(SourceTreeItems));
            OnPropertyChanged(nameof(OutputTreeItems));
            OnPropertyChanged(nameof(IsOutputPending));
        }

        /// <summary>
        /// Baris root pada tree hanya perlu tampil kalau ada lebih dari satu source.
        /// Untuk satu folder, namanya sudah ditampilkan di header kolom.
        /// </summary>
        [ObservableProperty]
        private bool _showRootRows = true;

        /// <summary>Nama folder yang tampil di header kolom SOURCE (bukan lagi label "SOURCE / INPUT").</summary>
        public string HeaderSourceName =>
            (SelectedBatchItem as BatchFolderRoot)?.DisplayName
            ?? SourceFolders.FirstOrDefault()?.DisplayName
            ?? SourceFolders.FirstOrDefault()?.FolderName
            ?? "SOURCE";

        /// <summary>Nama folder yang tampil di header kolom OUTPUT/MASTER.</summary>
        public string HeaderOutputName =>
            (SelectedBatchItem as BatchFolderRoot)?.OutputHeader
            ?? SourceFolders.FirstOrDefault()?.OutputHeader
            ?? SourceFolders.FirstOrDefault()?.FolderName
            ?? "OUTPUT";

        private void UpdateRootRowVisibility()
        {
            ShowRootRows = SourceFolders.Count > 1;
            OnPropertyChanged(nameof(HeaderSourceName));
            OnPropertyChanged(nameof(HeaderOutputName));
            NotifyTreeItemsChanged();
        }

        partial void OnSelectedBatchItemChanged(object? value)
        {
            UpdateRootRowVisibility();
            if (value is BatchNodeItem node)
            {
                // Update Target
                _currentTargetNode = node;
                
                if (node.IsDirectory)
                {
                    MasterBrowserTargetPath = node.FullPath;
                    MasterBrowserTargetName = node.Name;
                }
                else
                {
                    MasterBrowserTargetPath = Path.GetDirectoryName(node.FullPath) ?? "";
                    MasterBrowserTargetName = Path.GetFileName(MasterBrowserTargetPath);
                }

                // Auto Switch to Master Browser (index 1)
                SelectedActivityMode = 1;
            }
            else if (value is BatchFolderRoot root)
            {
                // Try to use SourceRoot if available, otherwise just set path
                if (root.SourceRoot != null) _currentTargetNode = root.SourceRoot;
                
                MasterBrowserTargetPath = root.SourcePath;
                MasterBrowserTargetName = root.DisplayName;
                SelectedActivityMode = 1;
            }
            
            _ = LoadMasterNodes();
        }

    private void OpenMasterBrowser(BatchNodeItem target, string side)
    {
        _currentTargetNode = target;
        MasterBrowserTargetName = target.Name;
        MasterBrowserTargetPath = target.FullPath; 
        
        // If node is a file, use parent dir
        if (!target.IsDirectory)
        {
             MasterBrowserTargetPath = Path.GetDirectoryName(target.FullPath) ?? "";
        }

        _ = LoadMasterNodes(); // Load data

        if (side == "Left")
        {
            IsMasterBrowserOpenLeft = true;
            IsMasterBrowserOpenRight = false; // Close other
        }
        else
        {
            IsMasterBrowserOpenRight = true;
            IsMasterBrowserOpenLeft = false;
        }
    }

    [RelayCommand]
    private void CloseMasterBrowser()
    {
        IsMasterBrowserOpenLeft = false;
        IsMasterBrowserOpenRight = false;
        _currentTargetNode = null;
        MasterSearchText = "";
    }

    [RelayCommand]
    private async Task CopyMasterFile(MasterNode item)
    {
        if (item.IsDirectory) return; // Can't copy folder directly yet

        if (string.IsNullOrEmpty(MasterBrowserTargetPath) || !Directory.Exists(MasterBrowserTargetPath))
        {
            _logService?.AddLog("[ERROR] Target folder not found.");
            return;
        }

        IsCopying = true;
        
        // Log Start
        if (_logService != null)
        {
             await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
             {
                 _logService.AddLog($"[INFO] Copying {item.Name}...");
             });
        }

        var source = item.FullPath;
        var dest = Path.Combine(MasterBrowserTargetPath, item.Name);

        // Auto Rename Logic if Exists
        if (File.Exists(dest))
        {
            string nameNoExt = Path.GetFileNameWithoutExtension(dest);
            string ext = Path.GetExtension(dest);
            int count = 1;
            while (File.Exists(dest))
            {
                dest = Path.Combine(MasterBrowserTargetPath, $"{nameNoExt} ({count}){ext}");
                count++;
            }
        }

        try
        {
             // Copy in background
             BusyMessage = WorkflowText("workflowmsg.batch.copying", "Copying {0}…", item.Name);
             IsBusy = true;
             
             await Task.Run(() => File.Copy(source, dest));
             
             // Refresh Target Node Children
             if (_currentTargetNode != null)
             {
                 await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                 {
                     _currentTargetNode.LoadChildren(); 
                 });
             }
             
             // Notify explorer instances to refresh their file list
             WeakReferenceMessenger.Default.Send(new ExplorerRefreshRequestMessage());
             
             if (_logService != null)
             {
                 await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                 {
                     _logService.AddLog($"[INFO] Copied: {Path.GetFileName(dest)}");
                 });
            }
        }
        catch (Exception ex)
        {
            if (_logService != null)
            {
                 await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                 {
                     _logService.AddLog($"[ERROR] Copy failed: {ex.Message}");
                 });
            }
        }
        finally
        {
            IsCopying = false;
            IsBusy = false;
            BusyMessage = "";
        }
    }

    [RelayCommand]
    private async Task SendToPhotoshop(MasterNode item)
    {
        if (item.IsDirectory) return;
        
        IsBusy = true;
        BusyMessage = WorkflowText("workflowmsg.batch.placing", "Placing {0}…", item.Name);
        
        try
        {
             // Use Place Embedded Logic
             // 1. Write target to temp
             var tempFile = Path.Combine(Path.GetTempPath(), "bmachine_place_target.txt");
             await File.WriteAllTextAsync(tempFile, item.FullPath);
             
             // 2. Resolve script path
             var scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action", "_place_on_layer.jsx");
             
             if (File.Exists(scriptPath))
             {
                 // 3. Run Jsx
                 // We need a Photoshop Path.
                 var psPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath");
                 if (!string.IsNullOrEmpty(psPath) && _platformService.IsExecutableValid(psPath))
                 {
                      _platformService.RunJsxInPhotoshop(scriptPath, psPath);
                      _logService?.AddLog($"[INFO] Sent to Photoshop: {item.Name}");
                 }
                 else
                 {
                      // Fallback: Just open file if PS not found/configured
                      _logService?.AddLog("[WARN] Photoshop path not configured. Opening file normally.");
                      await SendFileToPhotoshop(item.FullPath, item.Name);
                 }
             }
             else
             {
                 _logService?.AddLog("[ERROR] Script '_place_on_layer.jsx' not found.");
                 // Fallback
                 await SendFileToPhotoshop(item.FullPath, item.Name);
             }
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Photoshop integration failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            BusyMessage = "";
        }
    }

    public async Task SendFileToPhotoshop(string fullPath, string name)
    {
        try 
        {
             // Log
            _logService?.AddLog($"[INFO] Opening in Photoshop: {name}");
            
            await Task.Run(async () => 
            {
                // Fallback Reveal? Maybe not needed for direct open
                // _platformService.RevealFileInExplorer(fullPath); 
                
                // Try to Find Photoshop executable or just Shell Execute
                // 1. Try User Configured Path
                string psPath = "";
                if (_database != null)
                {
                     psPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath") ?? "";
                }

                // 2. Fallback to Helper
                if (string.IsNullOrEmpty(psPath) || !_platformService.IsExecutableValid(psPath))
                {
                    var psPaths = _platformService.GetPhotoshopSearchPaths();
                    psPath = psPaths.FirstOrDefault(p => _platformService.IsExecutableValid(p));
                }
                
                if (!string.IsNullOrEmpty(psPath) && _platformService.IsExecutableValid(psPath))
                {
                     // Use specific Photoshop executable
                     Process.Start(new ProcessStartInfo(psPath) { Arguments = $"\"{fullPath}\"", UseShellExecute = false });
                }
                else
                {
                    // Default Shell Execute (System Default)
                    Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true });
                    if (string.IsNullOrEmpty(psPath)) 
                    {
                         _logService?.AddLog("[WARN] Photoshop path not found, using system default.");
                    }
                }
            });
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Failed to open: {ex.Message}");
        }
    }


    // --- SCRIPT EXECUTION CONTROLS ---
    
    // Event to request file/folder picker from View
    public event Func<Task<string?>>? RequestMasterPathBrowse;
    public event Func<string, Task<string?>>? RequestManualReplaceFolderBrowse;

    /// <summary>
    /// Snapshot of all items currently selected in the SOURCE TreeView (multi-select).
    /// Updated by the View on SelectionChanged; Replace (Auto) uses this to batch
    /// replace every selected folder at once instead of only the right-clicked one.
    /// </summary>
    [ObservableProperty]
    private System.Collections.Generic.List<object> _selectedSourceItems = new();

    /// <summary>
    /// Snapshot of all items currently selected in the OUTPUT TreeView (multi-select).
    /// </summary>
    [ObservableProperty]
    private System.Collections.Generic.List<object> _selectedOutputItems = new();

    /// <summary>
    /// True when the most recent Replace (Auto) run came from a multi-selection
    /// (more than one folder selected). Drives logging + report title.
    /// </summary>
    [ObservableProperty]
    private bool _isMultiSelectionActive;

    [RelayCommand]
    private Task ReplaceSourceAuto(object? target) => ReplaceBatchFolderAsync(target, isOutputSide: false, manual: false);

    [RelayCommand]
    private Task ReplaceSourceManual(object? target) => ReplaceBatchFolderAsync(target, isOutputSide: false, manual: true);

    [RelayCommand]
    private Task ReplaceOutputAuto(object? target) => ReplaceBatchFolderAsync(target, isOutputSide: true, manual: false);

    [RelayCommand]
    private Task ReplaceOutputManual(object? target) => ReplaceBatchFolderAsync(target, isOutputSide: true, manual: true);

    /// <summary>
    /// View hook: push the currently selected items in the SOURCE tree to the VM
    /// so Replace (Auto) can batch-process the whole multi-selection.
    /// </summary>
    public void UpdateSelectedSourceItems(System.Collections.IEnumerable items)
    {
        var list = new System.Collections.Generic.List<object>();
        foreach (var i in items) if (i != null) list.Add(i);
        SelectedSourceItems = list;
        IsMultiSelectionActive = SelectedSourceItems.Count > 1;
    }

    /// <summary>
    /// View hook: push the currently selected items in the OUTPUT tree to the VM.
    /// </summary>
    public void UpdateSelectedOutputItems(System.Collections.IEnumerable items)
    {
        var list = new System.Collections.Generic.List<object>();
        foreach (var i in items) if (i != null) list.Add(i);
        SelectedOutputItems = list;
        IsMultiSelectionActive = SelectedOutputItems.Count > 1;
    }

    private async Task ReplaceBatchFolderAsync(object? target, bool isOutputSide, bool manual)
    {
        // MULTI-SELECT AUTO-REPLACE:
        // Kalau user men-ganti (shift/ctrl) beberapa folder di TreeView lalu klik
        // "Replace (Auto)" dari context menu, SEMUA folder terpilih diproses sekaligus.
        // Target dari context menu (right-click) hanya dipakai sebagai fallback
        // kalau memang hanya 1 item yang terpilih.
        if (!manual)
        {
            var selection = isOutputSide ? SelectedOutputItems : SelectedSourceItems;
            if (selection.Count > 1)
            {
                var pairs = new List<string[]>();
                foreach (var obj in selection)
                {
                    if (!TryResolveReplaceFolders(obj, isOutputSide, out var o, out var s, out var err))
                    {
                        _logService?.AddLog($"[WARN] Replace: skipping {obj}: {err}");
                        continue;
                    }
                    pairs.Add(new[] { o, s });
                }

                if (pairs.Count == 0)
                {
                    _logService?.AddLog("[ERROR] Replace (Auto multi): no valid pairs from selection.");
                    return;
                }

                await LaunchReplaceScriptAsync(pairs.ToArray());
                return;
            }
        }

        if (!TryResolveReplaceFolders(target, isOutputSide, out var outputPath, out var sourcePath, out var error))
        {
            _logService?.AddLog($"[ERROR] Replace: {error}");
            return;
        }

        if (manual)
        {
            var title = isOutputSide
                ? "Select matching Source / Input folder"
                : "Select matching Output / Master folder";
            if (RequestManualReplaceFolderBrowse == null)
            {
                _logService?.AddLog("[ERROR] Replace: folder picker is unavailable.");
                return;
            }

            var selectedPath = await RequestManualReplaceFolderBrowse.Invoke(title);
            if (string.IsNullOrWhiteSpace(selectedPath)) return;
            if (isOutputSide) sourcePath = selectedPath;
            else outputPath = selectedPath;
        }

        await LaunchReplaceScriptAsync(outputPath, sourcePath);
    }

    private bool TryResolveReplaceFolders(object? target, bool isOutputSide, out string outputPath, out string sourcePath, out string error)
    {
        outputPath = "";
        sourcePath = "";
        error = "Select a folder in the Batch Source or Output tree.";

        BatchFolderRoot? root;
        string clickedPath;
        string relativePath;

        if (target is BatchFolderRoot batchRoot)
        {
            root = batchRoot;
            clickedPath = isOutputSide ? batchRoot.OutputPath : batchRoot.SourcePath;
            relativePath = "";
        }
        else if (target is BatchNodeItem node && node.IsDirectory)
        {
            clickedPath = node.FullPath;
            root = null;
            relativePath = "";

            foreach (var candidate in SourceFolders)
            {
                var candidateRoot = isOutputSide ? candidate.OutputPath : candidate.SourcePath;
                if (!TryGetRelativePath(candidateRoot, clickedPath, out var candidateRelative)) continue;
                if (root == null || candidateRoot.Length > (isOutputSide ? root.OutputPath.Length : root.SourcePath.Length))
                {
                    root = candidate;
                    relativePath = candidateRelative;
                }
            }
        }
        else
        {
            return false;
        }

        if (root == null)
        {
            error = "The selected folder is not part of a Batch Source/Output pair.";
            return false;
        }

        outputPath = CombineBatchPath(root.OutputPath, relativePath);
        sourcePath = CombineBatchPath(root.SourcePath, relativePath);
        if (isOutputSide) outputPath = clickedPath;
        else sourcePath = clickedPath;
        error = "";
        return true;
    }

    private static bool TryGetRelativePath(string rootPath, string targetPath, out string relativePath)
    {
        relativePath = "";
        if (string.IsNullOrWhiteSpace(rootPath) || string.IsNullOrWhiteSpace(targetPath)) return false;
        try
        {
            var normalizedRoot = Path.GetFullPath(rootPath);
            var normalizedTarget = Path.GetFullPath(targetPath);
            if (string.Equals(normalizedRoot, normalizedTarget, StringComparison.OrdinalIgnoreCase)) return true;
            var prefix = Path.TrimEndingDirectorySeparator(normalizedRoot) + Path.DirectorySeparatorChar;
            if (!normalizedTarget.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            relativePath = Path.GetRelativePath(normalizedRoot, normalizedTarget);
            return relativePath != ".." && !relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private static string CombineBatchPath(string rootPath, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(rootPath)) return "";
        return string.IsNullOrEmpty(relativePath) ? rootPath : Path.Combine(rootPath, relativePath);
    }

    private async Task LaunchReplaceScriptAsync(string outputPath, string sourcePath)
    {
        await LaunchReplaceScriptAsync(new[] { new[] { outputPath, sourcePath } });
    }

    /// <summary>
    /// Launches replace.jsx with one or more (Output, Source) folder pairs.
    /// All pairs are executed sequentially inside Photoshop in a single invocation,
    /// then a combined report is shown at the end.
    /// </summary>
    private async Task LaunchReplaceScriptAsync(string[][] pairs)
    {
        if (_database == null)
        {
            _logService?.AddLog("[ERROR] Replace: Photoshop path settings are unavailable.");
            return;
        }

        var validPairs = new List<string[]>();
        foreach (var pair in pairs)
        {
            var outputPath = pair[0];
            var sourcePath = pair[1];
            if (string.IsNullOrWhiteSpace(outputPath) || !Directory.Exists(outputPath))
            {
                _logService?.AddLog($"[ERROR] Replace: Output/Master folder not found: {outputPath}");
                continue;
            }
            if (string.IsNullOrWhiteSpace(sourcePath) || !Directory.Exists(sourcePath))
            {
                _logService?.AddLog($"[ERROR] Replace: Source/Input folder not found: {sourcePath}");
                continue;
            }
            validPairs.Add(new[] { outputPath, sourcePath });
        }

        if (validPairs.Count == 0)
        {
            _logService?.AddLog("[ERROR] Replace: no valid Master/Output + Input/Source pairs to run.");
            return;
        }

        try
        {
            var photoshopPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath") ?? "";
            if (string.IsNullOrWhiteSpace(photoshopPath) || !_platformService.IsExecutableValid(photoshopPath))
            {
                _logService?.AddLog("[ERROR] Replace: Configure a valid Photoshop executable in Settings first.");
                return;
            }

            var scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "Action", "replace.jsx");
            if (!File.Exists(scriptPath))
            {
                _logService?.AddLog($"[ERROR] Replace: replace.jsx was not found at {scriptPath}");
                return;
            }

            var folderPairs = validPairs
                .Select(p => new { SourcePath = p[1], OutputPath = p[0] })
                .ToList();

            var context = new
            {
                SourceFolders = folderPairs,
                OutputBasePath = Path.GetDirectoryName(validPairs[0][0]) ?? validPairs[0][0],
                UseInput = true,
                UseOutput = true,
                MasterTemplatePath = validPairs[0][0],
                BatchAutoReplace = true
            };
            var json = System.Text.Json.JsonSerializer.Serialize(context);
            var wrapperPath = Path.Combine(Path.GetTempPath(), $"bmachine_replace_auto_{Guid.NewGuid():N}.jsx");
            var wrapper = "$.global.BMachineBatchContext = " + json + ";\n" +
                          "$.evalFile(new File(" + System.Text.Json.JsonSerializer.Serialize(scriptPath) + "));\n" +
                          "delete $.global.BMachineBatchContext;\n";
            await File.WriteAllTextAsync(wrapperPath, wrapper, new System.Text.UTF8Encoding(false));

            // The wrapper delivers this invocation's exact paths directly to replace.jsx.
            _platformService.RunJsxInPhotoshop(wrapperPath, photoshopPath);
            _logService?.AddLog($"[INFO] Replace launched ({validPairs.Count} pair(s)).");
            foreach (var p in validPairs)
            {
                _logService?.AddLog($"[INFO]   Master: {p[0]} | Input: {p[1]}");
            }
            _logService?.AddLog($"[INFO] Replace wrapper: {wrapperPath}");
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Replace launch failed: {ex.Message}");
        }
    }

    // --- REPLACE ALL (multi-pair auto) ---

    [RelayCommand]
    private async Task ReplaceAllAuto()
    {
        if (SourceFolders == null || SourceFolders.Count == 0)
        {
            _logService?.AddLog("[ERROR] Replace All: no batch source/output pairs loaded.");
            return;
        }

        var pairs = new List<string[]>();
        foreach (var root in SourceFolders)
        {
            if (string.IsNullOrWhiteSpace(root.OutputPath) || string.IsNullOrWhiteSpace(root.SourcePath)) continue;
            if (!Directory.Exists(root.OutputPath) || !Directory.Exists(root.SourcePath)) continue;
            pairs.Add(new[] { root.OutputPath, root.SourcePath });
        }

        if (pairs.Count == 0)
        {
            _logService?.AddLog("[ERROR] Replace All: no valid Master/Output + Input/Source pairs available.");
            return;
        }

        await LaunchReplaceScriptAsync(pairs.ToArray());
    }

    /// <summary>
    /// The selected Master Template Folder path (e.g. D:\MASTER).
    /// </summary>
    [ObservableProperty]
    private string _masterTemplatePath = "";

    [RelayCommand]
    private async Task BrowseMaster()
    {
        if (RequestMasterPathBrowse != null)
        {
            var path = await RequestMasterPathBrowse.Invoke();
            if (!string.IsNullOrEmpty(path))
            {
                MasterTemplatePath = path;
                // Save to DB (Last Used Template Path)
                if (_database != null)
                {
                    await _database.SetAsync("Configs.Master.LastTemplatePath", path);
                }
            }
        }
    }
    
    [ObservableProperty]
    private ObservableCollection<BatchScriptOption> _masterScriptOptions = new();

    // Redundant but useful for ItemsControl binding specifically (if separate sorting needed later)
    public ObservableCollection<BatchScriptOption> MasterScriptOrderList => MasterScriptOptions;

    [ObservableProperty]
    private ObservableCollection<BatchScriptOption> _actionScriptOptions = new();

    // Store selected PATH
    [ObservableProperty]
    private string _selectedMasterScript = "";

    [ObservableProperty]
    private string _selectedActionScript = "";
    
    // Helper objects for AutoCompleteBox binding
    [ObservableProperty]
    private BatchScriptOption? _selectedMasterOption;

    [ObservableProperty]
    private BatchScriptOption? _selectedActionOption;

    partial void OnSelectedMasterOptionChanged(BatchScriptOption? value)
    {
        if (value != null) SelectedMasterScript = value.Path;
    }

    partial void OnSelectedActionOptionChanged(BatchScriptOption? value)
    {
        if (value != null) SelectedActionScript = value.Path;
    }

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
                
                try 
                {
                    _scriptAliases = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, ScriptConfig>>(json) ?? new();
                }
                catch
                {
                    _scriptAliases = new(); 
                }
            }
        }
        catch 
        { 
            _scriptAliases = new(); 
        }
    }

    /// <summary>
    /// Load script lists off the UI thread to avoid freezing. Icon resolution runs on UI thread.
    /// </summary>
    private async Task LoadScriptsAsync()
    {
        var prevMaster = SelectedMasterScript;
        var prevAction = SelectedActionScript;
        List<BatchScriptOption>? sortedMasterList = null;
        List<BatchScriptOption>? sortedActionList = null;

        try
        {
            await Task.Run(() =>
            {
                LoadMetadata();
                var baseDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts");
                if (!string.IsNullOrEmpty(CustomScriptsPath) && Directory.Exists(CustomScriptsPath))
                    baseDir = CustomScriptsPath;

                // 1. Master Scripts (IconGeometry set on UI thread)
                var masterList = new List<(BatchScriptOption Option, int Order)>();
                var masterDir = Path.Combine(baseDir, "Master");
                if (Directory.Exists(masterDir))
                {
                    foreach (var f in Directory.GetFiles(masterDir, "*.*").Where(f => f.EndsWith(".py")))
                    {
                        var fname = Path.GetFileName(f);
                        // Helper internal ber-prefix "_" (mis. _photoshop_utils.py) BUKAN tombol master:
                        // file itu library yang di-import skrip lain, bukan sesuatu yang dijalankan user.
                        // Samakan dengan SettingsViewModel.LoadScriptsForAsync yang sudah menyaringnya.
                        if (fname.StartsWith("_")) continue;

                        // Ikon mata di MASTER SCRIPT: "enabled" = false -> tidak jadi tombol.
                        bool hasAlias = _scriptAliases.TryGetValue(fname, out var config);
                        if (hasAlias && !config!.Enabled) continue;

                        // buat_master_duplikat.py punya tombol tersendiri di panel OUTPUT (posisi ditandai
                        // user), jadi TIDAK ikut deretan tombol footer master. Dia hanya muncul di footer
                        // kalau user sendiri menyalakan ikon matanya di MASTER SCRIPT (enabled = true).
                        if (fname.Equals("buat_master_duplikat.py", StringComparison.OrdinalIgnoreCase)
                            && !(hasAlias && config!.Enabled)) continue;

                        string display = Path.GetFileNameWithoutExtension(fname);
                        int order = 9999;
                        if (hasAlias)
                        {
                            display = config!.Name;
                            order = config!.Order;
                        }
                        masterList.Add((new BatchScriptOption
                        {
                            Name = display,
                            OriginalName = fname,
                            Path = f,
                            IconGeometry = null
                        }, order));
                    }
                }
                sortedMasterList = masterList.OrderBy(x => x.Order).ThenBy(x => x.Option.Name).Select(x => x.Option).ToList();

                // 2. Action Scripts (JSX + PYW)
                var actionList = new List<(BatchScriptOption Option, int Order)>();
                var actionDir = Path.Combine(baseDir, "Action");
                if (Directory.Exists(actionDir))
                {
                    foreach (var f in Directory.GetFiles(actionDir, "*.jsx"))
                    {
                        var fname = Path.GetFileName(f);
                        string display = Path.GetFileNameWithoutExtension(fname);
                        int order = 9999;
                        if (_scriptAliases.TryGetValue(fname, out var ac))
                        {
                            display = ac.Name;
                            order = ac.Order;
                        }
                        actionList.Add((new BatchScriptOption { Name = display, Path = f }, order));
                    }
                }
                foreach (var f in Directory.GetFiles(baseDir, "*.pyw"))
                {
                    var fname = Path.GetFileName(f);
                    string display = Path.GetFileNameWithoutExtension(fname);
                    int order = 9999;
                    if (_scriptAliases.TryGetValue(fname, out var ac))
                    {
                        display = ac.Name;
                        order = ac.Order;
                    }
                    actionList.Add((new BatchScriptOption { Name = display, Path = f }, order));
                }
                sortedActionList = actionList.OrderBy(x => x.Order).ThenBy(x => x.Option.Name).Select(x => x.Option).ToList();
            });

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (sortedMasterList == null || sortedActionList == null) return;
                // Resolve icons on UI thread (TryGetResource requires it)
                foreach (var opt in sortedMasterList)
                {
                    if (!string.IsNullOrEmpty(opt.OriginalName) && _scriptAliases.TryGetValue(opt.OriginalName, out var config) && !string.IsNullOrEmpty(config.IconKey))
                    {
                        if (Avalonia.Application.Current?.TryGetResource(config.IconKey, null, out var res) == true && res is Avalonia.Media.StreamGeometry g)
                            opt.IconGeometry = g;
                    }
                }
                MasterScriptOptions = new ObservableCollection<BatchScriptOption>(sortedMasterList);
                OnPropertyChanged(nameof(MasterScriptOrderList));
                if (MasterScriptOptions.Count > 0)
                {
                    var toSelect = MasterScriptOptions.FirstOrDefault(x => x.Path == prevMaster) ?? MasterScriptOptions[0];
                    SelectedMasterOption = toSelect;
                }
                ActionScriptOptions = new ObservableCollection<BatchScriptOption>(sortedActionList);
                if (ActionScriptOptions.Count > 0)
                {
                    var toSelect = ActionScriptOptions.FirstOrDefault(x => x.Path == prevAction) ?? ActionScriptOptions[0];
                    SelectedActionOption = toSelect;
                }
            });
        }
        catch { }
    }

    /// <summary>
    /// Execute Buat Master Duplikat directly from the dedicated button in the Output panel.
    /// </summary>
    [RelayCommand]
    private async Task ExecuteBuatMasterDuplikat()
    {
        if (IsProcessing) return;

        var baseDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts");
        if (!string.IsNullOrEmpty(CustomScriptsPath) && Directory.Exists(CustomScriptsPath))
            baseDir = CustomScriptsPath;

        var scriptPath = Path.Combine(baseDir, "Master", "buat_master_duplikat.py");
        if (!File.Exists(scriptPath))
        {
            _logService?.AddLog("[ERROR] Script buat_master_duplikat.py tidak ditemukan.");
            return;
        }

        SelectedMasterScript = scriptPath;
        await ExecuteMaster();
    }

    /// <summary>
    /// Execute Buat Master directly from the dedicated button in the Output panel.
    /// </summary>
    [RelayCommand]
    private async Task ExecuteBuatMaster()
    {
        if (IsProcessing) return;

        var baseDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts");
        if (!string.IsNullOrEmpty(CustomScriptsPath) && Directory.Exists(CustomScriptsPath))
            baseDir = CustomScriptsPath;

        var scriptPath = Path.Combine(baseDir, "Master", "buat_master.py");
        if (!File.Exists(scriptPath))
        {
            _logService?.AddLog("[ERROR] Script buat_master.py tidak ditemukan.");
            return;
        }

        SelectedMasterScript = scriptPath;
        await ExecuteMaster();
    }

    /// <summary>
    /// Execute a specific Master script directly from the UI button.
    /// </summary>
    [RelayCommand]
    private async Task ExecuteSpecificMaster(BatchScriptOption option)
    {
        if (option == null) return;
        SelectedMasterScript = option.Path; // Set selection
        await ExecuteMaster(); // Execute standard logic
    }

    [RelayCommand]
    private async Task ExecuteMaster()
    {
        if (string.IsNullOrEmpty(SelectedMasterScript) || !HasFolders) return;
        
        IsProcessing = true;
        
        var scriptName = Path.GetFileName(SelectedMasterScript);
        _logService?.AddLog($"[INFO] Memulai Batch Master: {scriptName}");

        // Broadcast Start
        WeakReferenceMessenger.Default.Send(new ProcessStatusMessage(true, scriptName));

        try
        {
            // --- Determine Master Paths based on Script Type ---
            string masterPrimary = "";
            string masterSecondary = "";
            string masterTertiary = "";
            string okeBasePath = await _database.GetAsync<string>("Configs.Master.OkeBase") ?? ""; // Fetch OKE BASE
            string userName = await _database.GetAsync<string>("User.Name") ?? "USER"; // Fetch User Name

            string lowerScript = scriptName.ToLower();

            if (_database != null)
            {
                if (lowerScript.Contains("wisuda"))
                {
                    // Wisuda: 10RP (Primary), 8R (Secondary)
                    masterPrimary = await _database.GetAsync<string>("Configs.Master.Wisuda10RP") ?? "";
                    masterSecondary = await _database.GetAsync<string>("Configs.Master.Wisuda8R") ?? "";
                }
                else if (lowerScript.Contains("manasik"))
                {
                    // Manasik: 10RP (Primary), 8R (Secondary)
                    masterPrimary = await _database.GetAsync<string>("Configs.Master.Manasik10RP") ?? "";
                    masterSecondary = await _database.GetAsync<string>("Configs.Master.Manasik8R") ?? "";
                }
                else if (lowerScript.Contains("profesi"))
                {
                     // Profesi: Profesi (Primary), Sporty (Secondary), Profesi8R (Tertiary)
                     masterPrimary = await _database.GetAsync<string>("Configs.Master.Profesi") ?? "";
                     masterSecondary = await _database.GetAsync<string>("Configs.Master.Sporty") ?? "";
                     masterTertiary = await _database.GetAsync<string>("Configs.Master.Profesi8R") ?? "";
                }
                else if (lowerScript.Contains("pasfoto") || lowerScript.Contains("pas_foto"))
                {
                     // Pas Foto
                     masterPrimary = await _database.GetAsync<string>("Configs.Master.PasFoto") ?? "";
                }
                else
                {
                    // Default / Generic: Use manually Browsed Path if available
                    masterPrimary = MasterTemplatePath;
                }
            }
            
            // Fallback if DB lookup empty but Browse button used (Manual override or generic script)
            if (string.IsNullOrEmpty(masterPrimary) && !string.IsNullOrEmpty(MasterTemplatePath))
            {
                masterPrimary = MasterTemplatePath;
            }

            // Validation
            bool isBuatMaster = lowerScript.Contains("buat_master");
            if (string.IsNullOrEmpty(masterPrimary) && !isBuatMaster)
            {
                _logService?.AddLog($"[ERROR] Master Template belum diset untuk '{scriptName}' di Settings > Paths, dan belum dipilih manual.");
                IsProcessing = false;
                return;
            }
            
            if (isBuatMaster)
            {
                masterPrimary = "Auto-detected by Buat Master Orchestrator";
            }
            
            _logService?.AddLog($"[INFO] Master 1: {masterPrimary}");
            if (!string.IsNullOrEmpty(masterSecondary)) _logService?.AddLog($"[INFO] Master 2: {masterSecondary}");
            if (!string.IsNullOrEmpty(masterTertiary)) _logService?.AddLog($"[INFO] Master 3: {masterTertiary}");


            // ALL Root Folders in the list are processed (Implicit selection)
            var rootsToProcess = SourceFolders.ToList(); // All source folders
            
            if (rootsToProcess.Count == 0)
            {
                _logService?.AddLog("[WARNING] Tidak ada folder untuk diproses.");
                IsProcessing = false;
                WeakReferenceMessenger.Default.Send(new ProcessStatusMessage(false));
                return;
            }
            
            _logService?.AddLog($"[INFO] Memproses {rootsToProcess.Count} folder...");

            foreach (var item in rootsToProcess)
            {
                if (string.IsNullOrEmpty(item.SourcePath)) continue;

                _logService?.AddLog($"[INFO] Memproses: {item.DisplayName}...");
                
                // Construct Arguments
                // python batch_wrapper.py --target <script> --pilihan <source> --master <template> --master2 <template2> --output <output>
                
                // Helper to Trim Trailing Slash which causes issue with closing quote logic if passed raw
                // Although ArgumentList handles it, it's safer to be clean.
                string CleanPath(string p) => string.IsNullOrEmpty(p) ? "" : p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                var args = new List<string>
                {
                    "Scripts/batch_wrapper.py",
                    "--target", scriptName,
                    "--pilihan", CleanPath(item.SourcePath), 
                    "--master", CleanPath(masterPrimary),
                    "--master2", CleanPath(masterSecondary),
                    "--output", CleanPath(OutputBasePath), // Pass Base Path only
                    "--okebase", CleanPath(okeBasePath)  // Pass OKE Base
                };

                if (!string.IsNullOrEmpty(masterTertiary))
                {
                    args.Add("--master3");
                    args.Add(CleanPath(masterTertiary));
                }

                // Pass User Name via Environment Variable
                var envVars = new Dictionary<string, string>
                {
                    { "BMACHINE_USER_NAME", userName }
                };

                await Task.Run(async () => await RunPythonProcess(args, envVars));
                
                // Refresh Output
                Avalonia.Threading.Dispatcher.UIThread.Post(() => item.RefreshOutput());
            }
            
            _logService?.AddLog("[SUCCESS] Batch Selesai.");
        }
        catch (Exception ex)
        {
             _logService?.AddLog($"[ERROR] Batch Gagal: {ex.Message}");
        }
        finally
        {
            IsProcessing = false;
            WeakReferenceMessenger.Default.Send(new ProcessStatusMessage(false));
        }
    }
    
    private async Task RunPythonProcess(List<string> args, Dictionary<string, string>? envVars = null)
    {
        try
        {
            // The first argument contains the wrapper script; the service resolves Python.
            string actualScript = "";
            var actualArgs = new List<string>();
            
            if (args.Count > 0)
            {
                actualScript = args[0];
                if (args.Count > 1) actualArgs = args.Skip(1).ToList();
            }
            
            // Resolve script path to absolute if it's relative?
            // "Scripts/batch_wrapper.py" implies relative to BaseDirectory.
            if (!Path.IsPathRooted(actualScript))
            {
                actualScript = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, actualScript);
            }

            await _platformService.RunPythonScriptAsync(
                actualScript, 
                actualArgs, 
                envVars,
                onOutput: (data) => _logService?.AddLog(data),
                onError: (data) => _logService?.AddLog($"[ERROR] {data}")
            );
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Failed to start python: {ex.Message}");
        }
    }
    
    [ObservableProperty] private bool _isProcessing;
    [ObservableProperty] private bool _isUseInputFolder = false;
    [ObservableProperty] private bool _isUseOutputFolder = false;

    [RelayCommand]
    private async Task ExecuteAction()
    {
        if (string.IsNullOrEmpty(SelectedActionScript)) return;

        IsProcessing = true;
        _logService?.AddLog($"[INFO] Menjalankan Action Script: {Path.GetFileName(SelectedActionScript)}");

        try
        {
            // 1. Write Context to Temp File (for script to read if supported)
            var context = new { 
                SourceFolders = SourceFolders.Select(x => new { x.SourcePath, x.OutputPath }).ToList(),
                OutputBasePath = OutputBasePath,
                UseInput = IsUseInputFolder,
                UseOutput = IsUseOutputFolder,
                MasterTemplatePath = MasterTemplatePath
            };
            
            var json = System.Text.Json.JsonSerializer.Serialize(context, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            _logService?.AddLog($"[DEBUG] Context Payload:\n{json}"); // DEBUG LOG
            
            var tempPath = await Services.BmachineContextService.WriteContextAsync(
                json, msg => _logService?.AddLog($"[INFO] Context written to: {msg}"));
            
            _logService?.AddLog($"[INFO] Context written to: {tempPath}");

            // 2. Run Photoshop
            // Assume Photoshop is in PATH or just use 'start' via Process
            // Command: photoshop.exe -r "path/to/script.jsx"
            
            if (SelectedActionScript.EndsWith(".pyw", StringComparison.OrdinalIgnoreCase))
            {
                 // Run Python GUI Script direclty
                 _logService?.AddLog($"[INFO] Launching Python Script: {Path.GetFileName(SelectedActionScript)}");
                 _platformService.RunPythonScript(SelectedActionScript, true);
            }
            else
            {
                // Default: Photoshop Action (.jsx)
                 _logService?.AddLog($"[INFO] Launching Photoshop...");
                 // Need Photoshop path? 
                 // The old code assumed "photoshop" in PATH.
                 // We can lookup or just try "photoshop" if we implement fuzzy search in Service?
                 // Or we can use RunJsxInPhotoshop which requires a path.
                 // Let's get the path from DB first as Best Practice.
                 var photoshopPath = await _database.GetAsync<string>("Configs.Master.PhotoshopPath") ?? "photoshop";
                 
                 _platformService.RunJsxInPhotoshop(SelectedActionScript, photoshopPath);
            }
            
            _logService?.AddLog("[SUCCESS] Script sent to Photoshop.");
        }
        catch (Exception ex)
        {
             _logService?.AddLog($"[ERROR] Action Launch Failed: {ex.Message}");
             _logService?.AddLog("[HINT] Pastikan Photoshop terinstall dan ada di SYSTEM PATH.");
        }
        finally
        {
            IsProcessing = false;
        }
    }
    
    /// <summary>
    /// Open dialog to browse for Master Template folder.
    /// </summary>
    [RelayCommand]
    private async Task BrowseMasterTemplate()
    {
        var topLevel = Avalonia.Controls.TopLevel.GetTopLevel(
            Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop 
            ? desktop.MainWindow : null);
            
        if (topLevel == null) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        {
            Title = WorkflowText("workflowmsg.batch.selectMasterTemplateFolder", "Select Master Template Folder"),
            AllowMultiple = false
        });

        if (folders.Count == 1)
        {
            MasterTemplatePath = folders[0].Path.LocalPath;
             // Save to DB
            if (_database != null)
                await _database.SetAsync("Configs.Master.LastTemplatePath", MasterTemplatePath);
                
            _logService?.AddLog($"[INFO] Master Template set: {MasterTemplatePath}");
        }
    }

    // --- QUICK ACTIONS ---
    [ObservableProperty]
    private string _newFolderName = "";

    [ObservableProperty]
    private bool _isFolderOverlayVisible = false;

    [ObservableProperty]
    private string _folderOverlayTitle = WorkflowText("workflowmsg.batch.newFolder", "New Folder");

    [ObservableProperty]
    private string _folderOverlayType = "Source";

    [ObservableProperty]
    private int _folderOverlayGridColumn;

    [ObservableProperty]
    private string _folderOverlayDescription = "";

    [ObservableProperty]
    private string _folderOverlayStatusMessage = "";

    [ObservableProperty]
    private bool _isFolderOverlayStatusVisible;
    
    [ObservableProperty]
    private bool _isFolderTemplatesVisible = false;

    public System.Collections.ObjectModel.ObservableCollection<string> FolderTemplates { get; } = new();

    [RelayCommand]
    private void OpenFolderOverlay(string type)
    {
        FolderOverlayType = type;
        FolderOverlayTitle = type.Equals("Source", StringComparison.OrdinalIgnoreCase)
            ? WorkflowText("workflowmsg.batch.newSourceFolder", "New Source Folder")
            : WorkflowText("workflowmsg.batch.newOutputFolder", "New Output Folder");
        FolderOverlayGridColumn = type.Equals("Source", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
        FolderOverlayDescription = type.Equals("Source", StringComparison.OrdinalIgnoreCase)
            ? WorkflowText("workflowmsg.batch.folderSourceDescription", "Create inside the selected Source / Input folder.")
            : WorkflowText("workflowmsg.batch.folderOutputDescription", "Create inside the current Output / Master destination.");
        NewFolderName = "";
        IsFolderTemplatesVisible = false;
        SetFolderOverlayStatus("");
        IsFolderOverlayVisible = true;
    }

    [RelayCommand]
    private void CloseFolderOverlay()
    {
        IsFolderOverlayVisible = false;
        IsFolderTemplatesVisible = false;
        NewFolderName = "";
        SetFolderOverlayStatus("");
    }

    private void SetFolderOverlayStatus(string message)
    {
        FolderOverlayStatusMessage = message;
        IsFolderOverlayStatusVisible = !string.IsNullOrWhiteSpace(message);
    }

    [RelayCommand]
    private void ToggleFolderTemplates()
    {
        IsFolderTemplatesVisible = !IsFolderTemplatesVisible;
    }

    [RelayCommand]
    private async Task ApplyFolderTemplate(string template)
    {
        NewFolderName = template;
        SetFolderOverlayStatus("");
        await CreateFolder(FolderOverlayType);
    }
    
    [RelayCommand]
    private async Task AddFolderTemplate()
    {
        if (string.IsNullOrWhiteSpace(NewFolderName))
        {
            SetFolderOverlayStatus(WorkflowText("workflowmsg.batch.folderTemplateNameRequired", "Enter a folder name before saving a template."));
            return;
        }

        var t = NewFolderName.Trim().ToUpper();
        if (!FolderTemplates.Contains(t))
        {
            FolderTemplates.Add(t);
            await SaveFolderTemplatesAsync();
            SetFolderOverlayStatus(WorkflowText("workflowmsg.batch.folderTemplateSaved", "Template saved."));
        }
        else
            SetFolderOverlayStatus(WorkflowText("workflowmsg.batch.folderTemplateExists", "That template is already saved."));
    }

    [RelayCommand]
    private async Task RemoveFolderTemplate(string template)
    {
        if (FolderTemplates.Contains(template))
        {
            FolderTemplates.Remove(template);
            await SaveFolderTemplatesAsync();
        }
    }

    private async Task LoadFolderTemplatesAsync()
    {
        if (_database == null) return;
        var json = await _database.GetAsync<string>("Batch.FolderTemplates");
        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                var list = System.Text.Json.JsonSerializer.Deserialize<List<string>>(json);
                if (list != null && list.Count > 0)
                {
                    Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        FolderTemplates.Clear();
                        foreach (var i in list) FolderTemplates.Add(i);
                    });
                    return;
                }
            }
            catch { }
        }
        
        // Defaults
        Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
        {
            FolderTemplates.Clear();
            FolderTemplates.Add("REVISI");
            FolderTemplates.Add("FINAL");
            FolderTemplates.Add("DESIGN");
            FolderTemplates.Add("ASSETS");
            FolderTemplates.Add("OUTPUT");
            FolderTemplates.Add("EXPORT");
        });
    }

    private async Task SaveFolderTemplatesAsync()
    {
        if (_database == null) return;
        var json = System.Text.Json.JsonSerializer.Serialize(FolderTemplates.ToList());
        await _database.SetAsync("Batch.FolderTemplates", json);
    }

    [RelayCommand]
    private async Task CreateFolder(string targetType)
    {
        if (string.IsNullOrWhiteSpace(NewFolderName))
        {
            SetFolderOverlayStatus(WorkflowText("workflowmsg.batch.folderNameRequired", "Enter a folder name to continue."));
            return;
        }

        SetFolderOverlayStatus("");
        
        string? targetPath = null;
        BatchFolderRoot? itemToRefresh = null;

        // Determine Target Path
        if (targetType.Equals("Source", StringComparison.OrdinalIgnoreCase))
        {
            var root = SourceFolders.FirstOrDefault();
            if (root != null) 
            {
                targetPath = root.SourcePath;
                itemToRefresh = root;
            }
        }
        else if (targetType.Equals("Output", StringComparison.OrdinalIgnoreCase))
        {
             // For Output, we create in the Output Base Path + Relative Path of first item?
             // Or just in the Output Base Path directly if no folder structure?
             // Let's assume user wants to create folder in the Output directory of the first item
             // OR in the main OutputBasePath if it's set.
             
             // Strategy: Try to use the first item's OutputPath
             var root = SourceFolders.FirstOrDefault();
             if (root != null && !string.IsNullOrEmpty(root.OutputPath))
             {
                 targetPath = root.OutputPath;
                 itemToRefresh = root;
             }
             else if (!string.IsNullOrEmpty(OutputBasePath))
             {
                 targetPath = OutputBasePath;
             }
        }

        if (string.IsNullOrEmpty(targetPath))
        {
            _logService?.AddLog("[WARNING] Cannot create folder: Target path not found.");
            SetFolderOverlayStatus(WorkflowText("workflowmsg.batch.folderDestinationMissing", "No destination folder is available for this batch."));
            return;
        }
        
        try
        {
            var newPath = Path.Combine(targetPath, NewFolderName);
            if (!Directory.Exists(newPath))
            {
                Directory.CreateDirectory(newPath);
                
                // Show success (log)
                _logService?.AddLog($"[INFO] Folder Created: {newPath}");
                
                // Refresh
                if (itemToRefresh != null)
                {
                    itemToRefresh.RefreshSource();
                    itemToRefresh.RefreshOutput();
                }
                else
                {
                    Refresh();
                }
                
                // Clear input and close overlay
                NewFolderName = "";
                IsFolderOverlayVisible = false;
                IsFolderTemplatesVisible = false;
                SetFolderOverlayStatus("");
            }
            else
            {
                 _logService?.AddLog($"[WARNING] Folder already exists: {NewFolderName}");
                 SetFolderOverlayStatus(WorkflowText("workflowmsg.batch.folderAlreadyExists", "A folder with that name already exists."));
            }
        }
        catch (Exception ex)
        {
            _logService?.AddLog($"[ERROR] Failed to create folder: {ex.Message}");
            SetFolderOverlayStatus(WorkflowText("workflowmsg.batch.folderCreateFailed", "Could not create the folder: {0}", ex.Message));
        }
    }


    /// <summary>
    /// Load settings from database.
    /// </summary>
    private async Task LoadOutputBasePathAsync()
    {
        if (_database != null)
        {
            OutputBasePath = await _database.GetAsync<string>("Paths.LocalOutput")
                ?? await _database.GetAsync<string>("Configs.Master.LocalOutput") ?? "";
            if (Regular != null) await Regular.RefreshWorkingSetCommand.ExecuteAsync(null);
            MasterTemplatePath = await _database.GetAsync<string>("Configs.Master.LastTemplatePath") ?? "";
            
            // Load custom scripts path
            var customScripts = await _database.GetAsync<string>("Configs.System.ScriptsPath");
            if (!string.IsNullOrEmpty(customScripts) && Directory.Exists(customScripts))
            {
                CustomScriptsPath = customScripts;
            }
        }
        await LoadScriptsAsync();
    }
    
    [ObservableProperty]
    private string _customScriptsPath = "";
    
    [RelayCommand]
    private async Task BrowseScriptsFolder()
    {
        var topLevel = Avalonia.Controls.TopLevel.GetTopLevel(
            Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop 
            ? desktop.MainWindow : null);
            
        if (topLevel == null) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        {
            Title = WorkflowText("workflowmsg.batch.selectScriptsRootFolder", "Select Scripts Root Folder"),
            AllowMultiple = false
        });

        if (folders.Count == 1)
        {
            CustomScriptsPath = folders[0].Path.LocalPath;
            if (_database != null)
                await _database.SetAsync("Configs.System.ScriptsPath", CustomScriptsPath);
            
            _logService?.AddLog($"[INFO] Scripts Path updated: {CustomScriptsPath}");
            await LoadScriptsAsync();
        }
    }

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyMessage = "";

    private string ResolveShortcutTarget(string shortcutPath)
    {
        try
        {
            if (!File.Exists(shortcutPath)) return "";

            string tempVbs = Path.Combine(Path.GetTempPath(), $"resolve_lnk_{System.Guid.NewGuid()}.vbs");
            string script = $@"
                Set wshShell = CreateObject(""WScript.Shell"")
                Set sc = wshShell.CreateShortcut(""{shortcutPath}"")
                WScript.Echo sc.TargetPath
            ";
            
            File.WriteAllText(tempVbs, script);

            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cscript",
                Arguments = $"//Nologo \"{tempVbs}\"",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc != null)
            {
                string target = proc.StandardOutput.ReadToEnd().Trim();
                proc.WaitForExit();
                try { File.Delete(tempVbs); } catch {}
                return target;
            }
            
            try { File.Delete(tempVbs); } catch {}
        }
        catch { }
        return "";
    }
}



