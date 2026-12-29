using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Controls;

public partial class DynamicIslandSurface : UserControl
{
    private readonly DispatcherTimer _idleTimer = new();
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(145) };
    private readonly DispatcherTimer _toolsTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _privacyTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _lyricTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private DynamicIslandViewModel? _vm;
    private bool _pickingLyrics, _readingMedia, _refreshAfterRead;
    private string? _lastTrackId;
    private DateTimeOffset _lastWheel;
    private int _lyricScrollRetries;
    private bool _lyricScrollSettling;

    public DynamicIslandSurface()
    {
        InitializeComponent();
        Loaded += (_, _) => Bind(DataContext as DynamicIslandViewModel);
        Unloaded += (_, _) => Bind(null);
        DataContextChanged += (_, _) => { if (IsLoaded) Bind(DataContext as DynamicIslandViewModel); };
        PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            ScheduleIdle();
            UpdateToolsTimer();
            UpdateLyricTimer();
            if (_vm is { } vm && IsEffectivelyVisible) _ = RefreshMediaAsync(vm);
        };
        PointerEntered += (_, _) =>
        {
            if (_vm is { IsPill: true, IsClickMode: false, ShowDailyTools: true } vm)
            {
                vm.IsPointerInside = true;
                _hoverTimer.Start();
            }
            else _vm?.PointerEntered(DateTime.Now);
            ScheduleIdle();
        };
        PointerExited += (_, _) =>
        {
            _hoverTimer.Stop();
            _vm?.PointerExited(DateTime.Now);
            ScheduleIdle();
        };
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (_vm is { IsPointerInside: true, IsClickMode: false } vm) vm.PointerEntered(DateTime.Now);
        };
        _idleTimer.Tick += (_, _) =>
        {
            _idleTimer.Stop();
            if (IsEffectivelyVisible) _vm?.CheckAutoHide(DateTime.Now);
            ScheduleIdle();
        };
        _toolsTimer.Tick += async (_, _) =>
        {
            if (_vm is not { } vm) return;
            var running = vm.Tools.FocusRunning;
            var due = vm.Tools.WaterReminderDue;
            vm.Tools.Refresh(DateTimeOffset.Now);
            if (vm.Tools.WaterReminderDue && vm.IsLine) vm.IsLine = false;
            if (running != vm.Tools.FocusRunning || due != vm.Tools.WaterReminderDue) ScheduleIdle();
            if (vm.Track?.Playing == true || (vm.IsExpanded && vm.IsMediaPage)) await RefreshMediaAsync(vm);

            UpdateToolsTimer();
        };
        _privacyTimer.Tick += (_, _) =>
        {
            if (_vm is not { } vm || !IsEffectivelyVisible) return;
            vm.RefreshPrivacyIndicators();
            if (vm.IsExpanded && vm.IsMediaPage) vm.RefreshAudioOutput();
            if (vm.IsConversationPage) vm.RefreshVoiceState();
            if (vm.IsTransferPage) vm.RefreshPhoneTransfer();
        };
        _lyricTimer.Tick += (_, _) =>
        {
            if (_vm is not { Track.Playing: true } vm) return;
            vm.AdvanceLyricClock(DateTimeOffset.Now,
                animateBars: Application.Current?.Resources["SakugaReducedMotion"] is not true);

            UpdateLyricTimer();
        };
    }

    private void Bind(DynamicIslandViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm)) return;
        _hoverTimer.Stop();
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnPresentationChanged;
            if (_vm.MediaSource is { } old) old.Changed -= OnMediaChanged;
        }
        if (vm is null) { _lyricTimer.Stop(); _toolsTimer.Stop(); _idleTimer.Stop(); _privacyTimer.Stop(); }
        _vm = vm;
        _lastTrackId = null;
        if (vm is not null)
        {
            vm.RefreshPrivacyIndicators();
            if (vm.IsTransferPage) vm.RefreshPhoneTransfer();
            _privacyTimer.Start();
        }
        if (vm is not null)
        {
            vm.PropertyChanged += OnPresentationChanged;
            RenderPageTabs(vm);
            if (vm.MediaSource is { } media)
            {
                media.Changed += OnMediaChanged;
                _ = RefreshMediaAsync(vm);
            }
            if (!vm.IsExpanded && !vm.IsPointerInside) vm.PointerExited(DateTime.Now);
        }
        ScheduleIdle();
        UpdateToolsTimer();
        UpdateLyricTimer();

    }

    private void RenderPageTabs(DynamicIslandViewModel vm)
    {
        if (this.FindControl<StackPanel>("Part_DailyTabs") is not { } tabs) return;
        tabs.Children.Clear();
        foreach (var choice in vm.PinnedPages)
        {
            var icon = Application.Current?.TryGetResource(choice.IconKey, null, out var resource) == true
                ? resource as Geometry
                : null;
            var tab = new ToggleButton
            {
                Classes = { "islandTool" },
                Tag = choice.Id,
                IsChecked = choice.IsActive,
                Content = new PathIcon { Data = icon, Width = 14, Height = 14 }
            };
            ToolTip.SetTip(tab, choice.Label);
            Avalonia.Automation.AutomationProperties.SetName(tab, choice.Label);
            tab.Click += OnToolClick;
            tabs.Children.Add(tab);
        }
        if (this.FindControl<Button>("Part_AllFeatures") is { } allFeatures)
            allFeatures.IsVisible = vm.HasAvailablePages;
    }

    private void OnPageMoveUp(object? sender, RoutedEventArgs e) => MovePageOrder(sender, -1);

    private void OnPageMoveDown(object? sender, RoutedEventArgs e) => MovePageOrder(sender, 1);

    private void MovePageOrder(object? sender, int delta)
    {
        if (_vm is not { } vm || sender is not Button { Tag: string id }) return;
        var pages = vm.PinnedPages;
        var index = pages.ToList().FindIndex(page => page.Id == id);
        if (index < 0 || index + delta < 0 || index + delta >= pages.Count) return;
        vm.MovePinnedPage(id, index + delta);
    }

    private void OnPageReset(object? sender, RoutedEventArgs e) => _vm?.ResetPinnedPages();

    private void OnAllFeaturesClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { HasAvailablePages: true } vm || sender is not Button button) return;
        var menu = new ContextMenu();
        foreach (var choice in vm.AvailablePages)
        {
            var icon = Application.Current?.TryGetResource(choice.IconKey, null, out var resource) == true
                ? resource as Geometry
                : null;
            var item = new MenuItem
            {
                Header = choice.Label,
                Tag = choice.Id,
                Icon = new PathIcon { Data = icon, Width = 14, Height = 14 }
            };
            item.Click += OnFeatureMenuClick;
            menu.Items.Add(item);
        }
        button.ContextMenu = menu;
        menu.Open(button);
    }

    private void OnFeatureMenuClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || sender is not MenuItem { Tag: string id }) return;
        var route = IslandPageCatalog.GetRoute(id);
        if (route is null) return;
        vm.DailyPage = route;
        if (vm.IsMediaPage) _ = RefreshMediaAsync(vm);
    }

    private void OnPresentationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DynamicIslandViewModel.IsExpanded) or nameof(DynamicIslandViewModel.IsLine)
            or nameof(DynamicIslandViewModel.AutoHide) or nameof(DynamicIslandViewModel.AutoHideDelaySeconds)
            or nameof(DynamicIslandViewModel.InteractionMode) or nameof(DynamicIslandViewModel.IsEnabled)) ScheduleIdle();
        if (e.PropertyName is nameof(DynamicIslandViewModel.IsExpanded) or nameof(DynamicIslandViewModel.DailyPage)
            or nameof(DynamicIslandViewModel.IsEnabled)) UpdateToolsTimer();
        if (e.PropertyName is nameof(DynamicIslandViewModel.DailyPage) or nameof(DynamicIslandViewModel.PinnedPages)
            or nameof(DynamicIslandViewModel.HasAvailablePages)) RenderPageTabs(_vm!);
        if (e.PropertyName == nameof(DynamicIslandViewModel.Track)) { ScheduleIdle(); UpdateToolsTimer(); UpdateLyricTimer(); }
        if (e.PropertyName is nameof(DynamicIslandViewModel.HasPlayableLyric) or nameof(DynamicIslandViewModel.IsTrackPlaying)) UpdateLyricTimer();
        if (e.PropertyName is nameof(DynamicIslandViewModel.DailyPage) or nameof(DynamicIslandViewModel.IsExpanded))
        {
            UpdateLyricTimer();
            // Buka halaman Media saat baris aktif sudah ditentukan: pusatkan lagi setelah layout terukur.
            Dispatcher.UIThread.Post(ScrollActiveLyric, DispatcherPriority.Background);
        }
        if (e.PropertyName == nameof(DynamicIslandViewModel.LyricActiveIndex)) ScrollActiveLyric();
    }

    private void ScheduleIdle()
    {
        _idleTimer.Stop();
        if (_pickingLyrics || !IsEffectivelyVisible || _vm?.IdleDeadline is not { } deadline) return;
        _idleTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(20, (deadline - DateTime.Now).TotalMilliseconds));
        _idleTimer.Start();
    }

    private void UpdateToolsTimer()
    {
        if (IsEffectivelyVisible && _vm is { IsEnabled: true, ShowDailyTools: true } vm &&
            (vm.Tools.NeedsTick || (vm.MediaSource is not null && (vm.Track?.Playing == true || (vm.IsExpanded && vm.IsMediaPage)))))
        {
            if (!_toolsTimer.IsEnabled) _toolsTimer.Start();
        }
        else _toolsTimer.Stop();
    }

    private void UpdateLyricTimer()
    {
        var active = IsEffectivelyVisible && _vm is { IsEnabled: true, Track.Playing: true } vm
            && (vm.IsPill || vm.IsExpanded && vm.IsMediaPage);
        if (active) { if (!_lyricTimer.IsEnabled) _lyricTimer.Start(); }
        else _lyricTimer.Stop();
    }

    private static string Text(string key, string fallback) => LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;

    private void OnFocusDurationClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || sender is not Button button) return;
        var menu = new ContextMenu();
        foreach (var minutes in new[] { 5, 15, 25, 45, 60, 90 })
        {
            var item = new MenuItem { Header = LocalizationRuntime.Current?.Format("islandui.tools.minutes", minutes) ?? $"{minutes} min", Tag = minutes.ToString() };
            item.Click += OnFocusDurationSelected;
            menu.Items.Add(item);
        }
        button.ContextMenu = menu;
        menu.Open(button);
    }

    private void OnFocusDurationSelected(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || sender is not MenuItem { Tag: string value } || !int.TryParse(value, out var minutes)) return;
        vm.Tools.SetFocusMinutes(minutes);
        UpdateToolsTimer();
    }

    private void OnFocusPresetClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || sender is not Button { Tag: string value } || !int.TryParse(value, out var minutes)) return;
        vm.Tools.SetFocusMinutes(minutes);
        UpdateToolsTimer();
    }

    private void OnFocusReset(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm) return;
        vm.Tools.SetFocusMinutes(vm.Tools.FocusIntervalMinutes);
        UpdateToolsTimer();
    }

    private void OnWaterPresetClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || sender is not Button { Tag: string value } || !int.TryParse(value, out var minutes)) return;
        vm.Tools.ScheduleWater(DateTimeOffset.Now, minutes);
        UpdateToolsTimer();
    }

    private void OnWaterClear(object? sender, RoutedEventArgs e)
    {
        _vm?.Tools.ClearWater();
        UpdateToolsTimer();
    }

    private void OnWaterOptionsClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || sender is not Button button) return;
        var menu = new ContextMenu();
        foreach (var minutes in new[] { 30, 60, 90 })
        {
            var item = new MenuItem { Header = LocalizationRuntime.Current?.Format("islandui.tools.minutes", minutes) ?? $"{minutes} min", Tag = minutes.ToString() };
            item.Click += OnWaterIntervalSelected;
            menu.Items.Add(item);
        }
        button.ContextMenu = menu;
        menu.Open(button);
    }

    private void OnWaterIntervalSelected(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string value } || !int.TryParse(value, out var minutes)) return;
        _vm?.Tools.ScheduleWater(DateTimeOffset.Now, minutes);
        UpdateToolsTimer();
    }

    private void OnTabClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is { IsExpanded: true } vm && sender is RadioButton { Tag: string tab } && int.TryParse(tab, out var index))
            vm.SlideIndex = index;
    }

    private async void OnToolClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || sender is not Button { Tag: string pageId } button) return;
        var target = IslandPageCatalog.GetRoute(pageId);
        if (target is null) return;
        vm.DailyPage = target;
        if (button is ToggleButton tab) tab.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
        if (vm.IsMediaPage) await RefreshMediaAsync(vm);
    }

    private async void OnToolsWheel(object? sender, PointerWheelEventArgs e)
    {
        if (_vm is not { } vm || e.Delta == default) return;
        e.Handled = true;
        var now = DateTimeOffset.Now;
        if (now - _lastWheel < TimeSpan.FromMilliseconds(230)) return;
        _lastWheel = now;
        var delta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? -e.Delta.X : -e.Delta.Y;
        var pages = vm.PinnedPages;
        if (pages.Count == 0) return;
        var i = pages.ToList().FindIndex(page => page.Route == vm.DailyPage);
        if (i < 0) i = 0;
        vm.DailyPage = pages[(i + Math.Sign(delta) + pages.Count) % pages.Count].Route;
        if (vm.IsMediaPage) await RefreshMediaAsync(vm);
    }

    private void OnMediaChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        if (IsEffectivelyVisible && _vm is { IsEnabled: true } vm) _ = RefreshMediaAsync(vm, retryIfBusy: true);
    });

    private async Task RefreshMediaAsync(DynamicIslandViewModel vm, bool retryIfBusy = false)
    {
        if (vm.MediaSource is not { } source || !vm.IsEnabled) return;
        if (_readingMedia) { _refreshAfterRead |= retryIfBusy; return; }
        _readingMedia = true;
        try
        {
            var track = await source.ReadAsync();
            if (!ReferenceEquals(vm, _vm)) return;
            vm.Track = track;
            vm.MediaStatus = Text("islandui.media.empty", "No active media session in Windows.");
            if (_lastTrackId != track?.Id) _lastTrackId = track?.Id;
            if (track is not null) vm.EnsureLyricsForCurrentTrack();
        }
        catch
        {
            vm.Track = null;
            vm.MediaStatus = Text("islandui.media.unavailable", "Windows media session is unavailable.");
        }
        finally
        {
            _readingMedia = false;
            if (_refreshAfterRead)
            {
                _refreshAfterRead = false;
                Dispatcher.UIThread.Post(() => { if (_vm is { } retry) _ = RefreshMediaAsync(retry); });
            }
        }
    }

    private async void OnMediaClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || sender is not Button { Tag: string tag }) return;
        if (tag == "lyrics")
        {
            vm.LyricsOnly = !vm.LyricsOnly;
            return;
        }
        if (vm.MediaSource is not { } media || !Enum.TryParse<IslandMediaAction>(tag, out var action)) return;
        try
        {
            var ok = await media.ControlAsync(action);
            if (ok && action == IslandMediaAction.Toggle && vm.Track is { } current)
            {
                // SMTC often reports the old PlaybackStatus for a short moment after the toggle call.
                // Reflect the new state immediately, then reconcile with the player a bit later.
                vm.Track = current with { Playing = !current.Playing };
                await Task.Delay(180);
            }
            await RefreshMediaAsync(vm);
        }
        catch { vm.MediaStatus = Text("islandui.media.controlUnavailable", "Media controls are unavailable."); }
    }

    private async void OnSeekLyric(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { CurrentLyricPosition: { } time, MediaSource: { } media } vm) return;
        try { await media.SeekAsync(time); await RefreshMediaAsync(vm); }
        catch { vm.MediaStatus = Text("islandui.media.seekUnavailable", "Playback position cannot be changed."); }
    }

    private void OnLyricOffsetMinus(object? sender, RoutedEventArgs e) => _vm?.AdjustLyricOffset(-0.2);
    private void OnLyricOffsetPlus(object? sender, RoutedEventArgs e) => _vm?.AdjustLyricOffset(0.2);
    private void OnLyricVersionCycle(object? sender, RoutedEventArgs e) => _vm?.CycleLyricVersion();
    private async void OnGlobalLyricOffsetMinus(object? sender, RoutedEventArgs e) => await ShiftGlobalLyricOffsetAsync(-0.2);
    private async void OnGlobalLyricOffsetPlus(object? sender, RoutedEventArgs e) => await ShiftGlobalLyricOffsetAsync(0.2);
    private async void OnGlobalLyricOffsetReset(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm) return;
        vm.ResetLyricGlobalOffset();
        await DynamicIslandService.Current.SetLyricGlobalOffsetAsync(0);
    }

    private async Task ShiftGlobalLyricOffsetAsync(double delta)
    {
        if (_vm is not { } vm) return;
        vm.AdjustLyricGlobalOffset(delta);
        await DynamicIslandService.Current.SetLyricGlobalOffsetAsync(vm.LyricGlobalOffset);
    }
    private void OnAudioOutputCycle(object? sender, RoutedEventArgs e) => _vm?.CycleAudioOutput();
    private void OnPhoneTransferToggle(object? sender, RoutedEventArgs e) => _vm?.TogglePhoneTransfer();
    private void OnPhoneResetPairing(object? sender, RoutedEventArgs e) => _vm?.ResetPhonePairing();
    private async void OnPhoneCopyUrl(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { PhoneTransferUrl.Length: > 0 } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        try
        {
            await clipboard.SetTextAsync(vm.PhoneTransferUrl);
            vm.ShowAgentToast("HP", Text("islandui.transfer.urlCopied", "Alamat transfer disalin"));
        }
        catch { /* Clipboard bisa terkunci oleh aplikasi lain. */ }
    }
    private async void OnPhoneAddFile(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } provider) return;
        _pickingLyrics = true;
        ScheduleIdle();
        try
        {
            var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = true, Title = Text("islandui.transfer.addFile", "Add file to phone shelf") });
            var added = 0;
            foreach (var file in files)
            {
                if (file.TryGetLocalPath() is not { } path) continue;
                if (PhoneTransferService.Current.AddToShelf(path) is not null) added++;
            }
            vm.RefreshPhoneTransfer();
            if (added > 0) vm.ShowAgentToast("HP", LocalizationRuntime.Current?.Format("islandui.transfer.added", added) ?? $"{added} files ready for phone download");
        }
        finally { _pickingLyrics = false; ScheduleIdle(); }
    }
    private async void OnVoiceClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm) return;
        ScheduleIdle();
        await vm.VoiceActionAsync();
        ScheduleIdle();
    }

    private async void OnChooseLyricsFolder(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } provider) return;
        _pickingLyrics = true;
        ScheduleIdle();
        try
        {
            var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Text("islandui.lyrics.folderPicker", "Local lyrics folder (.lrc)") });
            if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path) return;
            await DynamicIslandService.Current.SetLyricFolderAsync(path);
            vm.LyricFolder = path;
            var matched = await vm.AutoMatchLyricsAsync();
            if (!matched && vm.Track is not null) vm.LyricText = Text("islandui.lyrics.noMatch", "No matching lyric file was found in this folder.");
            if (vm.Track is null) vm.MediaStatus = Text("islandui.lyrics.folderSaved", "Lyrics folder saved. Open a player to detect a track.");

        }
        catch { vm.MediaStatus = Text("islandui.lyrics.folderUnreadable", "The lyrics folder could not be read."); }
        finally { _pickingLyrics = false; ScheduleIdle(); }
    }

    private async void OnImportLyrics(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { Track: { } original } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } provider) return;
        _pickingLyrics = true;
        ScheduleIdle();
        try
        {
            var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Text("islandui.lyrics.filePicker", "Choose local lyrics"), AllowMultiple = false, FileTypeFilter = [new FilePickerFileType(Text("islandui.lyrics.fileType", "LRC lyrics")) { Patterns = ["*.lrc"] }]
            });
            if (files.Count == 0 || vm.Track?.Id != original.Id) return;
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            var buffer = new char[256_001];
            var read = await reader.ReadBlockAsync(buffer.AsMemory());
            if (vm.Track?.Id == original.Id && !vm.ImportLyrics(new string(buffer, 0, read))) vm.LyricText = Text("islandui.lyrics.invalidTimestamps", "The file contains no valid LRC timestamps.");
        }
        catch { vm.LyricText = Text("islandui.lyrics.fileUnreadable", "The lyrics file could not be read."); }
        finally { _pickingLyrics = false; ScheduleIdle(); }
    }

    private void OnFocusToggle(object? sender, RoutedEventArgs e) { _vm?.Tools.ToggleFocus(DateTimeOffset.Now); UpdateToolsTimer(); }

    private void OnWaterSchedule(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value } && int.TryParse(value, out var minutes))
            _vm?.Tools.ScheduleWater(DateTimeOffset.Now, minutes);
        UpdateToolsTimer();
    }

    private void OnRevealLine(object? sender, RoutedEventArgs e)
    {
        _hoverTimer.Stop();
        _vm?.RevealLine(DateTime.Now);
        ScheduleIdle();
    }

    private void OnToggleClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { } vm) return;
        _hoverTimer.Stop();
        vm.UpdateClock(DateTime.Now);
        vm.ToggleExpanded();
        if (!vm.IsPointerInside) vm.PointerExited(DateTime.Now);
        ScheduleIdle();
    }

    /// <summary>
    /// Klik area kosong pill membuka panel lengkap: saat lagu diputar (hover hanya melebar
    /// di pill) klik selalu expand; saat idle mengikuti mode interaksi. Tombol transport
    /// tetap milik dirinya sendiri.
    /// </summary>
    private void OnPillMediaPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm is not { IsPill: true } vm) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        for (var source = e.Source as Visual; source is not null; source = source.GetVisualParent())
            if (source is Button) return;
        if (vm.IsTrackPlaying)
        {
            e.Handled = true;
            _hoverTimer.Stop();
            vm.UpdateClock(DateTime.Now);
            vm.IsExpanded = true;
            ScheduleIdle();
            return;
        }
        if (!vm.IsClickMode) return;
        e.Handled = true;
        OnToggleClick(sender, e);
    }

    private void ScrollActiveLyric()
    {
        if (_vm is not { LyricActiveIndex: >= 0 } vm) { _lyricScrollRetries = 0; _lyricScrollSettling = false; return; }
        var scroll = Part_LyricScroll;
        var list = Part_LyricList;
        if (scroll is null || list is null) return;

        var container = list.ContainerFromIndex(vm.LyricActiveIndex) as Control;
        var viewport = scroll.Viewport.Height;
        if (container is null || container.Bounds.Height <= 0 || viewport <= 0)
        {
            // Layout belum selesai: tunggu satu pass, dibatasi 2 percobaan agar tidak berputar.
            if (_lyricScrollRetries >= 2) return;
            _lyricScrollRetries++;
            Dispatcher.UIThread.Post(ScrollActiveLyric, DispatcherPriority.Background);
            return;
        }
        _lyricScrollRetries = 0;

        var extent = scroll.Extent.Height;
        var target = extent <= viewport ? 0 : CenterActiveLine(container, list, viewport, extent);
        if (Math.Abs(target - scroll.Offset.Y) < 0.01) { _lyricScrollSettling = false; return; }
        scroll.Offset = new Vector(scroll.Offset.X, target);

        // Gaya baris aktif mengubah ukuran font, jadi layout baru selesai setelah perubahan properti ini.
        // Satu pass latar belakang menyetel ulang pusat baris setelah layout selesai.
        if (_lyricScrollSettling) { _lyricScrollSettling = false; return; }
        _lyricScrollSettling = true;
        Dispatcher.UIThread.Post(ScrollActiveLyric, DispatcherPriority.Background);
    }

    private static double CenterActiveLine(Control container, ItemsControl list, double viewport, double extent)
    {
        var activeTop = container.TranslatePoint(new Point(0, 0), list)?.Y ?? container.Bounds.Y;
        var max = Math.Max(0, extent - viewport);
        return Math.Clamp(activeTop + container.Bounds.Height / 2 - viewport / 2, 0, max);
    }

    private void OnCalendarPrevious(object? sender, RoutedEventArgs e) => _vm?.PreviousCalendarMonth();
    private void OnCalendarNext(object? sender, RoutedEventArgs e) => _vm?.NextCalendarMonth();
    private void OnCalendarToday(object? sender, RoutedEventArgs e) => _vm?.ReturnCalendarToToday();

    private void OnRecentFileClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path } || !File.Exists(path)) return;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { /* The shell decides whether this file type can be opened. */ }
    }

    /// <summary>Double-click pill = ultra-mini line di tepi atas (pola Luna Land); klik garis untuk membuka lagi.</summary>
    private void OnPillDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_vm is not { IsPill: true } vm) return;
        for (var source = e.Source as Visual; source is not null; source = source.GetVisualParent())
            if (source is Button) return;
        e.Handled = true;
        vm.IsLine = true;
    }

    private async void OnClipboardCopy(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(Part_ClipboardBox.Text ?? "");
    }

    private async void OnClipboardPaste(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        Part_ClipboardBox.Text = await clipboard.GetTextAsync() ?? "";
    }

    private void OnClipboardClear(object? sender, RoutedEventArgs e) => Part_ClipboardBox.Text = "";

    private void OnQuickNoteSend(object? sender, RoutedEventArgs e)
    {
        _vm?.SendQuickNote();
        Part_QuickNotesScroll?.ScrollToEnd();
    }

    private async void OnSizeSetting(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value }) await DynamicIslandService.Current.SetSizeAsync(value);
    }

    private async void OnContentSetting(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value }) await DynamicIslandService.Current.SetContentAsync(value);
    }

    private async void OnPositionSetting(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value }) await DynamicIslandService.Current.SetPositionAsync(value);
    }

    private async void OnInteractionSetting(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value }) await DynamicIslandService.Current.SetInteractionModeAsync(value);
    }

    private async void OnAutoHideToggle(object? sender, RoutedEventArgs e)
    {
        if (_vm is { } vm) await DynamicIslandService.Current.SetAutoHideAsync(!vm.AutoHide);
    }

    private async void OnAutoHideDelay(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value } && int.TryParse(value, out var seconds))
            await DynamicIslandService.Current.SetAutoHideDelayAsync(seconds);
    }

    private async void OnOpacityChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!IsLoaded) return;
        await DynamicIslandService.Current.SetOpacityAsync(e.NewValue);
    }
}
