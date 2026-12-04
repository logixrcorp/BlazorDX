using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// Broad smoke tests: the showcase loads and key interactive routes hydrate without
/// throwing console errors — a cheap guard against a whole page being dead on arrival.
/// </summary>
[Collection("e2e")]
public sealed class SmokeE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task Home_renders_the_hero_and_catalog()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}/", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });

        Assert.StartsWith("Headless Blazor components", await page.Locator("h1").First.TextContentAsync(), StringComparison.Ordinal);
        Assert.True(await page.Locator("#data-grids a[href='/docs/datagrid']").IsVisibleAsync());

        // One measure, one hue, and the accent radios recolour it (DX-35).
        const string Fills = "() => [...new Set([...document.querySelectorAll('.dx-bar-rect')].map(b => getComputedStyle(b).fill))].join()";
        Assert.Equal("rgb(31, 92, 69)", await page.EvaluateAsync<string>(Fills));
        await page.Locator("#accent-blue").CheckAsync();
        Assert.Equal("rgb(29, 79, 145)", await page.EvaluateAsync<string>(Fills));
    }

    [SkippableFact]
    public async Task Grid_intro_reads_the_same_before_and_after_hydration()
    {
        // It used to name the compute backend: "Managed C#" prerendered, "Rust (WebAssembly)" in the browser.
        // The longer text made it the page's largest paragraph after hydration, which moved desktop LCP to then.
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.AddInitScriptAsync(
            "document.addEventListener('DOMContentLoaded', () => { window.__dxIntro = document.querySelector('main p.dx-demo-meta').textContent; });");

        await page.GotoInteractiveAsync($"{fx.BaseUrl}/grid", "main p.dx-demo-meta");

        static string Normalize(string? s) => string.Join(' ', (s ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        string prerendered = Normalize(await page.EvaluateAsync<string>("() => window.__dxIntro"));
        Assert.NotEmpty(prerendered);
        Assert.Equal(prerendered, Normalize(await page.Locator("main p.dx-demo-meta").First.TextContentAsync()));
    }

    [SkippableTheory]
    [InlineData("/grid")]
    [InlineData("/imageeditor")]
    [InlineData("/docviewer")]
    [InlineData("/keyboard")]
    public async Task Interactive_route_hydrates_without_console_errors(string route)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);

        // The Mono WASM runtime occasionally fails to initialize on a CI runner — a fatal,
        // route-independent flake whose console output is the runtime's own startup crash
        // (mono_wasm_load_runtime / StartupHookProvider), not anything the page did. Retry
        // such loads on a fresh page; a persistent or APP-level console error still fails.
        const int maxAttempts = 3;
        List<string> errors = [];

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            IPage page = await fx.NewPageAsync();
            errors = [];
            page.Console += (_, msg) =>
            {
                if (msg.Type == "error")
                {
                    errors.Add(msg.Text);
                }
            };

            await page.GotoAsync($"{fx.BaseUrl}{route}", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });
            try
            {
                await page.WaitForFunctionAsync("() => !!window.DotNet", null, new PageWaitForFunctionOptions { Timeout = 60_000 });
            }
            catch (PlaywrightException)
            {
                // window.DotNet never appeared (timeout/closed) — treat as a transient load
                // failure and let the console-error check below decide whether to retry.
            }

            if (errors.Count == 0)
            {
                return; // hydrated cleanly
            }

            // A real application error (not the WASM runtime failing to boot) fails immediately.
            if (!errors.TrueForAll(IsTransientRuntimeLoadFailure))
            {
                break;
            }

            await page.CloseAsync();
        }

        Assert.True(errors.Count == 0, $"Console errors on {route} after retries: {string.Join(" | ", errors)}");
    }

    /// <summary>
    /// A page with WebAssembly components preloads the runtime, an enhanced navigation's response has
    /// no preload link, and Blazor's DOM merge turned the preload into the stylesheet link after it: for
    /// a moment a stylesheet pointed at dotnet.js, and the first link followed from such a page logged
    /// "Refused to apply style" (DX-30).
    /// </summary>
    [SkippableFact]
    public async Task An_enhanced_navigation_loads_no_script_as_a_stylesheet()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            List<string> errors = [];
            page.Console += (_, msg) =>
            {
                if (msg.Type == "error")
                {
                    errors.Add(msg.Text);
                }
            };
            await page.GotoAsync($"{fx.BaseUrl}/docs", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });
            await page.WaitForFunctionAsync("() => !!window.Blazor", null, new PageWaitForFunctionOptions { Timeout = 60_000 });
            await page.EvaluateAsync("() => { window.__dxSameDocument = true; }");

            Assert.Equal(1, await page.Locator("link[rel=preload][href*='_framework/dotnet.']").CountAsync());
            // Clicked in one step: hydration replaces the sidebar, and on a slow runner it lands between a mouse press and its release.
            await page.EvaluateAsync("() => document.querySelector(\".dx-docs-nav a[href='/docs/guide/theming']\").click()");
            await Assertions.Expect(page.Locator("h1")).ToHaveTextAsync("Theming", new() { Timeout = 30_000 });

            Assert.True(await page.EvaluateAsync<bool>("() => window.__dxSameDocument === true"), "the link loaded a new document, so no enhanced navigation was tested");
            Assert.DoesNotContain(errors, e => e.Contains("Refused to apply style", StringComparison.Ordinal));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // The signature of a Mono WASM runtime that failed to initialize (vs. an app error).
    private static bool IsTransientRuntimeLoadFailure(string message) =>
        message.Contains("mono_wasm_load_runtime", StringComparison.OrdinalIgnoreCase)
        || message.Contains("StartupHookProvider", StringComparison.OrdinalIgnoreCase)
        || message.Contains("ProcessStartupHooks", StringComparison.OrdinalIgnoreCase)
        || message.Contains("FATAL UNHANDLED EXCEPTION", StringComparison.OrdinalIgnoreCase);
}
