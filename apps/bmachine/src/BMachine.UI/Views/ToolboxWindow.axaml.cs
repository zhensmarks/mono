using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using CommunityToolkit.Mvvm.Messaging;

namespace BMachine.UI.Views;

public partial class ToolboxWindow : Window
{
    private readonly string _settingsPath;
    private Avalonia.Point _advancedDragStartPoint;
    private RenamePreviewItem? _advancedDragTarget;
    private bool _advancedDragCandidate;

    public ToolboxWindow()
    {
        InitializeComponent();
        var vm = new ToolboxViewModel();
        DataContext = vm;
        var advancedTargetPanel = this.FindControl<Control>("NamaAdvancedTargetPanel");
        advancedTargetPanel?.AddHandler(InputElement.PointerPressedEvent, OnAdvancedTargetPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        advancedTargetPanel?.AddHandler(InputElement.PointerMovedEvent, OnAdvancedTargetPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        var advancedPairList = this.FindControl<Control>("NamaAdvancedPairList");
        advancedPairList?.AddHandler(DragDrop.DragOverEvent, OnAdvancedPairDragOver, RoutingStrategies.Bubble, handledEventsToo: true);
        advancedPairList?.AddHandler(DragDrop.DropEvent, OnAdvancedPairDrop, RoutingStrategies.Bubble, handledEventsToo: true);

        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ToolboxViewModel.CurrentTab) or nameof(ToolboxViewModel.IsOverlayOpen))
                UpdateResponsiveLayout();
        };

        vm.PsdBucinVM.OnTypingModeExecuted += () =>
        {
            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
            {
                await System.Threading.Tasks.Task.Delay(50);
                var txt = this.FindControl<AutoCompleteBox>("TypingModeTextBox");
                if (txt != null)
                {
                    txt.IsDropDownOpen = false;
                    var innerTextBox = txt.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
                    (innerTextBox ?? (Control)txt).Focus();
                }
            }, Avalonia.Threading.DispatcherPriority.Background);
        };

        // Drag & Drop
        AddHandler(DragDrop.DropEvent, Drop, handledEventsToo: true);
        DragDrop.SetAllowDrop(this, true);

        // Window state memory
        var bmachineDir = BMachine.Core.Platform.PlatformServiceFactory.Get().GetAppDataDirectory();
        _settingsPath = Path.Combine(bmachineDir, "ToolboxWindowState.json");
        LoadWindowState();
        SizeChanged += (_, _) => UpdateResponsiveLayout();
        Opened += (_, _) => UpdateResponsiveLayout();
    }

    private void UpdateResponsiveLayout()
    {
        var width = Bounds.Width;
        var compact = width > 0 && width < 640;
        Classes.Set("NavXs", width > 0 && width < 760);
        Classes.Set("NavXxs", width > 0 && width < 620);
        Classes.Set("NavSm", width >= 760 && width < 1000);
        if (this.FindControl<ItemsControl>("LauncherModules")?.ItemsPanelRoot is LauncherTilePanel tiles)
            tiles.Columns = Bounds.Width < 760 ? 1 : 2;

        // Mantra Bucin setup: landscape pakai dua kartu kiri-kanan; viewport sempit
        // atau portrait pakai atas-bawah. Kedua dropzone tetap mengisi sel grid.
        var bucinCards = this.FindControl<Grid>("BucinSetupCards");
        if (bucinCards is not null)
        {
            var stackBucin = Bounds.Width < 720 || Bounds.Height < 500 || Bounds.Height > Bounds.Width * 1.15;
            bucinCards.ColumnDefinitions = new ColumnDefinitions(stackBucin ? "*" : "*,*");
            bucinCards.RowDefinitions = new RowDefinitions(stackBucin ? "*,*" : "*");
            bucinCards.ColumnSpacing = stackBucin ? 0 : 12;
            bucinCards.RowSpacing = stackBucin ? 8 : 0;
            Grid.SetRow(this.FindControl<Control>("MasterDropZone")!, 0);
            Grid.SetColumn(this.FindControl<Control>("MasterDropZone")!, 0);
            Grid.SetRow(this.FindControl<Control>("PhotoDropZone")!, stackBucin ? 1 : 0);
            Grid.SetColumn(this.FindControl<Control>("PhotoDropZone")!, stackBucin ? 0 : 1);
        }

        // Mantra Nama normal: preview dan konfigurasi berbagi viewport dalam dua
        // kolom; window sempit/portrait mengalihkan panel ke susunan atas-bawah.
        var namaGrid = this.FindControl<Grid>("NamaNormalGrid");
        if (namaGrid is not null)
        {
            var stackNama = Bounds.Width < 900 || Bounds.Height < 500 || Bounds.Height > Bounds.Width * 1.15;
            namaGrid.ColumnDefinitions = new ColumnDefinitions(stackNama ? "*" : "*,*");
            namaGrid.RowDefinitions = new RowDefinitions(stackNama ? "*,*" : "*");
            namaGrid.ColumnSpacing = stackNama ? 0 : 12;
            namaGrid.RowSpacing = stackNama ? 12 : 0;
            var preview = this.FindControl<Border>("NamaPreviewCard");
            var config = this.FindControl<Border>("NamaConfigCard");
            if (preview is not null) { Grid.SetRow(preview, 0); Grid.SetColumn(preview, 0); }
            if (config is not null) { Grid.SetRow(config, stackNama ? 1 : 0); Grid.SetColumn(config, stackNama ? 0 : 1); }
        }

        UpdateGandaResponsiveLayout(compact);
    }

    // Di lebar kecil, dua kolom konfigurasi menjadi satu kolom agar label dan stepper tidak bertabrakan.
    // Pada lebar normal susunan dua kolom dipulihkan; semua kontrol tetap berada di form yang sama.
    private void UpdateGandaResponsiveLayout(bool compact)
    {
        var fields = this.FindControl<Grid>("GandaConfigurationFields");
        var duplicateCount = this.FindControl<StackPanel>("GandaDuplicateCountField");
        var startNumber = this.FindControl<StackPanel>("GandaStartNumberField");
        var separator = this.FindControl<StackPanel>("GandaSeparatorField");
        var baseName = this.FindControl<StackPanel>("GandaBaseNameField");
        // GandaSourceFormatField sudah dipindah ke GandaSourceFormatInline (di atas KONFIGURASI).
        if (fields is null || duplicateCount is null || startNumber is null || separator is null || baseName is null)
            return;

        // Ruang form lebih sempit daripada window karena padding overlay dan kartu.
        if (compact)
        {
            fields.ColumnDefinitions = new ColumnDefinitions("*");
            fields.RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto");
            fields.RowSpacing = 8;

            Grid.SetRow(duplicateCount, 0); Grid.SetColumn(duplicateCount, 0);
            Grid.SetRow(startNumber, 1); Grid.SetColumn(startNumber, 0);
            Grid.SetRow(separator, 2); Grid.SetColumn(separator, 0);
            Grid.SetRow(baseName, 3); Grid.SetColumn(baseName, 0);
            return;
        }

        fields.ColumnDefinitions = new ColumnDefinitions("*,16,*");
        fields.RowDefinitions = new RowDefinitions("Auto,12,Auto");
        fields.RowSpacing = 0;
        Grid.SetRow(duplicateCount, 0); Grid.SetColumn(duplicateCount, 0);
        Grid.SetRow(startNumber, 0); Grid.SetColumn(startNumber, 2);
        Grid.SetRow(separator, 2); Grid.SetColumn(separator, 0);
        Grid.SetRow(baseName, 2); Grid.SetColumn(baseName, 2);
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            this.BeginMoveDrag(e);
        }
    }

    private void OnCloseButtonClick(object? sender, RoutedEventArgs e)
    {
        this.Close();
    }

    private void OnReportBugClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new Dialogs.MantraData.ReportBugDialog
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        dialog.ShowDialog(this);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        SaveWindowState();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && (e.Key == Key.E || e.Key == Key.N))
        {
            CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default.Send(new BMachine.UI.Messages.RequestOpenExplorerWindowMessage());
            e.Handled = true;
            return;
        }

        if ((e.Source is TextBox || e.Source is AutoCompleteBox) && e.Key != Key.Escape) return;

        if (DataContext is ToolboxViewModel vm && vm.IsPsdBucinVisible && vm.PsdBucinVM.IsManualModeActive)
        {
            string key = e.Key.ToString();
            // Handle numeric keys D1-D9 and NumPad1-NumPad9
            if (key.StartsWith("D") && key.Length == 2 && char.IsDigit(key[1]))
            {
                key = key.Substring(1);
            }
            else if (key.StartsWith("NumPad") && key.Length == 7 && char.IsDigit(key[6]))
            {
                key = key.Substring(6);
            }

            vm.PsdBucinVM.HandleShortcut(key);
        }
    }

    private class WindowStateConfig
    {
        public double Width { get; set; }
        public double Height { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }
        public bool? IsTypingMode { get; set; }
    }

    private void LoadWindowState()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var json = File.ReadAllText(_settingsPath);
                var config = JsonSerializer.Deserialize<WindowStateConfig>(json);
                if (config != null)
                {
                    if (config.Width > 0) Width = config.Width;
                    if (config.Height > 0) Height = config.Height;
                    if (config.X.HasValue && config.Y.HasValue)
                    {
                        WindowStartupLocation = WindowStartupLocation.Manual;
                        Position = new Avalonia.PixelPoint(config.X.Value, config.Y.Value);
                    }
                    if (config.IsTypingMode.HasValue && DataContext is ToolboxViewModel vm)
                    {
                        vm.PsdBucinVM.IsTypingMode = config.IsTypingMode.Value;
                    }
                }
            }
        }
        catch { }
    }

    private void SaveWindowState()
    {
        try
        {
            var config = new WindowStateConfig 
            { 
                Width = Bounds.Width, 
                Height = Bounds.Height,
                X = Position.X,
                Y = Position.Y,
                IsTypingMode = (DataContext as ToolboxViewModel)?.PsdBucinVM.IsTypingMode
            };
            var json = JsonSerializer.Serialize(config);
            File.WriteAllText(_settingsPath, json);
        }
        catch { }
    }

    private static T? FindVisualDataContext<T>(object? source) where T : class
    {
        for (var visual = source as Visual; visual != null; visual = visual.GetVisualParent())
        {
            if (visual is Control control && control.DataContext is T data) return data;
        }
        return null;
    }

    private void OnAdvancedTargetPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var item = FindVisualDataContext<RenamePreviewItem>(e.Source);
        var leftPressed = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
        if (item == null || item.IsHeader) return;
        if (!leftPressed) return;
        _advancedDragTarget = item;
        _advancedDragStartPoint = e.GetPosition(this);
        _advancedDragCandidate = true;
    }

    private async void OnAdvancedTargetPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_advancedDragCandidate || _advancedDragTarget == null) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _advancedDragCandidate = false;
            _advancedDragTarget = null;
            return;
        }
        var current = e.GetPosition(this);
        if (Math.Abs(current.X - _advancedDragStartPoint.X) < 8 && Math.Abs(current.Y - _advancedDragStartPoint.Y) < 8) return;

        var item = _advancedDragTarget;
        _advancedDragCandidate = false;
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(item.OriginalPath));
        try { await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Copy); }
        catch (Exception ex)
        {
            if (DataContext is ToolboxViewModel vm)
                vm.MantraNamaVM.StatusText = LocalizationRuntime.Current?.FormatWithFallback("mantracontrolsmsg.toolbox.dragPhotoFailed", "Photo drag failed: {0}", ex.Message) ?? $"Photo drag failed: {ex.Message}";
        }
        finally { _advancedDragTarget = null; }
    }

    private void OnAdvancedPairDragOver(object? sender, DragEventArgs e)
    {
        var path = e.DataTransfer.TryGetText();
        var pair = FindVisualDataContext<AdvancedRenamePair>(e.Source);
        if (pair == null) return;
        if (path is string targetPath && File.Exists(targetPath) && pair.TargetOptions.Any(item => string.Equals(item.OriginalPath, targetPath, StringComparison.OrdinalIgnoreCase)))
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnAdvancedPairDrop(object? sender, DragEventArgs e)
    {
        var pair = FindVisualDataContext<AdvancedRenamePair>(e.Source);
        if (pair == null) return;
        var targetPath = e.DataTransfer.TryGetText();
        if (targetPath is not string path || DataContext is not ToolboxViewModel vm) return;
        if (!vm.MantraNamaVM.AssignAdvancedTarget(pair, path)) return;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void Drop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles()?.Select(f => f.Path.LocalPath).ToList();
        if (files == null || files.Count == 0 || DataContext is not ToolboxViewModel vm) return;

        // Di layar depan (launcher) belum ada modul aktif: drop diabaikan.
        if (vm.IsHomeVisible) return;

        var firstPath = files[0];
        bool isDir = Directory.Exists(firstPath);

        if (vm.IsPsdBucinVisible)
        {
            if (isDir)
            {
                bool isPhotoZone = (e.Source as Visual)?.GetVisualAncestors().Any(x => x.Name == "PhotoDropZone") == true || (e.Source as Control)?.Name == "PhotoDropZone";
                bool isMasterZone = (e.Source as Visual)?.GetVisualAncestors().Any(x => x.Name == "MasterDropZone") == true || (e.Source as Control)?.Name == "MasterDropZone";

                if (isPhotoZone)
                {
                    vm.PsdBucinVM.PhotoDirectory = firstPath;
                }
                else if (isMasterZone)
                {
                    vm.PsdBucinVM.MasterDirectory = firstPath;
                }
                else
                {
                    // Simple heuristic: if it contains PSDs, it's Master. Otherwise Photo.
                    bool hasPsd = Directory.EnumerateFiles(firstPath, "*.*", SearchOption.TopDirectoryOnly)
                        .Any(f => f.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".psb", StringComparison.OrdinalIgnoreCase));
                    
                    if (hasPsd) vm.PsdBucinVM.MasterDirectory = firstPath;
                    else vm.PsdBucinVM.PhotoDirectory = firstPath;
                }
            }
            else
            {
                _ = vm.PsdBucinVM.ProcessManualFilesAsync(files);
            }
        }
        else if (vm.IsMantraNamaVisible && vm.MantraNamaVM.IsAdvancedMode)
        {
            bool isReferenceZone = (e.Source as Visual)?.GetVisualAncestors().Any(x => x.Name is "NamaAdvancedReferenceDropZone" or "NamaAdvancedReferencePanel") == true
                                   || (e.Source as Control)?.Name is "NamaAdvancedReferenceDropZone" or "NamaAdvancedReferencePanel";
            bool isTargetZone = (e.Source as Visual)?.GetVisualAncestors().Any(x => x.Name is "NamaAdvancedTargetDropZone" or "NamaAdvancedTargetPanel") == true
                                || (e.Source as Control)?.Name is "NamaAdvancedTargetDropZone" or "NamaAdvancedTargetPanel";
            if (isReferenceZone)
            {
                if (isDir) vm.MantraNamaVM.SetAdvancedReferenceDirectory(firstPath);
                else vm.MantraNamaVM.SetAdvancedReferencePath(firstPath);
            }
            else if (isTargetZone)
            {
                if (isDir) vm.MantraNamaVM.SetAdvancedTargetDirectory(firstPath);
                else vm.MantraNamaVM.SetAdvancedTargetPath(firstPath);
            }
        }
        else if (vm.IsMantraNamaVisible)
        {
            if (isDir)
            {
                vm.MantraNamaVM.AddFromDirectory(firstPath);
            }
            else
            {
                vm.MantraNamaVM.AddFiles(files);
            }
        }
        else if (vm.IsMantraGandaVisible)
        {
            bool isDataZone = (e.Source as Visual)?.GetVisualAncestors().Any(x => x.Name == "GandaDataDropZone") == true || (e.Source as Control)?.Name == "GandaDataDropZone";
            if (isDataZone)
            {
                vm.MantraGandaVM.DataFolder = firstPath;
            }
            else
            {
                vm.MantraGandaVM.MasterPath = firstPath;
            }
        }
        else if (vm.IsMantraDataVisible)
        {
            if (!isDir && files.Count > 0)
            {
                _ = vm.MantraDataVM.LoadFileByPathAsync(files[0]);
            }
        }
    }

    private async void OnPsdSelectMasterClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.picker.masterPsdFolder", "Select Master PSD Folder") ?? "Select Master PSD Folder",
            AllowMultiple = false
        });

        if (folders != null && folders.Count > 0 && DataContext is ToolboxViewModel vm)
        {
            vm.PsdBucinVM.MasterDirectory = folders[0].Path.LocalPath;
        }
    }

    private async void OnPsdSelectPhotoClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.picker.photoJpgFolderAuto", "Select JPG Photo Folder (Automatic)") ?? "Select JPG Photo Folder (Automatic)",
            AllowMultiple = false
        });

        if (folders != null && folders.Count > 0 && DataContext is ToolboxViewModel vm)
        {
            vm.PsdBucinVM.PhotoDirectory = folders[0].Path.LocalPath;
        }
    }

    private async void OnPsdManualClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.picker.jpgPhotosManual", "Select JPG Photos (Manual Mode)") ?? "Select JPG Photos (Manual Mode)",
            AllowMultiple = true
        });

        if (files != null && files.Count > 0 && DataContext is ToolboxViewModel vm)
        {
            var paths = files.Select(f => f.Path.LocalPath).ToList();
            _ = vm.PsdBucinVM.ProcessManualFilesAsync(paths);
        }
    }

    private async void OnNamaSelectFolderClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.picker.targetFolder", "Select Target Folder") ?? "Select Target Folder",
            AllowMultiple = false
        });

        if (folders != null && folders.Count > 0 && DataContext is ToolboxViewModel vm)
        {
            vm.MantraNamaVM.AddFromDirectory(folders[0].Path.LocalPath);
        }
    }
    private async void OnNamaAdvancedReferenceFolderClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.picker.referenceFolder", "Select Reference Folder") ?? "Select Reference Folder",
            AllowMultiple = false
        });

        if (folders != null && folders.Count > 0 && DataContext is ToolboxViewModel vm)
        {
            vm.MantraNamaVM.SetAdvancedReferenceDirectory(folders[0].Path.LocalPath);
        }
    }

    private async void OnNamaAdvancedTargetFolderClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.picker.advancedTargetFolder", "Select Advanced Target Folder") ?? "Select Advanced Target Folder",
            AllowMultiple = false
        });

        if (folders != null && folders.Count > 0 && DataContext is ToolboxViewModel vm)
        {
            vm.MantraNamaVM.SetAdvancedTargetDirectory(folders[0].Path.LocalPath);
        }
    }

    private async void OnGandaSelectFileClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.picker.masterFile", "Select Master File") ?? "Select Master File",
            AllowMultiple = false
        });

        if (files != null && files.Count > 0 && DataContext is ToolboxViewModel vm)
        {
            vm.MantraGandaVM.MasterPath = files[0].Path.LocalPath;
        }
    }

    private async void OnGandaSelectDataFolderClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.picker.dataFolder", "Select Data Folder") ?? "Select Data Folder",
            AllowMultiple = false
        });

        if (folders != null && folders.Count > 0 && DataContext is ToolboxViewModel vm)
        {
            vm.MantraGandaVM.DataFolder = folders[0].Path.LocalPath;
        }
    }
}
