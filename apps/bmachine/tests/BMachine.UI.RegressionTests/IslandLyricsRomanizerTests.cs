using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class IslandLyricsRomanizerTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string, HttpResponseMessage> _reply;
        public int Calls { get; private set; }
        public StubHandler(Func<HttpRequestMessage, string, HttpResponseMessage> reply) => _reply = reply;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            return _reply(request, body);
        }
    }

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Theory]
    [InlineData("夜に駆ける", "ja")]
    [InlineData("안녕하세요", "ko")]
    [InlineData("你好世界", "zh-Hans")]
    [InlineData("Привет мир", "ru")]
    [InlineData("Hello world", null)]
    public void DetectLanguageReadsScriptRanges(string text, string? expected) =>
        Assert.Equal(expected, IslandLyricsRomanizer.DetectLanguage(text));

    [Fact]
    public void NonLatinFlagsOnlyLinesThatNeedRomanization()
    {
        Assert.False(IslandLyricsRomanizer.NonLatin("I saw your face in a magazine"));
        Assert.False(IslandLyricsRomanizer.NonLatin("Café déjà vu"));
        Assert.True(IslandLyricsRomanizer.NonLatin("夜に駆ける"));
        Assert.True(IslandLyricsRomanizer.NonLatin("안녕하세요"));
    }

    [Fact]
    public async Task UnisonRomanizationWinsWithoutCallingGoogle()
    {
        var handler = new StubHandler((request, _) =>
        {
            Assert.Contains("unison.betterlyrics.org", request.RequestUri!.ToString());
            return Json("""{"lines":[{"translation":"run into the night","romanization":"yoru ni kakeru"}],"detectedLang":"ja","provider":"unison"}""");
        });
        using var client = new HttpClient(handler);
        var result = await IslandLyricsRomanizer.RomanizeAsync(["夜に駆ける", "Hello"], client, CancellationToken.None);
        Assert.Equal("yoru ni kakeru", result[0]);
        Assert.Null(result[1]);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GoogleFallbackFillsLinesWhoseUnisonRomanizationIsMissing()
    {
        var handler = new StubHandler((request, _) =>
        {
            var url = request.RequestUri!.ToString();
            if (url.Contains("unison.betterlyrics.org"))
                return Json("""{"lines":[{"translation":"x","romanization":null}],"detectedLang":"ja"}""");
            Assert.Contains("tl=ja-Latn", url);
            Assert.Contains("dt=rm", url);
            return Json("""[[["夜に駆ける 0000 君の心","夜に駆ける 0000 君の心",null,null,5],[null,null,"Yoru ni kakeru 0000-kun no kokoro","Yoru ni kakeru 0000-kun no kokoro"]],null,"ja"]""");
        });
        using var client = new HttpClient(handler);
        var result = await IslandLyricsRomanizer.RomanizeAsync(["夜に駆ける", "君の心"], client, CancellationToken.None);
        Assert.Equal("Yoru ni kakeru", result[0]);
        Assert.Equal("kun no kokoro", result[1]);
        Assert.Equal(2, handler.Calls);
    }

    [AvaloniaFact]
    public async Task ImportedLyricsGetRomanizedAndPillUsesRomanizedLine()
    {
        var vm = new DynamicIslandViewModel { IsExpanded = false, IsLine = false, ShowDailyTools = true };
        vm.Track = new IslandTrack("jp-track", "Yoru ni Kakeru", "YOASOBI", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(4), true, true, true, true, true);
        string[] seen = [];
        vm.LyricsRomanizer = lines =>
        {
            seen = lines;
            return Task.FromResult<string?[]>(["yoru ni kakeru", "kimi no kokoro", null]);
        };
        Assert.True(vm.ImportLyrics("[00:01.00]夜に駆ける\n[00:05.00]君の心\n[00:09.00]Hello"));
        Assert.NotNull(vm.RomanizationTask);
        await vm.RomanizationTask!;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(3, seen.Length);
        Assert.Equal("yoru ni kakeru", vm.LyricLines[0].Romanization);
        Assert.True(vm.LyricLines[0].HasRomanization);
        Assert.False(vm.LyricLines[2].HasRomanization);
        Assert.Equal("yoru ni kakeru", vm.PillLyricText);
        Assert.Equal("kimi no kokoro", vm.PillNextLyricText);
        Assert.Equal("君の心", vm.LyricLines[1].Text);
    }

    [Fact]
    public void AsciiOnlyLyricsNeverTriggerRomanizer()
    {
        var vm = new DynamicIslandViewModel();
        var called = false;
        vm.LyricsRomanizer = lines => { called = true; return Task.FromResult<string?[]>(new string?[lines.Length]); };
        vm.Track = new IslandTrack("ascii-track", "Example", "Artist", TimeSpan.FromSeconds(2),
            TimeSpan.FromMinutes(1), true, false, true, true, true);
        Assert.True(vm.ImportLyrics("[00:01.00]First line\n[00:02.00]Second line"));
        Assert.False(called);
        Assert.Null(vm.RomanizationTask);
    }
}
