using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using System;
using System.Threading.Tasks;
using PixelcutCompact.ViewModels;
using PixelcutCompact.Services;
using Avalonia;

namespace PixelcutCompact.Views;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    
    public MainWindow()
    {
        InitializeComponent();
        
        // Enforce Min Size
        MinWidth = 380;
        MinHeight = 350;

        // Load Window Settings immediately
        LoadWindowSettings();

        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        
        Closing += OnClosing;
        Loaded += OnMainWindowLoaded;
    }

    private void OnMainWindowLoaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.ScrollToItemRequested += item =>
            {
                // Auto-scroll the file list to the currently processing item
                var listBox = this.FindControl<ListBox>("FileListBox");
                listBox?.ScrollIntoView(item);
            };

            // Subscribe to VM PropertyChanged to automatically close flyout cleanly without race conditions
            vm.PropertyChanged += Vm_PropertyChanged;
        }
    }

    private void LoadWindowSettings()
    {
        var settings = _settingsService.Load();
        
        if (settings.WindowWidth >= MinWidth) Width = settings.WindowWidth;
        if (settings.WindowHeight >= MinHeight) Height = settings.WindowHeight;
        
        // Restore Position
        if (settings.WindowX != -1 && settings.WindowY != -1)
        {
            Position = new PixelPoint(settings.WindowX, settings.WindowY);
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (settings.IsMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        var settings = _settingsService.Load();
        
        settings.IsMaximized = WindowState == WindowState.Maximized;
        
        if (WindowState == WindowState.Normal)
        {
            settings.WindowWidth = Width;
            settings.WindowHeight = Height;
            settings.WindowX = Position.X;
            settings.WindowY = Position.Y;
        }

        _settingsService.Save(settings);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
         if (e.DataTransfer.Contains(DataFormat.File))
         {
             e.DragEffects = DragDropEffects.Copy; 
         }
         else
         {
             e.DragEffects = DragDropEffects.None;
         }
         e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        try
        {
            if (e.DataTransfer.Contains(DataFormat.File))
            {
                var files = e.DataTransfer.TryGetFiles();
                if (files != null && DataContext is MainWindowViewModel vm)
                {
                   var paths = new System.Collections.Generic.List<string>();
                   foreach(var f in files)
                   {
                       if (f.Path.IsAbsoluteUri)
                           paths.Add(f.Path.LocalPath);
                       else
                           paths.Add(f.Path.ToString());
                   }
                   
                   if (paths.Count > 0)
                   {
                       vm.DropFilesCommand.Execute(paths.ToArray());
                   }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Drop Error: {ex.Message}");
        }
        e.Handled = true;
    }

    private async void OnDashboardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ||
            DataContext is not MainWindowViewModel vm)
            return;

        e.Handled = true;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Pilih gambar untuk diproses",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Gambar")
                {
                    Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.tif", "*.tiff" }
                }
            }
        });

        var paths = new System.Collections.Generic.List<string>();
        foreach (var file in files)
            if (file.Path.IsAbsoluteUri) paths.Add(file.Path.LocalPath);
        if (paths.Count > 0)
            await vm.DropFilesCommand.ExecuteAsync(paths.ToArray());
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnCloseWindow(object? sender, RoutedEventArgs e)
    {
         Close();
    }

    private void OnFileItemPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control control && control.DataContext is PixelcutCompact.Models.PixelcutFileItem item)
        {
            if (DataContext is MainWindowViewModel vm)
            {
                // Check Shift Key using KeyModifiers
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    vm.SelectRange(item);
                }
                else
                {
                    // To ensure standard ToggleSelection works even if we bypass Button
                    // We only want to handle left click though
                    var props = e.GetCurrentPoint(this).Properties;
                    if (props.IsLeftButtonPressed)
                    {
                        vm.ToggleSelectionCommand.Execute(item);
                    }
                }
            }
        }
    }

    private void CloseSettings(object? sender, PointerPressedEventArgs e)
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.CloseSettingsCommand.Execute(null);
            }
        }

        // Tab pengaturan = anchor: semua section selalu tampil, klik tab scroll ke bagiannya
        private void OnSettingsTabChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (DataContext is not MainWindowViewModel vm) return;
            var section = vm.SettingsSection switch
            {
                "Browser" => this.FindControl<StackPanel>("SecBrowser"),
                "Akun" => this.FindControl<StackPanel>("SecAkun"),
                "Tampilan" => this.FindControl<StackPanel>("SecTampilan"),
                "Pembaruan" => this.FindControl<StackPanel>("SecPembaruan"),
                _ => this.FindControl<StackPanel>("SecEngine"),
            };
            section?.BringIntoView();
        }

    private void CloseAlert(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseAlertCommand.Execute(null);
        }
    }

    private async void OnExportAccountBackupClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Ekspor cadangan akun PixaCompact",
                SuggestedFileName = $"PixaCompact-accounts-{DateTime.Now:yyyyMMdd}.json",
                DefaultExtension = "json",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } }
                }
            });
            if (file == null) return;
            if (!file.Path.IsFile)
            {
                vm.ShowAccountBackupPickerError();
                return;
            }
            vm.ExportAccountBackup(file.Path.LocalPath);
        }
        catch
        {
            vm.ShowAccountBackupPickerError();
        }
    }

    private async void OnImportAccountBackupClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Pulihkan akun PixaCompact",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("PixaCompact account/settings JSON") { Patterns = new[] { "*.json" } }
                }
            });
            if (files.Count == 0) return;
            if (!files[0].Path.IsFile)
            {
                vm.ShowAccountBackupPickerError();
                return;
            }
            vm.ImportAccountBackup(files[0].Path.LocalPath);
        }
        catch
        {
            vm.ShowAccountBackupPickerError();
        }
    }

    private void OnFileDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control control && control.DataContext is PixelcutCompact.Models.PixelcutFileItem item)
        {
            if (DataContext is MainWindowViewModel vm)
            {
                 vm.PreviewItemCommand.Execute(item);
            }
        }
    }

    private void Vm_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.RemoveBgEngine))
        {
            if (DataContext is MainWindowViewModel vm)
            {
                // Auto-close Flyout for all engines except REMBG (which has secondary settings)
                if (vm.RemoveBgEngine != "REMBG")
                {
                    var selectorBtn = this.FindControl<Button>("EngineSelectorButton");
                    if (selectorBtn?.Flyout != null && selectorBtn.Flyout.IsOpen)
                    {
                        // Defer closing using Dispatcher to avoid detaching the visual tree 
                        // during command execution and event propagation.
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => selectorBtn.Flyout.Hide());
                    }
                }
            }
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.RembgModel))
        {
            // Auto-close Flyout once offline model is selected in ComboBox
            var selectorBtn = this.FindControl<Button>("EngineSelectorButton");
            if (selectorBtn?.Flyout != null && selectorBtn.Flyout.IsOpen)
            {
                // Defer closing using Dispatcher to avoid detaching the visual tree 
                // during command execution and event propagation.
                Avalonia.Threading.Dispatcher.UIThread.Post(() => selectorBtn.Flyout.Hide());
            }
        }
    }

}
