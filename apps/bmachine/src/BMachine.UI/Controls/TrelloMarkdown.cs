using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BMachine.UI.Controls;

public enum TrelloBlockKind { Paragraph, Heading1, Heading2, Heading3, Bullet, Numbered, Quote, Code }

public sealed record TrelloBlock(TrelloBlockKind Kind, int Indent, string Marker, string Content);

public enum TrelloInlineKind { Plain, Bold, Italic, BoldItalic, Strike, Code, Link, Mention }

public sealed record TrelloInline(string Text, TrelloInlineKind Kind, string Url = "");

/// <summary>Markdown Trello: heading, list (penanda terpisah dari teks), quote, kode, dan gaya inline.</summary>
public static class TrelloMarkdown
{
    private static readonly Regex Bullet = new(@"^([ ]{0,3})[-*+][ \t]+(.+)$", RegexOptions.Compiled);
    private static readonly Regex Numbered = new(@"^([ ]*)(\d{1,3})[.)][ \t]+(.+)$", RegexOptions.Compiled);
    private static readonly Regex Heading = new(@"^(#{1,3})[ \t]+(.+)$", RegexOptions.Compiled);

    public static IReadOnlyList<TrelloBlock> ParseBlocks(string source)
    {
        source = (source ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = source.Split('\n');
        var result = new List<TrelloBlock>();
        var paragraph = new List<string>();
        var code = new List<string>();
        var inCode = false;

        void FlushParagraph()
        {
            while (paragraph.Count > 0 && string.IsNullOrWhiteSpace(paragraph[^1])) paragraph.RemoveAt(paragraph.Count - 1);
            if (paragraph.Count == 0) return;
            result.Add(new TrelloBlock(TrelloBlockKind.Paragraph, 0, "", string.Join("\n", paragraph)));
            paragraph.Clear();
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i].TrimEnd();
            var trimmed = raw.TrimStart();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                if (inCode)
                {
                    result.Add(new TrelloBlock(TrelloBlockKind.Code, 0, "", string.Join("\n", code)));
                    code.Clear();
                    inCode = false;
                }
                else
                {
                    FlushParagraph();
                    inCode = true;
                }
                continue;
            }
            if (inCode) { code.Add(raw); continue; }

            if (trimmed.Length == 0) { FlushParagraph(); continue; }

            var heading = Heading.Match(trimmed);
            if (heading.Success)
            {
                FlushParagraph();
                var level = heading.Groups[1].Value.Length;
                var kind = level == 1 ? TrelloBlockKind.Heading1 : level == 2 ? TrelloBlockKind.Heading2 : TrelloBlockKind.Heading3;
                result.Add(new TrelloBlock(kind, 0, "", heading.Groups[2].Value.Trim()));
                continue;
            }

            if (trimmed.StartsWith(">", StringComparison.Ordinal))
            {
                FlushParagraph();
                result.Add(new TrelloBlock(TrelloBlockKind.Quote, 0, "", trimmed[1..].TrimStart()));
                continue;
            }

            var bullet = Bullet.Match(raw);
            if (bullet.Success)
            {
                FlushParagraph();
                var content = bullet.Groups[2].Value;
                var j = i + 1;
                while (j < lines.Length && IsContinuation(lines[j], out var continuation))
                {
                    content += "\n" + continuation;
                    j++;
                }
                result.Add(new TrelloBlock(TrelloBlockKind.Bullet, bullet.Groups[1].Value.Length / 2, "•", content));
                i = j - 1;
                continue;
            }

            var numbered = Numbered.Match(raw);
            if (numbered.Success)
            {
                FlushParagraph();
                var content = numbered.Groups[3].Value;
                var j = i + 1;
                while (j < lines.Length && IsContinuation(lines[j], out var continuation))
                {
                    content += "\n" + continuation;
                    j++;
                }
                result.Add(new TrelloBlock(TrelloBlockKind.Numbered, numbered.Groups[1].Value.Length / 2,
                    numbered.Groups[2].Value + ".", content));
                i = j - 1;
                continue;
            }

            paragraph.Add(raw);
        }

        if (inCode) result.Add(new TrelloBlock(TrelloBlockKind.Code, 0, "", string.Join("\n", code)));
        FlushParagraph();
        return result;
    }

    private static bool IsContinuation(string line, out string content)
    {
        var trimmed = line.TrimStart();
        content = trimmed;
        return line.Length - trimmed.Length >= 2 && trimmed.Length > 0 && !trimmed.StartsWith("```", StringComparison.Ordinal);
    }

    public static IReadOnlyList<TrelloInline> ParseInline(string text)
    {
        var segments = new List<TrelloInline>();
        var buffer = new StringBuilder();
        text ??= "";
        void Flush()
        {
            if (buffer.Length == 0) return;
            Add(segments, new TrelloInline(buffer.ToString(), TrelloInlineKind.Plain));
            buffer.Clear();
        }

        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length && "*_`[]\\@".Contains(text[i + 1]))
            {
                buffer.Append(text[++i]);
                i++;
                continue;
            }
            if (c == '`')
            {
                var end = FindMarker(text, i + 1, '`', 1);
                if (end > i + 1)
                {
                    Flush();
                    Add(segments, new TrelloInline(text[(i + 1)..end], TrelloInlineKind.Code));
                    i = end + 1;
                    continue;
                }
            }
            if (c == '[' && TryParseLink(text, i, out var linkText, out var url, out var linkEnd))
            {
                Flush(); Add(segments, new TrelloInline(linkText, TrelloInlineKind.Link, url)); i = linkEnd; continue;
            }
            if (c == '!' && i + 1 < text.Length && text[i + 1] == '[' &&
                TryParseLink(text, i + 1, out linkText, out url, out linkEnd))
            {
                Flush(); Add(segments, new TrelloInline(linkText, TrelloInlineKind.Link, url)); i = linkEnd; continue;
            }
            if (c == '~' && i + 1 < text.Length && text[i + 1] == '~')
            {
                var end = FindMarker(text, i + 2, '~', 2);
                if (end >= 0)
                {
                    var inner = text[(i + 2)..end];
                    if (!string.IsNullOrWhiteSpace(inner))
                    {
                        Flush(); Add(segments, new TrelloInline(inner, TrelloInlineKind.Strike));
                        i = end + 2; continue;
                    }
                }
            }
            if (c == '*' || c == '_')
            {
                var triple = i + 2 < text.Length && text[i + 1] == c && text[i + 2] == c;
                var dbl = i + 1 < text.Length && text[i + 1] == c;
                if (triple)
                {
                    var end = FindMarker(text, i + 3, c, 3);
                    if (end >= 0 && !string.IsNullOrWhiteSpace(text[(i + 3)..end]))
                    {
                        Flush(); Add(segments, new TrelloInline(text[(i + 3)..end], TrelloInlineKind.BoldItalic));
                        i = end + 3; continue;
                    }
                    buffer.Append(c, 3); i += 3; continue;
                }
                if (dbl)
                {
                    var end = FindMarker(text, i + 2, c, 2);
                    if (end >= 0 && !string.IsNullOrWhiteSpace(text[(i + 2)..end]))
                    {
                        Flush(); Add(segments, new TrelloInline(text[(i + 2)..end], TrelloInlineKind.Bold));
                        i = end + 2; continue;
                    }
                    buffer.Append(c, 2); i += 2; continue;
                }
                var wordOk = c != '_' || !(i > 0 && char.IsLetterOrDigit(text[i - 1]) && i + 1 < text.Length && char.IsLetterOrDigit(text[i + 1]));
                if (wordOk)
                {
                    var end = FindMarker(text, i + 1, c, 1);
                    if (end >= 0 && end > i + 1 && !string.IsNullOrWhiteSpace(text[(i + 1)..end]))
                    {
                        Flush(); Add(segments, new TrelloInline(text[(i + 1)..end], TrelloInlineKind.Italic));
                        i = end + 1; continue;
                    }
                }
            }
            if (c == '@' && (i == 0 || !char.IsLetterOrDigit(text[i - 1])))
            {
                var j = i + 1;
                while (j < text.Length && (char.IsLetterOrDigit(text[j]) || "_-. ".Contains(text[j]) && text[j] != ' ')) j++;
                if (j > i + 1)
                {
                    Flush(); Add(segments, new TrelloInline(text[i..j], TrelloInlineKind.Mention));
                    i = j; continue;
                }
            }
            if (StartsBareUrl(text, i))
            {
                var j = i;
                while (j < text.Length && !char.IsWhiteSpace(text[j]) && !")]<\"'".Contains(text[j])) j++;
                var end = j;
                while (end > i && ".,;:!?".Contains(text[end - 1])) end--;
                if (end > i)
                {
                    Flush();
                    var shown = text[i..end];
                    var target = shown.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + shown : shown;
                    Add(segments, new TrelloInline(shown, TrelloInlineKind.Link, target));
                    i = end; continue;
                }
            }
            buffer.Append(c);
            i++;
        }
        Flush();
        return segments;
    }

    private static void Add(List<TrelloInline> list, TrelloInline item)
    {
        if (item.Text.Length == 0) return;
        if (list.Count > 0 && list[^1].Kind == item.Kind && list[^1].Url == item.Url)
        {
            list[^1] = list[^1] with { Text = list[^1].Text + item.Text };
            return;
        }
        list.Add(item);
    }

    private static int FindMarker(string text, int from, char marker, int count)
    {
        for (var j = from; j + count <= text.Length;)
        {
            var all = true;
            for (var k = 0; k < count; k++) if (text[j + k] != marker) { all = false; break; }
            if (!all) { j++; continue; }
            if (count == 1)
            {
                if (j + 1 < text.Length && text[j + 1] == marker) { j += 2; continue; }
                if (j > from && text[j - 1] == marker) { j++; continue; }
            }
            return j;
        }
        return -1;
    }

    private static bool TryParseLink(string text, int i, out string label, out string url, out int end)
    {
        label = url = ""; end = i;
        var j = i + 1;
        while (j < text.Length && text[j] != ']')
        {
            if (text[j] == '[') return false;
            j++;
        }
        if (j >= text.Length || j == i + 1 || j + 1 >= text.Length || text[j + 1] != '(') return false;
        label = text[(i + 1)..j];
        var k = j + 2;
        while (k < text.Length && text[k] != ')') k++;
        if (k >= text.Length) return false;
        var candidate = text[(j + 2)..k];
        if (!candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
        url = candidate; end = k + 1;
        return true;
    }

    private static bool StartsBareUrl(string text, int i) =>
        string.CompareOrdinal(text, i, "http://", 0, 7) == 0 ||
        string.CompareOrdinal(text, i, "https://", 0, 8) == 0 ||
        string.CompareOrdinal(text, i, "www.", 0, 4) == 0;

    public static string PlainText(string source)
    {
        var sb = new StringBuilder();
        foreach (var block in ParseBlocks(source))
        {
            foreach (var inline in ParseInline(block.Content)) sb.Append(inline.Text);
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd();
    }
}
