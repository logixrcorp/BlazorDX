using Microsoft.Playwright;

namespace BlazorDX.E2E.Tests;

internal static class E2EHelpers
{
    /// <summary>
    /// Navigates to a demo route and waits for the page's first interactive render, so
    /// handlers are wired before a test exercises them.
    /// </summary>
    /// <remarks>
    /// Every route this is used for is <c>@rendermode InteractiveWebAssembly</c> and prerendered.
    /// The ready selector alone matches the server's prerendered copy, and <c>window.DotNet</c>
    /// exists once <c>blazor.web.js</c> has loaded, before the runtime has rendered anything. Both
    /// held while a slow WebKit was still booting, so tests dispatched a dragover, set an upload's
    /// files or clicked a toggle on dead prerendered markup (DX-5: one WebKit job in
    /// four failed, each time a different test).
    /// <para>
    /// The interactive render replaces the prerendered DOM rather than reusing it. So the page is
    /// interactive once the ready element is one the HTML parser did not build. Every parsed
    /// element is recorded at <c>DOMContentLoaded</c>, long before the runtime can render.
    /// </para>
    /// </remarks>
    /// <param name="waitUntil">
    /// Defaults to <see cref="WaitUntilState.NetworkIdle"/>, which most demo pages need:
    /// it's the only signal here that waits for a page's own async setup (fetches,
    /// lazy asset loads) to finish before the ready-selector check, and most pages have
    /// no long-lived connection to prevent it from ever firing.
    /// <para>
    /// Pass <see cref="WaitUntilState.Load"/> for any page that opens a persistent
    /// connection (EventSource/WebSocket) unconditionally as part of its <em>initial</em>
    /// render. <c>networkidle</c> can never fire while that connection is open, so it hangs
    /// until this method's own 60s timeout on every run against such a page, deterministically,
    /// not just flakily. Pages where a long-lived connection only opens later, in response to a
    /// user action, are unaffected and should keep the default.
    /// </para>
    /// </param>
    public static async Task GotoInteractiveAsync(
        this IPage page, string url, string readySelector, WaitUntilState waitUntil = WaitUntilState.NetworkIdle)
    {
        await page.AddInitScriptAsync(
            "document.addEventListener('DOMContentLoaded', () => { window.__dxParsed = new WeakSet(document.querySelectorAll('*')); });");
        await page.GotoAsync(url, new PageGotoOptions { WaitUntil = waitUntil, Timeout = 60_000 });
        await page.WaitForFunctionAsync(
            "(sel) => { const el = document.querySelector(sel); return !!el && !!window.__dxParsed && !window.__dxParsed.has(el); }",
            readySelector,
            new PageWaitForFunctionOptions { Timeout = 60_000 });

        // The client render starts entry animations (a chart mark's 360 ms draw-in); a hover during one scrolled the
        // moving mark to the page's top on a slow runner (#36's WebKit CI). Wait for every finite one to end.
        await page.EvaluateAsync(
            "() => Promise.allSettled(document.getAnimations().filter(a => a.effect?.getComputedTiming().endTime !== Infinity).map(a => a.finished))");
    }
}
