using Avalonia;
using BMachine.UI.Models;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using BMachine.UI.ViewModels;
using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Avalonia.Input;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Messaging;
using BMachine.UI.Messages;

namespace BMachine.UI.Views;

public partial class LogPanelSidebar : UserControl
{
    private FloatingPanelHost? _toneFloatingHost;
    private TopLevel? _keyTopLevel;
    private Window? _lifetimeOwner;
    public PanelFloatingWindow? ToneFloatingWindow => _toneFloatingHost?.Window;

    public void DetachTone()
    {
        if (DataContext is not DashboardViewModel vm || TopLevel.GetTopLevel(this) is not Window owner) return;
        var workspace = this.FindControl<TonePanelView>("ToneWorkspace")!;
        // TONE panel ikut bisa dikecilkan seperti Instan Redaksi:
        // lebar min 220, tinggi min 185 (cukup untuk header + 2 tombol +
        // chip tab + daftar layer yang bisa di-scroll).
        _toneFloatingHost ??= new FloatingPanelHost((Panel)workspace.Parent!, workspace, "TONE",
            floating => { vm.BatchVM.IsToneFloating = floating; if (floating && vm.BatchVM.SelectedActivityMode == 4) vm.BatchVM.SelectedActivityMode = 0; },
            () => { vm.IsExplorerPanelSelected = false; vm.BatchVM.SelectedActivityMode = vm.IsToneTabEnabled ? 4 : 0; },
            minWidth: 220, minHeight: 185, initialWidth: 320, initialHeight: 460);
        _toneFloatingHost.Detach(owner, vm);
    }

    private void OnDetachToneClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => DetachTone();

    private DocFloatingWindow? _docFloatingWindow;
    public DocFloatingWindow? DocFloatingWindow => _docFloatingWindow;
    private DashboardViewModel? _navigationDashboardViewModel;
    private BatchViewModel? _navigationBatchViewModel;

    public LogPanelSidebar()
    {
        InitializeComponent();
        TabDetachGesture.Attach(TonePanelTab, DetachTone);
        TabDetachGesture.Attach(DocPanelTab, () =>
        {
            if (DataContext is DashboardViewModel vm && !vm.BatchVM.IsDocFloating)
                vm.BatchVM.ToggleDocFloatingCommand.Execute(null);
        });
        DataContextChanged += (_, _) => RebindPanelNavigationSources();
        RebindPanelNavigationSources();
        
        WeakReferenceMessenger.Default.Register<DocFloatingChangedMessage>(this, (r, m) =>
        {
            var sidebar = (LogPanelSidebar)r;
            if (TopLevel.GetTopLevel(sidebar) == null) return; // Ignore if detached

            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (m.Value)
                {
                    if (sidebar._docFloatingWindow is { } existingWindow)
                    {
                        if (existingWindow.WindowState == WindowState.Minimized)
                            existingWindow.WindowState = WindowState.Normal;
                        _ = ActivateFloatingDocWindowAsync(existingWindow);
                        return;
                    }

                    sidebar._docFloatingWindow = new DocFloatingWindow
                    {
                        DataContext = sidebar.DataContext
                    };
                    sidebar._docFloatingWindow.Closed += (s, e) => sidebar._docFloatingWindow = null;
                    // Top-level window (no owner) so Windows snap layouts / FancyZones can place it like the main app.
                    sidebar._docFloatingWindow.Show();
                }
                else
                {
                    // Close if open
                    sidebar._docFloatingWindow?.Close();
                }
            });
        });
    }

    private void RebindPanelNavigationSources()
    {
        // Teardown/reattach during navigation must not close floating panels. Keep the
        // existing floating windows alive until the user closes them or the app exits.
        if (DataContext == null) return;
        if (!ReferenceEquals(_navigationDashboardViewModel, DataContext))
        {
            _toneFloatingHost?.Dispose(); _toneFloatingHost = null;
            _docFloatingWindow?.Close();
            _progressWatcher?.Dispose(); _progressWatcher = null;
            _resultWatcher?.Dispose(); _resultWatcher = null;
            if (_navigationDashboardViewModel != null) _navigationDashboardViewModel.LogItems.CollectionChanged -= LogItems_CollectionChanged;
        }
        if (_navigationDashboardViewModel != null)
            _navigationDashboardViewModel.PropertyChanged -= OnPanelNavigationPropertyChanged;
        if (_navigationBatchViewModel != null)
            _navigationBatchViewModel.PropertyChanged -= OnPanelNavigationPropertyChanged;

        _navigationDashboardViewModel = DataContext as DashboardViewModel;
        _navigationBatchViewModel = _navigationDashboardViewModel?.BatchVM;

        if (_navigationDashboardViewModel != null)
            _navigationDashboardViewModel.PropertyChanged += OnPanelNavigationPropertyChanged;
        if (_navigationBatchViewModel != null)
            _navigationBatchViewModel.PropertyChanged += OnPanelNavigationPropertyChanged;

        UpdatePanelNavigationColumns();
    }

    private void OnMasterSearchButtonClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var host = this.FindControl<Grid>("Part_MasterTargetHost");
        var box = this.FindControl<TextBox>("Part_MasterBottomSearchBox");
        if (host != null) host.IsVisible = false;
        if (box != null)
        {
            box.IsVisible = true;
            box.Focus();
            box.SelectAll();
        }
    }

    private void OnMasterTargetPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var host = this.FindControl<Grid>("Part_MasterTargetHost");
        var box = this.FindControl<TextBox>("Part_MasterBottomSearchBox");
        if (host == null || box == null) return;
        host.IsVisible = false;
        box.IsVisible = true;
        box.Focus();
        e.Handled = true;
    }

    private void OnMasterBottomSearchLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not TextBox box || _navigationBatchViewModel == null) return;
        if (!string.IsNullOrWhiteSpace(_navigationBatchViewModel.MasterSearchText)) return;
        box.IsVisible = false;
        var host = this.FindControl<Grid>("Part_MasterTargetHost");
        if (host != null) host.IsVisible = true;
    }

    private void OnMasterBottomSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || sender is not TextBox box || _navigationBatchViewModel == null) return;
        _navigationBatchViewModel.MasterSearchText = "";
        box.IsVisible = false;
        var host = this.FindControl<Grid>("Part_MasterTargetHost");
        if (host != null) host.IsVisible = true;
        e.Handled = true;
    }

    private void OnPanelNavigationPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DashboardViewModel.IsOutputExplorerVisible)
            or nameof(DashboardViewModel.IsMasterTabEnabled)
            or nameof(DashboardViewModel.IsDocTabEnabled)
            or nameof(DashboardViewModel.IsToneTabEnabled)
            or nameof(BatchViewModel.IsDocFloating)
            or nameof(BatchViewModel.IsToneFloating)
            or nameof(BatchViewModel.SelectedActivityMode))
            UpdatePanelNavigationColumns();
    }

    private void UpdatePanelNavigationColumns()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(UpdatePanelNavigationColumns);
            return;
        }

        var tabsGrid = this.FindControl<Grid>("PanelTabsGrid");
        if (tabsGrid == null || tabsGrid.ColumnDefinitions.Count != PanelNavigationLayout.ColumnCount)
            return;

        var widths = PanelNavigationLayout.GetColumnWidths(
            _navigationDashboardViewModel?.IsOutputExplorerVisible ?? true,
            _navigationBatchViewModel?.IsDocFloating != true && _navigationDashboardViewModel?.IsDocTabEnabled != false,
            _navigationDashboardViewModel?.IsMasterTabEnabled != false,
            _navigationBatchViewModel?.IsToneFloating != true && _navigationDashboardViewModel?.IsToneTabEnabled != false);

        if (_navigationDashboardViewModel is { } dashboard && _navigationBatchViewModel is { } batch &&
            ((batch.IsToneVisible && !dashboard.IsToneTabEnabled) ||
             (batch.IsMasterVisible && !dashboard.IsMasterTabEnabled) ||
             (batch.IsDocVisible && !dashboard.IsDocTabEnabled)))
            batch.SelectedActivityMode = 0;

        for (var i = 0; i < widths.Length; i++)
            tabsGrid.ColumnDefinitions[i].Width = widths[i];
    }

    private static async System.Threading.Tasks.Task ActivateFloatingDocWindowAsync(DocFloatingWindow window)
    {
        await System.Threading.Tasks.Task.Delay(120);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (window.IsVisible && window.WindowState != WindowState.Minimized)
                window.Activate();
        });
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RebindPanelNavigationSources();
        BindScriptWatchers();
        _keyTopLevel = TopLevel.GetTopLevel(this);
        if (_keyTopLevel != null) _keyTopLevel.KeyDown += TopLevel_KeyDown;
        if (_keyTopLevel is Window owner && _lifetimeOwner != owner)
        {
            if (_lifetimeOwner != null) _lifetimeOwner.Closed -= OnOwnerClosed;
            _lifetimeOwner = owner;
            owner.Closed += OnOwnerClosed;
        }
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_keyTopLevel != null) _keyTopLevel.KeyDown -= TopLevel_KeyDown;
        _keyTopLevel = null;
        // Keep TONE/DOC floating windows alive across navigation. Their owners close
        // them on user action or when the main window closes.
        if (_navigationDashboardViewModel != null) _navigationDashboardViewModel.PropertyChanged -= OnPanelNavigationPropertyChanged;
        if (_navigationBatchViewModel != null) _navigationBatchViewModel.PropertyChanged -= OnPanelNavigationPropertyChanged;
        _progressWatcher?.Dispose(); _progressWatcher = null;
        _resultWatcher?.Dispose(); _resultWatcher = null;
        if (_navigationDashboardViewModel != null) _navigationDashboardViewModel.LogItems.CollectionChanged -= LogItems_CollectionChanged;
    }

    private void OnOwnerClosed(object? sender, EventArgs e)
    {
        _toneFloatingHost?.Dispose();
        _toneFloatingHost = null;
        _docFloatingWindow?.Close();
        if (_lifetimeOwner != null) _lifetimeOwner.Closed -= OnOwnerClosed;
        _lifetimeOwner = null;
    }

    private void TopLevel_KeyDown(object? sender, KeyEventArgs e) => HandleTopLevelKeyDown(sender, e);

    private void HandleTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.V)
        {
            if (DataContext is DashboardViewModel vm && vm.BatchVM != null && vm.BatchVM.IsDocVisible)
            {
                var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
                if (focused is TextBox)
                {
                    // If a TextBox is focused, let it handle its own paste. 
                    // We only paste logo if they aren't typing text, or we can just try both.
                    // But if they paste text, we don't want to show 'No image found' warning.
                    // To be safe, if they are in a TextBox, we skip pasting logo unless the clipboard has an image.
                    // But we can't easily check clipboard synchronously here. 
                    // We will just let the command run, it handles it safely.
                }
                
                vm.BatchVM.PasteLogoCommand.Execute("1");
                e.Handled = true;
            }
        }
    }

    private void LogItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Scroll to bottom when items are added
        if (e.Action == NotifyCollectionChangedAction.Add || e.Action == NotifyCollectionChangedAction.Reset)
        {
            Dispatcher.UIThread.Post(() => 
            {
                 var scroll = this.FindControl<ScrollViewer>("LogScrollViewer");
                 scroll?.ScrollToEnd();
            }, DispatcherPriority.Background);
        }
    }

    private void OnRootPointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsRightButtonPressed)
        {
            if (DataContext is DashboardViewModel vm)
            {
                vm.ToggleLogPanelCommand.Execute(null);
                e.Handled = true;
            }
        }
        }


    private void OnMasterNodeDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && FindMasterNode(e.Source) is { } node)
        {
            vm.BatchVM.CopyMasterFileCommand.Execute(node);
        }
    }

    private void OnMasterPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter and not Key.Space) return;
        if (DataContext is DashboardViewModel vm && sender is Control control && control.DataContext is MasterNode node)
        {
            vm.BatchVM.CopyMasterFileCommand.Execute(node);
            e.Handled = true;
        }
    }

    private void OnPhotoshopNodeDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && FindMasterNode(e.Source) is { } node)
        {
            vm.BatchVM.SendToPhotoshopCommand.Execute(node);
        }
    }

    private static MasterNode? FindMasterNode(object? source)
    {
        for (Visual? visual = source as Visual; visual != null; visual = visual.GetVisualParent())
        {
            if (visual is Control control && control.DataContext is MasterNode node)
                return node;
        }

        return null;
    }

    private System.IO.FileSystemWatcher? _progressWatcher;
    private System.IO.FileSystemWatcher? _resultWatcher;
    private DateTime _lastReadTime = DateTime.MinValue;
    private DateTime _lastResultTime = DateTime.MinValue;

    protected override void OnDataContextChanged(EventArgs e)
    {
         base.OnDataContextChanged(e);
         BindScriptWatchers();
    }

    private void BindScriptWatchers()
    {
         if (DataContext is DashboardViewModel vm)
         {
             // Subscribe to collection changes
            if (vm.LogItems != null)
            {
                vm.LogItems.CollectionChanged -= LogItems_CollectionChanged;
                vm.LogItems.CollectionChanged += LogItems_CollectionChanged;
            }

            // Setup Progress Watcher if not already
            if (_progressWatcher == null)
            {
                try 
                {
                    var tempPath = System.IO.Path.GetTempPath();
                    _progressWatcher = new System.IO.FileSystemWatcher(tempPath, "bmachine_progress.json");
                    _progressWatcher.NotifyFilter = System.IO.NotifyFilters.LastWrite;
                    _progressWatcher.Changed += (s, args) => OnProgressFileChanged(vm);
                    _progressWatcher.EnableRaisingEvents = true;
                }
                catch (Exception ex)
                { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "LogPanelSidebar", "BindScriptWatchers", ex);
                    System.Diagnostics.Debug.WriteLine($"Failed to start progress watcher: {ex.Message}");
                }
            }
            
            // Setup Result Watcher (for script completion alerts)
            if (_resultWatcher == null)
            {
                try 
                {
                    var tempPath = System.IO.Path.GetTempPath();
                    _resultWatcher = new System.IO.FileSystemWatcher(tempPath, "bmachine_result.json");
                    _resultWatcher.NotifyFilter = System.IO.NotifyFilters.LastWrite;
                    _resultWatcher.Changed += (s, args) => OnResultFileChanged(vm);
                    _resultWatcher.EnableRaisingEvents = true;
                }
                catch (Exception ex)
                { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "LogPanelSidebar", "BindScriptWatchers", ex);
                    System.Diagnostics.Debug.WriteLine($"Failed to start result watcher: {ex.Message}");
                }
            }
         }
    }

    private void OnProgressFileChanged(DashboardViewModel vm)
    {
        // Debounce simple to avoid double reads (FileSystemWatcher fires multiple times often)
        if ((DateTime.Now - _lastReadTime).TotalMilliseconds < 50) return;
        _lastReadTime = DateTime.Now;

        try 
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bmachine_progress.json");
            if (!System.IO.File.Exists(path)) return;

            string json = "";
            // Retry loop for file lock
            for (int i = 0; i < 5; i++)
            {
                try 
                {
                    using (var stream = System.IO.File.Open(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                    using (var reader = new System.IO.StreamReader(stream))
                    {
                        json = reader.ReadToEnd();
                    }
                    break; 
                }
                catch (System.IO.IOException) 
                { 
                    System.Threading.Thread.Sleep(20); 
                }
            }
            
            if (string.IsNullOrWhiteSpace(json)) return;

            // Simple JSON parsing to avoid heavy dependencies if possible, or use System.Text.Json
            // Format: {"current": 1, "total": 10, "file": "name.jpg", "status": "processing"}
            
            int current = 0;
            int total = 0;
            string file = "";
            
            // Regex parsing is safer/faster for this specific known format without adding dependencies
            var matchCur = System.Text.RegularExpressions.Regex.Match(json, "\"current\":\\s*(\\d+)");
            if (matchCur.Success) int.TryParse(matchCur.Groups[1].Value, out current);

            var matchTot = System.Text.RegularExpressions.Regex.Match(json, "\"total\":\\s*(\\d+)");
            if (matchTot.Success) int.TryParse(matchTot.Groups[1].Value, out total);

            var matchFile = System.Text.RegularExpressions.Regex.Match(json, "\"file\":\\s*\"([^\"]+)\"");
            if (matchFile.Success) file = matchFile.Groups[1].Value;

            if (total > 0 || current > 0)
            {
                Dispatcher.UIThread.Post(() => 
                {
                     // Update Progress Bar
                     vm.ProgressMax = total > 0 ? total : 100;
                     vm.ProgressValue = current;
                     vm.IsDeterminateProgress = total > 0;

                     if (total > 0)
                     {
                         int percent = (int)((double)current / total * 100);
                         vm.ProcessStatusText = $"Running... {percent}%";
                     }

                     // Update Log UI
                     // We could remove the previous 'Progress' line to avoid spamming the log? 
                     // Or just append? User asked to "show process".
                     // If we append every file of 500 files, log becomes useless.
                     // Better: Update the LAST log item if it IS a progress item, otherwise Add new.
                     
                     var msg = $"[Photoshop] Processing {current}/{total}: {file}";
                     
                     var last = vm.LogItems.LastOrDefault();
                     if (last != null && last.Message.StartsWith("[Photoshop] Processing"))
                     {
                         // Update existing item (Hack: LogItem usually immutable? Let's see)
                         // LogItem is a record or class? Check later. 
                         // If we can't update, we remove last and add new.
                         vm.LogItems.Remove(last);
                     }
                     
                     vm.LogItems.Add(new BMachine.UI.Models.LogItem(msg, BMachine.UI.Models.LogLevel.Info) 
                     { 
                         Color = Avalonia.Media.Brushes.Cyan 
                     });

                     // Auto Scroll
                     var scroll = this.FindControl<ScrollViewer>("LogScrollViewer");
                     scroll?.ScrollToEnd();
                }, DispatcherPriority.Background);
            }
        }
        catch (Exception ex)
        { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "LogPanelSidebar", "OnProgressFileChanged", ex);
            System.Diagnostics.Debug.WriteLine($"Progress read error: {ex.Message}");
        }
    }

    private void OnResultFileChanged(DashboardViewModel vm)
    {
        // Debounce
        if ((DateTime.Now - _lastResultTime).TotalMilliseconds < 100) return;
        _lastResultTime = DateTime.Now;

        try 
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bmachine_result.json");
            if (!System.IO.File.Exists(path)) return;

            string json = "";
            // Retry loop for file lock
            for (int i = 0; i < 5; i++)
            {
                try 
                {
                    using (var stream = System.IO.File.Open(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                    using (var reader = new System.IO.StreamReader(stream))
                    {
                        json = reader.ReadToEnd();
                    }
                    break; 
                }
                catch (System.IO.IOException) 
                { 
                    System.Threading.Thread.Sleep(20); 
                }
            }
            
            if (string.IsNullOrWhiteSpace(json)) return;

            // Parse JSON
            var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            
            string title = root.TryGetProperty("title", out var titleProp) ? titleProp.GetString() ?? "Result" : "Result";
            
            if (root.TryGetProperty("lines", out var linesProp) && linesProp.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                Dispatcher.UIThread.Post(() => 
                {
                     // Add Header
                     vm.LogItems.Add(new BMachine.UI.Models.LogItem($"=== {title} ===", BMachine.UI.Models.LogLevel.Info) 
                     { 
                         Color = Avalonia.Media.Brushes.LimeGreen 
                     });
                     
                     // Add Each Line
                     foreach (var line in linesProp.EnumerateArray())
                     {
                         var text = line.GetString() ?? "";
                         var color = Avalonia.Media.Brushes.White;
                         if (text.StartsWith("OK")) color = Avalonia.Media.Brushes.LimeGreen;
                         else if (text.StartsWith("GAGAL") || text.StartsWith("LEWATI")) color = Avalonia.Media.Brushes.Orange;
                         
                         vm.LogItems.Add(new BMachine.UI.Models.LogItem(text, BMachine.UI.Models.LogLevel.Info) 
                         { 
                             Color = color 
                         });
                     }

                     // Auto Scroll
                     var scroll = this.FindControl<ScrollViewer>("LogScrollViewer");
                     scroll?.ScrollToEnd();
                }, DispatcherPriority.Background);
            }
        }
        catch (Exception ex)
        { BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "LogPanelSidebar", "OnResultFileChanged", ex);
            System.Diagnostics.Debug.WriteLine($"Result read error: {ex.Message}");
        }
    }

    // --- Panel Navigation Tab Handlers ---
    private void OnExplorerTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm)
            vm.IsExplorerPanelSelected = true;
    }

    private void OnConsoleTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && vm.BatchVM != null)
        {
            vm.IsExplorerPanelSelected = false;
            vm.BatchVM.SelectedActivityMode = 0;
        }
    }
    
    private void OnMasterTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && vm.BatchVM != null)
        {
            vm.IsExplorerPanelSelected = false;
            vm.BatchVM.SelectedActivityMode = 1;
        }
    }
    
    private void OnPhotoshopTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && vm.BatchVM != null)
        {
            vm.IsExplorerPanelSelected = false;
            vm.BatchVM.SelectedActivityMode = 2;
        }
    }

    private void OnDocTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && vm.BatchVM != null)
        {
            vm.IsExplorerPanelSelected = false;
            vm.BatchVM.SelectedActivityMode = 3;
            if (vm.BatchVM.IsDocFloating)
                WeakReferenceMessenger.Default.Send(new DocFloatingChangedMessage(true));
        }
    }

    private void OnToneTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && vm.BatchVM != null)
        {
            vm.IsExplorerPanelSelected = false;
            vm.BatchVM.SelectedActivityMode = BMachine.UI.ViewModels.DocPanelStatePolicy.ToneActivityMode;
        }
    }

    private void OnBringDocToFrontClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        WeakReferenceMessenger.Default.Send(new DocFloatingChangedMessage(true));
    }

    private void OnDragOver(object? sender, Avalonia.Input.DragEventArgs e)
    {
        e.DragEffects = Avalonia.Input.DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, Avalonia.Input.DragEventArgs e)
    {
        if (DataContext is not DashboardViewModel vm) return;

        var paths = new List<string>();

        if (e.Data.Contains(Avalonia.Input.DataFormats.Files))
        {
            var files = e.Data.GetFiles();
            if (files != null)
            {
                foreach (var file in files)
                {
                    try
                    {
                        var path = file.Path?.LocalPath ?? file.Path?.ToString();
                        if (!string.IsNullOrEmpty(path)) paths.Add(path);
                    }
                    catch (System.Exception failure){ BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "LogPanelSidebar", "OnDrop", failure); /* skip */ }
                }
            }
        }

        if (paths.Count == 0 && e.Data.Contains(Avalonia.Input.DataFormats.FileNames))
        {
            var names = e.Data.GetFileNames();
            if (names != null) paths.AddRange(names);
        }

        var textExtensions = new[] { ".txt", ".docx", ".log", ".md", ".json", ".xml", ".csv", ".ini", ".cfg" };
        foreach (var path in paths)
        {
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) continue;
            var ext = System.IO.Path.GetExtension(path);
            if (textExtensions.Any(ext2 => ext.Equals(ext2, StringComparison.OrdinalIgnoreCase)))
            {
                if (vm.BatchVM != null)
                {
                    vm.IsExplorerPanelSelected = false;
                    vm.BatchVM.SelectedActivityMode = 0;
                }
                await vm.HandleDroppedLogFile(path);
                e.Handled = true;
                return;
            }
        }
    }

    private void AutoCompleteBox_GotFocus(object? sender, GotFocusEventArgs e)
    {
        if (sender is AutoCompleteBox acb)
        {
            BMachine.UI.Controls.AutoCompleteBoxHelper.OnGotFocus(acb, e);
        }
    }
    }