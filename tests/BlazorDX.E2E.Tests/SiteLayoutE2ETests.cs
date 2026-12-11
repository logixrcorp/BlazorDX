using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>The demo site's own pages fit their text (DX-35).</summary>
[Collection("e2e")]
public sealed class SiteLayoutE2ETests(PlaywrightFixture fx)
{
    private const string Fits = "e => e.scrollWidth <= e.clientWidth";
    private const string NoSidewaysScroll = $"all('html').every({Fits})";

    [SkippableTheory]
    // The home page's grid is a picture nobody can scroll.
    [InlineData("/", 320, $"all('.dx-intro :is(.dx-grid-row, .dx-grid-th-label)').every({Fits})")]
    // ContentVault's documents: only the pinned names may be cut.
    [InlineData("/ecm", 1280, $"all('.dx-grid-row').length > 5 && all('.dx-grid-th-label, .dx-grid-cell:not(.dx-grid-pinned)').every({Fits})")]
    // Its folders are a tree in the column beside the grid, and a plain row of names on a phone.
    [InlineData("/ecm", 1280, "distinct('.app-folders button', e => getComputedStyle(e).paddingInlineStart) === 2")]
    [InlineData("/ecm", 390, "distinct('.app-folders button', e => getComputedStyle(e).paddingInlineStart) === 1")]
    [InlineData("/privacy", 1440, "distinct('.dx-section :is(p, li)', e => Math.round(e.getBoundingClientRect().right)) === 1")]
    // A message's labels: the click does nothing until WebAssembly has started, and then this is asked again.
    [InlineData("/mail", 1280, "(all('.app-messages strong').find(e => e.textContent === 'Q3 planning notes').click(), / Work Planning\\s*$/.test(all('[aria-label=\"Reading pane\"] p')[0].textContent))")]
    // Narrow screens (DX-37): tabs and toolbars wrap.
    [InlineData("/barcodes", 320, NoSidewaysScroll)]
    [InlineData("/charts", 320, NoSidewaysScroll)]
    [InlineData("/layout", 320, NoSidewaysScroll)]
    [InlineData("/hr/employee/1", 320, NoSidewaysScroll)]
    [InlineData("/sales", 320, NoSidewaysScroll)]
    [InlineData("/scheduler", 320, $"all('.dx-sched-view').length === 3 && all('.dx-sched-views, .dx-sched-view').every({Fits})")]
    [InlineData("/grid", 320, "all('.dx-grid-toolbar > *').length > 3 && all('.dx-grid-toolbar > *').every(e => e.getBoundingClientRect().left >= 0)")]
    [InlineData("/pivot", 320, $"all('.dx-pivot-tools').length > 0 && all('.dx-pivot-tools').every({Fits})")]
    [InlineData("/docviewer", 320, $"all('.dx-docview-toolbar').length > 1 && all('.dx-docview-toolbar').every({Fits})")]
    // A tree grid's numbers end under the end of their heading (DX-36).
    [InlineData("/hr/org", 1280, "distinct('.dx-grid-end > .dx-grid-th-label, .dx-grid-cell.dx-grid-end', e => { const r = document.createRange(); r.selectNodeContents(e); return Math.round(r.getBoundingClientRect().right); }) === 1")]
    // On a phone a grid scrolls sideways to its last column, its headings with it.
    [InlineData("/formatting", 390, "(all('.dx-grid')[0].scrollLeft = 999, getComputedStyle(all('.dx-grid')[0]).overflowX === 'auto' && distinct('.dx-grid-th:last-child, .dx-grid-row > :last-child', e => Math.round(e.getBoundingClientRect().right)) === 1 && all('.dx-grid-row > :last-child')[0].getBoundingClientRect().right < 390)")]
    // The server and a reader anywhere write an order's date alike, so it does not change as the page starts.
    [InlineData("/slicers", 1280, "all('.dx-grid-row')[0]?.children[1].textContent === '2026-01-02'")]
    // The file manager's icons take the text's colour, which Windows contrast themes replace (DX-37).
    [InlineData("/files", 1280, "distinct('.dx-fm-name, .dx-fm-name > svg', e => getComputedStyle(e).color) === 1")]
    public async Task The_page_fits(string route, int width, string condition)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.SetViewportSizeAsync(width, 800);
            await page.GotoAsync(fx.BaseUrl + route, new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });
            await page.WaitForFunctionAsync($$"""
                () => {
                    const all = s => [...document.querySelectorAll(s)];
                    const distinct = (s, f) => new Set(all(s).map(f)).size;
                    return {{condition}};
                }
                """, null, new PageWaitForFunctionOptions { Timeout = 60_000 });
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
