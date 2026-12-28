using System;
using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

public sealed partial class DynamicIslandTools : ObservableObject
{
    private static string Text(string key, string fallback) => LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;
    private static string Copy(string key, string fallback, params object?[] args) => LocalizationRuntime.Current?.Format(key, args) ?? string.Format(LocalizationRuntime.Current?.CurrentLanguage ?? System.Globalization.CultureInfo.GetCultureInfo("en-US"), fallback, args);
    private DateTimeOffset? _focusEnd, _waterDue, _waterStarted;
    private long _lastWaterTextSecond = -1;
    private TimeSpan _remaining = TimeSpan.FromMinutes(25);
    [ObservableProperty] private int _focusIntervalMinutes = 25;
    public string FocusIntervalLabel => Copy("islandui.tools.focusIntervalShort", "{0} min", FocusIntervalMinutes);
    partial void OnFocusIntervalMinutesChanged(int value) => OnPropertyChanged(nameof(FocusIntervalLabel));
    private bool _isBreak;
    [ObservableProperty] private string _focusTime = "25:00";
    [ObservableProperty] private string _focusPhase = Copy("islandui.tools.phase", "Focus · {0} minutes", 25);
    [ObservableProperty] private bool _focusRunning;
    public string FocusActionLabel => Text(FocusRunning ? "islandui.tools.action.pause" : "islandui.tools.action.start", FocusRunning ? "Pause" : "Start");
    partial void OnFocusRunningChanged(bool value) => OnPropertyChanged(nameof(FocusActionLabel));
    [ObservableProperty] private double _focusProgress = 1;
    [ObservableProperty] private double _waterProgress;
    [ObservableProperty] private bool _waterPending;
    [ObservableProperty] private int? _waterIntervalMinutes;
    [ObservableProperty] private bool _waterReminderDue;
    public bool IsWater30Active => WaterPending && WaterIntervalMinutes == 30;
    public bool IsWater60Active => WaterPending && WaterIntervalMinutes == 60;
    public bool IsWater90Active => WaterPending && WaterIntervalMinutes == 90;
    public string WaterIntervalLabel => WaterIntervalMinutes is { } minutes ? Copy("islandui.tools.interval", "{0} min", minutes) : Text("islandui.tools.water.intervalUnset", "Set");

    partial void OnWaterPendingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsWater30Active));
        OnPropertyChanged(nameof(IsWater60Active));
        OnPropertyChanged(nameof(IsWater90Active));
    }

    partial void OnWaterIntervalMinutesChanged(int? value)
    {
        OnPropertyChanged(nameof(WaterIntervalLabel));
        OnPropertyChanged(nameof(IsWater30Active));
        OnPropertyChanged(nameof(IsWater60Active));
        OnPropertyChanged(nameof(IsWater90Active));
    }
    [ObservableProperty] private string _waterStatus = Text("islandui.tools.water.unscheduled", "No reminder scheduled");
    [ObservableProperty] private string _waterRemainingText = Text("islandui.tools.water.notSet", "Not set");
    public bool NeedsTick => FocusRunning || WaterPending;

    public void ToggleFocus(DateTimeOffset now)
    {
        Refresh(now);
        if (_focusEnd is not null)
        {
            _focusEnd = null;
            FocusRunning = false;
        }
        else
        {
            _focusEnd = now + _remaining;
            FocusRunning = true;
        }
    }

    private string _focusPhaseKind = "focus";

    /// <summary>Render ulang semua teks turunan setelah bahasa UI berganti.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(FocusIntervalLabel));
        OnPropertyChanged(nameof(FocusActionLabel));
        OnPropertyChanged(nameof(WaterIntervalLabel));
        FocusPhase = _focusPhaseKind switch
        {
            "readyBreak" => Text("islandui.tools.focus.readyBreak", "Session complete · ready for a break"),
            "readyFocus" => Text("islandui.tools.focus.readyFocus", "Break complete · ready to focus"),
            _ => Copy("islandui.tools.phase", "Focus · {0} minutes", FocusIntervalMinutes)
        };
        if (WaterPending && _waterDue is { } due)
        {
            WaterStatus = Copy("islandui.tools.water.next", "Next reminder at {0:HH:mm}", due.ToLocalTime());
            Refresh(DateTimeOffset.Now);
        }
        else if (WaterReminderDue)
        {
            WaterStatus = Text("islandui.tools.water.due", "Time for a water break");
            WaterRemainingText = Text("islandui.tools.water.shortBreak", "Time for a short break");
        }
        else
        {
            WaterStatus = Text("islandui.tools.water.unscheduled", "No reminder scheduled");
            WaterRemainingText = Text("islandui.tools.water.notSet", "Not set");
        }
    }

    public void SetFocusMinutes(int minutes)
    {
        var value = Math.Clamp(minutes, 5, 120);
        _focusEnd = null;
        _isBreak = false;
        _remaining = TimeSpan.FromMinutes(value);
        FocusIntervalMinutes = value;
        FocusTime = $"{value:00}:00";
        FocusProgress = 1;
        _focusPhaseKind = "focus";
        FocusPhase = Copy("islandui.tools.phase", "Focus · {0} minutes", value);
        FocusRunning = false;
    }

    public void ResetFocus() => SetFocusMinutes(25);

    public void ClearWater()
    {
        _waterStarted = null;
        _waterDue = null;
        WaterPending = false;
        WaterReminderDue = false;
        WaterProgress = 0;
        WaterIntervalMinutes = null;
        WaterStatus = Text("islandui.tools.water.unscheduled", "No reminder scheduled");
        WaterRemainingText = Text("islandui.tools.water.notSet", "Not set");
        _lastWaterTextSecond = -1;
    }

    public void ScheduleWater(DateTimeOffset now, int minutes)
    {
        _waterStarted = now;
        _waterDue = now.AddMinutes(Math.Clamp(minutes, 1, 1440));
        var interval = Math.Clamp(minutes, 1, 1440);
        WaterIntervalMinutes = interval;
        WaterProgress = 0;
        WaterReminderDue = false;
        WaterStatus = Copy("islandui.tools.water.next", "Next reminder at {0:HH:mm}", _waterDue.Value.ToLocalTime());
        WaterRemainingText = Copy("islandui.tools.water.remainingMinutes", "In {0} minutes", interval);
        _lastWaterTextSecond = -1;
        WaterPending = true;
    }

    public void Refresh(DateTimeOffset now)
    {
        if (_focusEnd is { } end)
        {
            _remaining = end - now;
            if (_remaining <= TimeSpan.Zero)
            {
                _focusEnd = null;
                _isBreak = !_isBreak;
                _remaining = TimeSpan.FromMinutes(_isBreak ? 5 : FocusIntervalMinutes);
                _focusPhaseKind = _isBreak ? "readyBreak" : "readyFocus";
                FocusPhase = Text(_isBreak ? "islandui.tools.focus.readyBreak" : "islandui.tools.focus.readyFocus", _isBreak ? "Session complete · ready for a break" : "Break complete · ready to focus");
                FocusRunning = false;
            }
            var seconds = (int)Math.Ceiling(_remaining.TotalSeconds);
            FocusTime = $"{seconds / 60:00}:{seconds % 60:00}";
            FocusProgress = Math.Clamp(_remaining.TotalMinutes / (_isBreak ? 5 : FocusIntervalMinutes), 0, 1);
        }
        if (_waterDue is { } due && _waterStarted is { } start)
        {
            var remaining = due - now;
            var remainingSecond = (long)Math.Ceiling(remaining.TotalSeconds);
            if (remainingSecond != _lastWaterTextSecond)
            {
                _lastWaterTextSecond = remainingSecond;
                WaterRemainingText = remaining >= TimeSpan.FromMinutes(1)
                    ? Copy("islandui.tools.water.remainingMinutes", "In {0} minutes", Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes)))
                    : Copy("islandui.tools.water.remainingClock", "In {0}", $"{Math.Max(0, remainingSecond / 60):00}:{Math.Max(0, remainingSecond % 60):00}");
            }
            WaterProgress = Math.Clamp((now - start) / (due - start), 0, 1);
            if (now >= due)
            {
                _waterDue = _waterStarted = null;
                WaterPending = false;
                WaterReminderDue = true;
                WaterStatus = Text("islandui.tools.water.due", "Time for a water break");
                WaterRemainingText = Text("islandui.tools.water.shortBreak", "Time for a short break");
            }
        }
    }
}
