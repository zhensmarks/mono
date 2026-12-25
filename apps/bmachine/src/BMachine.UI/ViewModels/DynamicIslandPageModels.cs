using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BMachine.UI.ViewModels;

public sealed partial class IslandCalendarDay : ObservableObject
{
    public IslandCalendarDay(DateTime date, bool isCurrentMonth, bool isToday)
    {
        Date = date;
        IsCurrentMonth = isCurrentMonth;
        IsToday = isToday;
    }

    public DateTime Date { get; }
    public string DayText => Date.Day.ToString();
    public bool IsCurrentMonth { get; }
    public bool IsToday { get; }
    public bool IsWeekend => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}

public sealed record IslandFileItem(string Name, string Path, string Detail);

public sealed partial class IslandLyricLine : ObservableObject
{
    public IslandLyricLine(int index, TimeSpan at, string text)
    {
        Index = index;
        At = at;
        Text = string.IsNullOrWhiteSpace(text) ? "♪" : text.Trim();
    }

    public int Index { get; }
    public TimeSpan At { get; }
    public string Text { get; }

    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isPast;
    /// <summary>Isi warna (karaoke) baris aktif: 0..1 sepanjang baris ini.</summary>
    [ObservableProperty] private double _progress;
    /// <summary>Latinisasi baris (Unison/Google, pola Aeri); null bila tidak relevan.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRomanization))] private string? _romanization;
    public bool HasRomanization => !string.IsNullOrWhiteSpace(Romanization);
}
