using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// A real wheel-zoom and a real drag-pan gesture against the actual browser, on the demo's
/// zoomable line chart (<c>/charts</c>). bUnit already covers the full gesture matrix (wheel,
/// drag, keyboard, reset) against synthetic event args — this exists to prove the real browser
/// wiring works too: actual event names, <c>preventDefault</c> genuinely stopping page scroll
/// under the wheel, and pointer capture surviving across the pan overlay. Narrow and deliberate,
/// the same role <see cref="AccessibilityE2ETests"/>'s axe-core sweep plays for a11y.
/// </summary>
[Collection("e2e")]
public sealed class ChartZoomE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task Wheel_over_the_zoomable_line_chart_narrows_the_viewBox_and_does_not_scroll_the_page()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", ".dx-chart-zoomable");

        // Measure first: ChartBoxAsync also waits for the chart to be interactive.
        (double x, double y, double width, double height) = await ChartBoxAsync(page);

        ILocator chart = page.Locator(".dx-chart-zoomable").First;
        string? fullViewBox = await chart.GetAttributeAsync("viewBox");

        double scrollBefore = await page.EvaluateAsync<double>("() => window.scrollY");

        await page.Mouse.MoveAsync((float)(x + (width / 2)), (float)(y + (height / 2)));
        await page.Mouse.WheelAsync(0, -300); // zoom in

        // The zoom is applied synchronously in the wheel handler, but Blazor's own render still
        // needs a tick to update the DOM attribute.
        await page.WaitForFunctionAsync(
            "([sel, old]) => document.querySelector(sel).getAttribute('viewBox') !== old",
            new object?[] { ".dx-chart-zoomable", fullViewBox });

        string? zoomedViewBox = await chart.GetAttributeAsync("viewBox");
        Assert.NotEqual(fullViewBox, zoomedViewBox);

        double scrollAfter = await page.EvaluateAsync<double>("() => window.scrollY");
        Assert.Equal(scrollBefore, scrollAfter); // preventDefault actually stopped the page scroll
    }

    [SkippableFact]
    public async Task Dragging_the_zoomed_in_chart_pans_it()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", ".dx-chart-zoomable");

        (double x, double y, double width, double height) = await ChartBoxAsync(page);
        ILocator chart = page.Locator(".dx-chart-zoomable").First;

        // Zoom in first — panning at full zoom-out has nowhere to go (both edges already touch).
        string? beforeZoom = await chart.GetAttributeAsync("viewBox");
        await page.Mouse.MoveAsync((float)(x + (width / 2)), (float)(y + (height / 2)));
        await page.Mouse.WheelAsync(0, -600);

        // Wait for the zoom to have actually landed rather than sleeping for a guess at how long
        // it takes. This was a fixed 200ms, and it is where this test flaked on WebKit: on a
        // loaded runner the render had not finished, so beforePan captured a pre-zoom viewBox and
        // the re-measure below ran mid-layout. The drag then landed outside the plot, nothing
        // panned, and the wait at the end timed out with nothing to explain it — the failure the
        // next comment describes, arriving through the sleep rather than through the coordinates.
        await page.WaitForFunctionAsync(
            "([sel, old]) => document.querySelector(sel)?.getAttribute('viewBox') !== old",
            new object?[] { ".dx-chart-zoomable", beforeZoom });

        string? beforePan = await chart.GetAttributeAsync("viewBox");

        // Re-measure: zooming reveals the caption and the reset button, which changes the
        // document's height and can move the chart. Dragging at the pre-zoom coordinates lands
        // outside the plot, nothing pans, and the wait below times out with nothing to explain it.
        (x, y, width, height) = await ChartBoxAsync(page);
        float centerY = (float)(y + (height / 2));

        // A real drag: down inside the chart, move across (still within the page — the pan
        // overlay is a full-viewport element so this is a realistic gesture), up.
        await page.Mouse.MoveAsync((float)(x + (width * 0.3)), centerY);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)(x + (width * 0.7)), centerY, new MouseMoveOptions { Steps = 5 });
        await page.Mouse.UpAsync();

        await page.WaitForFunctionAsync(
            "([sel, old]) => document.querySelector(sel).getAttribute('viewBox') !== old",
            new object?[] { ".dx-chart-zoomable", beforePan });

        string? afterPan = await chart.GetAttributeAsync("viewBox");
        Assert.NotEqual(beforePan, afterPan);

        // The pan overlay must not linger after pointerup, or it would block clicks on the rest
        // of the page. Its removal is the render after pointerup, so wait for it rather than
        // counting once: a slow WebKit counted it before that render landed (DX-3).
        await Assertions.Expect(page.Locator(".dx-chart-pan-overlay")).ToHaveCountAsync(0);
    }

    [SkippableFact]
    public async Task Tab_leaves_the_zoomable_chart_for_its_legend_and_the_arrows_still_do_not_scroll()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts-multi", ".dx-chart-zoomable");
        await ChartBoxAsync(page);

        // Read at the window, after every listener on the way has had its say.
        await page.EvaluateAsync(
            "() => { window.__dxPrevented = {}; addEventListener('keydown', e => { window.__dxPrevented[e.key] = e.defaultPrevented; }); }");
        ILocator chart = page.Locator(".dx-chart-zoomable[data-dx-interactive]").First;
        await chart.FocusAsync();
        await page.Keyboard.PressAsync("ArrowDown");

        // A static preventDefault on keydown swallowed Tab too, so focus never left the chart and its
        // legend was out of reach (WCAG 2.1.2). DX-6 put the legend after the chart.
        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sensor A" })).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(chart).ToBeFocusedAsync();

        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['ArrowDown'] === true"));
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['Tab'] === false"));
    }

    /// <summary>
    /// Scrolls the zoomable chart into view and returns its box, in one in-page call.
    /// </summary>
    /// <remarks>
    /// <c>/charts</c> is <c>@rendermode InteractiveWebAssembly</c>, so the server-prerendered DOM
    /// is discarded and rebuilt when the WASM runtime finishes its first render.
    /// <c>GotoInteractiveAsync</c> used to return on the prerendered element (it waits for the first
    /// interactive render since DX-5), and a locator captured against it was
    /// detached moments later. Playwright then throws "Element is not attached to the DOM" from
    /// <c>ScrollIntoViewIfNeededAsync</c> rather than re-resolving, which is what made these two
    /// tests fail intermittently on WebKit (the slowest of the three to boot WASM). The chart also
    /// marks itself live one render after that first one, so this still waits for the marker.
    /// <para>
    /// Doing the scroll and the measurement inside a single <c>WaitForFunctionAsync</c> removes
    /// the window entirely: returning <c>null</c> keeps it polling until the element both exists
    /// and has a non-zero box, and there is no "found" state for a re-render to invalidate.
    /// </para>
    /// </remarks>
    private static async Task<(double X, double Y, double Width, double Height)> ChartBoxAsync(IPage page)
    {
        IJSHandle handle = await page.WaitForFunctionAsync(
            """
            () => {
                // Interactive, not merely prerendered: a wheel or drag before hydration does nothing.
                const el = document.querySelector('.dx-chart-zoomable[data-dx-interactive]');
                if (!el) return null;
                // 'nearest' scrolls only when the element is actually out of view, matching what
                // ScrollIntoViewIfNeededAsync did. Centring it every time moves the page for no
                // reason, and a moved page is one more thing that can invalidate a coordinate.
                el.scrollIntoView({ block: 'nearest' });
                const r = el.getBoundingClientRect();
                return r.width > 0 && r.height > 0 ? [r.x, r.y, r.width, r.height] : null;
            }
            """,
            null,
            new PageWaitForFunctionOptions { Timeout = 30_000 });

        double[] box = await handle.JsonValueAsync<double[]>();
        return (box[0], box[1], box[2], box[3]);
    }
}
