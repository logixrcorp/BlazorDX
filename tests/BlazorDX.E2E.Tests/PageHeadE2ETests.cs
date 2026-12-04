using System.Buffers.Binary;
using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// Reads the server-rendered head, as a crawler gets it, of every route the accessibility sweep
/// visits, of every docs page the /docs sidebar links, of every seeded TicketDesk record and of
/// the noindex pages (DX-26). Each page needs its own title (with "BlazorDX", at most 60
/// characters) and description (at most 160), share text equal to them, the one canonical form
/// (https://blazordx.com plus the lowercased path), and noindex exactly where it belongs.
/// </summary>
[Collection("e2e")]
public sealed class PageHeadE2ETests(PlaywrightFixture fx)
{
    // Kept out of search results: pages with no content of their own and the empty Insights pages.
    private static readonly string[] NoIndexed = ["/not-found", "/Error", "/audit", "/insights", "/insights/articles", "/insights/blog", "/insights/whitepapers"];

    [SkippableFact]
    public async Task Every_page_has_its_own_title_and_description_and_the_fixed_canonical()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        using HttpClient http = new();

        MethodInfo sweep = typeof(AccessibilityE2ETests).GetMethod(nameof(AccessibilityE2ETests.Page_has_no_serious_axe_violations))!;
        IEnumerable<string> swept = sweep.GetCustomAttributes<InlineDataAttribute>()
            .SelectMany(a => a.GetData(sweep))
            .Select(row => ((string)row[0]).Split('?')[0]);
        string docsHome = await http.GetStringAsync(new Uri($"{fx.BaseUrl}/docs"));
        IEnumerable<string> docs = Regex.Matches(docsHome, "href=\"(/docs/[a-z0-9/-]+)\"").Select(m => m.Groups[1].Value);

        // Every seeded record: ids run from 1, and the first missing one is noindex (or, once DX-27
        // lands, a 404). Their descriptions quote the record's own text.
        // ponytail: capped at 500 so a broken not-found answer cannot loop forever.
        List<string> records = [];
        for (int id = 1; id <= 500; id++)
        {
            using HttpResponseMessage record = await http.GetAsync(new Uri($"{fx.BaseUrl}/app/record/{id}"));
            if (record.StatusCode != HttpStatusCode.OK || (await record.Content.ReadAsStringAsync()).Split("</head>")[0].Contains("noindex", StringComparison.Ordinal))
            {
                break;
            }

            records.Add($"/app/record/{id}");
        }

        List<string> problems = [];
        Dictionary<string, string> titles = [];
        Dictionary<string, string> descriptions = [];
        foreach (string route in swept.Concat(docs).Concat(records).Concat(NoIndexed).Distinct())
        {
            string head = await HeadAsync(http, route);
            bool noindex = Regex.IsMatch(head, "<meta name=\"robots\" content=\"noindex\"");
            if (noindex != NoIndexed.Contains(route))
            {
                problems.Add($"{route}: noindex is {noindex}");
            }

            string title = One(head, "<title>(.*?)</title>", route, problems);
            string description = One(head, "<meta name=\"description\" content=\"([^\"]*)\"", route, problems);
            string canonical = One(head, "<link rel=\"canonical\" href=\"([^\"]*)\"", route, problems);

            if (!title.Contains("BlazorDX", StringComparison.Ordinal) || title.Length > 60 || title.Contains('—'))
            {
                problems.Add($"{route}: title \"{title}\" needs BlazorDX, at most 60 characters and no em dash");
            }

            if (description.Length is 0 or > 160 || description.Contains('—'))
            {
                problems.Add($"{route}: description \"{description}\" needs 1 to 160 characters and no em dash");
            }

            foreach ((string tag, string want) in new[] { ("property=\"og:title\"", title), ("name=\"twitter:title\"", title), ("property=\"og:description\"", description), ("name=\"twitter:description\"", description), ("property=\"og:url\"", canonical) })
            {
                string got = One(head, $"<meta {tag} content=\"([^\"]*)\"", route, problems);
                if (got != want)
                {
                    problems.Add($"{route}: {tag} is \"{got}\", not \"{want}\"");
                }
            }

            if (canonical != Canonical(route))
            {
                problems.Add($"{route}: canonical {canonical}, not {Canonical(route)}");
            }

            if (!titles.TryAdd(title, route))
            {
                problems.Add($"{route}: title \"{title}\" is also {titles[title]}'s");
            }

            if (!descriptions.TryAdd(description, route))
            {
                problems.Add($"{route}: description \"{description}\" is also {descriptions[description]}'s");
            }
        }

        // Another case, a trailing slash and a query still name the one canonical page.
        string odd = One(await HeadAsync(http, "/DOCS/?dir=rtl"), "<link rel=\"canonical\" href=\"([^\"]*)\"", "/DOCS/?dir=rtl", problems);
        if (odd != "https://blazordx.com/docs")
        {
            problems.Add($"/DOCS/?dir=rtl: canonical {odd}");
        }

        Assert.True(problems.Count == 0, $"{problems.Count} head problem(s) over {titles.Count} pages:\n{string.Join('\n', problems)}");
    }

    [SkippableFact]
    public async Task Head_links_a_png_share_card_the_favicons_and_the_build_s_version()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        using HttpClient http = new();
        List<string> problems = [];
        string head = await HeadAsync(http, "/");

        foreach (string tag in new[] { "<meta property=\"og:image\" content=\"https://blazordx.com/og-image.png\"", "<meta name=\"twitter:image\" content=\"https://blazordx.com/og-image.png\"", "<link rel=\"icon\" href=\"/favicon.ico\"", "<link rel=\"icon\" href=\"/favicon.svg\"", "<link rel=\"apple-touch-icon\" href=\"/apple-touch-icon.png\"" })
        {
            if (!head.Contains(tag, StringComparison.Ordinal))
            {
                problems.Add($"no {tag}");
            }
        }

        foreach (string file in new[] { "/favicon.ico", "/favicon.svg", "/apple-touch-icon.png", "/og-image.png" })
        {
            using HttpResponseMessage got = await http.GetAsync(new Uri(fx.BaseUrl + file));
            string type = got.Content.Headers.ContentType?.MediaType ?? string.Empty;
            if (got.StatusCode != HttpStatusCode.OK || !type.StartsWith("image/", StringComparison.Ordinal))
            {
                problems.Add($"{file}: {(int)got.StatusCode} {type}");
            }
        }

        // A PNG's IHDR holds its width and height at bytes 16 and 20.
        using HttpResponseMessage cardResponse = await http.GetAsync(new Uri(fx.BaseUrl + "/og-image.png"));
        byte[] card = await cardResponse.Content.ReadAsByteArrayAsync();
        (int width, int height) = card.Length > 24 ? (BinaryPrimitives.ReadInt32BigEndian(card.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(card.AsSpan(20))) : (0, 0);
        if ((width, height) != (1200, 630))
        {
            problems.Add($"og-image.png is {width}x{height}, not 1200x630");
        }

        // This assembly and BlazorDX.Components both take Directory.Build.props' <Version>.
        string version = typeof(PageHeadE2ETests).Assembly.GetName().Version!.ToString(3);
        using JsonDocument ld = JsonDocument.Parse(One(head, "<script type=\"application/ld(?:\\+|&#x2B;)json\">(.*?)</script>", "/", problems));
        foreach (JsonElement node in ld.RootElement.GetProperty("@graph").EnumerateArray())
        {
            string type = node.GetProperty("@type").GetString()!;
            if (type == "SoftwareApplication" && (node.GetProperty("softwareVersion").GetString() != version || node.TryGetProperty("dateModified", out _)))
            {
                problems.Add($"SoftwareApplication: softwareVersion is not {version}, or it has a dateModified");
            }

            if (type == "Organization" && (node.GetProperty("url").GetString()!.Contains("blazordx.com", StringComparison.Ordinal) || !node.TryGetProperty("logo", out _)))
            {
                problems.Add("Organization: its url is the product site, or it has no logo");
            }
        }

        string notFound = await PageAsync(http, "/not-found");
        int h1s = Regex.Matches(notFound, "<h1[\\s>]").Count;
        if (h1s != 1)
        {
            problems.Add($"/not-found has {h1s} h1 elements");
        }

        Assert.True(problems.Count == 0, string.Join('\n', problems));
    }

    private static string Canonical(string route) => "https://blazordx.com/" + route.Trim('/').ToLowerInvariant();

    // The page whatever its status, so a 404 or 500 page's head is read too.
    private async Task<string> PageAsync(HttpClient http, string route)
    {
        using HttpResponseMessage response = await http.GetAsync(new Uri(fx.BaseUrl + route));
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<string> HeadAsync(HttpClient http, string route) => (await PageAsync(http, route)).Split("</head>")[0];

    // The one match's decoded text; a missing or repeated tag is a problem of its own.
    private static string One(string head, string pattern, string route, List<string> problems)
    {
        MatchCollection found = Regex.Matches(head, pattern, RegexOptions.Singleline);
        if (found.Count != 1)
        {
            problems.Add($"{route}: {found.Count} matches of {pattern}");
        }

        return found.Count == 0 ? string.Empty : WebUtility.HtmlDecode(found[0].Groups[1].Value.Trim());
    }
}
