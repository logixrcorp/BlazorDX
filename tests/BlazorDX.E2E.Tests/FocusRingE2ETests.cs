using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DX-44: a chart's active mark and a tree table's active row are ringed for the keyboard only, as
/// <c>:focus-visible</c> is: not before anyone focuses them, not after a mouse click, and again at the next
/// arrow key (WCAG 2.4.7), which Firefox's own <c>:focus-visible</c> misses. Only a browser draws focus.
/// </summary>
[Collection("e2e")]
public sealed class FocusRingE2ETests(PlaywrightFixture fx)
{
    [SkippableTheory]
    [InlineData("/charts-stacked", "svg[role=application] rect.dx-bar-rect", ".dx-chart-mark-active")]
    [InlineData("/pivot", ".dx-pivot[role=treegrid] tbody td", ".dx-grid-row-active")]
    [InlineData("/tree", ".dx-tree-grid .dx-grid-cell + .dx-grid-cell", ".dx-grid-row-active")]
    [InlineData("/maps", "path.dx-map-region", null)]   // its focused region keeps its outline: the status line names it
    public async Task A_mouse_click_draws_no_focus_ring_and_the_next_arrow_key_does(string route, string mark, string? active)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}", mark);
            if (active is ".dx-grid-row-active")
            {
                await Assertions.Expect(page.Locator(active).First).ToHaveCSSAsync("outline-style", "none");
            }

            await page.Locator(mark).Nth(3).ClickAsync();
            await Assertions.Expect(page.Locator("[data-dx-nav-keys]:focus, [role=treegrid]:focus")).ToHaveCSSAsync("outline-style", "none");
            if (active is null)
            {
                return;
            }

            await Assertions.Expect(page.Locator(active)).ToHaveCSSAsync("outline-style", "none");
            await page.Keyboard.PressAsync("ArrowDown");
            await Assertions.Expect(page.Locator(active)).ToHaveCSSAsync("outline-style", "solid");

            await page.Keyboard.PressAsync("Tab");
            await Assertions.Expect(page.Locator(active)).ToHaveCSSAsync("outline-style", "none");
            // Not Shift+Tab: after a click, WebKit's goes to a button inside the grid.
            await page.Locator("[data-dx-nav-keys], [role=treegrid]").Filter(new() { Has = page.Locator(active) }).First.FocusAsync();
            await Assertions.Expect(page.Locator(active)).ToHaveCSSAsync("outline-style", "solid");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // DX-20: after a click, Ctrl+H makes the first mark active and rings it, though no browser turns :focus-visible on
    // for a Ctrl key. Ctrl alone, the start of a Ctrl+click, rings nothing.
    [SkippableFact]
    public async Task Ctrl_H_after_a_click_rings_the_mark_it_makes_active()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            const string Bars = "svg[role=application][aria-label='Bar chart with 5 categories']";
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", Bars);
            ILocator chart = page.Locator(Bars).First;
            await chart.ClickAsync(new() { Position = new() { X = 2, Y = 2 } });   // a corner, on no bar
            await Assertions.Expect(chart).ToBeFocusedAsync();

            await page.Keyboard.PressAsync("Control");
            Assert.False(await chart.EvaluateAsync<bool>("e => e.hasAttribute('data-dx-keys')"));
            await page.Keyboard.PressAsync("Control+h");
            await Assertions.Expect(chart.Locator(".dx-chart-mark-active")).ToHaveCSSAsync("outline-style", "solid");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // Its active cell is the one a click chose, so its ring stays after the click, but a grid nobody is in shows none.
    [SkippableFact]
    public async Task A_data_grid_rings_its_active_cell_only_while_focus_is_in_it()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/grid", ".dx-grid-cell-active");
            ILocator cell = page.Locator(".dx-grid-cell-active");
            await Assertions.Expect(cell).ToHaveCSSAsync("outline-style", "none");
            await page.Locator(".dx-grid[tabindex='0']").FocusAsync();
            await Assertions.Expect(cell).ToHaveCSSAsync("outline-style", "solid");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
