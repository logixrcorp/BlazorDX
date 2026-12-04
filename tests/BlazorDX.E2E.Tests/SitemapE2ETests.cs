using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// /sitemap.xml, the status codes and HEAD (DX-27). The sitemap lists the pages the
/// accessibility sweep visits and the docs pages the catalog names, each answering 200, and a page it
/// links that is not listed is noindex or not a 200. An unknown slug or id answers 404, and HEAD
/// answers like GET.
/// </summary>
[Collection("e2e")]
public sealed class SitemapE2ETests(PlaywrightFixture fx)
{
    private const string Origin = "https://blazordx.com";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    // The sweep opens record 1; the sitemap lists every sample record and employee.
    private static readonly Regex SampleRecord = new(@"^/(app/record|hr/employee)/\d+$");

    [SkippableFact]
    public async Task Sitemap_lists_the_swept_pages_and_the_docs_pages_and_nothing_else()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        List<string> listed = await ListedPathsAsync();
        HashSet<string> paths = [.. listed];
        Assert.Equal(listed.Count, paths.Count);

        // /audit, the screen-reader audit kit, is swept but noindex.
        HashSet<string> swept = [.. typeof(AccessibilityE2ETests)
            .GetMethod(nameof(AccessibilityE2ETests.Page_has_no_serious_axe_violations))!
            .GetCustomAttributes<InlineDataAttribute>()
            .Select(a => ((string)a.GetData(null!).Single()[0]).Split('?')[0])
            .Where(route => route != "/audit")];

        // The docs sidebar links every guide and every catalog entry.
        string docs = await Http.GetStringAsync($"{fx.BaseUrl}/docs");
        HashSet<string> docPages = [.. Regex.Matches(docs, "href=\"(/docs/[^\"#?]+)\"").Select(m => m.Groups[1].Value)];
        Assert.True(docPages.Count > 100, $"only {docPages.Count} docs links on /docs");

        Assert.Empty(swept.Except(paths));
        Assert.Empty(docPages.Except(paths));
        Assert.DoesNotContain(paths.Except(swept).Except(docPages), p => !SampleRecord.IsMatch(p));
    }

    // "Every canonical page" from the other side: a page a listed page links to is listed too, or it
    // keeps itself out of the index (noindex, not a 200, or not HTML).
    [SkippableFact]
    public async Task Every_listed_page_answers_200_and_is_indexable_and_links_no_unlisted_indexable_page()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        List<string> failures = [];
        List<string> listed = await ListedPathsAsync();
        HashSet<string> linked = [];
        foreach (string path in listed)
        {
            (HttpStatusCode status, _, bool noindex, string body) = await GetAsync(path);
            if (status != HttpStatusCode.OK || noindex)
            {
                failures.Add($"{path}: {(int)status}");
            }

            linked.UnionWith(Regex.Matches(body, "<a\\s[^>]*?href=\"(/(?!/)[^\"#?]*)").Select(m => m.Groups[1].Value));

            // A docs page's live demo is a listed page, never an empty noindex one such as /insights (DX-31).
            failures.AddRange(Regex.Matches(body, "href=\"([^\"]*)\">Open live demo")
                .Where(m => !listed.Contains(m.Groups[1].Value))
                .Select(m => $"{path}: its live demo {m.Groups[1].Value} is not in the sitemap"));
        }

        foreach (string path in linked.Except(listed))
        {
            (HttpStatusCode status, bool html, bool noindex, _) = await GetAsync(path);
            if (status == HttpStatusCode.OK && html && !noindex)
            {
                failures.Add($"{path}: linked and indexable, but not in the sitemap");
            }
        }

        Assert.Empty(failures);
    }

    [SkippableTheory]
    [InlineData("/docs/not-a-component")]
    [InlineData("/docs/guide/nope")]
    [InlineData("/app/record/999999")]
    [InlineData("/app/records/nope")]
    [InlineData("/hr/employee/999999")]
    [InlineData("/insights/blog/nope")]
    [InlineData("/insights/whitepapers/nope")]
    public async Task An_unknown_slug_or_id_answers_404(string route)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        using HttpResponseMessage get = await Http.GetAsync($"{fx.BaseUrl}{route}");
        using HttpResponseMessage head = await Http.SendAsync(new HttpRequestMessage(HttpMethod.Head, $"{fx.BaseUrl}{route}"));

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, head.StatusCode);
    }

    [SkippableTheory]
    [InlineData("/")]
    [InlineData("/docs/dialog")]
    [InlineData("/app/record/1")]
    [InlineData("/sitemap.xml")]
    public async Task Head_answers_like_get_without_a_body(string route)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        using HttpResponseMessage get = await Http.GetAsync($"{fx.BaseUrl}{route}");
        using HttpResponseMessage head = await Http.SendAsync(new HttpRequestMessage(HttpMethod.Head, $"{fx.BaseUrl}{route}"));

        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(get.Content.Headers.ContentType?.MediaType, head.Content.Headers.ContentType?.MediaType);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync());
    }

    // The server does not know a record created in the browser, so its page must still open
    // when the app navigates to it, while a direct request for an unknown id gets the 404 above.
    [SkippableFact]
    public async Task A_record_created_in_the_browser_opens()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/app/new", "button[type=submit]");
            await page.GetByLabel("Short description").FillAsync("Printer on floor 3 is offline");
            await page.GetByLabel("Description", new PageGetByLabelOptions { Exact = true }).FillAsync("It shows a paper jam with no paper in it.");
            await page.GetByLabel("Requester").FillAsync("Ana Vidal");
            await page.Locator("button[type=submit]").ClickAsync();

            await page.WaitForURLAsync(new Regex(@"/app/record/\d+$"), new PageWaitForURLOptions { Timeout = 30_000 });
            await Assertions.Expect(page.Locator("h1")).ToContainTextAsync("Printer on floor 3 is offline", new() { Timeout = 30_000 });
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    private async Task<(HttpStatusCode Status, bool Html, bool NoIndex, string Body)> GetAsync(string path)
    {
        using HttpResponseMessage res = await Http.GetAsync($"{fx.BaseUrl}{path}");
        string body = await res.Content.ReadAsStringAsync();
        return (res.StatusCode, res.Content.Headers.ContentType?.MediaType == "text/html", Regex.IsMatch(body.Split("</head>")[0], "<meta[^>]+noindex"), body);
    }

    private async Task<List<string>> ListedPathsAsync()
    {
        using HttpResponseMessage res = await Http.GetAsync($"{fx.BaseUrl}/sitemap.xml");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("application/xml", res.Content.Headers.ContentType?.MediaType);

        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        List<string> urls = [.. XDocument.Parse(await res.Content.ReadAsStringAsync()).Descendants(ns + "loc").Select(l => l.Value)];
        Assert.All(urls, url => Assert.Matches($"^{Regex.Escape(Origin)}/[^?#]*$", url));
        return [.. urls.Select(url => url[Origin.Length..])];
    }
}
