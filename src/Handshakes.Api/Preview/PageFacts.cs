using System.Net;
using System.Text;
using Handshakes.Api.Features;

namespace Handshakes.Api.Preview;

/// <summary>What a web page says about itself, for people who share a link to it.</summary>
public record PageFacts(string? Title, string? SiteName, string? Summary, string? Picture)
{
    private const int MaxTags = 5000;

    /// <summary>
    /// Reads only the title and the "meta" tags, one after another, up to the body of the page. It does not build the whole
    /// page, because a page made on purpose can make that slow, or stop the app.
    /// </summary>
    public static PageFacts Read(string html)
    {
        string? title = null;
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var at = 0;
        for (var tags = 0; tags < MaxTags && Next(html, '<', at) is var start && start < html.Length; tags++)
        {
            at = start + 1;
            if (StartsWith(html, at, "!--"))
            {
                at = After(html, "-->", at + 3);
                continue;
            }

            var nameEnd = at;
            while (nameEnd < html.Length && char.IsAsciiLetterOrDigit(html[nameEnd]))
            {
                nameEnd++;
            }

            var name = html[at..nameEnd].ToLowerInvariant();
            if (name == "body")
            {
                break;
            }

            at = nameEnd;
            var attributes = ReadAttributes(html, ref at);
            if (name == "meta" && attributes.GetValueOrDefault("content") is { } content
                && (attributes.GetValueOrDefault("property") ?? attributes.GetValueOrDefault("name")) is { } key)
            {
                meta.TryAdd(key.Trim(), content);
            }
            else if (name is "title" or "script" or "style" or "noscript" or "template")
            {
                var end = html.IndexOf("</" + name, at, StringComparison.OrdinalIgnoreCase);
                if (end < 0)
                {
                    break;
                }

                if (name == "title")
                {
                    title ??= WebUtility.HtmlDecode(html[at..end]);
                }

                at = end;
            }
        }

        return new PageFacts(
            Clean(First("og:title", "twitter:title") ?? title, EvidenceRules.MaxTitleLength),
            Clean(First("og:site_name"), EvidenceRules.MaxNameLength),
            Clean(First("og:description", "description", "twitter:description"), EvidenceRules.MaxSummaryLength),
            First("og:image", "og:image:url", "twitter:image")?.Trim());

        string? First(params string[] keys) => keys.Select(k => meta.GetValueOrDefault(k)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
    }

    /// <summary>Reads up to the end of the tag, and moves <paramref name="at"/> there.</summary>
    private static Dictionary<string, string> ReadAttributes(string html, ref int at)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (at < html.Length && html[at] != '>')
        {
            if (char.IsWhiteSpace(html[at]) || html[at] is '/' or '=')
            {
                at++;
                continue;
            }

            var start = at;
            while (at < html.Length && !char.IsWhiteSpace(html[at]) && html[at] is not ('=' or '>' or '/'))
            {
                at++;
            }

            var name = html[start..at];
            SkipSpaces(html, ref at);
            if (at >= html.Length || html[at] != '=')
            {
                continue;
            }

            at++;
            SkipSpaces(html, ref at);
            if (at >= html.Length)
            {
                break;
            }

            var quote = html[at];
            if (quote is '"' or '\'')
            {
                start = ++at;
                at = Next(html, quote, at);
            }
            else
            {
                start = at;
                while (at < html.Length && !char.IsWhiteSpace(html[at]) && html[at] != '>')
                {
                    at++;
                }
            }

            found.TryAdd(name, WebUtility.HtmlDecode(html[start..at]));
            if (quote is '"' or '\'')
            {
                at = Math.Min(at + 1, html.Length);
            }
        }

        at = Math.Min(at + 1, html.Length);
        return found;
    }

    /// <summary>One line without characters that the app refuses, cut to the longest length.</summary>
    private static string? Clean(string? text, int maxLength)
    {
        if (text is null)
        {
            return null;
        }

        var clean = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            var next = rune.ToString();
            if (Rune.IsWhiteSpace(rune) || !PersonText.IsPlainLine(next))
            {
                next = clean.Length > 0 && clean[^1] != ' ' ? " " : "";
            }

            if (clean.Length + next.Length > maxLength)
            {
                break;
            }

            clean.Append(next);
        }

        return clean.ToString().Trim() is { Length: > 0 } found ? found : null;
    }

    private static void SkipSpaces(string html, ref int at)
    {
        while (at < html.Length && char.IsWhiteSpace(html[at]))
        {
            at++;
        }
    }

    private static bool StartsWith(string html, int at, string text) => html.AsSpan(at).StartsWith(text, StringComparison.Ordinal);

    private static int Next(string html, char wanted, int from) =>
        html.IndexOf(wanted, from) is >= 0 and var found ? found : html.Length;

    private static int After(string html, string wanted, int from) =>
        from <= html.Length && html.IndexOf(wanted, from, StringComparison.Ordinal) is >= 0 and var found ? found + wanted.Length : html.Length;
}
