using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BMachine.UI.Services;

public sealed record IslandLyricsResult(string Text, string Source);

/// <summary>
/// Universal lyric lookup: several providers with different APIs and parsers run in
/// parallel, and the first one that returns usable time-synced lyrics wins.
/// LRCLIB (JSON syncedLyrics), NetEase (search + lyric endpoint, LRC) and
/// QQ Music (search + lyric endpoint, HTML-escaped LRC).
/// </summary>
public static class IslandLyricsClient
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly Dictionary<string, IslandLyricsResult> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly Regex TimestampLine = new(@"\[\d{1,2}:\d{2}(?:[.:]\d{1,3})?\]", RegexOptions.Compiled);
    private static readonly Regex BracketTag = new(@"[({\[][^)}\]]*?(?:feat\.?|ft\.?|with|remaster|live|version|official|audio|lyric|edit)[^)}\]]*?[)}\]]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DashTag = new(@"\s+[-–—]\s+(?:.*?(?:feat\.?|ft\.?|remaster|live|version|edit).*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            MaxConnectionsPerServer = 6
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) BMachine/15.30.2");
        return client;
    }

    public static async Task<IslandLyricsResult?> FetchAsync(IslandTrack track)
    {
        if (string.IsNullOrWhiteSpace(track.Title)) return null;
        var key = $"{track.Title}\n{track.Artist}\n{track.Album}\n{Math.Round(track.Duration.TotalSeconds)}";
        await Gate.WaitAsync().ConfigureAwait(false);
        try { if (Cache.TryGetValue(key, out var cached)) return cached; }
        finally { Gate.Release(); }

        // Every provider starts at once; the first usable result wins, the rest are left to finish harmlessly.
        var providers = new (string Source, Func<Task<string?>> Run)[]
        {
            ("LRCLIB", () => TryLrclibAsync(track)),
            ("NetEase", () => TryNetEaseAsync(track)),
            ("QQ Music", () => TryQqMusicAsync(track))
        };
        var pending = providers
            .Select(p => RunProviderAsync(p.Source, p.Run))
            .ToList();

        IslandLyricsResult? found = null;
        while (pending.Count > 0 && found is null)
        {
            var done = await Task.WhenAny(pending).ConfigureAwait(false);
            pending.Remove(done);
            var result = await done.ConfigureAwait(false);
            if (result is not null) found = result;
        }

        if (found is not null)
        {
            await Gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (Cache.Count >= 128) Cache.Clear();
                Cache[key] = found;
            }
            finally { Gate.Release(); }
        }
        return found;
    }

    private static async Task<IslandLyricsResult?> RunProviderAsync(string source, Func<Task<string?>> run)
    {
        try
        {
            var text = await run().ConfigureAwait(false);
            return text is null ? null : new IslandLyricsResult(text, source);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static async Task<string?> TryLrclibAsync(IslandTrack track)
    {
        // Exact lookup is tiny and fast when it hits; search is the wider fallback. Run both at once.
        var exact = TryLrclibExactAsync(track);
        var search = TryLrclibSearchAsync(track);
        var pending = new List<Task<string?>> { exact, search };
        while (pending.Count > 0)
        {
            var done = await Task.WhenAny(pending).ConfigureAwait(false);
            pending.Remove(done);
            var value = await done.ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }

    private static async Task<string?> TryLrclibExactAsync(IslandTrack track)
    {
        var query = new StringBuilder("https://lrclib.net/api/get?track_name=");
        query.Append(Uri.EscapeDataString(track.Title));
        if (!string.IsNullOrWhiteSpace(track.Artist)) query.Append("&artist_name=").Append(Uri.EscapeDataString(track.Artist));
        if (!string.IsNullOrWhiteSpace(track.Album)) query.Append("&album_name=").Append(Uri.EscapeDataString(track.Album));
        if (track.Duration > TimeSpan.Zero) query.Append("&duration=").Append((int)Math.Round(track.Duration.TotalSeconds));
        var json = await GetStringAsync(query.ToString()).ConfigureAwait(false);
        return json is null ? null : PickSynced(json, track);
    }

    private static async Task<string?> TryLrclibSearchAsync(IslandTrack track)
    {
        var query = new StringBuilder("https://lrclib.net/api/search?track_name=");
        query.Append(Uri.EscapeDataString(CleanTitle(track.Title)));
        if (!string.IsNullOrWhiteSpace(track.Artist)) query.Append("&artist_name=").Append(Uri.EscapeDataString(track.Artist));
        var json = await GetStringAsync(query.ToString()).ConfigureAwait(false);
        return json is null ? null : PickSynced(json, track);
    }

    private static async Task<string?> TryNetEaseAsync(IslandTrack track)
    {
        const string referer = "https://music.163.com";
        var term = Uri.EscapeDataString($"{track.Title} {track.Artist}".Trim());
        var searchJson = await GetStringAsync($"https://music.163.com/api/search/get?s={term}&type=1&offset=0&limit=10", referer).ConfigureAwait(false);
        if (searchJson is null) return null;
        long songId = 0;
        var bestScore = double.MinValue;
        try
        {
            using var document = JsonDocument.Parse(searchJson);
            if (!document.RootElement.TryGetProperty("result", out var result) ||
                !result.TryGetProperty("songs", out var songs) || songs.ValueKind != JsonValueKind.Array) return null;
            foreach (var song in songs.EnumerateArray())
            {
                var artist = JoinArtists(song, "artists", "name");
                var duration = song.TryGetProperty("duration", out var d) && d.TryGetDouble(out var ms) ? ms / 1000d : 0;
                var score = MatchScore(Text(song, "name"), artist, duration, track);
                if (score <= bestScore) continue;
                bestScore = score;
                songId = song.TryGetProperty("id", out var id) && id.TryGetInt64(out var value) ? value : 0;
            }
        }
        catch (JsonException) { return null; }
        if (songId == 0) return null;

        var lyricJson = await GetStringAsync($"https://music.163.com/api/song/lyric?id={songId}&lv=1&kv=1&tv=-1", referer).ConfigureAwait(false);
        if (lyricJson is null) return null;
        try
        {
            using var document = JsonDocument.Parse(lyricJson);
            return document.RootElement.TryGetProperty("lrc", out var lrc) ? CleanLrc(Text(lrc, "lyric")) : null;
        }
        catch (JsonException) { return null; }
    }

    private static async Task<string?> TryQqMusicAsync(IslandTrack track)
    {
        const string referer = "https://y.qq.com/";
        var term = Uri.EscapeDataString($"{track.Title} {track.Artist}".Trim());
        var searchJson = await GetStringAsync($"https://c.y.qq.com/soso/fcgi-bin/client_search_cp?p=1&n=10&w={term}&format=json", referer).ConfigureAwait(false);
        if (searchJson is null) return null;
        string songMid = "";
        var bestScore = double.MinValue;
        try
        {
            using var document = JsonDocument.Parse(searchJson);
            if (!document.RootElement.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("song", out var song) ||
                !song.TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array) return null;
            foreach (var item in list.EnumerateArray())
            {
                var artist = JoinArtists(item, "singer", "name");
                var duration = item.TryGetProperty("interval", out var i) && i.TryGetDouble(out var seconds) ? seconds : 0;
                var score = MatchScore(Text(item, "songname"), artist, duration, track);
                if (score <= bestScore) continue;
                bestScore = score;
                songMid = Text(item, "songmid");
            }
        }
        catch (JsonException) { return null; }
        if (songMid.Length == 0) return null;

        var lyricJson = await GetStringAsync($"https://c.y.qq.com/lyric/fcgi-bin/fcg_query_lyric_new.fcg?songmid={Uri.EscapeDataString(songMid)}&format=json&nobase64=1&g_tk=5381", referer).ConfigureAwait(false);
        if (lyricJson is null) return null;
        try
        {
            using var document = JsonDocument.Parse(lyricJson);
            return document.RootElement.TryGetProperty("lyric", out var lyric)
                ? CleanLrc(WebUtility.HtmlDecode(Text(lyric, "lyric")))
                : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Pick only a timed, non-instrumental result from the same artist and duration.</summary>
    public static string? PickSynced(string json, IslandTrack track) =>
        PickSyncedCandidates(json, track).FirstOrDefault();

    /// <summary>Semua kandidat LRCLIB yang cocok, terurut skor (judul/artist/album/durasi + penalti varian).</summary>
    public static IReadOnlyList<string> PickSyncedCandidates(string json, IslandTrack track)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            IEnumerable<JsonElement> items = root.ValueKind switch
            {
                JsonValueKind.Array => root.EnumerateArray(),
                JsonValueKind.Object when root.TryGetProperty("syncedLyrics", out _) || root.TryGetProperty("trackName", out _) => [root],
                _ => []
            };
            var title = CleanTitle(track.Title);
            var artist = Normalize(track.Artist);
            var album = Normalize(track.Album);
            var queryFull = $"{track.Title} {track.Artist} {track.Album}".ToLowerInvariant();
            var scored = new List<(string Synced, double Score)>();
            foreach (var item in items)
            {
                if (item.TryGetProperty("instrumental", out var inst) && inst.ValueKind == JsonValueKind.True) continue;
                var synced = item.TryGetProperty("syncedLyrics", out var lyrics) && lyrics.ValueKind == JsonValueKind.String ? lyrics.GetString() : null;
                if (string.IsNullOrWhiteSpace(synced)) continue;
                var candidateTitle = CleanTitle(Text(item, "trackName"));
                var candidateArtist = Normalize(Text(item, "artistName"));
                if (candidateTitle.Length == 0 || candidateTitle != title || candidateArtist.Length == 0) continue;
                if (candidateArtist != artist && !candidateArtist.Contains(artist) && !artist.Contains(candidateArtist)) continue;
                var candidateAlbum = Text(item, "albumName");
                var duration = item.TryGetProperty("duration", out var d) && d.TryGetDouble(out var seconds) ? seconds : 0;
                var secondsDelta = track.Duration > TimeSpan.Zero ? Math.Abs(duration - track.Duration.TotalSeconds) : 0;
                if (track.Duration > TimeSpan.Zero && secondsDelta > 6) continue;
                // Fits() guard ala Luna Land: lirik yang melewati durasi lagu atau terpotong
                // jauh sebelum lagu habis adalah versi lain/snippet, bukan sinkron untuk lagu ini.
                var trackSeconds = track.Duration.TotalSeconds;
                var partialPenalty = 0.0;
                if (trackSeconds >= 15)
                {
                    var lastTimestamp = LastLyricTimestampSeconds(synced);
                    if (lastTimestamp > trackSeconds + 6) continue;
                    if (trackSeconds >= 60 && lastTimestamp < trackSeconds * 0.35) partialPenalty = 15;
                }
                var variantPenalty = VariantPenalty(queryFull,
                    $"{Text(item, "trackName")} {Text(item, "artistName")} {candidateAlbum}".ToLowerInvariant());
                var score = 10 - secondsDelta - partialPenalty - variantPenalty;
                if (album.Length > 0 && Normalize(candidateAlbum) == album) score += 3;
                if (candidateArtist == artist) score += 2;
                scored.Add((synced, score));
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<string>();
            foreach (var (synced, _) in scored.OrderByDescending(entry => entry.Score))
                if (seen.Add(synced)) result.Add(synced);
            return result;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Kandidat versi lirik dari semua provider (LRCLIB multi-varian, NetEase, QQ Music).</summary>
    public static async Task<IReadOnlyList<IslandLyricsResult>> FetchCandidatesAsync(IslandTrack track)
    {
        if (string.IsNullOrWhiteSpace(track.Title)) return [];
        var lrclib = Task.Run(() => FetchLrclibCandidatesAsync(track));
        var netease = Task.Run(async () =>
        {
            var result = await RunProviderAsync("NetEase", () => TryNetEaseAsync(track)).ConfigureAwait(false);
            return result is null ? (IReadOnlyList<IslandLyricsResult>)[] : [result];
        });
        var qq = Task.Run(async () =>
        {
            var result = await RunProviderAsync("QQ Music", () => TryQqMusicAsync(track)).ConfigureAwait(false);
            return result is null ? (IReadOnlyList<IslandLyricsResult>)[] : [result];
        });
        var groups = await Task.WhenAll(lrclib, netease, qq).ConfigureAwait(false);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var candidates = new List<IslandLyricsResult>();
        foreach (var candidate in groups.SelectMany(group => group))
        {
            if (string.IsNullOrWhiteSpace(candidate.Text) || !seen.Add(candidate.Text)) continue;
            candidates.Add(candidate);
        }
        return candidates.Take(8).ToList();
    }

    /// <summary>Kandidat versi lirik LRCLIB (exact + search); dipakai untuk tombol ganti versi di halaman Media.</summary>
    public static async Task<IReadOnlyList<IslandLyricsResult>> FetchLrclibCandidatesAsync(IslandTrack track)
    {
        if (string.IsNullOrWhiteSpace(track.Title)) return [];
        var exact = Task.Run(async () =>
        {
            try
            {
                var query = new StringBuilder("https://lrclib.net/api/get?track_name=");
                query.Append(Uri.EscapeDataString(track.Title));
                if (!string.IsNullOrWhiteSpace(track.Artist)) query.Append("&artist_name=").Append(Uri.EscapeDataString(track.Artist));
                if (!string.IsNullOrWhiteSpace(track.Album)) query.Append("&album_name=").Append(Uri.EscapeDataString(track.Album));
                if (track.Duration > TimeSpan.Zero) query.Append("&duration=").Append((int)Math.Round(track.Duration.TotalSeconds));
                return await GetStringAsync(query.ToString()).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or InvalidOperationException) { return null; }
        });
        var search = Task.Run(async () =>
        {
            try
            {
                var query = new StringBuilder("https://lrclib.net/api/search?track_name=");
                query.Append(Uri.EscapeDataString(CleanTitle(track.Title)));
                if (!string.IsNullOrWhiteSpace(track.Artist)) query.Append("&artist_name=").Append(Uri.EscapeDataString(track.Artist));
                return await GetStringAsync(query.ToString()).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or InvalidOperationException) { return null; }
        });
        var payloads = await Task.WhenAll(exact, search).ConfigureAwait(false);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var candidates = new List<IslandLyricsResult>();
        foreach (var payload in payloads)
        {
            if (string.IsNullOrWhiteSpace(payload)) continue;
            foreach (var text in PickSyncedCandidates(payload, track))
                if (seen.Add(text)) candidates.Add(new IslandLyricsResult(text, "LRCLIB"));
        }
        return candidates.Take(8).ToList();
    }

    private static async Task<string?> GetStringAsync(string url, string? referer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (referer is not null) request.Headers.Referrer = new Uri(referer);
        using var response = await Http.SendAsync(request).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
    }

    private static double MatchScore(string candidateTitle, string candidateArtist, double candidateSeconds, IslandTrack track)
    {
        var title = CleanTitle(track.Title);
        var artist = Normalize(track.Artist);
        var otherTitle = CleanTitle(candidateTitle);
        if (title.Length == 0 || otherTitle != title) return double.MinValue;
        var otherArtist = Normalize(candidateArtist);
        if (artist.Length > 0 && otherArtist.Length > 0 &&
            otherArtist != artist && !otherArtist.Contains(artist) && !artist.Contains(otherArtist)) return double.MinValue;
        var delta = track.Duration > TimeSpan.Zero && candidateSeconds > 0
            ? Math.Abs(candidateSeconds - track.Duration.TotalSeconds)
            : 0;
        if (track.Duration > TimeSpan.Zero && candidateSeconds > 0 && delta > 12) return double.MinValue;
        return 20 - delta + (otherArtist == artist ? 3 : 0);
    }

    private static string JoinArtists(JsonElement item, string arrayName, string nameProperty)
    {
        if (!item.TryGetProperty(arrayName, out var artists) || artists.ValueKind != JsonValueKind.Array) return "";
        return string.Join(" ", artists.EnumerateArray().Select(a => Text(a, nameProperty)).Where(n => n.Length > 0));
    }

    private static string? CleanLrc(string? lrc)
    {
        if (string.IsNullOrWhiteSpace(lrc)) return null;
        return TimestampLine.IsMatch(lrc) ? lrc : null;
    }

    private static readonly string[] VariantTags =
    {
        "sped up", "speed up", "slowed", "reverb", "nightcore", "remix", "karaoke",
        "instrumental", "acoustic", "live", "cover", "8d", "pitched"
    };

    private static double VariantPenalty(string queryFullLower, string candidateFullLower)
    {
        var penalty = 0.0;
        foreach (var variant in VariantTags)
        {
            var inQuery = queryFullLower.Contains(variant, StringComparison.Ordinal);
            var inCandidate = candidateFullLower.Contains(variant, StringComparison.Ordinal);
            if (inCandidate && !inQuery) penalty += 18;
            else if (inQuery && !inCandidate) penalty += 8;
        }
        return penalty;
    }

    private static double LastLyricTimestampSeconds(string lrc)
    {
        var last = 0.0;
        foreach (Match match in TimestampLine.Matches(lrc))
        {
            var token = match.Value.Trim('[', ']');
            var colon = token.IndexOf(':');
            if (colon <= 0) continue;
            if (!int.TryParse(token[..colon], out var minutes)) continue;
            var rest = token[(colon + 1)..];
            var dot = rest.IndexOfAny(new[] { '.', ':' });
            var secondPart = dot >= 0 ? rest[..dot] : rest;
            var fractionPart = dot >= 0 ? rest[(dot + 1)..] : "";
            if (!int.TryParse(secondPart, out var seconds)) continue;
            double fraction = 0;
            if (fractionPart.Length > 0 && int.TryParse(fractionPart.PadRight(3, '0')[..3], out var ms))
                fraction = ms / 1000.0;
            last = Math.Max(last, minutes * 60 + seconds + fraction);
        }
        return last;
    }

    private static string Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string CleanTitle(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var cleaned = BracketTag.Replace(value, " ");
        cleaned = DashTag.Replace(cleaned, "");
        return Normalize(cleaned);
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit))
            builder.Append(char.ToLowerInvariant(ch));
        return builder.ToString();
    }
}
