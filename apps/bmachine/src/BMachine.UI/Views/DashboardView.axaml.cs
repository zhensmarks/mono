using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Automation;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using System;
using System.Linq;
using CommunityToolkit.Mvvm.Messaging;
using BMachine.UI.Messages;
using BMachine.UI.Services;

namespace BMachine.UI.Views;

public partial class DashboardView : UserControl
{
    private void OnDashboardWindowDragPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled || sender is not Control grip || e.Source is not Visual source
            || !e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
        for (Visual? current = source; current != grip; current = current.GetVisualParent())
        {
            if (current is null || current is Button
                or TextBox or Avalonia.Controls.Primitives.SelectingItemsControl
                or Slider or Avalonia.Controls.Primitives.ScrollBar) return;
        }
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        BeginDashboardWindowDrag(owner, e);
        e.Handled = true;
    }

    protected virtual void BeginDashboardWindowDrag(Window owner, PointerPressedEventArgs e) => owner.BeginMoveDrag(e);

    private FloatingPanelHost? _batchFloatingHost;
    private BatchViewModel? _browseBatchVm;
    private DashboardViewModel? _floatingDashboardVm;
    private bool _quickStateSubscriptionsAttached;

    private void OnFloatingDashboardChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DashboardViewModel.SelectedTabIndex) &&
            _floatingDashboardVm is { SelectedTabIndex: 1 } vm && _batchFloatingHost?.Window is { } window)
        {
            vm.SelectedTabIndex = 0;
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }
    }
    private Window? _floatingOwner;
    private void OnFloatingOwnerClosed(object? sender, EventArgs e)
    {
        _batchFloatingHost?.Dispose();
        _batchFloatingHost = null;
        if (_floatingDashboardVm != null) _floatingDashboardVm.PropertyChanged -= OnFloatingDashboardChanged;
        if (_browseBatchVm != null)
        {
            _browseBatchVm.RequestMasterPathBrowse -= HandleRequestMasterPathBrowse;
            _browseBatchVm.RequestManualReplaceFolderBrowse -= HandleRequestManualReplaceFolderBrowse;
        }
        if (_floatingOwner != null) _floatingOwner.Closed -= OnFloatingOwnerClosed;
        _floatingOwner = null;
    }
    public PanelFloatingWindow? BatchFloatingWindow => _batchFloatingHost?.Window;

    public void DetachBatch()
    {
        if (DataContext is not DashboardViewModel vm || TopLevel.GetTopLevel(this) is not Window owner) return;
        var workspace = this.FindControl<Grid>("BatchWorkspace")!;
        _batchFloatingHost ??= new FloatingPanelHost((Panel)workspace.Parent!, workspace, "BATCH",
            floating => { vm.BatchVM.IsBatchFloating = floating; if (floating) vm.SelectedTabIndex = 0; },
            () => vm.SelectedTabIndex = vm.IsBatchVisible ? 1 : 0, Resources);
        _batchFloatingHost.Detach(owner, vm);
    }

    private void OnDetachBatchClick(object? sender, RoutedEventArgs e) => DetachBatch();


    private object? _lastClickedSourceItem;
    private object? _lastClickedOutputItem;
    private System.Collections.Generic.List<object>? _sourceSelectionBeforeContextMenu;
    private System.Collections.Generic.List<object>? _outputSelectionBeforeContextMenu;

    public DashboardView()
    {
        InitializeComponent();
        Loaded += (_, _) => AttachQuickStateSubscriptions();
        Unloaded += (_, _) => DetachQuickStateSubscriptions();
        LayoutUpdated += (_, _) => { if (IsProfileDropdownOpen) UpdateProfileSurface(); };
        TabDetachGesture.Attach(BatchNavTab, DetachBatch);
        var scripts = this.FindControl<ScrollViewer>("BatchScriptsScroll")!;
        var leftCue = this.FindControl<Border>("BatchScriptsLeftCue")!;
        var rightCue = this.FindControl<Border>("BatchScriptsRightCue")!;
        void UpdateScriptCues()
        {
            var max = Math.Max(0, scripts.Extent.Width - scripts.Viewport.Width);
            leftCue.IsVisible = max > 0.5 && scripts.Offset.X > 0.5;
            rightCue.IsVisible = max > 0.5 && scripts.Offset.X < max - 0.5;
        }
        scripts.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.OffsetProperty || e.Property == ScrollViewer.ExtentProperty
                || e.Property == ScrollViewer.ViewportProperty) UpdateScriptCues();
        };
        scripts.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            var max = Math.Max(0, scripts.Extent.Width - scripts.Viewport.Width);
            if (max <= 0.5) return;
            var delta = e.Delta.X != 0 ? e.Delta.X : e.Delta.Y;
            if (delta == 0) return;
            scripts.Offset = new Vector(Math.Clamp(scripts.Offset.X - delta * 48, 0, max), 0);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        
        // Register InAppToast control for ToastNotificationService
        var toastControl = this.FindControl<Controls.InAppToast>("AppToast");
        if (toastControl != null)
        {
            toastControl.AttachedToVisualTree += (_, _) => Services.ToastNotificationService.Instance.RegisterToastControl(toastControl);
        }
        
        // Wire up Batch Drop Zone drag-drop handlers
        // handledEventsToo: drop harus tetap sampai ke handler walau ada kontrol di dalamnya
        // (TreeView/Border) yang ikut menangani event drag-drop.
        var workspace = this.FindControl<Grid>("BatchWorkspace")!;
        workspace.AddHandler(DragDrop.DropEvent, OnBatchDrop, RoutingStrategies.Bubble, handledEventsToo: true);
        workspace.AddHandler(DragDrop.DragOverEvent, OnBatchDragOver);



        // Wire up TreeView multi-select (Shift/Ctrl) so Replace (Auto) from the
        // context menu can batch-process EVERY selected folder at once.
        var sourceTree = this.FindControl<TreeView>("SourceTreeView");
        if (sourceTree != null)
        {
            sourceTree.SelectionChanged += (s, e) =>
            {
                if (DataContext is DashboardViewModel dashVm)
                {
                    dashVm.BatchVM?.UpdateSelectedSourceItems(sourceTree.SelectedItems);
                }
            };
            sourceTree.PointerReleased += OnBatchTreePointerReleased;
            sourceTree.AddHandler(PointerPressedEvent, OnBatchTreePointerPressed, RoutingStrategies.Tunnel);
        }

        var outputTree = this.FindControl<TreeView>("OutputTreeView");
        if (outputTree != null)
        {
            outputTree.SelectionChanged += (s, e) =>
            {
                if (DataContext is DashboardViewModel dashVm)
                {
                    dashVm.BatchVM?.UpdateSelectedOutputItems(outputTree.SelectedItems);
                }
            };
            outputTree.PointerReleased += OnBatchTreePointerReleased;
            outputTree.AddHandler(PointerPressedEvent, OnBatchTreePointerPressed, RoutingStrategies.Tunnel);
        }
    }

    private async void OnBatchSchoolDropDownOpened(object? sender, EventArgs e)
    {
        if (DataContext is DashboardViewModel vm) await vm.BatchVM.Regular.RefreshWorkingSetCommand.ExecuteAsync(null);
    }

    private async void OnBatchToolbarRefreshClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not DashboardViewModel vm) return;
        e.Handled = true;
        try
        {
            if (vm.BatchVM.Regular?.RefreshWorkingSetCommand?.CanExecute(null) == true)
                await vm.BatchVM.Regular.RefreshWorkingSetCommand.ExecuteAsync(null);
        }
        catch { }
        try
        {
            if (vm.BatchVM.RefreshCommand.CanExecute(null))
                vm.BatchVM.RefreshCommand.Execute(null);
        }
        catch { }
    }

    private void OnBatchToolbarClearClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not DashboardViewModel vm) return;
        e.Handled = true;
        try
        {
            if (vm.BatchVM.ClearCommand.CanExecute(null))
                vm.BatchVM.ClearCommand.Execute(null);
        }
        catch { }
    }

    private void OnBatchSchoolSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm && !vm.BatchVM.Regular.IsRefreshingWorkingSet
            && sender is ComboBox { SelectedItem: Services.ForjaSchoolRow row })
            vm.BatchVM.Regular.ActivateWorkingSchool(row);
    }

    private void OnBatchTreePointerPressed(object? sender, PointerEventArgs e)
    {
        // Right-clicking a TreeViewItem normally collapses multi-selection to the
        // clicked item before its ContextMenu command runs. Preserve it in Tunnel,
        // then restore after the native TreeView finishes handling the click.
        if (sender is not TreeView tree || !e.GetCurrentPoint(tree).Properties.IsRightButtonPressed)
            return;

        var selected = tree.SelectedItems?.Cast<object>().ToList();
        if (selected == null || selected.Count <= 1)
            return;

        if (tree.Name == "OutputTreeView")
            _outputSelectionBeforeContextMenu = selected;
        else if (tree.Name == "SourceTreeView")
            _sourceSelectionBeforeContextMenu = selected;
        else
            return;

        Avalonia.Threading.Dispatcher.UIThread.Post(() => RestoreBatchTreeSelection(tree),
            Avalonia.Threading.DispatcherPriority.Input);
    }

    private void RestoreBatchTreeSelection(TreeView tree)
    {
        var saved = tree.Name == "OutputTreeView"
            ? _outputSelectionBeforeContextMenu
            : _sourceSelectionBeforeContextMenu;
        if (saved == null || saved.Count <= 1) return;

        tree.SelectedItems?.Clear();
        foreach (var item in saved)
            tree.SelectedItems?.Add(item);

        if (DataContext is DashboardViewModel dashVm && dashVm.BatchVM != null)
        {
            if (tree.Name == "OutputTreeView")
                dashVm.BatchVM.UpdateSelectedOutputItems(tree.SelectedItems!);
            else
                dashVm.BatchVM.UpdateSelectedSourceItems(tree.SelectedItems!);
        }
    }

    private void OnBatchTreePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        // Native TreeView applies Ctrl toggle after press. Snapshot here is therefore
        // the final selection used by a context-menu Replace (Auto) immediately after.
        if (sender is not TreeView tree || DataContext is not DashboardViewModel dashVm || dashVm.BatchVM == null)
            return;

        if (tree.Name == "OutputTreeView")
            dashVm.BatchVM.UpdateSelectedOutputItems(tree.SelectedItems);
        else if (tree.Name == "SourceTreeView")
            dashVm.BatchVM.UpdateSelectedSourceItems(tree.SelectedItems);
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is Window owner && _floatingOwner != owner)
        {
            if (_floatingOwner != null) _floatingOwner.Closed -= OnFloatingOwnerClosed;
            _floatingOwner = owner;
            owner.Closed += OnFloatingOwnerClosed;
        }
        if (TopLevel.GetTopLevel(this) is TopLevel keyOwner && _profileKeyOwner != keyOwner)
        {
            if (_profileKeyOwner != null && _profileKeyHandler != null)
                _profileKeyOwner.RemoveHandler(KeyDownEvent, _profileKeyHandler);
            _profileKeyOwner = keyOwner;
            _profileKeyHandler ??= OnOwnerKeyDown;
            keyOwner.AddHandler(KeyDownEvent, _profileKeyHandler, RoutingStrategies.Tunnel);
        }
        CloseProfileDropdown();
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (_profileKeyOwner != null && _profileKeyHandler != null)
            _profileKeyOwner.RemoveHandler(KeyDownEvent, _profileKeyHandler);
        _profileKeyOwner = null;
        CloseProfileDropdown();
        base.OnDetachedFromVisualTree(e);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // A recreated view has zero Bounds. Apply responsive geometry from the
        // actual layout constraint BEFORE measuring children, not after arranging
        // the first frame (or via a delayed attachment/restore callback).
        UpdateNavDensityClasses(availableSize.Width);
        UpdateLogPanelMaxWidth(availableSize.Width);
        return base.MeasureOverride(availableSize);
    }

    // Subset nav tab height/padding/font to the available width so buttons
    // never dominate small layouts (640x480 test VM) and stay stable on resize.
    private void UpdateNavDensityClasses(double hostWidth)
    {
        if (double.IsNaN(hostWidth) || double.IsInfinity(hostWidth) || hostWidth <= 0) return;
        var root = this.FindControl<Control>("Root");
        if (root is null) return;
        root.Classes.Set("NavXs", hostWidth < 760);
        root.Classes.Set("NavXxs", hostWidth < 620);
        root.Classes.Set("NavSm", hostWidth >= 760 && hostWidth < 1000);
    }

    private void UpdateLogPanelMaxWidth(double hostWidth)
    {
        if (double.IsNaN(hostWidth) || double.IsInfinity(hostWidth) || hostWidth <= 0) return;

        var logPanel = this.FindControl<Control>("LogPanel");
        if (logPanel is null) return;

        // Reserve at least 340px for the compact dashboard and its 6px splitter.
        logPanel.MaxWidth = Math.Min(600, Math.Max(180, hostWidth - 340));
    }

    private TopLevel? _profileKeyOwner;
    private EventHandler<KeyEventArgs>? _profileKeyHandler;
    // The original avatar remains in its navigation parent. The overlay has a
    // rectangular rendering/hit-test aperture over that existing control.

    public bool IsProfileDropdownOpen => this.FindControl<Grid>("ProfileDropdownOverlay")?.IsVisible == true;

    private void OnProfileAvatarClick(object? sender, RoutedEventArgs e)
    {
        if (IsProfileDropdownOpen) CloseProfileDropdown();
        else OpenProfileDropdown();
    }

    private void OpenProfileDropdown()
    {
        if (this.FindControl<Grid>("ProfileDropdownOverlay") is not { } overlay) return;
        overlay.IsVisible = true;
        overlay.RemoveHandler(PointerPressedEvent, OnProfileAperturePressed);
        overlay.AddHandler(PointerPressedEvent, OnProfileAperturePressed, RoutingStrategies.Tunnel);
        overlay.UpdateLayout();
        UpdateProfileSurface();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        if (IsProfileDropdownOpen) UpdateProfileSurface();
        return result;
    }

    private void UpdateProfileSurface()
    {
        if (this.FindControl<Grid>("ProfileDropdownOverlay") is not { IsVisible: true } overlay ||
            this.FindControl<Button>("Part_ProfileNavButton") is not { } trigger ||
            this.FindControl<Border>("ProfileDropdownSurface") is not { } surface) return;
        var origin = trigger.TranslatePoint(default, overlay);
        if (!origin.HasValue || overlay.Bounds.Width <= 0) return;
        const double inset = 12;
        surface.MaxWidth = Math.Max(1, overlay.Bounds.Width - 2 * inset);
        var left = Math.Clamp(origin.Value.X - 8, inset,
            Math.Max(inset, overlay.Bounds.Width - surface.Width - inset));
        var top = Math.Max(inset, origin.Value.Y - 8);
        var margin = new Thickness(left, top, 0, 0);
        if (surface.Margin != margin) surface.Margin = margin;
        surface.Classes.Set("shortViewport", overlay.Bounds.Height < 460);
        surface.MaxHeight = Math.Max(1, overlay.Bounds.Height - top - inset);
        // Measure the visible original frame, not the larger button hit area. Header
        // border and child margin must not reserve the same avatar space twice.
        if (this.FindControl<Border>("ProfileFlyoutHeader") is { } header &&
            this.FindControl<Border>("ProfileNavAvatarFrame") is { } frame &&
            frame.TranslatePoint(default, overlay) is { } frameOrigin &&
            header.TranslatePoint(default, overlay) is { } headerOrigin)
            header.Padding = new Thickness(Math.Max(0, frameOrigin.X + frame.Bounds.Width + 10 - headerOrigin.X - header.BorderThickness.Left),
                Math.Max(8, origin.Value.Y - top), 12, 12);
        // Even-odd clipping removes painting AND hit-testing over the ORIGINAL
        // button, preserving its native theme/template and unchanged parent.
        // Leave the clipping AA fringe outside the original frame as well.
        var hole = new Rect(origin.Value, trigger.Bounds.Size).Inflate(1);

        if (_profileAperture == hole && _profileClipSize == overlay.Bounds.Size) return;
        _profileAperture = hole;
        _profileClipSize = overlay.Bounds.Size;
        var clip = new Avalonia.Media.StreamGeometry();
        using (var context = clip.Open())
        {
            context.SetFillRule(Avalonia.Media.FillRule.EvenOdd);
            AddClipRectangle(context, new Rect(overlay.Bounds.Size));
            AddClipRectangle(context, hole);
        }
        overlay.Clip = clip;
    }

    // Route aperture presses to the original button as well on backends whose
    // input hit-test only considers the geometry's outer bounds (headless).
    private void OnProfileAperturePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Grid overlay || !e.GetCurrentPoint(overlay).Properties.IsLeftButtonPressed ||
            !_profileAperture.Contains(e.GetPosition(overlay))) return;
        this.FindControl<Button>("Part_ProfileNavButton")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        e.Handled = true;
    }

    private Rect _profileAperture;
    private Size _profileClipSize;

    private static void AddClipRectangle(Avalonia.Media.StreamGeometryContext context, Rect rect)
    {
        context.BeginFigure(rect.TopLeft, true);
        context.LineTo(rect.TopRight);
        context.LineTo(rect.BottomRight);
        context.LineTo(rect.BottomLeft);
        context.EndFigure(true);
    }

    private void CloseProfileDropdown()
    {
        if (this.FindControl<Grid>("ProfileDropdownOverlay") is { } overlay)
            overlay.IsVisible = false;
    }

    private void OnProfileHeaderClick(object? sender, RoutedEventArgs e) => CloseProfileDropdown();

    private void OnProfileOverlayDismissPressed(object? sender, PointerPressedEventArgs e)
    {
        CloseProfileDropdown();
        e.Handled = true;
    }

    private void OnProfileNavTabClick(object? sender, RoutedEventArgs e) => CloseProfileDropdown();

    private void OnProfileDropdownActionClick(object? sender, RoutedEventArgs e) => CloseProfileDropdown();

    private async void OnQuickThemeToggleClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var request = new ToggleThemeRequestMessage();
        WeakReferenceMessenger.Default.Send(request);
        try { await request.Completion; }
        catch { }
        UpdateQuickThemeFace(Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
    }

    private async void OnDynamicIslandToggleClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var service = BMachine.UI.Services.DynamicIslandService.Current;
        await service.SetEnabledAsync(!service.ViewModel.IsEnabled);
        UpdateIslandQuickFace(service.ViewModel.IsEnabled);
    }

    private void AttachQuickStateSubscriptions()
    {
        if (_quickStateSubscriptionsAttached) return;
        _quickStateSubscriptionsAttached = true;
        if (Application.Current is { } app) app.ActualThemeVariantChanged += OnActualThemeVariantChanged;
        BMachine.UI.Services.DynamicIslandService.Current.ViewModel.PropertyChanged += OnIslandViewModelChanged;
        UpdateQuickThemeFace(Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
        UpdateIslandQuickFace(BMachine.UI.Services.DynamicIslandService.Current.ViewModel.IsEnabled);
    }

    private void DetachQuickStateSubscriptions()
    {
        if (!_quickStateSubscriptionsAttached) return;
        _quickStateSubscriptionsAttached = false;
        if (Application.Current is { } app) app.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        BMachine.UI.Services.DynamicIslandService.Current.ViewModel.PropertyChanged -= OnIslandViewModelChanged;
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e) =>
        UpdateQuickThemeFace(Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);

    private void OnIslandViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BMachine.UI.ViewModels.DynamicIslandViewModel.IsEnabled)
            && sender is BMachine.UI.ViewModels.DynamicIslandViewModel vm)
            UpdateIslandQuickFace(vm.IsEnabled);
    }

    private void UpdateQuickThemeFace(bool isDark)
    {
        if (this.FindControl<PathIcon>("FlyoutThemeMoon") is { } moon) moon.IsVisible = isDark;
        if (this.FindControl<PathIcon>("FlyoutThemeSun") is { } sun) sun.IsVisible = !isDark;
        if (this.FindControl<TextBlock>("FlyoutThemeStateLabel") is { } state) state.Text = LocalizationRuntime.Current?.GetString(isDark ? "dashboardmsg.theme.dark" : "dashboardmsg.theme.light", isDark ? "Dark" : "Light") ?? (isDark ? "Dark" : "Light");
        if (this.FindControl<Avalonia.Controls.Shapes.Ellipse>("FlyoutThemeThumb") is { } thumb) thumb.HorizontalAlignment = isDark ? Avalonia.Layout.HorizontalAlignment.Right : Avalonia.Layout.HorizontalAlignment.Left;
        if (this.FindControl<Button>("ProfileFlyoutThemeToggle") is { } button)
        {
            Avalonia.Controls.ToolTip.SetTip(button, LocalizationRuntime.Current?.GetString(isDark ? "dashboardmsg.theme.darkToLight.tip" : "dashboardmsg.theme.lightToDark.tip", isDark ? "App theme: Dark (click to switch to Light)" : "App theme: Light (click to switch to Dark)") ?? (isDark ? "App theme: Dark (click to switch to Light)" : "App theme: Light (click to switch to Dark)"));
            AutomationProperties.SetName(button, LocalizationRuntime.Current?.GetString(isDark ? "dashboardmsg.theme.darkToLight.name" : "dashboardmsg.theme.lightToDark.name", isDark ? "Dark theme, switch to light" : "Light theme, switch to dark") ?? (isDark ? "Dark theme, switch to light" : "Light theme, switch to dark"));
        }
        // legacy header chip fallback
        if (this.FindControl<PathIcon>("QuickThemeMoon") is { } moon2) moon2.IsVisible = isDark;
        if (this.FindControl<PathIcon>("QuickThemeSun") is { } sun2) sun2.IsVisible = !isDark;
    }

    private void UpdateIslandQuickFace(bool enabled)
    {
        if (this.FindControl<TextBlock>("IslandQuickStateLabel") is { } label)
        {
            label.Text = enabled ? "ON" : "OFF";
            label.Classes.Set("islandOff", !enabled);
        }
        if (this.FindControl<Border>("IslandQuickIndicator") is { } indicator)
            indicator.Classes.Set("islandOff", !enabled);
        if (this.FindControl<Button>("ProfileFlyoutIslandToggle") is { } button)
        {
            Avalonia.Controls.ToolTip.SetTip(button, LocalizationRuntime.Current?.GetString(enabled ? "dashboardmsg.island.disable.tip" : "dashboardmsg.island.enable.tip", enabled ? "Turn off Dynamic Island" : "Turn on Dynamic Island") ?? (enabled ? "Turn off Dynamic Island" : "Turn on Dynamic Island"));
            AutomationProperties.SetName(button, LocalizationRuntime.Current?.GetString(enabled ? "dashboardmsg.island.active.name" : "dashboardmsg.island.inactive.name", enabled ? "Dynamic Island is on; press to turn it off" : "Dynamic Island is off; press to turn it on") ?? (enabled ? "Dynamic Island is on; press to turn it off" : "Dynamic Island is off; press to turn it on"));
        }
    }

    private void OnOwnerKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && IsProfileDropdownOpen)
        {
            CloseProfileDropdown();
            e.Handled = true;
        }
    }

    private void OnTerminalToggleClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm)
        {
            bool wasOpen = vm.IsLogPanelOpen;


            if (!wasOpen)
                UpdateLogPanelMaxWidth(Bounds.Width);

            // Opening/closing a sidebar must not silently resize the user's window.
            vm.IsLogPanelOpen = !wasOpen;

        }
        CloseProfileDropdown();
    }

    private void OnViewProfileClick(object? sender, RoutedEventArgs e)
    {
        CloseProfileDropdown();
    }
    private void OnLogoutClick(object? sender, RoutedEventArgs e)
    {
        CloseProfileDropdown();
        if (DataContext is DashboardViewModel vm && vm.OpenLogoutDialogCommand.CanExecute(null))
        {
            vm.OpenLogoutDialogCommand.Execute(null);
        }
        e.Handled = true;
    }

    private void OnBatchDragOver(object? sender, DragEventArgs e)
    {
        // Only accept folders
        e.DragEffects = e.Data.Contains(DataFormats.Files) 
            ? DragDropEffects.Copy 
            : DragDropEffects.None;
    }

    private void OnBatchDrop(object? sender, DragEventArgs e)
    {
        try
        {
            if (DataContext is not DashboardViewModel vm) return;
            if (vm.BatchVM == null) return;
            
            // Prevent Drop if Locker is Active
            if (vm.IsLockerTabSelected && !vm.BatchVM.IsBatchFloating) return;

            var files = e.Data.GetFiles();
            if (files == null) return;

            var folderPaths = files
                .Where(f => f?.Path?.LocalPath != null)
                .Select(f => f.Path.LocalPath)
                .Where(p => !string.IsNullOrEmpty(p) && (System.IO.Directory.Exists(p) || p.EndsWith(".lnk", System.StringComparison.OrdinalIgnoreCase)))
                .ToArray();

            if (folderPaths.Length > 0)
            {
                vm.BatchVM.AddFolders(folderPaths);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error in OnBatchDrop: {ex.Message}\n{ex.StackTrace}");
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // A null context during navigation teardown must keep the floating BATCH
        // window and its subscriptions alive until the user closes it or the app exits.
        if (DataContext is not DashboardViewModel newVm) return;
        if (ReferenceEquals(_floatingDashboardVm, newVm)) return;

        if (_browseBatchVm != null)
        {
            _browseBatchVm.RequestMasterPathBrowse -= HandleRequestMasterPathBrowse;
            _browseBatchVm.RequestManualReplaceFolderBrowse -= HandleRequestManualReplaceFolderBrowse;
        }
        if (_floatingDashboardVm != null) _floatingDashboardVm.PropertyChanged -= OnFloatingDashboardChanged;
        // Only tear down the floating BATCH window when a different dashboard VM
        // replaces the old one.
        _batchFloatingHost?.Dispose();
        _batchFloatingHost = null;
        _floatingDashboardVm = newVm;
        _floatingDashboardVm.PropertyChanged += OnFloatingDashboardChanged;
        _browseBatchVm = _floatingDashboardVm.BatchVM;
        if (_browseBatchVm != null)
        {
            _browseBatchVm.RequestMasterPathBrowse += HandleRequestMasterPathBrowse;
            _browseBatchVm.RequestManualReplaceFolderBrowse += HandleRequestManualReplaceFolderBrowse;
        }
    }

    private TopLevel? BatchTopLevel => (TopLevel?)_batchFloatingHost?.Window ?? TopLevel.GetTopLevel(this);

    private async System.Threading.Tasks.Task<string?> HandleRequestMasterPathBrowse()
    {
        var topLevel = BatchTopLevel;
        if (topLevel?.StorageProvider == null) return null;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("dashboardmsg.masterFolder.picker", "Choose master root folder") ?? "Choose master root folder",
            AllowMultiple = false
        });

        return folders.FirstOrDefault()?.Path.LocalPath;
    }

    private async System.Threading.Tasks.Task<string?> HandleRequestManualReplaceFolderBrowse(string title)
    {
        var topLevel = BatchTopLevel;
        if (topLevel?.StorageProvider == null) return null;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });

        return folders.FirstOrDefault()?.Path.LocalPath;
    }

    private void OnReportBugClick(object? sender, RoutedEventArgs e)
    {
        CloseProfileDropdown();
        var dialog = new Dialogs.MantraData.ReportBugDialog
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            dialog.ShowDialog(owner);
        }
        else
        {
            dialog.Show();
        }
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel vm)
        {
            // Reflection fallback if Command property isn't efficient or just to be safe
            var method = vm.GetType().GetMethod("OpenSettingsCommand"); 
             // Actually vm.OpenSettingsCommand is an IRelayCommand property
             if (vm.OpenSettingsCommand.CanExecute(null))
             {
                 vm.OpenSettingsCommand.Execute(null);
                 CloseProfileDropdown();
             }
        }
        else
        {
            System.Diagnostics.Debug.WriteLine($"DataContext is {DataContext?.GetType().Name ?? "null"}");
        }
    }

    private async void OnLockClick(object? sender, RoutedEventArgs e)
    {
        var config = BMachine.Core.Security.FolderLockerConfig.Load();
        
        var dialog = new Window
        {
            Title = LocalizationRuntime.Current?.GetString("dashboardmsg.folderLocker.title", "Folder Locker") ?? "Folder Locker",
            Width = config.WindowWidth > 0 ? config.WindowWidth : 540,
            Height = config.WindowHeight > 0 ? config.WindowHeight : 480,
            WindowStartupLocation = WindowStartupLocation.Manual,
            CanResize = true, // Allow resizing to save preference
            Content = new FolderLockerView
            {
                DataContext = new FolderLockerViewModel()
            }
        };

        // Restore Position if valid
        if (config.WindowX != -1 && config.WindowY != -1)
        {
            dialog.Position = new PixelPoint(config.WindowX, config.WindowY);
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        // Save Position on Close
        dialog.Closing += (s, args) =>
        {
            var c = BMachine.Core.Security.FolderLockerConfig.Load(); // Reload to be safe
            c.WindowX = dialog.Position.X;
            c.WindowY = dialog.Position.Y;
            c.WindowWidth = (int)dialog.Width;
            c.WindowHeight = (int)dialog.Height;
            c.Save();
        };

        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner != null)
        {
            await dialog.ShowDialog(owner);
        }
        else
        {
            dialog.Show();
        }
    }

    private void OnEmbeddedViewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Detect Right Click for Back Navigation
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            if (DataContext is DashboardViewModel vm)
            {
                vm.NavigateBack();
                e.Handled = true;
            }
        }
    }

    private void OnOverlayBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        // Close folder overlay when backdrop clicked
        if (DataContext is DashboardViewModel vm && vm.BatchVM != null)
        {
            if (vm.BatchVM.CloseFolderOverlayCommand?.CanExecute(null) == true)
            {
                vm.BatchVM.CloseFolderOverlayCommand.Execute(null);
                e.Handled = true;
            }
        }
    }

    private void OnNodePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(sender as Visual);
        var mod = e.KeyModifiers;

        bool isShift = (mod & Avalonia.Input.KeyModifiers.Shift) != 0;
        bool isCtrl  = (mod & Avalonia.Input.KeyModifiers.Control) != 0;

        // --- Shift+click: range select manual (Avalonia Multiple tidak support ini) ---
        if (e.ClickCount == 1 && point.Properties.IsLeftButtonPressed && isShift && !isCtrl)
        {
            if (sender is Control ctl)
            {
                var tv = FindParentTreeView(ctl);
                if (tv != null && ctl.DataContext != null)
                {
                    bool isOutput = tv.Name == "OutputTreeView";
                    var items = tv.ItemsSource?.Cast<object>().ToList();
                    if (items != null && items.Count > 0)
                    {
                        var targetItem = ctl.DataContext;
                        var targetIdx = items.IndexOf(targetItem);

                        // Anchor: gunakan last clicked item bila ada, fallback ke item pertama yang selected
                        var lastItem = isOutput ? _lastClickedOutputItem : _lastClickedSourceItem;
                        int anchorIdx = (lastItem != null) ? items.IndexOf(lastItem) : -1;
                        if (anchorIdx < 0)
                        {
                            var currentSelected = tv.SelectedItems?.Cast<object>().ToList();
                            anchorIdx = currentSelected?.Count > 0 ? items.IndexOf(currentSelected[0]) : -1;
                        }

                        if (targetIdx >= 0 && anchorIdx >= 0 && anchorIdx != targetIdx)
                        {
                            int lo = Math.Min(anchorIdx, targetIdx);
                            int hi = Math.Max(anchorIdx, targetIdx);
                            tv.SelectedItems?.Clear();
                            for (int i = lo; i <= hi; i++)
                                tv.SelectedItems?.Add(items[i]);
                            e.Handled = true;

                            // Sync ke VM
                            if (DataContext is DashboardViewModel dashVm2 && dashVm2.BatchVM != null)
                            {
                                if (isOutput)
                                    dashVm2.BatchVM.UpdateSelectedOutputItems(tv.SelectedItems!);
                                else
                                    dashVm2.BatchVM.UpdateSelectedSourceItems(tv.SelectedItems!);
                            }
                            return;
                        }
                    }
                }
            }
            return;
        }

        // Ctrl+click: Avalonia Multiple handle toggle — jangan intercept, biarkan jalan.
        if (e.ClickCount == 1 && point.Properties.IsLeftButtonPressed && isCtrl)
        {
            if (sender is Control ctlCtrl && ctlCtrl.DataContext != null)
            {
                var tvCtrl = FindParentTreeView(ctlCtrl);
                if (tvCtrl?.Name == "OutputTreeView") _lastClickedOutputItem = ctlCtrl.DataContext;
                else _lastClickedSourceItem = ctlCtrl.DataContext;
            }
            return;
        }

        // Alt+click: biarkan juga
        if (e.ClickCount == 1 && point.Properties.IsLeftButtonPressed
            && (mod & Avalonia.Input.KeyModifiers.Alt) != 0)
            return;

        // Detect Double Left Click (Open Text - BatchNodeItem only)
        if (e.ClickCount == 2 && point.Properties.IsLeftButtonPressed)
        {
            if (sender is Control control && control.DataContext is BatchNodeItem item)
            {
                if (DataContext is DashboardViewModel vm)
                {
                    HandleDoubleTap(item, vm);
                    e.Handled = true;
                }
            }
        }
        // Detect Single Left Click (Copy Path + set MASTER target)
        else if (e.ClickCount == 1 && point.Properties.IsLeftButtonPressed)
        {
            if (sender is Control control)
            {
                var clickMod = e.KeyModifiers;
                bool isMultiModifier = (clickMod & Avalonia.Input.KeyModifiers.Control) != 0
                                    || (clickMod & Avalonia.Input.KeyModifiers.Shift) != 0;

                string? pathToCopy = null;
                object? batchItem = null;
                bool isOutputRootClick = false;

                if (control.DataContext is BatchNodeItem item)
                {
                    pathToCopy = item.FullPath;
                    batchItem = item;
                }
                else if (control.DataContext is BatchFolderRoot root)
                {
                    isOutputRootClick = string.Equals(control.Tag as string, "Output", System.StringComparison.OrdinalIgnoreCase);
                    pathToCopy = isOutputRootClick ? root.OutputPath : root.SourcePath;
                    batchItem = root;
                }

                // Update the batch selection so the Log Panel MASTER status bar
                // TARGET follows the clicked source/output folder.
                // TAPI: kalau Ctrl/Shift modifier aktif, JANGAN set SelectedBatchItem
                // karena itu reset TreeView selection ke 1 item saja (TwoWay binding).
                if (!isMultiModifier && batchItem != null && DataContext is DashboardViewModel dashVm && dashVm.BatchVM != null)
                {
                    dashVm.BatchVM.SelectBatchItemFromTree(batchItem, isOutputRootClick);
                    if (isOutputRootClick) _lastClickedOutputItem = batchItem;
                    else _lastClickedSourceItem = batchItem;
                }

                // Copy path to clipboard tapi JANGAN set e.Handled = true
                // agar TreeViewItem tetap menerima event dan ter-select secara visual.
                if (!isMultiModifier && !string.IsNullOrEmpty(pathToCopy))
                {
                    _ = CopyToClipboardAsync(pathToCopy);
                }
            }
        }
    }

    private async System.Threading.Tasks.Task CopyToClipboardAsync(string text)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.Clipboard != null)
            {
                await topLevel.Clipboard.SetTextAsync(text);
                System.Diagnostics.Debug.WriteLine($"[Clipboard] Copied: {text}");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Clipboard] Error: {ex.Message}");
        }
    }

    /// <summary>Cari TreeView induk via Visual Tree (akurat & andal).</summary>
    private static TreeView? FindParentTreeView(Control? ctl)
    {
        return ctl?.FindAncestorOfType<TreeView>();
    }


    private void HandleDoubleTap(BatchNodeItem item, DashboardViewModel vm)
    {
        if (item.IsDirectory) return;
        
        string ext = System.IO.Path.GetExtension(item.FullPath).ToLower();
        if (string.IsNullOrEmpty(ext)) return;

        // Text Files -> Console
        string[] textExts = { ".txt", ".json", ".xml", ".log", ".md", ".jsx", ".js", ".csv", ".ini" };
        if (textExts.Contains(ext))
        {
             if (item.OpenTextCommand.CanExecute(null)) 
             {
                 item.OpenTextCommand.Execute(null);
                 vm.BatchVM.SelectedActivityMode = 0; // Switch to Console
             }
        }
        // Photoshop Files -> Photoshop
        else if (ext == ".psd" || ext == ".psb")
        {
             _ = vm.BatchVM.SendFileToPhotoshop(item.FullPath, item.Name);
        }
        // Images -> Default Viewer
        else if (ext == ".jpg" || ext == ".png" || ext == ".jpeg" || ext == ".bmp" || ext == ".tiff" || ext == ".tif")
        {
             try 
             {
                 System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(item.FullPath) { UseShellExecute = true });
             }
             catch (Exception ex)
             {
                 System.Diagnostics.Debug.WriteLine($"Failed to open image: {ex.GetType().Name}");
             }
        }
    }

    // ===== LOG PANEL MANUAL RESIZE =====
    private bool _isResizingLogPanel = false;
    private Point _resizeStartPoint;
    private double _resizeStartWidth;

    private void OnResizeHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isResizingLogPanel = true;
            _resizeStartPoint = e.GetPosition(this);
            if (DataContext is ViewModels.DashboardViewModel vm)
                _resizeStartWidth = vm.LogPanelWidth;
            else
            {
                var logPanel = this.FindControl<Control>("LogPanel");
                _resizeStartWidth = logPanel?.Bounds.Width ?? 280;
            }
            e.Pointer.Capture((IInputElement)sender!);
            e.Handled = true;
        }
    }

    private void OnResizeHandleMoved(object? sender, PointerEventArgs e)
    {
        if (!_isResizingLogPanel) return;

        if (DataContext is not ViewModels.DashboardViewModel vm) return;

        var currentPos = e.GetPosition(this);
        double delta = _resizeStartPoint.X - currentPos.X;
        double maxWidth = Math.Max(180, Math.Min(600, Bounds.Width - 340));
        double newWidth = Math.Clamp(_resizeStartWidth + delta, 180, maxWidth);
        vm.LogPanelWidth = newWidth;
        e.Handled = true;
    }

    private void OnResizeHandleReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isResizingLogPanel)
        {
            _isResizingLogPanel = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }
}