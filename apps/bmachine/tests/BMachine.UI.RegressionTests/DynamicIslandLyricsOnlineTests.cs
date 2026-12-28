using System.Net.Http;
using System.Text.Json;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class DynamicIslandLyricsOnlineTests
{
    [Fact]
    public void PicksSyncedCandidateWithMatchingArtistTitleAndDuration()
    {
        const string json = """
        [
          {"id":1,"trackName":"Example","artistName":"Other Artist","albumName":"X","duration":181,"instrumental":false,"syncedLyrics":"[00:01.00]Wrong"},
          {"id":2,"trackName":"Example","artistName":"Artist","albumName":"Album","duration":181,"instrumental":true,"syncedLyrics":null},
          {"id":3,"trackName":"Example","artistName":"Artist","albumName":"Album","duration":180,"instrumental":false,"syncedLyrics":"[00:01.00]Right"}
        ]
        """;
        var track = new IslandTrack("id", "Example", "Artist", TimeSpan.Zero, TimeSpan.FromSeconds(180), true, false, true, false, true) { Album = "Album" };
        var lrc = IslandLyricsClient.PickSynced(json, track);
        Assert.Equal("[00:01.00]Right", lrc);
    }

    [Fact]
    public void RejectsPlainTextOnlyCandidate()
    {
        const string json = """
        [{"trackName":"Example","artistName":"Artist","albumName":"Album","duration":180,"instrumental":false,"syncedLyrics":null}]
        """;
        var track = new IslandTrack("id", "Example", "Artist", TimeSpan.Zero, TimeSpan.FromSeconds(180), true, false, true, false, true) { Album = "Album" };
        Assert.Null(IslandLyricsClient.PickSynced(json, track));
    }

    [Fact]
    public void AcceptsExactGetObjectAndCleansCommonTitleSuffixes()
    {
        const string json = """
        {"trackName":"Example (feat. Guest) - Remastered 2011","artistName":"Artist","albumName":"Album","duration":180,"instrumental":false,"syncedLyrics":"[00:01.00]Exact"}
        """;
        var track = new IslandTrack("id", "Example", "Artist", TimeSpan.Zero, TimeSpan.FromSeconds(180), true, false, true, false, true) { Album = "Album" };
        Assert.Equal("[00:01.00]Exact", IslandLyricsClient.PickSynced(json, track));
    }
}
