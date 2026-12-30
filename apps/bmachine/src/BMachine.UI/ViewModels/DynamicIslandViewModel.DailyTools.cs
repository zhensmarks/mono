using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BMachine.UI.Controls;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

public partial class DynamicIslandViewModel
{
    public DynamicIslandTools Tools { get; } = new();
    public bool IsClickMode => InteractionMode == DynamicIslandAppearance.InteractionClick;
    partial void OnInteractionModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsClickMode));
        OnPropertyChanged(nameof(IsInteractionHover));
    }
    public IIslandMediaSource? MediaSource { get; set; }
    public string? LyricFolder { get; set; }
    public Func<IslandTrack, Task<IslandLyricsResult?>>? OnlineLyricsFetcher { get; set; } = IslandLyricsClient.FetchAsync;
    /// <summary>Pencari kandidat versi lirik (diisi service di produksi; null di test agar tidak memanggil jaringan).</summary>
    public Func<IslandTrack, Task<IReadOnlyList<IslandLyricsResult>>>? LyricCandidatesFetcher { get; set; }
    private List<IslandLyricsResult> _lyricCandidates = [];
    private int _lyricCandidateIndex;
    private bool _selectingLyricCandidate;
    public bool HasLyricVersions => _lyricCandidates.Count > 1;
    public int LyricCandidateIndex => _lyricCandidateIndex;
    public int LyricCandidateCount => _lyricCandidates.Count;
    public string LyricVersionLabel => HasLyricVersions
        ? $"{Math.Min(_lyricCandidateIndex + 1, _lyricCandidates.Count)}/{_lyricCandidates.Count}"
        : "";
    [ObservableProperty] private string _lyricsSource = "";
    public bool HasActiveLyric => _lyricAt.HasValue;
    public bool HasLyrics => Track is not null && _lyricTrack == Track.Id && _lines.Length > 0;
    // Aeri: satu baris lirik saat pointer di luar; hover menggantinya dengan judul/artis
    // dan menggeser kontrol keluar. Tombol mikrofon mengaktifkan/menonaktifkan mode lirik.
    [ObservableProperty] private bool _showPillLyrics = true;
    public bool ShowPillLyric => HasLyrics && ShowPillLyrics && !IsPointerInside;
    public bool ShowPillControls => IsPointerInside;
    public void TogglePillLyrics()
    {
        ShowPillLyrics = !ShowPillLyrics;
        OnPropertyChanged(nameof(ShowPillLyric));
        NotifyPillHeightIfChanged();
    }
    /// <summary>Isi "mengisi warna" (karaoke) lirik di pill: 0..1 sepanjang baris aktif.</summary>
    public double PillLyricProgress => double.IsFinite(LyricProgress) ? Math.Clamp(LyricProgress, 0, 1) : 0;
    [ObservableProperty] private bool _showDailyTools;
    [ObservableProperty] private string _dailyPage = "";
    [ObservableProperty] private bool _lyricsOnly;
    // Mode "Lirik saja": kartu lirik membentang penuh dan kartu pemutar disembunyikan.
    public bool HideMediaPlayerForLyricsOnly => LyricsOnly;
    public bool ShowMediaPlayerEffective => ShowMediaPlayer && !HideMediaPlayerForLyricsOnly;
    public bool ShowMediaLyricsEffective => ShowMediaLyrics || (ShowMediaPlayer && HideMediaPlayerForLyricsOnly);
    public int MediaColumnsEffective => ((ShowMediaPlayerEffective ? 1 : 0) + (ShowMediaLyricsEffective ? 1 : 0)) switch { <= 1 => 1, _ => 2 };
    partial void OnLyricsOnlyChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowMediaPlayerEffective));
        OnPropertyChanged(nameof(ShowMediaLyricsEffective));
        OnPropertyChanged(nameof(MediaColumnsEffective));
    }
    [ObservableProperty] private IslandTrack? _track;
    [ObservableProperty] private Bitmap? _albumArt;
    public bool HasAlbumArt => AlbumArt is not null;
    partial void OnAlbumArtChanged(Bitmap? value) => OnPropertyChanged(nameof(HasAlbumArt));
    [ObservableProperty] private string _lyricText = LocalizationRuntime.Current?.GetString("island.lyrics.importPrompt", "Import an .lrc file for this track.") ?? "Import an .lrc file for this track.";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasNextLyric))] private string _nextLyricText = "";
    public bool HasNextLyric => !string.IsNullOrWhiteSpace(NextLyricText);
    /// <summary>Teks baris lirik untuk pill: romanisasi bila ada, kalau tidak baris asli.</summary>
    public string PillLyricText => PickPill(_pillIndex, LyricText);
    public string PillNextLyricText => PickPill(_pillIndex + 1, NextLyricText);
    private string PickPill(int index, string fallback) =>
        (uint)index < (uint)_roman.Length && !string.IsNullOrWhiteSpace(_roman[index]) ? _roman[index]! : fallback;
    private string?[] _roman = [];
    private int _pillIndex = -1;
    private int _romanGeneration;
    /// <summary>Romanisasi lirik (Unison → fallback Google, pola Aeri). Bisa diganti di test.</summary>
    public Func<string[], Task<string?[]>>? LyricsRomanizer { get; set; } = texts => IslandLyricsRomanizer.RomanizeAsync(texts);
    [ObservableProperty] private double _lyricProgress;
    partial void OnLyricProgressChanged(double value) => OnPropertyChanged(nameof(PillLyricProgress));
    [ObservableProperty] private double _lyricOffset;
    public bool HasLyricOffset => Math.Abs(LyricOffset) >= 0.05;
    public string LyricOffsetLabel => HasLyricOffset ? LyricOffset.ToString("+0.0;-0.0", System.Globalization.CultureInfo.InvariantCulture) + "s" : "";
    private string? _lyricOffsetKey;
    partial void OnLyricOffsetChanged(double value)
    {
        OnPropertyChanged(nameof(HasLyricOffset));
        OnPropertyChanged(nameof(LyricOffsetLabel));
    }
    [ObservableProperty] private double _lyricGlobalOffset;
    public bool HasLyricGlobalOffset => Math.Abs(LyricGlobalOffset) >= 0.05;
    public string LyricGlobalOffsetLabel => HasLyricGlobalOffset ? LyricGlobalOffset.ToString("+0.0;-0.0", System.Globalization.CultureInfo.InvariantCulture) + "s" : "";
    partial void OnLyricGlobalOffsetChanged(double value)
    {
        OnPropertyChanged(nameof(HasLyricGlobalOffset));
        OnPropertyChanged(nameof(LyricGlobalOffsetLabel));
    }
    [ObservableProperty] private double _musicBarOneHeight = 4;
    [ObservableProperty] private double _musicBarTwoHeight = 7;
    [ObservableProperty] private double _musicBarThreeHeight = 5;
    private DateTimeOffset _positionSampledAt = DateTimeOffset.Now;
    private TimeSpan _clockBase;
    private string? _clockTrackId;
    private bool _clockPlaying;
    private string? _sampleTrackId;
    private TimeSpan _samplePosition;
    private bool _samplePlaying;
    private bool _lyricLookupRunning;
    private string? _lyricLookupAttemptId;
    private DateTimeOffset _lyricLookupAttemptAt;
    private static readonly TimeSpan LyricLead = TimeSpan.FromMilliseconds(140);
    [ObservableProperty] private string _mediaStatus = LocalizationRuntime.Current?.GetString("island.media.empty", "No active media session in Windows.") ?? "No active media session in Windows.";
    private (TimeSpan At, string Text)[] _lines = [];
    private string? _lyricTrack;
    private TimeSpan? _lyricAt;
    private bool _notifiedActiveLyric;
    private bool _notifiedPillLyric;
    public ObservableCollection<IslandLyricLine> LyricLines { get; } = [];
    [ObservableProperty] private int _lyricActiveIndex = -1;
    private static readonly Regex Timestamp = new(@"\[(\d{1,4}):([0-5]\d)(?:[.:](\d{1,3}))?\]", RegexOptions.CultureInvariant);

    public bool IsMainPage => DailyPage.Length == 0;
    public bool IsMediaPage => DailyPage == "media";
    public bool IsFocusPage => DailyPage is "focus" or "desk";
    public bool IsWaterPage => DailyPage == "water";
    public bool IsTransferPage => DailyPage == "transfer";
    public bool IsDeskPage => DailyPage is "desk" or "focus";
    public bool IsFilesPage => DailyPage == "files";
    public bool IsCalendarPage => DailyPage == "calendar";
    public bool IsConversationPage => DailyPage == "conversation";
    public bool IsNotifsPage => DailyPage == "notifs";
    public bool IsSettingsPage => DailyPage == "settings";
    public bool FocusPreset15Active => Tools.FocusIntervalMinutes == 15;
    public bool FocusPreset25Active => Tools.FocusIntervalMinutes == 25;
    public bool FocusPreset50Active => Tools.FocusIntervalMinutes == 50;
    public bool FocusPresetCustomActive => Tools.FocusIntervalMinutes is not (15 or 25 or 50);
    public string FocusCustomLabel => FocusPresetCustomActive ? Tools.FocusIntervalLabel : LocText("islandui.focus.custom", "Custom");
    public bool HasTrack => Track is not null;
    public bool HasPlayableLyric => _lyricAt.HasValue && Track?.CanSeek == true;
    public string TrackProgress => Track is { } t ? $"{t.Position:m\\:ss} / {t.Duration:m\\:ss}" : "";
    public string ElapsedText => Track is { } t ? t.Position.ToString(@"m\:ss") : "0:00";
    public string RemainingText => Track is { Duration: var duration, Position: var position } && duration > position
        ? $"-{(duration - position).ToString(@"m\:ss")}" : "-0:00";
    public double ProgressPercent => Track is { Duration.TotalSeconds: > 0 } t ? Math.Clamp(ProjectedPosition(DateTimeOffset.Now) / t.Duration * 100, 0, 100) : 0;
    /// <summary>Progres 0..1 untuk cincin sampul (IslandCoverRing).</summary>
    public double ProgressFraction => ProgressPercent / 100.0;

    partial void OnDailyPageChanged(string value)
    {
        OnPropertyChanged(nameof(IsMainPage));
        OnPropertyChanged(nameof(IsMediaPage));
        OnPropertyChanged(nameof(IsFocusPage));
        OnPropertyChanged(nameof(IsWaterPage));
        OnPropertyChanged(nameof(IsTransferPage));
        OnPropertyChanged(nameof(IsDeskPage));
        OnPropertyChanged(nameof(IsFilesPage));
        OnPropertyChanged(nameof(IsCalendarPage));
        OnPropertyChanged(nameof(IsConversationPage));
        OnPropertyChanged(nameof(IsNotifsPage));
        OnPropertyChanged(nameof(IsSettingsPage));
        UpdateActivePageChoices();
        if (value == "files") RefreshRecentFiles();
        if (value == "transfer") RefreshPhoneTransfer();
        if (value == "calendar") ReturnCalendarToToday();
    }

    partial void OnTrackChanged(IslandTrack? oldValue, IslandTrack? newValue)
    {
        if (!ReferenceEquals(oldValue?.Artwork, newValue?.Artwork))
        {
            var previous = AlbumArt;
            Bitmap? next = null;
            if (newValue?.Artwork is { } bytes)
            {
                try
                {
                    using var input = new MemoryStream(bytes, writable: false);
                    next = Bitmap.DecodeToWidth(input, 160);
                }
                catch { /* Missing or unreadable artwork falls back to the media icon. */ }
            }
            AlbumArt = next;
            previous?.Dispose();
        }
        if (newValue?.Playing == true && IsLine) IsLine = false;
        if ((oldValue?.Playing == true) != (newValue?.Playing == true)
            || (oldValue is null) != (newValue is null)) NotifyPresentation();
        OnPropertyChanged(nameof(HasTrack));
        OnPropertyChanged(nameof(TrackProgress));
        OnPropertyChanged(nameof(ElapsedText));
        OnPropertyChanged(nameof(RemainingText));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(IsTrackPlaying));
        OnPropertyChanged(nameof(HasNowPlaying));
        OnPropertyChanged(nameof(HasIslandAlerts));
        if (newValue?.Playing != true)
        {
            MusicBarOneHeight = 4;
            MusicBarTwoHeight = 7;
            MusicBarThreeHeight = 5;
        }
        UpdatePlaybackClock(newValue);
        OnPropertyChanged(nameof(CornerRadius));
        if (newValue?.Id != _lyricTrack)
        {
            LyricLines.Clear();
            LyricActiveIndex = -1;
            _roman = [];
            _pillIndex = -1;
            _romanGeneration++;
            _lyricCandidates.Clear();
            _lyricCandidateIndex = 0;
            NotifyLyricVersions();
            OnPropertyChanged(nameof(PillLyricText));
            OnPropertyChanged(nameof(PillNextLyricText));
        }
        OnPropertyChanged(nameof(ProgressFraction));
        var offsetKey = newValue is null ? null : LyricSyncStore.NormalizeKey(newValue.Title, newValue.Artist);
        if (offsetKey != _lyricOffsetKey)
        {
            _lyricOffsetKey = offsetKey;
            LyricOffset = newValue is null ? 0 : LyricSyncStore.GetOffset(newValue.Title, newValue.Artist);
        }
        RefreshLyrics();
    }

    /// <summary>Geser sinkron lirik untuk lagu ini saja; disimpan permanen (pola Luna Land).</summary>
    public void AdjustLyricOffset(double deltaSeconds)
    {
        if (Track is not { } track) return;
        var next = Math.Round(Math.Clamp(LyricOffset + deltaSeconds, -30, 30), 1);
        if (Math.Abs(next - LyricOffset) < 0.001) return;
        LyricOffset = next;
        LyricSyncStore.SetOffset(track.Title, track.Artist, next);
        RefreshLyrics(DateTimeOffset.Now);
    }

    public void ResetLyricOffset()
    {
        if (Track is not { } track) return;
        LyricOffset = 0;
        LyricSyncStore.SetOffset(track.Title, track.Artist, 0);
        RefreshLyrics(DateTimeOffset.Now);
    }

    /// <summary>Offset global untuk semua lagu (clamp ±5 dtk); disimpan terpisah dari offset per lagu.</summary>
    public void AdjustLyricGlobalOffset(double deltaSeconds)
    {
        var next = LyricSyncStore.NormalizeGlobalOffset(LyricGlobalOffset + deltaSeconds);
        if (Math.Abs(next - LyricGlobalOffset) < 0.001) return;
        LyricGlobalOffset = next;
        RefreshLyrics(DateTimeOffset.Now);
    }

    public void ResetLyricGlobalOffset()
    {
        LyricGlobalOffset = 0;
        RefreshLyrics(DateTimeOffset.Now);
    }

    public async Task<bool> AutoMatchLyricsAsync()
    {
        if (Track is not { } original) return false;
        _lyricLookupRunning = true;
        _lyricLookupAttemptId = original.Id;
        _lyricLookupAttemptAt = DateTimeOffset.Now;
        try
        {
            var pending = new List<Task<(string? Text, string Source)>>();
            if (!string.IsNullOrWhiteSpace(LyricFolder))
            {
                var folder = LyricFolder;
                pending.Add(Task.Run(async () =>
                {
                    try { return (await IslandLyricLibrary.FindAsync(folder, original), LocalizationRuntime.Current?.GetString("island.lyrics.source.local", "Local folder") ?? "Local folder"); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return (null, ""); }
                }));
            }
            if (OnlineLyricsFetcher is { } fetch)
            {
                pending.Add(Task.Run(async () =>
                {
                    try
                    {
                        var found = await fetch(original);
                        return found is null ? (null, "") : (found.Text, found.Source);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { return (null, ""); }
                }));
            }
            if (pending.Count == 0) { LyricText = LocalizationRuntime.Current?.GetString("island.lyrics.unavailable", "Lyrics aren’t available for this track.") ?? "Lyrics aren’t available for this track."; return false; }
            LyricText = LocalizationRuntime.Current?.GetString("island.lyrics.searching", "Looking for lyrics…") ?? "Looking for lyrics…";
            while (pending.Count > 0)
            {
                var done = await Task.WhenAny(pending);
                pending.Remove(done);
                var (text, source) = await done;
                if (Track?.Id == original.Id && text is not null && ImportLyrics(text))
                {
                    LyricsSource = source;
                    if (LyricCandidatesFetcher is not null && source is "LRCLIB" or "NetEase" or "QQ Music")
                        await EnrichLyricCandidatesAsync(original, text, source);
                    else
                    {
                        _lyricCandidates = [new IslandLyricsResult(text, source)];
                        _lyricCandidateIndex = 0;
                        NotifyLyricVersions();
                    }
                    return true;
                }
            }
            if (Track?.Id == original.Id)
            {
                LyricsSource = "";
                LyricText = LocalizationRuntime.Current?.GetString("island.lyrics.unavailable", "Lyrics aren’t available for this track.") ?? "Lyrics aren’t available for this track.";
            }
            return false;
        }
        finally
        {
            _lyricLookupRunning = false;
        }
    }

    private async Task EnrichLyricCandidatesAsync(IslandTrack original, string currentText, string currentSource)
    {
        if (Track?.Id != original.Id || LyricCandidatesFetcher is not { } fetcher) return;
        IReadOnlyList<IslandLyricsResult> fetched;
        try { fetched = await fetcher(original); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or InvalidOperationException)
        { fetched = []; }
        if (Track?.Id != original.Id) return;
        var merged = new List<IslandLyricsResult> { new(currentText, currentSource) };
        var seen = new HashSet<string>(StringComparer.Ordinal) { currentText };
        foreach (var candidate in fetched)
            if (!string.IsNullOrWhiteSpace(candidate.Text) && seen.Add(candidate.Text)) merged.Add(candidate);
        _lyricCandidates = merged;
        var saved = LyricSyncStore.GetCandidateIndex(original.Title, original.Artist);
        if (saved > 0 && saved < merged.Count)
            SelectLyricCandidate(saved, persist: false);
        else
        {
            _lyricCandidateIndex = 0;
            NotifyLyricVersions();
        }
    }

    /// <summary>Ganti ke versi lirik berikutnya (kandidat LRCLIB) dan ingat pilihan per lagu.</summary>
    public void CycleLyricVersion()
    {
        if (_lyricCandidates.Count <= 1) return;
        SelectLyricCandidate((_lyricCandidateIndex + 1) % _lyricCandidates.Count, persist: true);
    }

    private void SelectLyricCandidate(int index, bool persist)
    {
        if ((uint)index >= (uint)_lyricCandidates.Count || Track is not { } track) return;
        var candidate = _lyricCandidates[index];
        _selectingLyricCandidate = true;
        bool imported;
        try { imported = ImportLyrics(candidate.Text); }
        finally { _selectingLyricCandidate = false; }
        if (!imported) return;
        LyricsSource = candidate.Source;
        _lyricCandidateIndex = index;
        if (persist) LyricSyncStore.SetCandidateIndex(track.Title, track.Artist, index);
        NotifyLyricVersions();
    }

    private void NotifyLyricVersions()
    {
        OnPropertyChanged(nameof(HasLyricVersions));
        OnPropertyChanged(nameof(LyricCandidateIndex));
        OnPropertyChanged(nameof(LyricCandidateCount));
        OnPropertyChanged(nameof(LyricVersionLabel));
    }

    public bool ImportLyrics(string content)
    {
        if (Track is not { } track || content.Length > 256_000) return false;
        var lines = from line in content.Split('\n')
            let stamps = Timestamp.Matches(line)
            where stamps.Count > 0
            let text = line[(stamps[^1].Index + stamps[^1].Length)..].Trim()
            where text.Length > 0
            from Match stamp in stamps
            let fraction = stamp.Groups[3].Value.PadRight(3, '0')
            let at = TimeSpan.FromMinutes(int.Parse(stamp.Groups[1].Value, CultureInfo.InvariantCulture)) +
                     TimeSpan.FromSeconds(int.Parse(stamp.Groups[2].Value, CultureInfo.InvariantCulture)) +
                     TimeSpan.FromMilliseconds(int.Parse(fraction, CultureInfo.InvariantCulture))
            orderby at
            select (at, text);
        var cues = lines.Take(5000).ToArray();
        if (cues.Length == 0) return false;
        if (!_selectingLyricCandidate)
        {
            _lyricCandidates.Clear();
            _lyricCandidateIndex = 0;
            NotifyLyricVersions();
        }
        _lines = cues;
        _lyricTrack = track.Id;
        _roman = new string?[cues.Length];
        _romanGeneration++;
        _positionSampledAt = DateTimeOffset.Now;
        RebuildLyricLines();
        RefreshLyrics();
        if (LyricLines.Any(l => IslandLyricsRomanizer.NonLatin(l.Text))) StartRomanization(_romanGeneration);
        return true;
    }

    /// <summary>
    /// Ambil romanisasi untuk seluruh baris (sekali per lirik) tanpa memblokir UI.
    /// Hasil hanya dipakai bila generasi & lagu masih sama (ganti lagu = hasil lama dibuang).
    /// </summary>
    private void StartRomanization(int generation)
    {
        if (LyricsRomanizer is not { } romanizer) { _romanizationTask = null; return; }
        var trackId = _lyricTrack;
        var texts = _lines.Select(l => l.Text).ToArray();
        _romanizationTask = RomanizeAndApplyAsync(romanizer, texts, generation, trackId);
    }

    private Task? _romanizationTask;
    /// <summary>Task romanisasi terakhir (dipakai test untuk menunggu hasil).</summary>
    public Task? RomanizationTask => _romanizationTask;

    private async Task RomanizeAndApplyAsync(Func<string[], Task<string?[]>> romanizer, string[] texts, int generation, string? trackId)
    {
        string?[] result;
        try { result = await romanizer(texts); }
        catch { return; }
        if (result.Length != texts.Length) return;
        PostToUi(() =>
        {
            if (generation != _romanGeneration || trackId != _lyricTrack || result.Length != _lines.Length) return;
            _roman = result;
            ApplyRomanization();
        });
    }

    private static void PostToUi(Action action)
    {
        var dispatcher = Dispatcher.UIThread;
        if (dispatcher.CheckAccess()) action();
        else dispatcher.Post(action);
    }

    private void ApplyRomanization()
    {
        for (var i = 0; i < LyricLines.Count && i < _roman.Length; i++)
            LyricLines[i].Romanization = _roman[i];
        OnPropertyChanged(nameof(PillLyricText));
        OnPropertyChanged(nameof(PillNextLyricText));
        NotifyPillHeightIfChanged();
    }

    public TimeSpan? CurrentLyricPosition => HasPlayableLyric ? _lyricAt : null;

    public void AdvanceLyricClock(DateTimeOffset now, bool animateBars = true)
    {
        if (Track is not { Playing: true } track) return;
        var phase = ProjectedPosition(now).TotalSeconds * 9.2;
        if (!animateBars)
        {
            MusicBarOneHeight = 4;
            MusicBarTwoHeight = 7;
            MusicBarThreeHeight = 5;
        }
        else
        {
            MusicBarOneHeight = Math.Round(3 + Math.Abs(Math.Sin(phase)) * 7, 1);
            MusicBarTwoHeight = Math.Round(4 + Math.Abs(Math.Sin(phase + 1.8)) * 8, 1);
            MusicBarThreeHeight = Math.Round(3 + Math.Abs(Math.Sin(phase + 3.2)) * 7, 1);
        }
        if (track.Id == _lyricTrack) RefreshLyrics(now);
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ProgressFraction));
    }

    private double _clockRate = 1.0;
    private TimeSpan ProjectedUnclamped(DateTimeOffset now)
    {
        var position = _clockBase;
        if (_clockPlaying)
        {
            var delta = now - _positionSampledAt;
            if (delta > TimeSpan.Zero && delta < TimeSpan.FromMinutes(30))
                position += TimeSpan.FromTicks((long)Math.Round(delta.Ticks * _clockRate));
        }
        return position;
    }

    private static double ClampPlaybackRate(double rate) =>
        double.IsFinite(rate) ? Math.Clamp(rate, 0.25, 4.0) : 1.0;

    private TimeSpan ProjectedPosition(DateTimeOffset now)
    {
        if (Track is not { } track) return TimeSpan.Zero;
        var position = ProjectedUnclamped(now);
        if (track.Playing) position += LyricLead;
        if (track.Duration > TimeSpan.Zero) position = TimeSpan.FromTicks(Math.Clamp(position.Ticks, 0, track.Duration.Ticks));
        return position;
    }

    /// <summary>Waktu untuk lirik = posisi putar + offset per lagu (tidak menggeser cincin progres lagu).</summary>
    private TimeSpan ProjectedLyricPosition(DateTimeOffset now)
    {
        var position = ProjectedPosition(now) + TimeSpan.FromSeconds(LyricOffset + LyricGlobalOffset);
        if (Track is { } track && track.Duration > TimeSpan.Zero && position > track.Duration) position = track.Duration;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        return position;
    }

    /// <summary>
    /// Jam lirik tidak boleh bergantung pada pemutar yang rajin memperbarui timeline SMTC.
    /// Posisi sampel jadi jangkar; waktu dinding menggerakkan lagu di antaranya. Pemutar yang
    /// membekukan posisi (mis. ytm-rs selalu melaporkan 1 detik) tidak menarik jam mundur;
    /// sampel yang memang bergeser lebih dari 1,5 detik (seek/ganti lagu) me-jangkar ulang.
    /// </summary>
    private void UpdatePlaybackClock(IslandTrack? track)
    {
        var now = DateTimeOffset.Now;
        if (track is null)
        {
            _clockBase = TimeSpan.Zero;
            _clockTrackId = null;
            _clockPlaying = false;
            _clockRate = 1.0;
            _sampleTrackId = null;
            _samplePosition = TimeSpan.Zero;
            _samplePlaying = false;
            _positionSampledAt = now;
            return;
        }

        var sameTrack = track.Id == _sampleTrackId;
        var sameState = sameTrack && track.Playing == _samplePlaying;
        var positionMoved = track.Position != _samplePosition;
        _sampleTrackId = track.Id;
        _samplePosition = track.Position;
        _samplePlaying = track.Playing;

        var rate = ClampPlaybackRate(track.PlaybackRate);
        var resync = !sameTrack || track.Playing != _clockPlaying || Math.Abs(rate - _clockRate) > 0.001;
        if (!resync && sameState && positionMoved)
        {
            var projected = ProjectedUnclamped(now);
            var drift = (track.Position - projected).TotalSeconds;
            // Mundur > 0,75 dtk dari lirik yang sudah jalan hampir selalu sampel SMTC basi
            // (pemutar melaporkan posisi lama), bukan seek. Mengikutinya membuat lirik
            // melompat ke belakang lalu menyusul — terlihat seperti "telat".
            if (drift < -0.75 && track.Playing) return;
            resync = Math.Abs(drift) > 1.5;
        }
        if (!resync) return;

        _clockBase = track.Position;
        _clockTrackId = track.Id;
        _clockPlaying = track.Playing;
        _clockRate = rate;
        _positionSampledAt = now;
    }

    /// <summary>Cari lirik otomatis untuk lagu yang sedang diputar tanpa membanjiri provider.</summary>
    public void EnsureLyricsForCurrentTrack()
    {
        if (Track is not { } track || HasLyrics || _lyricLookupRunning) return;
        if (_lyricLookupAttemptId == track.Id && DateTimeOffset.Now - _lyricLookupAttemptAt < TimeSpan.FromSeconds(15)) return;
        _ = AutoMatchLyricsAsync();
    }

    private void RefreshLyrics(DateTimeOffset? at = null)
    {
        _lyricAt = null;
        if (Track is { } track && track.Id == _lyricTrack)
        {
            var position = ProjectedLyricPosition(at ?? DateTimeOffset.Now);
            var line = Array.FindLastIndex(_lines, l => l.At <= position);
            if (line >= 0)
            {
                _pillIndex = line;
                _lyricAt = _lines[line].At;
                LyricText = _lines[line].Text;
                NextLyricText = line + 1 < _lines.Length ? _lines[line + 1].Text : "";
                var next = line + 1 < _lines.Length ? _lines[line + 1].At : (track.Duration > _lines[line].At ? track.Duration : _lines[line].At + TimeSpan.FromSeconds(5));
                var span = next - _lines[line].At;
                // Sapuan isi warna mengikuti tempo nyanyi baris ini, bukan seluruh jarak ke baris
                // berikutnya: jarak itu sering jeda instrumental, dan menyapu sepanjang jarak
                // membuat isi tertinggal dari suara (dibaca sebagai "lirik telat").
                var sweep = IslandKaraokeText.FillDuration(_lines[line].Text, span.TotalSeconds);
                LyricProgress = sweep > 0.01
                    ? Math.Clamp((position - _lines[line].At).TotalSeconds / sweep, 0, 1)
                    : 1;
                UpdateLyricLineStates(line);
            }
            else
            {
                _pillIndex = _lines.Length > 0 ? 0 : -1;
                LyricText = _lines.Length > 0 ? _lines[0].Text : LocalizationRuntime.Current?.GetString("island.lyrics.waiting", "Waiting for the first line…") ?? "Waiting for the first line…";
                NextLyricText = _lines.Length > 1 ? _lines[1].Text : "";
                LyricProgress = 0;
                UpdateLyricLineStates(-1);
            }
        }
        else
        {
            _pillIndex = -1;
            LyricText = LocalizationRuntime.Current?.GetString("island.lyrics.searching", "Looking for lyrics…") ?? "Looking for lyrics…";
            NextLyricText = "";
            LyricProgress = 0;
            UpdateLyricLineStates(-1);
        }
        OnPropertyChanged(nameof(PillLyricText));
        OnPropertyChanged(nameof(PillNextLyricText));
        NotifyPillHeightIfChanged();
        // Only invalidate bindings when the state actually flips; this runs every animation tick.
        var active = _lyricAt.HasValue;
        if (active != _notifiedActiveLyric)
        {
            _notifiedActiveLyric = active;
            OnPropertyChanged(nameof(HasActiveLyric));
            OnPropertyChanged(nameof(HasPlayableLyric));
        }
        var pill = ShowPillLyric;
        if (pill != _notifiedPillLyric)
        {
            _notifiedPillLyric = pill;
            OnPropertyChanged(nameof(ShowPillLyric));
        }
    }

    private double _lastPillHeight;
    /// <summary>Raise SurfaceHeight hanya saat tinggi pill benar-benar berubah (tiap tick 60 ms jangan bikin binding ribut).</summary>
    private void NotifyPillHeightIfChanged()
    {
        var height = PillContentHeight;
        if (Math.Abs(height - _lastPillHeight) < 0.01) return;
        _lastPillHeight = height;
        OnPropertyChanged(nameof(SurfaceHeight));
        OnPropertyChanged(nameof(PillLyricLines));
        OnPropertyChanged(nameof(PillContentHeight));
    }

    private void RebuildLyricLines()
    {
        LyricLines.Clear();
        for (var i = 0; i < _lines.Length; i++)
            LyricLines.Add(new IslandLyricLine(i, _lines[i].At, _lines[i].Text));
        LyricActiveIndex = -1;
    }

    private void UpdateLyricLineStates(int active)
    {
        if (active == LyricActiveIndex)
        {
            if ((uint)active < (uint)LyricLines.Count) LyricLines[active].Progress = PillLyricProgress;
            return;
        }
        LyricActiveIndex = active;
        for (var i = 0; i < LyricLines.Count; i++)
        {
            var item = LyricLines[i];
            item.IsActive = i == active;
            item.IsPast = active >= 0 && i < active;
            item.Progress = i == active ? PillLyricProgress : 0;
        }
    }
}
