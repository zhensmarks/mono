using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace BMachine.UI.Services;

/// <summary>
/// Romanisasi lirik ala Aeri/ytm-rs (src/translate.rs):
/// 1) Unison betterlyrics (<c>POST /translate</c>) — romanization yang dikirim bersama terjemahan;
/// 2) fallback Google Translate keyless (<c>client=gtx</c>, <c>dt=rm</c>) untuk baris yang masih kosong.
/// Hanya dipanggil bila lirik mengandung aksara non-Latin (Jepang, Korea, CJK, Arab, Kiril, dst).
/// </summary>
public static class IslandLyricsRomanizer
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static Task<string?[]> RomanizeAsync(IReadOnlyList<string> lines, CancellationToken ct = default) =>
        RomanizeAsync(lines, Http, ct);

    internal static async Task<string?[]> RomanizeAsync(IReadOnlyList<string> lines, HttpClient client, CancellationToken ct)
    {
        var result = new string?[lines.Count];
        var indices = new List<int>();
        for (var i = 0; i < lines.Count; i++)
            if (NonLatin(lines[i])) indices.Add(i);
        if (indices.Count == 0) return result;

        var sample = string.Join("\n", indices.Take(12).Select(i => lines[i]));
        var language = DetectLanguage(sample);
        if (language is null) return result;

        // Batch 40 baris per request: satu request raksasa (ratusan baris) bisa menggantung di Google.
        foreach (var chunk in indices.Chunk(40))
        {
            var chunkIndices = chunk.ToList();
            try { await FillFromUnisonAsync(client, lines, chunkIndices, language, result, ct); }
            catch { /* Unison tidak selalu memberi romanization; lanjut ke Google. */ }
            if (chunkIndices.All(i => !string.IsNullOrWhiteSpace(result[i]))) continue;
            try { await FillFromGoogleAsync(client, lines, chunkIndices, language, result, ct); }
            catch { /* Offline / diblokir: baris asli tetap dipakai. */ }
        }
        return result;
    }

    private static async Task FillFromUnisonAsync(HttpClient client, IReadOnlyList<string> lines,
        List<int> indices, string language, string?[] result, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["lines"] = new JsonArray(indices.Select(i => (JsonNode?)JsonValue.Create(lines[i].Trim())).ToArray()),
            ["to"] = "en",
            ["from"] = language
        };
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("https://unison.betterlyrics.org/translate", content, ct);
        response.EnsureSuccessStatusCode();
        var rows = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))?["lines"] as JsonArray;
        if (rows is null) return;
        for (var k = 0; k < indices.Count && k < rows.Count; k++)
        {
            var romanization = rows[k]?["romanization"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(romanization)) result[indices[k]] = romanization.Trim();
        }
    }

    private static readonly (string Url, string Client)[] GoogleEndpoints =
    [
        ("https://translate.googleapis.com/translate_a/single", "gtx"),
        ("https://clients5.google.com/translate_a/single", "dict-chrome-ex")
    ];

    private static async Task FillFromGoogleAsync(HttpClient client, IReadOnlyList<string> lines,
        List<int> indices, string language, string?[] result, CancellationToken ct)
    {
        var separator = "0000";
        var joined = string.Join(separator, indices.Select(i => lines[i].Trim()));
        Exception? last = null;
        foreach (var (endpoint, browserClient) in GoogleEndpoints)
        {
            try
            {
                var url = $"{endpoint}?client={browserClient}" +
                          $"&sl={Uri.EscapeDataString(language)}" +
                          $"&tl={Uri.EscapeDataString(language + "-Latn")}&dt=t&dt=rm";
                using var content = new StringContent("q=" + Uri.EscapeDataString(joined), Encoding.UTF8, "application/x-www-form-urlencoded");
                using var response = await client.PostAsync(url, content, ct);
                response.EnsureSuccessStatusCode();
                var parts = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))?[0] as JsonArray;
                if (parts is null) continue;
                var builder = new StringBuilder();
                foreach (var part in parts)
                {
                    if (part is not JsonArray piece || piece.Count < 3) continue;
                    var text = piece.Count > 3 ? piece[3]?.GetValue<string>() : null;
                    text ??= piece[2]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(text)) builder.Append(text);
                }
                var chunks = builder.ToString().Split(separator);
                if (chunks.Length != indices.Count) continue;
                for (var k = 0; k < indices.Count; k++)
                {
                    var roman = chunks[k].Trim().TrimStart('-').Trim();
                    if (roman.Length > 0 && !string.Equals(roman, lines[indices[k]].Trim(), StringComparison.Ordinal))
                        result[indices[k]] = roman;
                }
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                last = ex; // 429 di satu endpoint: coba endpoint browser berikutnya
            }
        }
        if (last is not null) throw last;
    }

    /// <summary>Ada huruf di luar blok Latin (Latin Extended berakhir di U+024F).</summary>
    public static bool NonLatin(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (var c in text)
            if (char.IsLetter(c) && c > '\u024F') return true;
        return false;
    }

    /// <summary>Deteksi bahasa dari rentang aksara — tabel yang sama dengan Aeri translate.rs.</summary>
    public static string? DetectLanguage(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var kana = false; var hangul = false; var han = false; var cyrillic = false; var devanagari = false;
        var arabic = false; var hebrew = false; var thai = false; var greek = false; var bengali = false;
        var tamil = false; var telugu = false; var gujarati = false; var kannada = false; var malayalam = false;
        var sinhala = false; var georgian = false; var armenian = false; var khmer = false; var lao = false;
        var myanmar = false; var tibetan = false; var ethiopic = false;
        foreach (var c in text)
        {
            switch (c)
            {
                case >= '\u3040' and <= '\u30FF': kana = true; break;      // Hiragana + Katakana
                case >= '\uAC00' and <= '\uD7AF': hangul = true; break;    // Hangul syllables
                case >= '\u1100' and <= '\u11FF': hangul = true; break;    // Hangul Jamo
                case >= '\u4E00' and <= '\u9FFF': han = true; break;       // CJK Unified
                case >= '\u3400' and <= '\u4DBF': han = true; break;       // CJK Ext A
                case >= '\u0400' and <= '\u04FF': cyrillic = true; break;  // Kiril
                case >= '\u0900' and <= '\u097F': devanagari = true; break;
                case >= '\u0600' and <= '\u06FF': arabic = true; break;
                case >= '\u0590' and <= '\u05FF': hebrew = true; break;
                case >= '\u0E00' and <= '\u0E7F': thai = true; break;
                case >= '\u0370' and <= '\u03FF': greek = true; break;
                case >= '\u0980' and <= '\u09FF': bengali = true; break;
                case >= '\u0B80' and <= '\u0BFF': tamil = true; break;
                case >= '\u0C00' and <= '\u0C7F': telugu = true; break;
                case >= '\u0A80' and <= '\u0AFF': gujarati = true; break;
                case >= '\u0C80' and <= '\u0CFF': kannada = true; break;
                case >= '\u0D00' and <= '\u0D7F': malayalam = true; break;
                case >= '\u0D80' and <= '\u0DFF': sinhala = true; break;
                case >= '\u10A0' and <= '\u10FF': georgian = true; break;
                case >= '\u0530' and <= '\u058F': armenian = true; break;
                case >= '\u1780' and <= '\u17FF': khmer = true; break;
                case >= '\u0E80' and <= '\u0EFF': lao = true; break;
                case >= '\u1000' and <= '\u109F': myanmar = true; break;
                case >= '\u0F00' and <= '\u0FFF': tibetan = true; break;
                case >= '\u1200' and <= '\u137F': ethiopic = true; break;
            }
        }
        if (kana) return "ja";
        if (hangul) return "ko";
        if (han) return "zh-Hans";
        if (cyrillic) return "ru";
        if (devanagari) return "hi";
        if (arabic) return "ar";
        if (hebrew) return "he";
        if (thai) return "th";
        if (greek) return "el";
        if (bengali) return "bn";
        if (tamil) return "ta";
        if (telugu) return "te";
        if (gujarati) return "gu";
        if (kannada) return "kn";
        if (malayalam) return "ml";
        if (sinhala) return "si";
        if (georgian) return "ka";
        if (armenian) return "hy";
        if (khmer) return "km";
        if (lao) return "lo";
        if (myanmar) return "my";
        if (tibetan) return "bo";
        if (ethiopic) return "am";
        return null;
    }
}
