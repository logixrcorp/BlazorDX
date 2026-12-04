using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// <c>/filter-url</c> and its drill-through page <c>/filter-url/orders</c> (DX-22). Only a browser shows
/// the address bar and its history, a reload, the demo's per-page interactive roots sharing one
/// app-level <c>FilterState</c> across an enhanced navigation, and focus staying on the slicer while
/// the URL changes under it.
/// </summary>
[Collection("e2e")]
public sealed class FilterUrlE2ETests(PlaywrightFixture fx)
{
    private const string Item = ".dx-slicer-item input";
    private const string Chips = "() => [...document.querySelectorAll('.dx-filterbar-list .dx-chip-label')].map(e => e.textContent).join('|')";
    private const string Ticked = "() => [...document.querySelectorAll('.dx-slicer-item')].filter(l => l.querySelector('input').checked).map(l => l.textContent).join('|')";

    [SkippableFact]
    public async Task A_tick_replaces_the_url_keeps_focus_and_history_and_a_reload_brings_the_view_back()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/filter-url", Item);
        int history = await page.EvaluateAsync<int>("() => history.length");

        await page.Locator(Item).Nth(0).PressAsync("Space"); // North
        await page.WaitForFunctionAsync("() => location.search === '?filter=Region%3ANorth'");
        Assert.Equal(history, await page.EvaluateAsync<int>("() => history.length"));
        Assert.True(await page.EvaluateAsync<bool>("() => document.activeElement.matches('.dx-slicer-item input')"));

        // The chart shows the selection by more than colour (DX-19): North pressed and outlined, the rest not.
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('.dx-bar-rect')].map(r => r.getAttribute('aria-pressed') + ' ' + r.classList.contains('dx-chart-hl')).join('|') === 'true true|false false|false false|false false'");

        await page.Locator(Item).Nth(2).PressAsync("Space"); // East
        await page.WaitForFunctionAsync("() => location.search === '?filter=Region%3AEast%2CNorth'");

        await page.ReloadAsync(new PageReloadOptions { WaitUntil = WaitUntilState.NetworkIdle });
        await page.WaitForFunctionAsync($"() => ({Ticked})() === 'North|East'");
        Assert.Equal("Region: East, North", await page.EvaluateAsync<string>(Chips));
    }

    [SkippableFact]
    public async Task Drill_through_carries_the_filters_and_both_pages_slicers_and_bookmarks_share_one_state()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/filter-url", Item);

        await page.Locator(Item).Nth(1).PressAsync("Space"); // South
        await page.WaitForFunctionAsync("() => location.search.includes('South')");
        await page.Locator(".dx-filterbookmarks input").FillAsync("South only");
        await page.Locator(".dx-filterbookmarks-save").ClickAsync();

        await page.Locator("a", new PageLocatorOptions { HasText = "East orders" }).ClickAsync();
        await page.WaitForURLAsync("**/filter-url/orders?filter=Region%3AEast");
        await page.WaitForFunctionAsync($"() => ({Ticked})() === 'East'");
        Assert.Equal("Showing 12 of 48 orders.", await page.Locator("p.dx-demo-meta").Nth(1).TextContentAsync());

        await page.Locator(Item).Nth(3).PressAsync("Space"); // West, on the orders page
        await page.WaitForFunctionAsync("() => location.search === '?filter=Region%3AEast%2CWest'");

        // A plain link, no filters in it: the overview shows the shared state, and writes it to its URL.
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Demos", Exact = true }).ClickAsync();
        await page.Locator("nav a[href='/filter-url']").ClickAsync();
        await page.WaitForFunctionAsync("() => location.pathname === '/filter-url' && location.search === '?filter=Region%3AEast%2CWest'");
        await page.WaitForFunctionAsync($"() => ({Ticked})() === 'East|West'");

        await page.Locator(".dx-filterbookmarks-apply", new PageLocatorOptions { HasText = "South only" }).ClickAsync();
        await page.WaitForFunctionAsync("() => location.search === '?filter=Region%3ASouth'");
        Assert.Equal("Region: South", await page.EvaluateAsync<string>(Chips));
    }
}
