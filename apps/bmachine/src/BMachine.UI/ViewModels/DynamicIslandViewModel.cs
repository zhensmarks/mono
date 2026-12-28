using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Controls;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

/// <summary>
/// State tampilan Dynamic Island (pill mengambang). Dipakai bersama oleh
/// DynamicIslandWindow (window nyata) dan halaman Settings → Dynamic Island
/// (pratinjau), sehingga keduanya selalu tampil identik.
/// </summary>
public partial class DynamicIslandViewModel : ObservableObject
{
    public static readonly CultureInfo DefaultCulture = CultureInfo.GetCultureInfo("en-US");
    private CultureInfo ActiveCulture => LocalizationRuntime.Current?.CurrentLanguage ?? DefaultCulture;
    private static readonly TimeSpan HoverExitGrace = TimeSpan.FromMilliseconds(250);
    private DateTime? _pointerExitedAt;
    [ObservableProperty] private bool _isLine;

    [ObservableProperty] private bool _isEnabled = true;
    [ObservableProperty] private string _position = DynamicIslandAppearance.TopCenter;
    [ObservableProperty] private string _size = DynamicIslandAppearance.SizeNormal;
    [ObservableProperty] private string _content = DynamicIslandAppearance.ContentStats;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AutoHideLabel))] private bool _autoHide = true;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DelayLabel))] private int _autoHideDelaySeconds = 3;
    [ObservableProperty] private string _interactionMode = DynamicIslandAppearance.InteractionHover;
    [ObservableProperty] private bool _fullscreenAutoHide = true;
    [ObservableProperty] private double _opacity = 1.0;
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private int _slideIndex;
    [ObservableProperty] private bool _isPointerInside;
    [ObservableProperty] private bool _isProcessing;
    [ObservableProperty] private string _processText = LocalizationRuntime.Current?.GetString("islandui.process.ready", "Ready") ?? "Ready";
    [ObservableProperty] private string _clockText = DateTime.Now.ToString("HH:mm");
    [ObservableProperty] private string _dateText = DateTime.Now.ToString("ddd, dd MMM", CultureInfo.GetCultureInfo("en-US"));
    [ObservableProperty] private string _statEditing = "0";
    [ObservableProperty] private string _statRevision = "0";
    [ObservableProperty] private string _statLate = "0";
    [ObservableProperty] private string _statPoints = "0";
    [ObservableProperty] private bool _isSakuga;

    public bool IsSizeCompact => Size == DynamicIslandAppearance.SizeCompact;
    public bool IsSizeNormal => Size == DynamicIslandAppearance.SizeNormal;
    public bool IsSizeLarge => Size == DynamicIslandAppearance.SizeLarge;
    public bool IsContentMinimal => Content == DynamicIslandAppearance.ContentMinimal;
    public bool IsContentStats => Content == DynamicIslandAppearance.ContentStats;
    public bool IsContentFull => Content == DynamicIslandAppearance.ContentFull;
    public bool IsPositionTopLeft => Position == DynamicIslandAppearance.TopLeft;
    public bool IsPositionTopCenter => Position == DynamicIslandAppearance.TopCenter;
    public bool IsPositionTopRight => Position == DynamicIslandAppearance.TopRight;
    public bool IsPositionBottomCenter => Position == DynamicIslandAppearance.BottomCenter;
    public bool IsInteractionHover => InteractionMode == DynamicIslandAppearance.InteractionHover;
    public bool IsDelay1 => AutoHideDelaySeconds == 1;
    public bool IsDelay3 => AutoHideDelaySeconds == 3;
    public bool IsDelay5 => AutoHideDelaySeconds == 5;
    public bool IsDelay10 => AutoHideDelaySeconds == 10;
    public string AutoHideActionLabel => AutoHide
        ? LocText("islandui.settings.autoHide.turnOff", "Turn off")
        : LocText("islandui.settings.autoHide.turnOn", "Turn on");
    public bool ShowStats => Content != DynamicIslandAppearance.ContentMinimal;
    public bool IsOneColumn => Content == DynamicIslandAppearance.ContentMinimal;
    public bool IsTwoColumns => Content == DynamicIslandAppearance.ContentStats;
    public bool IsThreeColumns => Content == DynamicIslandAppearance.ContentFull;
    public bool ShowStatus => Content == DynamicIslandAppearance.ContentFull;
    public int SlideCount => Content switch
    {
        DynamicIslandAppearance.ContentMinimal => 1,
        DynamicIslandAppearance.ContentStats => 2,
        _ => 3
    };
    public bool IsClockSlide => SlideIndex == 0;
    public bool IsStatsSlide => ShowStats && SlideIndex == 1;
    public bool IsStatusSlide => Content == DynamicIslandAppearance.ContentFull && SlideIndex == 2;
    public DynamicIslandMetrics Metrics => DynamicIslandAppearance.Metrics(Size);
    public double IslandScale => Metrics.Scale;
    /// <summary>Ukuran elemen pill mengikuti ukuran island (Compact 0.88 / Normal 1.0 / Large 1.12).</summary>
    public double PillRingSize => Math.Round(40 * IslandScale);
    public double PillCoverSize => Math.Round(30 * IslandScale);
    public double PillCoverRadius => Math.Round(PillCoverSize / 2);
    public double PillIconSize => Math.Round(14 * IslandScale);
    public double PillRingStroke => Math.Round(2 * IslandScale, 1);
    public double PillLyricFontSize => Math.Round(11 * IslandScale);
    public double PillNextLyricFontSize => Math.Max(8, Math.Round(9 * IslandScale));
    public double PillTitleFontSize => Math.Round(11 * IslandScale);
    public double PillArtistFontSize => Math.Max(8, Math.Round(9 * IslandScale));
    public double PillControlSize => Math.Round(24 * IslandScale);
    public double PillIconControlSize => Math.Round(13 * IslandScale);
    public double PillGap => Math.Round(6 * IslandScale);
    public double PillPaddingHorizontal => Math.Round(12 * IslandScale);
    public Avalonia.Thickness PillPadding => new(PillPaddingHorizontal, 0, PillPaddingHorizontal, 0);
    public double PillLineHeight => Math.Round(PillLyricFontSize * 1.25, 1);
    /// <summary>Lebar area teks lirik di pill saat istirahat (tanpa kontrol transport).</summary>
    public double PillLyricWidth
    {
        get
        {
            var rest = Math.Max(Metrics.MediaPillRestWidth, CollapsedWidth);
            return Math.Max(60, rest - PillPaddingHorizontal * 2 - PillRingSize - PillGap);
        }
    }
    /// <summary>Jumlah baris teks di pill: lirik aktif (hasil wrap) + baris berikutnya, atau judul + artis saat hover.</summary>
    public int PillLyricLines
    {
        get
        {
            if (!ShowPillLyric) return 2;
            var lines = IslandKaraokeText.CountLines(PillLyricText, PillLyricFontSize, Avalonia.Media.FontWeight.Bold, PillLyricWidth);
            if (HasNextLyric) lines++;
            return Math.Max(1, lines);
        }
    }
    public double PillContentHeight => Math.Ceiling(12 * IslandScale + PillLyricLines * PillLineHeight);
    public bool IsPill => !IsExpanded && !IsLine;
    public bool IsTrackPlaying => Track is { Playing: true };
    public bool ShowIdlePill => IsPill && !IsTrackPlaying;
    public bool ShowMediaPill => IsPill && IsTrackPlaying;
    public bool HasNowPlaying => Track is { Playing: true };
    public double SurfaceWidth => IsExpanded ? ExpandedWidth : IsLine ? DynamicIslandMetrics.LineWidth : IsTrackPlaying
        ? Math.Max(IsPointerInside ? Metrics.MediaPillWidth : Metrics.MediaPillRestWidth, CollapsedWidth)
        : CollapsedWidth;
    public double SurfaceHeight => IsExpanded ? ExpandedHeight : IsLine ? DynamicIslandMetrics.LineHeight : IsTrackPlaying
        ? Math.Max(Math.Max(Metrics.MediaPillHeight, CollapsedHeight), PillContentHeight) : CollapsedHeight;

    public DateTime? IdleDeadline
    {
        get
        {
            if (!IsEnabled || IsPointerInside || IsLine || _pointerExitedAt is not { } left) return null;
            if (IsExpanded && InteractionMode == DynamicIslandAppearance.InteractionHover)
                return left + HoverExitGrace;
            if (!IsExpanded && (Tools.FocusRunning || Tools.WaterReminderDue || Track?.Playing == true
                || HasAgentActivity || HasAgentToast)) return null;
            return AutoHide ? left.AddSeconds(DynamicIslandAppearance.NormalizeAutoHideDelay(AutoHideDelaySeconds)) : null;
        }
    }
    public double CollapsedWidth => Metrics.CollapsedWidth;
    public double CollapsedHeight => Metrics.CollapsedHeight;
    public double ExpandedWidth => Metrics.ExpandedWidth;
    public double ExpandedHeight => Metrics.ExpandedHeight;

    public double CornerRadius => IsExpanded
        ? Math.Min(16, Math.Round(SurfaceHeight / 4))
        : IsLine ? 2 : Math.Min(12, Math.Round(SurfaceHeight / 3));
    public double TopMargin => Metrics.TopMargin;
    public string PositionLabel => DynamicIslandAppearance.DescribePosition(Position);
    public string StatusBadge => IsProcessing
        ? LocText("islandui.status.running", "RUNNING")
        : LocText("islandui.status.ready", "READY");
    // Only surface process activity while something is actually running; idle "Siap" is noise.
    public bool HasProcessStatus => IsProcessing && !string.IsNullOrWhiteSpace(ProcessText);

    partial void OnContentChanged(string value)
    {
        OnPropertyChanged(nameof(ShowStats));
        OnPropertyChanged(nameof(IsOneColumn));
        OnPropertyChanged(nameof(IsTwoColumns));
        OnPropertyChanged(nameof(IsThreeColumns));
        OnPropertyChanged(nameof(ShowStatus));
        OnPropertyChanged(nameof(SlideCount));
        OnPropertyChanged(nameof(IsContentMinimal));
        OnPropertyChanged(nameof(IsContentStats));
        OnPropertyChanged(nameof(IsContentFull));
        SlideIndex = Math.Clamp(SlideIndex, 0, SlideCount - 1);
        NotifySlideProperties();
    }

    partial void OnSlideIndexChanged(int value)
    {
        var normalized = Math.Clamp(value, 0, SlideCount - 1);
        if (normalized != value)
        {
            SlideIndex = normalized;
            return;
        }
        NotifySlideProperties();
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value) IsLine = false;
        else SlideIndex = 0;
        NotifyPresentation();
    }

    partial void OnIsLineChanged(bool value) => NotifyPresentation();

    partial void OnAutoHideChanged(bool value)
    {
        if (!value) IsLine = false;
        OnPropertyChanged(nameof(AutoHideActionLabel));
    }

    partial void OnAutoHideDelaySecondsChanged(int value)
    {
        OnPropertyChanged(nameof(IsDelay1));
        OnPropertyChanged(nameof(IsDelay3));
        OnPropertyChanged(nameof(IsDelay5));
        OnPropertyChanged(nameof(IsDelay10));
    }

    private void NotifyPresentation()
    {
        OnPropertyChanged(nameof(IsPill));
        OnPropertyChanged(nameof(IsTrackPlaying));
        OnPropertyChanged(nameof(ShowIdlePill));
        OnPropertyChanged(nameof(ShowMediaPill));
        OnPropertyChanged(nameof(HasNowPlaying));
        OnPropertyChanged(nameof(ShowPillLyric));
        OnPropertyChanged(nameof(ShowPillControls));
        OnPropertyChanged(nameof(SurfaceWidth));
        OnPropertyChanged(nameof(SurfaceHeight));
        OnPropertyChanged(nameof(CornerRadius));
    }

    partial void OnIsPointerInsideChanged(bool value)
    {
        if (value) _pointerExitedAt = null;
        // Pill media melebar saat pointer masuk (264 → 352 px) dan menyempit lagi saat keluar.
        OnPropertyChanged(nameof(SurfaceWidth));
        OnPropertyChanged(nameof(ShowPillLyric));
        OnPropertyChanged(nameof(ShowPillControls));
        NotifyPillHeightIfChanged();
    }

    private void NotifyPillMetrics()
    {
        OnPropertyChanged(nameof(IslandScale));
        OnPropertyChanged(nameof(PillRingSize));
        OnPropertyChanged(nameof(PillCoverSize));
        OnPropertyChanged(nameof(PillCoverRadius));
        OnPropertyChanged(nameof(PillIconSize));
        OnPropertyChanged(nameof(PillRingStroke));
        OnPropertyChanged(nameof(PillLyricFontSize));
        OnPropertyChanged(nameof(PillNextLyricFontSize));
        OnPropertyChanged(nameof(PillTitleFontSize));
        OnPropertyChanged(nameof(PillArtistFontSize));
        OnPropertyChanged(nameof(PillControlSize));
        OnPropertyChanged(nameof(PillIconControlSize));
        OnPropertyChanged(nameof(PillGap));
        OnPropertyChanged(nameof(PillPaddingHorizontal));
        OnPropertyChanged(nameof(PillPadding));
        OnPropertyChanged(nameof(PillLineHeight));
        OnPropertyChanged(nameof(PillLyricWidth));
        OnPropertyChanged(nameof(PillLyricLines));
        OnPropertyChanged(nameof(PillContentHeight));
        OnPropertyChanged(nameof(SurfaceHeight));
    }

    partial void OnSizeChanged(string value)
    {
        OnPropertyChanged(nameof(Metrics));
        OnPropertyChanged(nameof(CollapsedWidth));
        OnPropertyChanged(nameof(CollapsedHeight));
        OnPropertyChanged(nameof(ExpandedWidth));
        OnPropertyChanged(nameof(ExpandedHeight));
        OnPropertyChanged(nameof(SurfaceWidth));
        OnPropertyChanged(nameof(SurfaceHeight));
        OnPropertyChanged(nameof(CornerRadius));
        OnPropertyChanged(nameof(TopMargin));
        OnPropertyChanged(nameof(IsSizeCompact));
        OnPropertyChanged(nameof(IsSizeNormal));
        OnPropertyChanged(nameof(IsSizeLarge));
        NotifyPillMetrics();
    }

    partial void OnPositionChanged(string value)
    {
        OnPropertyChanged(nameof(PositionLabel));
        OnPropertyChanged(nameof(IsPositionTopLeft));
        OnPropertyChanged(nameof(IsPositionTopCenter));
        OnPropertyChanged(nameof(IsPositionTopRight));
        OnPropertyChanged(nameof(IsPositionBottomCenter));
    }
    private string? _processTextCustom;

    /// <summary>Update status proses sambil menyimpan teks kustom agar bisa dirender ulang saat bahasa berganti.</summary>
    public void UpdateProcessStatus(bool isProcessing, string? text = null)
    {
        if (text is not null) _processTextCustom = text;
        IsProcessing = isProcessing;
        ProcessText = _processTextCustom ?? LocText(isProcessing ? "islandui.process.running" : "islandui.process.ready",
            isProcessing ? "Process running" : "Ready");
    }

    public void RefreshProcessLocalization()
    {
        if (_processTextCustom is not null) return;
        ProcessText = LocText(IsProcessing ? "islandui.process.running" : "islandui.process.ready",
            IsProcessing ? "Process running" : "Ready");
    }

    private static string LocText(string key, string fallback) =>
        LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;

    partial void OnIsProcessingChanged(bool value)
    {
        OnPropertyChanged(nameof(StatusBadge));
        OnPropertyChanged(nameof(HasProcessStatus));
    }
    partial void OnProcessTextChanged(string value) => OnPropertyChanged(nameof(HasProcessStatus));

    private void NotifySlideProperties()
    {
        OnPropertyChanged(nameof(IsClockSlide));
        OnPropertyChanged(nameof(IsStatsSlide));
        OnPropertyChanged(nameof(IsStatusSlide));
    }

    public void UpdateClock(DateTime now)
    {
        ClockText = now.ToString("HH:mm");
        DateText = now.ToString("ddd, dd MMM", ActiveCulture);
    }

    public void PointerEntered(DateTime now)
    {
        if (!IsEnabled) return;
        UpdateClock(now);
        if (IsLine) return; // Until explicitly clicked, a hidden line stays a line.
        if (IsClickMode) return; // Click mode: hover must never widen or reveal controls.
        IsPointerInside = true;
        _pointerExitedAt = null;
        if (MuteAlerts) return; // Do not disturb: a click can still open the island.
        // Pill saat lagu diputar: hover hanya menampilkan kontrol di pill (melebar), tidak
        // langsung expand. Expand lewat klik di area kosong pill.
        if (IsTrackPlaying) return;
        if (InteractionMode == DynamicIslandAppearance.InteractionHover) IsExpanded = true;
    }

    public void PointerExited(DateTime now)
    {
        IsPointerInside = false;
        _pointerExitedAt ??= now;
    }

    public void CheckAutoHide(DateTime now)
    {
        if (IdleDeadline is not { } deadline || now < deadline) return;
        if (IsExpanded)
        {
            _pointerExitedAt = now;
            Collapse();
        }
        else IsLine = true;
    }

    public void RevealLine(DateTime now)
    {
        if (!IsLine || !IsEnabled) return;
        UpdateClock(now);
        _pointerExitedAt = IsPointerInside ? null : now;
        IsLine = false;
    }

    public void NextSlide() => SlideIndex = (SlideIndex + 1) % SlideCount;
    public void PreviousSlide() => SlideIndex = (SlideIndex - 1 + SlideCount) % SlideCount;
    public void ToggleExpanded() => IsExpanded = !IsExpanded;
    public void Collapse() => IsExpanded = false;
}
