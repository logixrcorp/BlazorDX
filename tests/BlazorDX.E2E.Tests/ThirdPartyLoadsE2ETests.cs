using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// Google Fonts serve only the editorial typefaces, so only the Insights pages, the one place
/// <c>.dx-editorial</c> renders, ask for them, and htmx loads only on its 3 pages (DX-30, and what
/// /privacy says).
/// </summary>
[Collection("e2e")]
public sealed class ThirdPartyLoadsE2ETests(PlaywrightFixture fx)
{
    [SkippableTheory]
    [InlineData("/", false)]
    [InlineData("/privacy", false)]
    [InlineData("/insights", true)]
    [InlineData("/insights/blog", true)]
    public async Task Google_Fonts_load_only_on_the_Insights_pages(string route, bool loads)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}{route}", new PageGotoOptions { Timeout = 60_000 });

        int links = await page.Locator("link[href^='https://fonts.googleapis.com/css2']").CountAsync();
        Assert.Equal(loads ? 1 : 0, links);
    }

    /// <summary>
    /// The htmx script has to reach the served head, with its integrity hash: a page shows only one
    /// HeadContent, so a second one beside PageMeta's was dropped and htmx loaded nowhere.
    /// </summary>
    [SkippableFact]
    public async Task The_served_head_loads_htmx_on_its_3_pages_and_no_other_swept_page()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        using HttpClient http = new();
        MethodInfo sweep = typeof(AccessibilityE2ETests).GetMethod(nameof(AccessibilityE2ETests.Page_has_no_serious_axe_violations))!;
        List<string> wrong = [];
        foreach (string route in sweep.GetCustomAttributes<InlineDataAttribute>().SelectMany(a => a.GetData(sweep)).Select(row => (string)row[0]))
        {
            string head = (await http.GetStringAsync(new Uri(fx.BaseUrl + route))).Split("</head>")[0];
            int scripts = Regex.Matches(head, "<script src=\"https://unpkg\\.com/htmx\\.org@[0-9.]+\" integrity=\"sha384-[A-Za-z0-9+/=]+\" crossorigin=\"anonymous\"></script>").Count;
            if (scripts != (route.Split('?')[0] is "/htmx" or "/htmx/doc" or "/reports" ? 1 : 0))
            {
                wrong.Add($"{route}: {scripts}");
            }
        }

        Assert.Empty(wrong);
    }

    /// <summary>
    /// Blazor's enhanced navigation runs no script the next page adds, so the pages that load htmx
    /// answer it without "blazor-enhanced-nav: allow" and Blazor loads them in full. Every other swept
    /// page keeps enhanced navigation.
    /// </summary>
    [SkippableFact]
    public async Task Only_the_htmx_pages_refuse_enhanced_navigation()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        using HttpClient http = new();
        MethodInfo sweep = typeof(AccessibilityE2ETests).GetMethod(nameof(AccessibilityE2ETests.Page_has_no_serious_axe_violations))!;
        List<string> wrong = [];
        foreach (string route in sweep.GetCustomAttributes<InlineDataAttribute>().SelectMany(a => a.GetData(sweep)).Select(row => (string)row[0]))
        {
            using HttpRequestMessage request = new(HttpMethod.Get, new Uri(fx.BaseUrl + route));
            request.Headers.TryAddWithoutValidation("Accept", "text/html; blazor-enhanced-nav=on");
            using HttpResponseMessage response = await http.SendAsync(request);
            bool htmx = (await response.Content.ReadAsStringAsync()).Split("</head>")[0].Contains("https://unpkg.com/htmx.org@", StringComparison.Ordinal);
            bool allowed = response.Headers.TryGetValues("blazor-enhanced-nav", out IEnumerable<string>? values) && values.Contains("allow");
            if (allowed == htmx)
            {
                wrong.Add($"{route}: htmx {htmx}, enhanced navigation allowed {allowed}");
            }
        }

        Assert.Empty(wrong);
    }

    // The home page's component index links to /reports; htmx has to run there however the visitor arrives.
    [SkippableFact]
    public async Task Following_the_home_page_link_to_reports_runs_htmx()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoAsync($"{fx.BaseUrl}/", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });
            await page.WaitForFunctionAsync("() => !!window.Blazor", null, new PageWaitForFunctionOptions { Timeout = 60_000 });

            await page.Locator(".dx-index a[href='/reports']").ClickAsync();
            await page.WaitForFunctionAsync(
                "() => location.pathname === '/reports' && !!window.htmx", null, new PageWaitForFunctionOptions { Timeout = 30_000 });
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    /// <summary>
    /// /privacy says Cloudflare Web Analytics counts visits, so the CSP has to let its beacon run.
    /// Cloudflare adds the script tag at its edge, so the test adds it here, and a route answers
    /// for the beacon's host, so nothing is fetched from Cloudflare.
    /// </summary>
    [SkippableFact]
    public async Task The_CSP_lets_the_Cloudflare_Web_Analytics_beacon_load()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.RouteAsync("https://static.cloudflareinsights.com/**", route => route.FulfillAsync(
                new RouteFulfillOptions { ContentType = "text/javascript", Body = "window.dxBeacon = true;" }));
            await page.GotoAsync($"{fx.BaseUrl}/privacy", new PageGotoOptions { Timeout = 60_000 });

            string result = await page.EvaluateAsync<string>("""
                () => new Promise(done => {
                    const s = document.createElement("script");
                    s.src = "https://static.cloudflareinsights.com/beacon.min.js/v1";
                    s.onload = () => done(window.dxBeacon === true ? "ran" : "loaded, did not run");
                    s.onerror = () => done("blocked");
                    document.head.appendChild(s);
                })
                """);
            Assert.Equal("ran", result);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
