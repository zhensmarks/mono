using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using BMachine.SDK;
using BMachine.UI.Messages;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;

namespace BMachine.UI.Services;

/// <summary>
/// Pengelola tunggal Dynamic Island: baca/tulis setting, sinkron state dari
/// SettingsViewModel dan DashboardViewModel, buka/tutup DynamicIslandWindow.
/// Semua akses UI di-marshal ke UI thread.
/// </summary>
public sealed class DynamicIslandService :
    IRecipient<DynamicIslandChangedMessage>,
    IRecipient<ProcessStatusMessage>,
    IRecipient<DashboardVisibilityChangedMessage>,
    IRecipient<RefreshDashboardMessage>
{
    public static DynamicIslandService Current { get; } = new();

    private readonly DynamicIslandViewModel _vm = new();
    private const string LyricFolderKey = "Settings.DynamicIsland.LyricFolder";
    private IDatabase? _database;
    private bool _started;
    private bool _windowShown;
    private long _enabledRevision;
    private readonly System.Threading.SemaphoreSlim _enabledWriteGate = new(1, 1);

    public DynamicIslandViewModel ViewModel => _vm;
    public DynamicIslandWindow? Window => DynamicIslandWindow.Instance;

    private DynamicIslandService()
    {
        _vm.LyricCandidatesFetcher = IslandLyricsClient.FetchCandidatesAsync;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DynamicIslandViewModel.IsEnabled)
                && _vm.IsEnabled && !_windowShown
                && Application.Current is not null)
            {
                Dispatcher.UIThread.Post(EnsureWindow);
            }
        };
        _vm.WidgetVisibilityChanged += hidden =>
            Dispatcher.UIThread.Post(async () =>
            {
                if (_database is not null) await _database.SetAsync(IslandWidgets.SettingKey, hidden);
            });
        _vm.PageSelectionChanged += pinned =>
            Dispatcher.UIThread.Post(async () =>
            {
                if (_database is not null) await _database.SetAsync(IslandPageCatalog.SettingKey, pinned);
            });
    }

    /// <summary>Mulai sekali setelah MainWindow siap. Aman dipanggil berulang.</summary>
    public async Task StartAsync(IDatabase database)
    {
        if (_started) return;
        _started = true;
        _database = database;
        WeakReferenceMessenger.Default.RegisterAll(this);
        await LoadAsync(database);
        if (_vm.IsEnabled)
        {
            await Dispatcher.UIThread.InvokeAsync(EnsureWindow);
        }
    }

    public async Task LoadAsync(IDatabase database)
    {
        _database = database;
        var enabledRevision = System.Threading.Interlocked.Read(ref _enabledRevision);
        _vm.LyricFolder = await database.GetAsync<string>(LyricFolderKey);
        var widgets = await database.GetAsync<string>(IslandWidgets.SettingKey);
        var pinnedPages = await database.GetAsync<string>(IslandPageCatalog.SettingKey);
        var pagesVersionRaw = await database.GetAsync<string>(IslandPageCatalog.VersionKey);
        var pagesVersion = int.TryParse(pagesVersionRaw, out var parsedPagesVersion) ? parsedPagesVersion : 0;
        if (pagesVersion < IslandPageCatalog.CurrentVersion)
        {
            pinnedPages = IslandPageCatalog.MigratePinned(pinnedPages, pagesVersion);
            await database.SetAsync(IslandPageCatalog.SettingKey, pinnedPages);
            await database.SetAsync(IslandPageCatalog.VersionKey, IslandPageCatalog.CurrentVersion.ToString());
        }
        var enabled = DynamicIslandAppearance.ParseEnabled(await database.GetAsync<string>(DynamicIslandAppearance.SettingKey));
        var position = DynamicIslandAppearance.NormalizePosition(await database.GetAsync<string>(DynamicIslandAppearance.PositionKey));
        var size = DynamicIslandAppearance.NormalizeSize(await database.GetAsync<string>(DynamicIslandAppearance.SizeKey));
        var content = DynamicIslandAppearance.NormalizeContent(await database.GetAsync<string>(DynamicIslandAppearance.ContentKey));
var autoHide = await database.GetAsync<string>(DynamicIslandAppearance.AutoHideKey);
var autoHideDelay = DynamicIslandAppearance.ParseAutoHideDelay(await database.GetAsync<string>(DynamicIslandAppearance.AutoHideDelayKey));
var interactionMode = DynamicIslandAppearance.NormalizeInteractionMode(await database.GetAsync<string>(DynamicIslandAppearance.InteractionModeKey));
var fullscreenAutoHide = DynamicIslandAppearance.ParseFullscreenAutoHide(await database.GetAsync<string>(DynamicIslandAppearance.FullscreenAutoHideKey));
var opacity = DynamicIslandAppearance.ParseOpacity(await database.GetAsync<string>(DynamicIslandAppearance.OpacityKey));
var globalOffsetRaw = await database.GetAsync<string>(LyricSyncStore.GlobalOffsetKey);
var globalOffset = LyricSyncStore.NormalizeGlobalOffset(
    double.TryParse(globalOffsetRaw, System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out var parsedOffset) ? parsedOffset : 0);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            _vm.Position = position;
            _vm.Size = size;
            _vm.Content = content;
_vm.AutoHide = autoHide is null || !bool.TryParse(autoHide, out var ah) || ah;
_vm.AutoHideDelaySeconds = autoHideDelay;
_vm.InteractionMode = interactionMode;
_vm.FullscreenAutoHide = fullscreenAutoHide;
_vm.Opacity = opacity;
_vm.LyricGlobalOffset = globalOffset;
_vm.ApplyHiddenWidgets(widgets);
_vm.ApplyPinnedPages(pinnedPages);
_vm.IsSakuga = Application.Current?.Resources["SakugaEnabled"] is true;
            _vm.IsEnabled = enabled;
        });

        if (!_vm.IsEnabled) await Dispatcher.UIThread.InvokeAsync(HideWindow);
    }

    public async Task SetLyricFolderAsync(string folder)
    {
        if (_database is not null) await _database.SetAsync(LyricFolderKey, folder);
        _vm.LyricFolder = folder;
    }

    public async Task SetLyricGlobalOffsetAsync(double seconds)
    {
        var normalized = LyricSyncStore.NormalizeGlobalOffset(seconds);
        if (_database is not null)
            await _database.SetAsync(LyricSyncStore.GlobalOffsetKey,
                normalized.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        _vm.LyricGlobalOffset = normalized;
    }

    public async Task SetEnabledAsync(bool value)
    {
        var revision = System.Threading.Interlocked.Increment(ref _enabledRevision);
        await _enabledWriteGate.WaitAsync();
        try
        {
            if (revision != System.Threading.Interlocked.Read(ref _enabledRevision)) return;
            if (_database != null) await _database.SetAsync(DynamicIslandAppearance.SettingKey, value.ToString());
            _vm.IsEnabled = value;
            if (value) await Dispatcher.UIThread.InvokeAsync(EnsureWindow);
            else await Dispatcher.UIThread.InvokeAsync(HideWindow);
        }
        finally { _enabledWriteGate.Release(); }
    }

    public async Task SetPositionAsync(string? value)
    {
        var normalized = DynamicIslandAppearance.NormalizePosition(value);
        if (_database != null) await _database.SetAsync(DynamicIslandAppearance.PositionKey, normalized);
        _vm.Position = normalized;
        Window?.ApplyLayout();
    }

    public async Task SetSizeAsync(string? value)
    {
        var normalized = DynamicIslandAppearance.NormalizeSize(value);
        if (_database != null) await _database.SetAsync(DynamicIslandAppearance.SizeKey, normalized);
        _vm.Size = normalized;
        Window?.ApplyLayout();
    }

    public async Task SetContentAsync(string? value)
    {
        var normalized = DynamicIslandAppearance.NormalizeContent(value);
        if (_database != null) await _database.SetAsync(DynamicIslandAppearance.ContentKey, normalized);
        _vm.Content = normalized;
    }

    public async Task SetAutoHideAsync(bool value)
    {
        if (_database != null) await _database.SetAsync(DynamicIslandAppearance.AutoHideKey, value.ToString());
        _vm.AutoHide = value;
    }

public async Task SetAutoHideDelayAsync(int value)
{
    var delay = DynamicIslandAppearance.NormalizeAutoHideDelay(value);
    if (_database != null) await _database.SetAsync(DynamicIslandAppearance.AutoHideDelayKey, delay.ToString(System.Globalization.CultureInfo.InvariantCulture));
    _vm.AutoHideDelaySeconds = delay;
}

public async Task SetInteractionModeAsync(string? value)
{
    var mode = DynamicIslandAppearance.NormalizeInteractionMode(value);
    if (_database != null) await _database.SetAsync(DynamicIslandAppearance.InteractionModeKey, mode);
    _vm.InteractionMode = mode;
}

public async Task SetFullscreenAutoHideAsync(bool value)
{
    if (_database != null) await _database.SetAsync(DynamicIslandAppearance.FullscreenAutoHideKey, value.ToString());
    _vm.FullscreenAutoHide = value;
}

public async Task SetOpacityAsync(double value)
    {
        var clamped = Math.Clamp(value, 0.6, 1.0);
        if (_database != null)
            await _database.SetAsync(DynamicIslandAppearance.OpacityKey,
                clamped.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        _vm.Opacity = clamped;
        if (Window != null) Window.Opacity = clamped;
    }

    public void UpdateStats(string editing, string revision, string late, string points)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _vm.StatEditing = editing;
            _vm.StatRevision = revision;
            _vm.StatLate = late;
            _vm.StatPoints = points;
        });
    }

    public void UpdateProcess(bool isProcessing, string? text = null)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _vm.IsProcessing = isProcessing;
            _vm.ProcessText = text ?? (isProcessing
                ? LocalizationRuntime.Current?.GetString("islandui.process.running", "Process running") ?? "Process running"
                : LocalizationRuntime.Current?.GetString("islandui.process.ready", "Ready") ?? "Ready");
        });
    }

    public void SetAgentActivity(string title, string? detail = null, int? progress = null)
        => Dispatcher.UIThread.Post(() => _vm.SetAgentActivity(title, detail, progress));

    public void ClearAgentActivity()
        => Dispatcher.UIThread.Post(() => _vm.ClearAgentActivity());

    public void ShowAgentToast(string title, string body)
        => Dispatcher.UIThread.Post(() => _vm.ShowAgentToast(title, body));

    public void SendAgentNote(string text, string? title = null)
        => Dispatcher.UIThread.Post(() =>
        {
            _vm.AddQuickNote(text);
            _vm.ShowAgentToast(string.IsNullOrWhiteSpace(title) ? "AI Agent" : title, text);
        });

    public void UpdateSakuga(bool active)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _vm.IsSakuga = active;
            if (!active && _vm.IsExpanded) _vm.Collapse();
        });
    }

    private void EnsureWindow()
    {
        if (Application.Current is null || !_vm.IsEnabled) return;
        var window = DynamicIslandWindow.Instance;
        if (window is null)
        {
            window = new DynamicIslandWindow();
            window.Bind(_vm);
        }
        if (!window.IsVisible)
        {
            window.ApplyLayout();
            window.Show();
        }
        window.Resume();
        _windowShown = window.IsVisible;
    }

    public void HideWindow()
    {
        var window = DynamicIslandWindow.Instance;
        if (window is not null && window.IsVisible) window.Hide();
        _windowShown = false;
    }

    public void Receive(DynamicIslandChangedMessage message)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            switch (message.Key)
            {
                case DynamicIslandAppearance.PositionKey: await SetPositionAsync(message.Value); break;
                case DynamicIslandAppearance.SizeKey: await SetSizeAsync(message.Value); break;
                case DynamicIslandAppearance.ContentKey: await SetContentAsync(message.Value); break;
case DynamicIslandAppearance.AutoHideKey: await SetAutoHideAsync(message.Value == "True"); break;
case DynamicIslandAppearance.AutoHideDelayKey: await SetAutoHideDelayAsync(DynamicIslandAppearance.ParseAutoHideDelay(message.Value)); break;
case DynamicIslandAppearance.InteractionModeKey: await SetInteractionModeAsync(message.Value); break;
                case DynamicIslandAppearance.FullscreenAutoHideKey: await SetFullscreenAutoHideAsync(message.Value != "False"); break;
                case DynamicIslandAppearance.OpacityKey: await SetOpacityAsync(DynamicIslandAppearance.ParseOpacity(message.Value)); break;
                case DynamicIslandAppearance.SettingKey: await SetEnabledAsync(message.Value != "False"); break;
            }
        });
    }

    public void Receive(ProcessStatusMessage message)
        => UpdateProcess(message.Value, message.Value
            ? (string.IsNullOrEmpty(message.ProcessName)
                ? LocalizationRuntime.Current?.GetString("islandui.process.running", "Process running") ?? "Process running"
                : LocalizationRuntime.Current?.Format("islandui.process.runningNamed", message.ProcessName) ?? $"Running {message.ProcessName}")
            : LocalizationRuntime.Current?.GetString("islandui.process.ready", "Ready") ?? "Ready");

    public void Receive(DashboardVisibilityChangedMessage message)
    {
        // Visibilitas dashboard tidak mengubah konten island; cukup pastikan layout/theme sinkron.
        Window?.ApplyLayout();
    }

    public void Receive(RefreshDashboardMessage message)
    {
        // Sumber angka statistik dibaca langsung oleh SettingsViewModel/DashboardViewModel saat update.
    }
}
