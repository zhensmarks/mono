using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class IslandLyricSyncUpgradeTests
{
    [Fact]
    public void PlaybackRateScalesProjectedLyricClock()
    {
        var vm = new DynamicIslandViewModel();
        vm.Track = new IslandTrack("rate-2x", "Rate Song", "Artist", TimeSpan.Zero, TimeSpan.FromMinutes(1),
            true, false, true, false, true) { PlaybackRate = 2.0 };
        Assert.True(vm.ImportLyrics("[00:04.00]Slow line\n[00:12.00]Fast line\n[00:18.00]Last line"));
        // 7 detik dinding pada rate 2x = posisi media 14 detik + lead 0,14 detik.
        vm.AdvanceLyricClock(DateTimeOffset.Now.AddSeconds(7));
        Assert.Equal("Fast line", vm.LyricText);
    }

    [Fact]
    public void PickSyncedCandidatesSortsAlbumMatchBeforeVariant()
    {
        const string json = """
        [
          {"trackName":"Example","artistName":"Artist","albumName":"Other","duration":180,"instrumental":false,"syncedLyrics":"[00:01.00]Sped Up Version"},
          {"trackName":"Example","artistName":"Artist","albumName":"Album","duration":180,"instrumental":false,"syncedLyrics":"[00:01.00]Album Match"}
        ]
        """;
        var track = new IslandTrack("id", "Example", "Artist", TimeSpan.Zero, TimeSpan.FromSeconds(180), true, false, true, false, true) { Album = "Album" };
        var candidates = IslandLyricsClient.PickSyncedCandidates(json, track);
        Assert.Equal(2, candidates.Count);
        Assert.Equal("[00:01.00]Album Match", candidates[0]);
    }

    [Fact]
    public void GlobalOffsetShiftsLyricsForEveryTrackAndClampsToFiveSeconds()
    {
        var vm = new DynamicIslandViewModel();
        vm.Track = new IslandTrack("global-1", "Global One", "Artist", TimeSpan.Zero, TimeSpan.FromMinutes(1),
            false, false, true, false, true);
        Assert.True(vm.ImportLyrics("[00:02.00]First\n[00:10.00]Second"));
        vm.AdjustLyricGlobalOffset(3);
        Assert.Equal(3, vm.LyricGlobalOffset);
        Assert.True(vm.HasLyricGlobalOffset);
        Assert.Equal("+3.0s", vm.LyricGlobalOffsetLabel);

        // Lagu lain mewarisi offset global yang sama (tidak direset saat ganti lagu).
        vm.Track = new IslandTrack("global-2", "Global Two", "Artist", TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1),
            false, false, true, false, true);
        Assert.Equal(3, vm.LyricGlobalOffset);

        vm.AdjustLyricGlobalOffset(99);
        Assert.Equal(5, vm.LyricGlobalOffset);
        Assert.Equal("+5.0s", vm.LyricGlobalOffsetLabel);
        vm.AdjustLyricGlobalOffset(-99);
        Assert.Equal(-5, vm.LyricGlobalOffset);
        Assert.Equal("-5.0s", vm.LyricGlobalOffsetLabel);

        vm.ResetLyricGlobalOffset();
        Assert.Equal(0, vm.LyricGlobalOffset);
        Assert.False(vm.HasLyricGlobalOffset);
        Assert.Equal("", vm.LyricGlobalOffsetLabel);
    }

    [Fact]
    public void GlobalOffsetIsNormalizedAndIndependentFromPerTrackOffset()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bm-lyric-global-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            LyricSyncStore.ResetForTests(dir);
            var vm = new DynamicIslandViewModel();
            var track = new IslandTrack("stack", "Stack", "Artist", TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1),
                false, false, true, false, true);
            vm.Track = track;
            Assert.True(vm.ImportLyrics("[00:02.00]A\n[00:20.00]B"));
            vm.AdjustLyricGlobalOffset(1.5);
            vm.AdjustLyricOffset(0.4);

            // Offset per lagu tersimpan terpisah dan tidak menimpa offset global.
            Assert.Equal(0.4, LyricSyncStore.GetOffset("Stack", "Artist"));
            Assert.Equal(1.5, vm.LyricGlobalOffset);
            Assert.Equal(0.4, vm.LyricOffset);
            Assert.Equal(2.0, LyricSyncStore.NormalizeGlobalOffset(2.04));
            Assert.Equal(-5.0, LyricSyncStore.NormalizeGlobalOffset(-40));
            Assert.Equal(0.0, LyricSyncStore.NormalizeGlobalOffset(double.NaN));
        }
        finally
        {
            LyricSyncStore.ResetForTests(null);
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public async Task LyricVersionsCycleAndPersistSelectionWithOffset()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bm-lyric-versions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            LyricSyncStore.ResetForTests(dir);
            var track = new IslandTrack("versions", "Versions", "Artist", TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1),
                true, false, true, false, true);
            var all = new List<IslandLyricsResult>
            {
                new("[00:01.00]Version one", "LRCLIB"),
                new("[00:01.00]Version two", "LRCLIB"),
                new("[00:01.00]Version three", "LRCLIB")
            };
            var vm = new DynamicIslandViewModel();
            vm.OnlineLyricsFetcher = _ => Task.FromResult<IslandLyricsResult?>(all[0]);
            vm.LyricCandidatesFetcher = _ => Task.FromResult<IReadOnlyList<IslandLyricsResult>>(all);
            vm.Track = track;
            Assert.True(await vm.AutoMatchLyricsAsync());
            Assert.Equal(3, vm.LyricCandidateCount);
            Assert.Equal("1/3", vm.LyricVersionLabel);
            Assert.Equal("Version one", vm.LyricText);

            vm.CycleLyricVersion();
            Assert.Equal(1, vm.LyricCandidateIndex);
            Assert.Equal("Version two", vm.LyricText);
            Assert.Equal("2/3", vm.LyricVersionLabel);
            Assert.Equal(1, LyricSyncStore.GetCandidateIndex("Versions", "Artist"));

            LyricSyncStore.SetOffset("Versions", "Artist", 0.5);
            Assert.Equal(1, LyricSyncStore.GetCandidateIndex("Versions", "Artist"));

            var vm2 = new DynamicIslandViewModel();
            vm2.OnlineLyricsFetcher = _ => Task.FromResult<IslandLyricsResult?>(all[0]);
            vm2.LyricCandidatesFetcher = _ => Task.FromResult<IReadOnlyList<IslandLyricsResult>>(all);
            vm2.Track = track;
            Assert.True(await vm2.AutoMatchLyricsAsync());
            Assert.Equal(1, vm2.LyricCandidateIndex);
            Assert.Equal("Version two", vm2.LyricText);
            Assert.Equal(0.5, vm2.LyricOffset);
        }
        finally
        {
            LyricSyncStore.ResetForTests(null);
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
