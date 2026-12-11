using System.Globalization;
using System.Text.RegularExpressions;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// The sales report (<c>/sales</c>, DX-45): selecting a mark or a slicer's value filters every other
/// visual on all three pages, and undoing it brings the numbers back. The accessibility sweep only
/// sees the first page, so axe runs on the other two here.
/// </summary>
[Collection("e2e")]
public sealed class SalesReportE2ETests(PlaywrightFixture fx)
{
    private const string Revenue = ".dx-kpi-value >> nth=0";

    [SkippableFact]
    public async Task A_selection_filters_every_page_and_clearing_it_brings_the_numbers_back()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/sales", ".dx-kpi-value", WaitUntilState.Load);
            string all = await page.InnerTextAsync(Revenue);

            await page.GetByRole(AriaRole.Checkbox, new() { Name = "West", Exact = true }).ClickAsync();
            await Assertions.Expect(page.Locator(Revenue)).Not.ToHaveTextAsync(all);
            string west = await page.InnerTextAsync(Revenue);

            // West alone has Camping at 3,115.0: a format that drops a zero tenth shows "3,115".
            await OpenAsync(page, "Products");
            await page.WaitForFunctionAsync("""
                () => [...document.querySelectorAll('.dx-grid-row')].filter(r => /^[\d,]+\.\d$/.test(r.children[2].textContent.trim())).length === 9
                """);
            await OpenAsync(page, "Overview");

            await page.Locator("section", new() { HasText = "Revenue by channel" }).Locator("svg rect").First.ClickAsync();
            await Assertions.Expect(page.Locator(Revenue)).Not.ToHaveTextAsync(west);
            await Assertions.Expect(page.Locator(".dx-filterbar .dx-chip")).ToHaveCountAsync(2);
            await Assertions.Expect(page.Locator(Revenue)).ToHaveTextAsync(new Regex(@"^\$[\d.,]+[KM]$"));
            string revenue = await page.InnerTextAsync(Revenue);

            // The pivot grid's grand total, in $K, is the Revenue card's, and the product grid adds up the same rows.
            await OpenAsync(page, "Products");
            await page.WaitForFunctionAsync("""
                () => { const c = [...document.querySelectorAll('.dx-pivot td')].map(t => t.textContent.trim()); return c.length > 1 && c.every(t => /^[\d,]+\.\d$/.test(t)); }
                """);   // every pivot cell, not only the total: West and Stores' Outdoor/Q4 is 802.0
            ILocator totalCell = page.Locator(".dx-pivot-grand");
            await Assertions.Expect(totalCell).ToHaveTextAsync(new Regex(@"^[\d,]+\.\d$"));   // one decimal of $K, once the sums are in
            string total = await totalCell.InnerTextAsync();
            static double K(string s) => double.Parse(s.Trim('$', 'K', 'M').Replace(",", ""), CultureInfo.InvariantCulture) * (s.EndsWith('M') ? 1000 : 1);
            Assert.InRange(K(total), K(revenue) - 50, K(revenue) + 50);   // the card rounds to $0.1M
            await page.WaitForFunctionAsync("""
                total => {
                    const cells = [...document.querySelectorAll('.dx-grid-row')].map(r => r.children[2].textContent.trim());
                    const sum = cells.reduce((a, c) => a + +c.replace(/,/g, ''), 0);
                    // one decimal of $K in every row, adding up to the total within the rows' rounding
                    return cells.length === 9 && cells.every(c => /^[\d,]+\.\d$/.test(c)) && Math.abs(sum - +total.replace(/,/g, '')) <= 0.5;
                }
                """, total);

            await OpenAsync(page, "Overview");
            await page.GetByRole(AriaRole.Button, new() { Name = "Clear all" }).ClickAsync();
            await Assertions.Expect(page.Locator(Revenue)).ToHaveTextAsync(all);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task Climbing_out_of_a_quarter_drops_its_month_filter()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/sales", ".dx-kpi-value", WaitUntilState.Load);
            string all = await page.InnerTextAsync(Revenue);
            await OpenAsync(page, "Regions");
            ILocator drill = page.Locator("section", new() { HasText = "Revenue by quarter and month" });

            // Dispatched, not clicked: a bar's tooltip may lie over the next bar or the breadcrumb.
            await drill.Locator(".dx-bar-rect").Nth(1).DispatchEventAsync("click");   // Q2
            await Assertions.Expect(drill.GetByRole(AriaRole.Button, new() { Name = "2025", Exact = true })).ToBeVisibleAsync();
            await drill.Locator(".dx-bar-rect").First.DispatchEventAsync("click");    // Apr
            await Assertions.Expect(page.Locator(".dx-filterbar .dx-chip")).ToHaveCountAsync(2);

            await drill.GetByRole(AriaRole.Button, new() { Name = "2025", Exact = true }).DispatchEventAsync("click");
            await Assertions.Expect(page.Locator(".dx-filterbar .dx-chip")).ToHaveCountAsync(0);
            await OpenAsync(page, "Overview");
            await Assertions.Expect(page.Locator(Revenue)).ToHaveTextAsync(all);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // On a phone the treemap is wider than its region, which scrolls sideways. A key that makes a cell the region clips
    // active scrolls the region to it, as the browser scrolled to a cell that took focus before DX-20. Scrolled away
    // again, the cell's tooltip hides rather than stay beside the region over nothing. Shift+Tab to the region and Tab
    // back onto the treemap scroll the region to the active cell again, where its tooltip shows.
    [SkippableFact]
    public async Task A_key_or_Tab_back_scrolls_the_region_to_the_active_cell_and_a_clipped_cells_tooltip_hides()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.SetViewportSizeAsync(320, 640);
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/sales", ".dx-kpi-value", WaitUntilState.Load);
            await OpenAsync(page, "Products");
            await page.Mouse.MoveAsync(1, 1);   // off every chart, so no hover tooltip takes over as the region scrolls
            ILocator region = page.Locator(".report-scroll[aria-label='Revenue by product']");
            ILocator treemap = region.Locator("svg[role=application]");
            const string Clipped = """
                () => { const r = document.querySelector(".report-scroll[aria-label='Revenue by product']");
                  const a = r.getBoundingClientRect(), m = r.querySelector("[id$='-p8']").getBoundingClientRect();
                  return m.left >= a.right || m.right <= a.left; }
                """;
            const string Tip = "getComputedStyle(document.querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)')).visibility";
            Assert.True(await page.EvaluateAsync<bool>(Clipped), "The last cell is not clipped by its region before the key.");

            await treemap.FocusAsync();
            await page.Keyboard.PressAsync("End");   // the first key makes the first cell active
            await page.Keyboard.PressAsync("End");
            await Assertions.Expect(treemap).ToHaveAttributeAsync("aria-activedescendant", new Regex("-p8$"));
            await page.WaitForFunctionAsync($"() => !({Clipped})() && document.querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)') && {Tip} === 'visible'");

            await region.EvaluateAsync("r => r.scrollLeft = 0");
            await page.WaitForFunctionAsync($"() => ({Clipped})() && {Tip} === 'hidden'");
            await Assertions.Expect(treemap).ToBeFocusedAsync();

            await page.Keyboard.PressAsync("Shift+Tab");
            await Assertions.Expect(region).ToBeFocusedAsync();
            await Assertions.Expect(page.Locator(".dx-chart-tip")).ToHaveCountAsync(0);
            await page.Keyboard.PressAsync("Tab");
            await Assertions.Expect(treemap).ToBeFocusedAsync();
            await page.WaitForFunctionAsync($"() => !({Clipped})() && document.querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)') && {Tip} === 'visible'");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableTheory]
    [InlineData("Products")]
    [InlineData("Regions")]
    public async Task The_other_pages_have_no_serious_axe_violations(string tab)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/sales", ".dx-kpi-value", WaitUntilState.Load);
            await OpenAsync(page, tab);
            AxeResult result = await page.RunAxe(AccessibilityE2ETests.Wcag22AA);
            Assert.Empty(result.Violations.Where(v => v.Impact is "serious" or "critical").Select(v => $"{v.Id}: {v.Nodes[0].Target}"));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    private static async Task OpenAsync(IPage page, string tab)
    {
        ILocator t = page.GetByRole(AriaRole.Tab, new() { Name = tab, Exact = true });
        await t.ClickAsync();
        await Assertions.Expect(t).ToHaveAttributeAsync("aria-selected", "true");
    }
}
