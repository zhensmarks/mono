using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.ViewModels;

public partial class DynamicIslandViewModel
{
    public DynamicIslandViewModel()
    {
        RebuildCalendar();
        ApplyPinnedPages(null);
        if (LocalizationRuntime.Current is { } language)
        {
            var weakViewModel = new WeakReference<DynamicIslandViewModel>(this);
            PropertyChangedEventHandler? handler = null;
            handler = (sender, args) =>
            {
                if (weakViewModel.TryGetTarget(out var viewModel)) viewModel.OnLanguagePropertyChanged(sender, args);
                else if (sender is LanguageService service) service.PropertyChanged -= handler;
            };
            language.PropertyChanged += handler;
        }
        Tools.PropertyChanged += OnToolsPropertyChanged;
        foreach (var definition in IslandWidgets.All)
        {
            WidgetToggles.Add(new IslandWidgetToggle(definition.Id, definition.Label) { Changed = OnWidgetToggleChanged });
        }
    }

    private LanguageService? _observedLanguage;

    private void OnLanguagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LanguageService.CurrentLanguage) && !string.IsNullOrEmpty(e.PropertyName)) return;
        RefreshLocalizedChoices();
    }

    private void RefreshLocalizedChoices()
    {
        foreach (var choice in PageChoices) choice.RefreshLabel();
        foreach (var toggle in WidgetToggles) toggle.RefreshLabel();
        OnPropertyChanged(nameof(PageChoiceList));
        OnPropertyChanged(nameof(AvailablePages));
        OnPropertyChanged(nameof(FocusCustomLabel));
        OnPropertyChanged(nameof(PhoneFilesSummary));
        OnPropertyChanged(nameof(AutoHideActionLabel));
        OnPropertyChanged(nameof(StatusBadge));
        OnPropertyChanged(nameof(PhoneTransferToggleLabel));
        OnPropertyChanged(nameof(VoiceActionLabel));
        OnPropertyChanged(nameof(PhoneTransferHint));
        OnPropertyChanged(nameof(AutoHideLabel));
        OnPropertyChanged(nameof(DelayLabel));
        OnPropertyChanged(nameof(PinnedPages));
        Tools.RefreshLocalization();
        RefreshProcessLocalization();
        if (Track is null) MediaStatus = LocText("islandui.media.empty", "No active media session in Windows.");
        if (IsPhoneTransferSupported) RefreshPhoneTransfer();
        OnPropertyChanged(nameof(CalendarMonthLabel));
        OnPropertyChanged(nameof(CalendarTodayLabel));
        OnPropertyChanged(nameof(CalendarTodayMonth));
        OnPropertyChanged(nameof(DateText));
        UpdateClock(DateTime.Now);
        RebuildCalendar();
    }

    private void OnToolsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DynamicIslandTools.FocusRunning) or nameof(DynamicIslandTools.WaterReminderDue))
            OnPropertyChanged(nameof(HasIslandAlerts));
        if (e.PropertyName is nameof(DynamicIslandTools.FocusIntervalMinutes))
        {
            OnPropertyChanged(nameof(FocusPreset15Active));
            OnPropertyChanged(nameof(FocusPreset25Active));
            OnPropertyChanged(nameof(FocusPreset50Active));
            OnPropertyChanged(nameof(FocusPresetCustomActive));
            OnPropertyChanged(nameof(FocusCustomLabel));
        }
    }

    public ObservableCollection<IslandCalendarDay> CalendarDays { get; } = [];

    [ObservableProperty] private DateTime _calendarMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    public string CalendarMonthLabel => CalendarMonth.ToString("MMMM yyyy", ActiveCulture);
    public string CalendarTodayDay => DateTime.Today.Day.ToString("00", ActiveCulture);
    public string CalendarTodayLabel => DateTime.Today.ToString("dddd", ActiveCulture);
    public string CalendarTodayMonth => DateTime.Today.ToString("MMMM yyyy", ActiveCulture);

    partial void OnCalendarMonthChanged(DateTime value)
    {
        RebuildCalendar();
        OnPropertyChanged(nameof(CalendarMonthLabel));
    }

    public void NextCalendarMonth() => CalendarMonth = CalendarMonth.AddMonths(1);
    public void PreviousCalendarMonth() => CalendarMonth = CalendarMonth.AddMonths(-1);
    public void ReturnCalendarToToday() => CalendarMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

    private void RebuildCalendar()
    {
        CalendarDays.Clear();
        var first = new DateTime(CalendarMonth.Year, CalendarMonth.Month, 1);
        var start = first.AddDays(-(int)first.DayOfWeek);
        var today = DateTime.Today;
        for (var i = 0; i < 42; i++)
        {
            var date = start.AddDays(i);
            CalendarDays.Add(new IslandCalendarDay(date, date.Month == first.Month, date.Date == today));
        }
    }

    public ObservableCollection<IslandFileItem> RecentFiles { get; } = [];
    public bool HasRecentFiles => RecentFiles.Count > 0;

    public void RefreshRecentFiles()
    {
        RecentFiles.Clear();
        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };
        foreach (var root in roots.Where(Directory.Exists))
        {
            try
            {
                foreach (var file in new DirectoryInfo(root).EnumerateFiles()
                             .Where(f => IslandRecentFiles.ShouldInclude(f.Name))
                             .OrderByDescending(f => f.LastWriteTime).Take(6))
                {
                    RecentFiles.Add(new IslandFileItem(file.Name, file.FullName,
                        $"{FormatSize(file.Length)} · {FormatAge(DateTime.Now - file.LastWriteTime, ActiveCulture)}"));
                    if (RecentFiles.Count >= 6) break;
                }
            }
            catch { /* A folder can disappear or be locked while the island is open. */ }
            if (RecentFiles.Count >= 6) break;
        }
        OnPropertyChanged(nameof(HasRecentFiles));
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824d:0.#} GB",
        >= 1_048_576 => $"{bytes / 1_048_576d:0.#} MB",
        >= 1_024 => $"{bytes / 1_024d:0.#} KB",
        _ => $"{bytes} B"
    };

    private static string FormatAge(TimeSpan age, CultureInfo culture) => age.TotalMinutes switch
    {
        < 1 => LocalizationRuntime.Current?.GetString("islandui.files.age.now", "Just now") ?? "Just now",
        < 60 => LocalizationRuntime.Current?.Format("islandui.files.age.minutes", (int)age.TotalMinutes) ?? string.Format(culture, "{0} min ago", (int)age.TotalMinutes),
        < 1440 => LocalizationRuntime.Current?.Format("islandui.files.age.hours", (int)age.TotalHours) ?? string.Format(culture, "{0} hr ago", (int)age.TotalHours),
        _ => LocalizationRuntime.Current?.Format("islandui.files.age.days", (int)age.TotalDays) ?? string.Format(culture, "{0} days ago", (int)age.TotalDays)
    };

    public ObservableCollection<string> QuickNotes { get; } = [];
    [ObservableProperty] private string _conversationDraft = "";

    public void SendQuickNote()
    {
        var text = ConversationDraft.Trim();
        if (text.Length == 0) return;
        QuickNotes.Add(text);
        ConversationDraft = "";
    }

    [ObservableProperty] private bool _muteAlerts;

    public string AutoHideLabel => AutoHide
        ? LocalizationRuntime.Current?.GetString("islandui.island.autoHideOn", "Auto hide: ON") ?? "Auto hide: ON"
        : LocalizationRuntime.Current?.GetString("islandui.island.autoHideOff", "Auto hide: OFF") ?? "Auto hide: OFF";
    public string DelayLabel => LocalizationRuntime.Current?.Format("islandui.island.delay", AutoHideDelaySeconds)
        ?? $"Close: {AutoHideDelaySeconds}s";

    public bool HasIslandAlerts => Tools.WaterReminderDue || Tools.FocusRunning || IsTrackPlaying;

    partial void OnMuteAlertsChanged(bool value)
    {
        if (value && IsExpanded) Collapse();
    }
}
