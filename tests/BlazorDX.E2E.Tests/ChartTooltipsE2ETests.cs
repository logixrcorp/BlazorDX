using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// A chart's tooltip (DX-20) sits next to its mark, not over it, even when what it holds (here a
/// bar and a line chart) renders after it opened; the pointer can move onto it and it stays; Escape
/// closes it wherever focus is; and the arrow keys open it without moving focus, and Tab moves on
/// past it, which holds no tab stop (WCAG 1.4.13, 2.1.1, 2.4.3). Only a browser places the panel
/// and routes the pointer, Tab and Escape.
/// </summary>
[Collection("e2e")]
public sealed class ChartTooltipsE2ETests(PlaywrightFixture fx)
{
    private const string Ready = "svg[role=application]";

    [SkippableFact]
    public async Task A_hovered_bars_tooltip_sits_above_it_and_stays_while_the_pointer_is_on_it()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/chart-tooltips", Ready);
            ILocator bar = page.Locator("svg[role=application] rect.dx-bar-rect").Nth(3);
            ILocator tip = page.Locator(".dx-chart-tip");

            await bar.HoverAsync();
            await Assertions.Expect(tip.Locator("svg[role=img]").First).ToBeVisibleAsync();   // the region's quarters
            await page.WaitForTimeoutAsync(300);   // the inner chart has drawn and the panel has grown
            LocatorBoundingBoxResult t = (await tip.BoundingBoxAsync())!;
            LocatorBoundingBoxResult m = (await bar.BoundingBoxAsync())!;
            Assert.True(t.Y + t.Height <= m.Y, $"The tooltip ({t.Y + t.Height}) runs over its bar ({m.Y}).");

            await page.Mouse.MoveAsync(t.X + (t.Width / 2), t.Y + t.Height - 4, new MouseMoveOptions { Steps = 8 });
            await page.WaitForTimeoutAsync(700);
            await Assertions.Expect(tip).ToContainTextAsync("West");

            await page.Mouse.MoveAsync(5, 5, new MouseMoveOptions { Steps = 4 });
            await Assertions.Expect(tip).ToHaveCountAsync(0);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task Escape_closes_a_hovered_tooltip_with_focus_elsewhere()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            // The page's first tooltip loads the script that hears Escape, on a slow line after the panel is in the
            // page: it may not show before Escape can close it (main's Firefox CI, 2026-12-04).
            await page.RouteAsync("**/dx/overlay.*js", async route =>
            {
                await Task.Delay(1500);
                await route.ContinueAsync();
            });
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/chart-tooltips", Ready);
            ILocator tip = page.Locator(".dx-chart-tip");

            await page.Locator("svg[role=application] rect.dx-bar-rect").Nth(1).HoverAsync();
            await Assertions.Expect(tip).ToBeVisibleAsync();
            Assert.Equal("BODY", await page.EvaluateAsync<string>("() => document.activeElement.tagName"));

            await page.Keyboard.PressAsync("Escape");
            await Assertions.Expect(tip).ToHaveCountAsync(0);
            await page.WaitForTimeoutAsync(500);
            await Assertions.Expect(tip).ToHaveCountAsync(0);   // the pointer is still on the bar: it stays closed
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task The_arrow_keys_open_the_active_marks_tooltip_and_focus_stays_on_the_chart()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/chart-tooltips", Ready);
            ILocator chart = page.Locator(Ready).First;
            ILocator tip = page.Locator(".dx-chart-tip");

            await chart.FocusAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await Assertions.Expect(tip).ToContainTextAsync("North");
            await Assertions.Expect(chart).ToBeFocusedAsync();

            Assert.Equal(0, await tip.Locator("[tabindex='0'], button:not([tabindex='-1'])").CountAsync());   // its months' line chart is an image there

            await page.Keyboard.PressAsync("Tab");
            await Assertions.Expect(tip).ToHaveCountAsync(0);
            Assert.False(await page.EvaluateAsync<bool>("() => document.activeElement === document.body"), "Tab from the chart dropped focus to <body>.");
            await page.Keyboard.PressAsync("Shift+Tab");
            await Assertions.Expect(tip).ToContainTextAsync("North");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // A tooltip never takes focus, so its close must not move it: a control had focus, the pointer opened a
    // bar's tooltip, a click on the page's margin put focus on the body, and the tooltip closed after it.
    [SkippableFact]
    public async Task A_hover_tooltips_close_leaves_focus_and_the_scroll_where_a_page_click_put_them()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/chart-tooltips", Ready);
            // Below the fold, focused without scrolling to it: Firefox scrolled to it after a FocusAsync and a
            // scroll back to the top, so the hover found the bar off screen (#36's Firefox CI, scrollY 223).
            await page.EvaluateAsync("() => document.querySelector('.dx-pie-legend-btn').focus({ preventScroll: true })");
            await page.Locator("svg[role=application] rect.dx-bar-rect").Nth(3).HoverAsync();
            await Assertions.Expect(page.Locator(".dx-chart-tip")).ToBeVisibleAsync();
            await page.WaitForTimeoutAsync(1000);   // the overlay bridge has registered the panel (its first import)

            await page.Mouse.ClickAsync(5, 300);   // the page's margin
            Assert.Equal("BODY", await page.EvaluateAsync<string>("() => document.activeElement.tagName"));
            await Assertions.Expect(page.Locator(".dx-chart-tip")).ToHaveCountAsync(0);
            await page.WaitForTimeoutAsync(500);

            Assert.Equal("BODY", await page.EvaluateAsync<string>("() => document.activeElement.tagName"));
            Assert.Equal(0, await page.EvaluateAsync<double>("() => window.scrollY"));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // WCAG 1.4.13 hoverable: the gap between the pie's "Stores" slice and its tooltip lies over the
    // "Partners" slice; crossing it on the way up must not move the tooltip there.
    [SkippableFact]
    public async Task The_pointer_reaches_a_slices_tooltip_across_the_slice_under_the_gap()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.SetViewportSizeAsync(1280, 900);
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/chart-tooltips", Ready);
            ILocator stores = page.Locator("path.dx-pie-slice").Nth(1);
            ILocator tip = page.Locator(".dx-chart-tip[id^=dx-pie]");   // on its way the pointer may open a bar's
            await stores.ScrollIntoViewIfNeededAsync();
            LocatorBoundingBoxResult s = (await stores.BoundingBoxAsync())!;
            float x = s.X + (s.Width / 2);
            await page.Mouse.MoveAsync(x, s.Y + (s.Height * 0.6f), new MouseMoveOptions { Steps = 4 });
            await Assertions.Expect(tip).ToHaveTextAsync("Stores: 31%");
            await Assertions.Expect(tip).ToBeVisibleAsync();   // hidden until it is placed
            LocatorBoundingBoxResult t = (await tip.BoundingBoxAsync())!;
            string under = await page.EvaluateAsync<string>(
                "([x, y]) => document.elementFromPoint(x, y).getAttribute('aria-label') ?? ''", new double[] { x, t.Y + t.Height + 4 });
            Assert.StartsWith("Partners", under, StringComparison.Ordinal);   // the case this guards

            await page.Mouse.MoveAsync(x, t.Y + (t.Height / 2), new MouseMoveOptions { Steps = 30 });
            await page.WaitForTimeoutAsync(700);

            await Assertions.Expect(tip).ToHaveTextAsync("Stores: 31%");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
