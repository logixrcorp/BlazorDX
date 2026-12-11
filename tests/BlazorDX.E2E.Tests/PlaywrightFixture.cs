using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// Shared Playwright browser for the E2E suite. Reads the target from
/// <c>BLAZORDX_BASEURL</c> (default <c>http://localhost:5296</c>) and the browser
/// engine from <c>BLAZORDX_BROWSER</c> (<c>chromium</c> | <c>firefox</c> | <c>webkit</c>).
/// If the server is unreachable or the browser binaries are missing, <see cref="Ready"/>
/// is false and tests skip with <see cref="SkipReason"/> rather than failing, except under
/// <c>CI=true</c> (<see cref="FailWhenNotReady"/>), where every test fails.
/// </summary>
public sealed class PlaywrightFixture : IAsyncLifetime
{
    public string BaseUrl { get; init; } =
        Environment.GetEnvironmentVariable("BLAZORDX_BASEURL")?.TrimEnd('/') ?? "http://localhost:5296";

    /// <summary>The engine under test (<c>chromium</c> | <c>firefox</c> | <c>webkit</c>),
    /// from <c>BLAZORDX_BROWSER</c>. Lets a test skip itself on an engine with a known
    /// platform limitation.</summary>
    public string BrowserName { get; } =
        (Environment.GetEnvironmentVariable("BLAZORDX_BROWSER") ?? "chromium").ToLowerInvariant();

    public bool Ready { get; private set; }
    public string SkipReason { get; private set; } = "E2E disabled";

    /// <summary>
    /// True under <c>CI=true</c>, which GitHub and Gitea Actions set: there a fixture that is not
    /// <see cref="Ready"/> fails every test rather than skip it, so a run that tested nothing is red.
    /// </summary>
    internal bool FailWhenNotReady { get; init; } =
        bool.TryParse(Environment.GetEnvironmentVariable("CI"), out bool ci) && ci;

    private IPlaywright? playwright;
    private IBrowser? browser;

    public async Task InitializeAsync()
    {
        await LaunchAsync();
        if (!Ready && FailWhenNotReady)
        {
            throw new InvalidOperationException($"CI=true, so the E2E suite fails rather than skip: {SkipReason}");
        }
    }

    private async Task LaunchAsync()
    {
        if (!await ServerIsReachableAsync())
        {
            SkipReason = $"No demo server reachable at {BaseUrl}. " +
                "Start it (e.g. `dotnet run --project samples/BlazorDX.Demo/BlazorDX.Demo`) and re-run.";
            return;
        }

        try
        {
            playwright = await Playwright.CreateAsync();
            IBrowserType engine = BrowserName switch
            {
                "firefox" => playwright.Firefox,
                "webkit" => playwright.Webkit,
                _ => playwright.Chromium,
            };
            browser = await engine.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
            Ready = true;
        }
        catch (Exception ex)
        {
            // Most commonly: browsers not installed (run `playwright.ps1 install`).
            SkipReason = $"Playwright could not launch a browser: {ex.Message}";
        }
    }

    /// <summary>
    /// Opens a fresh, isolated page (its own browser context). Close it with <see cref="CloseAsync"/>
    /// when the test is finished with it; the next tests' calls close what it leaves open.
    /// </summary>
    public async Task<IPage> NewPageAsync()
    {
        // ponytail: tests run one at a time and none holds more than 3 pages, so an older context is one a
        // finished test left open (WebKit needed over 14 GB for them); raise this for a test that holds more.
        foreach (IBrowserContext left in browser!.Contexts.SkipLast(2).ToList())
        {
            await left.CloseAsync();
        }

        IBrowserContext context = await browser.NewContextAsync();
        return await context.NewPageAsync();
    }

    /// <summary>Disposes the page's whole context, which is what frees the browser's memory.</summary>
    /// <remarks>
    /// Every <see cref="NewPageAsync"/> call spins up a separate context and nothing released
    /// them: they stayed alive until the fixture was torn down at the end of the run. That was
    /// invisible while the accessibility sweep visited 22 routes. At 58 it was not — the WebKit
    /// job died repeatedly with "the runner has received a shutdown signal", which is what an
    /// out-of-memory kill looks like from inside Actions, while Chromium and Firefox (leaner per
    /// context) finished normally.
    /// </remarks>
    public static async Task CloseAsync(IPage page) => await page.Context.CloseAsync();

    private async Task<bool> ServerIsReachableAsync()
    {
        try
        {
            using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(3) };
            HttpResponseMessage res = await http.GetAsync(BaseUrl);
            return res.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task DisposeAsync()
    {
        if (browser is not null)
        {
            await browser.DisposeAsync();
        }

        playwright?.Dispose();
    }
}

/// <summary>Binds all E2E test classes to one shared browser instance.</summary>
[CollectionDefinition("e2e")]
public sealed class PlaywrightCollection : ICollectionFixture<PlaywrightFixture>;
