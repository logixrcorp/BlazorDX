using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace BlazorDX.Components;

/// <summary>
/// Converts a safe subset of Markdown to HTML. Security is structural: every text
/// run is HTML-encoded <em>before</em> any formatting tags are inserted, so the
/// only tags in the output are the fixed structural set this renderer emits — user
/// input can never introduce a tag. Link targets are checked against a scheme
/// allow-list (so <c>javascript:</c> URLs are dropped). This is the one audited
/// place outside <c>BlazorDX.Security</c> that builds a <see cref="MarkupString"/>
/// from runtime data; correctness here is the safety guarantee.
/// </summary>
public static class MarkdownRenderer
{
    private static readonly Regex Link = new(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.Compiled);
    private static readonly Regex Bold = new(@"\*\*([^*]+)\*\*", RegexOptions.Compiled);
    private static readonly Regex ItalicStar = new(@"\*([^*]+)\*", RegexOptions.Compiled);
    // GFM: an underscore opens or closes emphasis only next to a non-word character, so snake_case stays.
    private static readonly Regex ItalicUnderscore = new(@"(?<!\w)_([^_]+)_(?!\w)", RegexOptions.Compiled);
    private static readonly Regex EmptyHref = new("href=\"\"", RegexOptions.Compiled);
    private static readonly Regex Heading = new(@"^(#{1,6})\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex UnorderedItem = new(@"^[-*]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex OrderedItem = new(@"^\d+\.\s+(.*)$", RegexOptions.Compiled);
    // GFM-lite table: a "|"-delimited row followed by a separator row of dashes (optionally
    // colon-flanked for alignment, which this renderer doesn't act on -- alignment is a CSS
    // concern, not a content one). Matched two lines at a time so a lone "|" in a normal
    // paragraph never gets misread as a table.
    private static readonly Regex TableSeparatorRow = new(@"^\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?$", RegexOptions.Compiled);

    /// <summary>Renders Markdown to a sanitized <see cref="MarkupString"/> ready to display.</summary>
    public static MarkupString Render(string? markdown)
    {
        string html = ToHtml(markdown ?? string.Empty);

        // The single audited boundary: the HTML above is built only from encoded
        // text plus this renderer's fixed tag set, so it is safe by construction.
#pragma warning disable DX1001 // Audited: structurally-safe HTML from the Markdown renderer.
        return new MarkupString(html); // nosemgrep: cs-xss-sink -- the audited boundary, as DX1001's above
#pragma warning restore DX1001
    }

    private static string ToHtml(string markdown)
    {
        string[] lines = markdown.Replace("\r\n", "\n").Split('\n');
        StringBuilder html = new();
        int i = 0;

        while (i < lines.Length)
        {
            string line = lines[i];

            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                i = AppendFencedCode(lines, i, html);
            }
            else if (IsTableRow(line) && i + 1 < lines.Length && TableSeparatorRow.IsMatch(lines[i + 1].Trim()))
            {
                i = AppendTable(lines, i, html);
            }
            else if (Heading.Match(line) is { Success: true } heading)
            {
                int level = heading.Groups[1].Value.Length;
                html.Append("<h").Append(level).Append('>')
                    .Append(Inline(heading.Groups[2].Value))
                    .Append("</h").Append(level).Append('>');
                i++;
            }
            else if (UnorderedItem.IsMatch(line))
            {
                i = AppendList(lines, i, html, "ul", UnorderedItem);
            }
            else if (OrderedItem.IsMatch(line))
            {
                i = AppendList(lines, i, html, "ol", OrderedItem);
            }
            else if (string.IsNullOrWhiteSpace(line))
            {
                i++;
            }
            else
            {
                i = AppendParagraph(lines, i, html);
            }
        }

        return html.ToString();
    }

    private static int AppendFencedCode(string[] lines, int start, StringBuilder html)
    {
        int i = start + 1;
        StringBuilder code = new();
        while (i < lines.Length && !lines[i].StartsWith("```", StringComparison.Ordinal))
        {
            code.Append(WebUtility.HtmlEncode(lines[i])).Append('\n');
            i++;
        }

        // tabindex="0": dx-markdown.css makes <pre> horizontally scrollable for long lines
        // (the JSON schemas in the whitepapers are the first content to actually hit this) --
        // axe-core's scrollable-region-focusable rule is right that a scrollable region with no
        // other focusable content inside it needs to be reachable by keyboard on its own.
        html.Append("<pre tabindex=\"0\"><code>").Append(code).Append("</code></pre>");
        return i < lines.Length ? i + 1 : i;   // skip the closing fence
    }

    private static bool IsTableRow(string line) => line.TrimStart().StartsWith('|');

    // Splits a "| a | b |" row into its cell texts, tolerating a missing leading/trailing pipe
    // ("a | b" is still a valid GFM row).
    private static string[] SplitTableRow(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        return trimmed.Split('|').Select(cell => cell.Trim()).ToArray();
    }

    private static int AppendTable(string[] lines, int start, StringBuilder html)
    {
        html.Append("<table><thead><tr>");
        foreach (string cell in SplitTableRow(lines[start]))
        {
            html.Append("<th>").Append(Inline(cell)).Append("</th>");
        }

        html.Append("</tr></thead><tbody>");

        int i = start + 2;   // skip the header row and the separator row
        while (i < lines.Length && IsTableRow(lines[i]))
        {
            html.Append("<tr>");
            foreach (string cell in SplitTableRow(lines[i]))
            {
                html.Append("<td>").Append(Inline(cell)).Append("</td>");
            }

            html.Append("</tr>");
            i++;
        }

        html.Append("</tbody></table>");
        return i;
    }

    private static int AppendList(string[] lines, int start, StringBuilder html, string tag, Regex item)
    {
        html.Append('<').Append(tag).Append('>');
        int i = start;
        while (i < lines.Length && item.Match(lines[i]) is { Success: true } match)
        {
            html.Append("<li>").Append(Inline(match.Groups[1].Value)).Append("</li>");
            i++;
        }

        html.Append("</").Append(tag).Append('>');
        return i;
    }

    private static int AppendParagraph(string[] lines, int start, StringBuilder html)
    {
        List<string> parts = new();
        int i = start;
        while (i < lines.Length && !string.IsNullOrWhiteSpace(lines[i])
            && !lines[i].StartsWith("```", StringComparison.Ordinal)
            && !Heading.IsMatch(lines[i])
            && !UnorderedItem.IsMatch(lines[i])
            && !OrderedItem.IsMatch(lines[i]))
        {
            parts.Add(lines[i]);
            i++;
        }

        html.Append("<p>").Append(Inline(string.Join(" ", parts))).Append("</p>");
        return i;
    }

    // Encodes first, then layers formatting onto the encoded text so user input
    // can never inject markup. Splitting on backticks isolates code spans (their
    // contents stay literal) without needing placeholder sentinels.
    private static string Inline(string raw)
    {
        string[] segments = WebUtility.HtmlEncode(raw).Split('`');
        bool balanced = segments.Length % 2 == 1;   // even number of backticks
        StringBuilder result = new();

        for (int i = 0; i < segments.Length; i++)
        {
            bool isCode = i % 2 == 1 && (balanced || i < segments.Length - 1);
            if (isCode)
            {
                result.Append("<code>").Append(segments[i]).Append("</code>");
            }
            else
            {
                if (i > 0 && !balanced)
                {
                    result.Append('`');   // dangling backtick: render it literally
                }

                result.Append(FormatSpans(segments[i]));
            }
        }

        return result.ToString();
    }

    private static string FormatSpans(string encoded)
    {
        // Links go in with an empty href and get their URL back last, so emphasis never runs inside a
        // URL (CO-06). User text cannot hold a raw '"' (HtmlEncode made it &quot;), so every href=""
        // here is one of these links, in order.
        List<string> hrefs = new();
        encoded = Link.Replace(encoded, m =>
        {
            string text = m.Groups[1].Value;
            string href = m.Groups[2].Value;
            if (!IsSafeHref(href))
            {
                return text;   // unsafe scheme: drop the link, keep the text
            }

            hrefs.Add(href);
            return $"<a href=\"\" rel=\"noopener noreferrer\">{text}</a>";
        });

        encoded = Bold.Replace(encoded, "<strong>$1</strong>");
        encoded = ItalicStar.Replace(encoded, "<em>$1</em>");
        encoded = ItalicUnderscore.Replace(encoded, "<em>$1</em>");

        int next = 0;
        return EmptyHref.Replace(encoded, _ => $"href=\"{hrefs[next++]}\"");
    }

    // Allow only http(s)/mailto and relative (/, #, ./) targets. The href has already been
    // HTML-encoded, so ':' survives for this scheme check, and it is read as the browser reads it:
    // "/<TAB>/host" is "//host" there.
    private static bool IsSafeHref(string href)
    {
        string url = DxUrl.Normalize(href);

        // Scheme-relative ("//host", or "/\host" and the like, which browsers also accept) resolves to
        // an off-site URL despite looking relative: exclude it before the relative allowance below.
        if (DxUrl.IsSchemeRelative(url))
        {
            return false;
        }

        if (url.StartsWith('/') || url.StartsWith('#') || url.StartsWith("./", StringComparison.Ordinal))
        {
            return true;
        }

        return DxUrl.Scheme(url) is "http" or "https" or "mailto";
    }
}
