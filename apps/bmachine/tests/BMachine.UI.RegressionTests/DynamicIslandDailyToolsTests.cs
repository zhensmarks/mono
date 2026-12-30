using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BMachine.UI.Controls;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class DynamicIslandDailyToolsTests
{
    [AvaloniaFact]
    public void IdlePillHasCompactMarkAndNoOpenButtonButClickModeDoes()
    {
        var vm = new DynamicIslandViewModel { InteractionMode = "Hover" };
        var surface = new DynamicIslandSurface { DataContext = vm };
        var window = new Window { Content = surface };
        try
        {
            window.Show();
            Assert.True(surface.FindControl<Grid>("Part_IdleClock")?.IsEffectivelyVisible);
            Assert.Null(surface.FindControl<Grid>("Part_Eyes"));
            Assert.False(surface.FindControl<Button>("Part_ClickOpen")?.IsEffectivelyVisible);
            vm.InteractionMode = "Click";
            Assert.True(surface.FindControl<Button>("Part_ClickOpen")?.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void PlaybackWakesLineAndKeepsPillAfterHoverPanelCloses()
    {
        var vm = new DynamicIslandViewModel { IsLine = true };
        var now = new DateTime(2026, 12, 24, 12, 0, 0);
        vm.Track = new BMachine.UI.Services.IslandTrack("first", "Example", "Artist", TimeSpan.Zero,
            TimeSpan.FromMinutes(1), true, true, true, true, true);
        Assert.True(vm.IsPill);
        vm.PointerEntered(now);
        vm.PointerExited(now);
        vm.CheckAutoHide(now.AddSeconds(1));
        Assert.True(vm.IsPill);
        vm.CheckAutoHide(now.AddMinutes(1));
        Assert.False(vm.IsLine);
        vm.Track = vm.Track with { Playing = false };
        Assert.True(vm.ShowMediaPill);
        Assert.False(vm.ShowIdlePill);
        vm.CheckAutoHide(now.AddMinutes(1));
        Assert.True(vm.IsPill);
        vm.Track = null;
        vm.CheckAutoHide(now.AddMinutes(2));
        Assert.True(vm.IsLine);
    }

    [Fact]
    public void MediaPillMatchesAeriProportionsAndKeepsFixedHeight()
    {
        var vm = new DynamicIslandViewModel();
        vm.Track = new BMachine.UI.Services.IslandTrack("first", "Example", "Artist", TimeSpan.Zero,
            TimeSpan.FromMinutes(1), true, true, true, true, true);
        Assert.True(vm.ImportLyrics("[00:00.00]First lyric line\n[00:10.00]Second lyric line"));

        Assert.Equal(216, vm.SurfaceWidth);
        Assert.Equal(56, vm.SurfaceHeight);
        Assert.Equal(37, vm.PillRingSize);
        Assert.Equal(32, vm.PillCoverSize);
        Assert.Equal(28, vm.CornerRadius);
        Assert.Equal(1, vm.PillLyricLines);

        vm.PointerEntered(DateTime.Now);
        Assert.Equal(394, vm.SurfaceWidth);
        Assert.Equal(56, vm.SurfaceHeight);
        Assert.True(vm.ShowPillControls);
        Assert.False(vm.ShowPillLyric);
    }

    [Fact]
    public void PillLyricsCanBeSwitchedOffWithoutChangingExpandedPlayerMode()
    {
        var vm = new DynamicIslandViewModel();
        vm.Track = new BMachine.UI.Services.IslandTrack("first", "Example", "Artist", TimeSpan.Zero,
            TimeSpan.FromMinutes(1), true, true, true, true, true);
        Assert.True(vm.ImportLyrics("[00:00.00]First lyric line"));
        Assert.True(vm.ShowPillLyric);

        vm.TogglePillLyrics();
        Assert.False(vm.ShowPillLyric);
        Assert.False(vm.LyricsOnly);

        vm.TogglePillLyrics();
        Assert.True(vm.ShowPillLyric);
    }

    [Fact]
    public void LocalLyricsFollowTrackPositionAndDoNotCarryOverToAnotherSong()
    {
        var vm = new DynamicIslandViewModel();
        var track = new BMachine.UI.Services.IslandTrack("first", "Example", "Artist", TimeSpan.FromSeconds(7),
            TimeSpan.FromMinutes(1), true, true, true, true, true);
        vm.Track = track;
        Assert.True(vm.ImportLyrics("[00:04.00]First example\n[00:10.50]Second example"));
        Assert.Equal("First example", vm.LyricText);
        vm.Track = track with { Position = TimeSpan.FromSeconds(11) };
        Assert.Equal(TimeSpan.FromSeconds(10.5), vm.CurrentLyricPosition);
        Assert.Equal("Second example", vm.LyricText);
        vm.Track = track with { Id = "second" };
        Assert.Null(vm.CurrentLyricPosition);
        Assert.DoesNotContain("example", vm.LyricText);
    }

    [Fact]
    public async Task FindsUniqueLocalLyricsByTitleAndArtistFromSelectedFolder()
    {
        var folder = System.IO.Path.Combine(AppContext.BaseDirectory, $"island-lyrics-test-{Guid.NewGuid():N}");
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            await System.IO.File.WriteAllTextAsync(System.IO.Path.Combine(folder, "Artist - Example.lrc"), "[00:02.00]Local fixture");
            await System.IO.File.WriteAllTextAsync(System.IO.Path.Combine(folder, "Example.lrc"), "[00:02.00]Unqualified fixture");
            var vm = new DynamicIslandViewModel { LyricFolder = folder };
            vm.Track = new BMachine.UI.Services.IslandTrack("first", "Example", "Artist", TimeSpan.FromSeconds(3),
                TimeSpan.FromMinutes(1), true, true, true, true, true);
            Assert.True(await vm.AutoMatchLyricsAsync());
            Assert.Equal("Local fixture", vm.LyricText);
            vm.Track = vm.Track with { Id = "different", Title = "Missing track" };
            Assert.False(await vm.AutoMatchLyricsAsync());
            Assert.False(vm.HasActiveLyric);
        }
        finally { System.IO.Directory.Delete(folder, true); }
    }

    [Fact]
    public void DashboardMetersUseRealFocusAndWaterProgress()
    {
        var tools = new DynamicIslandTools();
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var focus = typeof(DynamicIslandTools).GetProperty("FocusProgress");
        var water = typeof(DynamicIslandTools).GetProperty("WaterProgress");
        Assert.NotNull(focus);
        Assert.NotNull(water);
        tools.ToggleFocus(now);
        tools.ScheduleWater(now, 10);
        tools.Refresh(now.AddMinutes(5));
        Assert.Equal(.8, (double)focus.GetValue(tools)!, 3);
        Assert.Equal(.5, (double)water.GetValue(tools)!, 3);
        tools.ToggleFocus(now.AddMinutes(5));
        tools.Refresh(now.AddMinutes(10));
        Assert.Equal(.8, (double)focus.GetValue(tools)!, 3);
        Assert.Equal(1, (double)water.GetValue(tools)!, 3);
    }

    [Fact]
    public void LyricClockSwitchesBetweenMediaSamplesWithSmallLead()
    {
        var vm = new DynamicIslandViewModel();
        var anchor = DateTimeOffset.Now;
        vm.Track = new BMachine.UI.Services.IslandTrack("sync", "Example", "Artist", TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(60), true, false, true, true, true);
        Assert.True(vm.ImportLyrics("[00:10.00]First example\n[00:12.00]Second example\n[00:20.00]Third example"));
        Assert.Equal("First example", vm.LyricText);
        vm.AdvanceLyricClock(anchor.AddSeconds(1));
        Assert.Equal("First example", vm.LyricText);
        Assert.InRange(vm.LyricProgress, 0.4, 0.75);
        vm.AdvanceLyricClock(anchor.AddSeconds(2));
        Assert.Equal("Second example", vm.LyricText);
        Assert.Equal("Third example", vm.NextLyricText);
    }

    [Fact]
    public async Task FrozenPlayerPositionDoesNotStopLyricClock()
    {
        var vm = new DynamicIslandViewModel();
        var track = new BMachine.UI.Services.IslandTrack("ytm", "Where'd All the Time Go?", "Dr. Dog",
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(235), true, true, true, true, true);
        vm.Track = track;
        Assert.True(vm.ImportLyrics("[00:01.00]First line\n[00:01.70]Second line\n[00:09.00]Third line"));
        Assert.Equal("First line", vm.LyricText);

        // ytm-rs: posisi SMTC macet di 1 detik. Jam lirik tetap jalan dari waktu dinding.
        await Task.Delay(800);
        vm.AdvanceLyricClock(DateTimeOffset.Now);
        Assert.Equal("Second line", vm.LyricText);

        // Sampel beku berikutnya (posisi masih 1 detik) tidak boleh menarik lirik mundur.
        vm.Track = track with { Position = TimeSpan.FromSeconds(1), Previous = false };
        Assert.Equal("Second line", vm.LyricText);

        // Lompatan nyata (seek 9 detik) tetap me-jangkar ulang jam.
        vm.Track = track with { Position = TimeSpan.FromSeconds(9) };
        Assert.Equal("Third line", vm.LyricText);
    }

    [Fact]
    public async Task EnsureLyricsFetchesOncePerTrackWhilePlaying()
    {
        var vm = new DynamicIslandViewModel();
        var calls = 0;
        vm.OnlineLyricsFetcher = _ =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<BMachine.UI.Services.IslandLyricsResult?>(
                new("[00:01.00]Fetched lyric", "LRCLIB"));
        };
        vm.Track = new BMachine.UI.Services.IslandTrack("auto", "Example", "Artist", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(1), true, true, true, true, true);
        vm.EnsureLyricsForCurrentTrack();
        Assert.True(await WaitUntil(() => vm.HasLyrics));
        vm.EnsureLyricsForCurrentTrack();
        vm.EnsureLyricsForCurrentTrack();
        Assert.Equal(1, calls);
        Assert.Equal("Fetched lyric", vm.LyricText);
        Assert.True(vm.ShowPillLyric);
    }

    private static async Task<bool> WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200; i++)
        {
            if (condition()) return true;
            await Task.Delay(10);
        }
        return condition();
    }

    [Fact]
    public void FocusPresetChangesTimerAndResetRestoresDefault()
    {
        var tools = new DynamicIslandTools();
        tools.SetFocusMinutes(45);
        Assert.Equal("45:00", tools.FocusTime);
        Assert.Contains("45", tools.FocusPhase);
        tools.ToggleFocus(DateTimeOffset.UnixEpoch);
        tools.Refresh(DateTimeOffset.UnixEpoch.AddMinutes(45));
        Assert.False(tools.FocusRunning);
        Assert.Equal("05:00", tools.FocusTime);
        tools.ResetFocus();
        Assert.Equal("25:00", tools.FocusTime);
        Assert.False(tools.FocusRunning);
    }

    [Fact]
    public async Task OnlineLyricsAreFetchedAutomaticallyForNewTrackWhenLocalFolderMissing()
    {
        var vm = new DynamicIslandViewModel();
        vm.OnlineLyricsFetcher = _ => Task.FromResult<BMachine.UI.Services.IslandLyricsResult?>(
            new("[00:01.00]Fetched lyric", "QQ Music"));
        vm.Track = new BMachine.UI.Services.IslandTrack("online", "Example", "Artist", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(1), true, true, true, true, true);
        Assert.True(await vm.AutoMatchLyricsAsync());
        Assert.Equal("Fetched lyric", vm.LyricText);
        Assert.Equal("QQ Music", vm.LyricsSource);
    }

    [Fact]
    public void RuntimeToolsAdvanceFocusAndWaterFromDeadlines()
    {
        var vm = new DynamicIslandViewModel();
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var tools = vm.GetType().GetProperty("Tools")?.GetValue(vm);
        Assert.NotNull(tools);
        void Call(string name, params object[] args) => tools.GetType().GetMethod(name)!.Invoke(tools, args);
        string? Value(string name) => (string?)tools.GetType().GetProperty(name)!.GetValue(tools);
        Call("ToggleFocus", now);
        Call("Refresh", now.AddSeconds(5));
        Assert.Equal("24:55", Value("FocusTime"));
        Call("ToggleFocus", now.AddSeconds(5));
        Call("Refresh", now.AddMinutes(5));
        Assert.Equal("24:55", Value("FocusTime"));
        Call("ScheduleWater", now, 10);
        Call("Refresh", now.AddMinutes(10));
        Assert.True((bool)tools.GetType().GetProperty("WaterReminderDue")!.GetValue(tools)!);
    }
}
