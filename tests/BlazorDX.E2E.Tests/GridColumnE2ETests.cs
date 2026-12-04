using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>DX-36: where a browser puts the grid's numbers. bUnit checks the classes; only a browser applies bidi and layout.</summary>
[Collection("e2e")]
public sealed class GridColumnE2ETests(PlaywrightFixture fx)
{
    [SkippableTheory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public async Task Numbers_and_their_header_line_up_at_the_end_of_the_column(string dir)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}/formatting?dir={dir}", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });

        // How far Revenue's header text and each of its numbers end from the column's end edge, then the left
        // edges of the icon, the minus and the first digit of Growth %'s "▼ -6".
        double[][] at = await page.EvaluateAsync<double[][]>(
            """
            () => {
              const grid = document.querySelector('.dx-grid');
              const column = i => [...grid.querySelectorAll('.dx-grid-row')].map(r => r.children[i]);
              const box = (node, from, to) => { const r = document.createRange(); r.setStart(node, from); r.setEnd(node, to); return r.getBoundingClientRect(); };
              const text = c => [...(c.querySelector('.dx-grid-th-label') ?? c).childNodes].filter(n => n.nodeType === 3 && n.data.trim()).at(-1);
              const gaps = [grid.querySelectorAll('.dx-grid-th')[1], ...column(1)].map(c => { const t = box(text(c), 0, text(c).length), e = c.getBoundingClientRect();
                return getComputedStyle(c).direction === 'rtl' ? t.left - e.left : e.right - t.right; });
              const minus = column(3).find(c => text(c).data.startsWith('-'));
              return [gaps, [minus.querySelector('.dx-cf-icon').getBoundingClientRect().left, box(text(minus), 0, 1).left, box(text(minus), 1, 2).left]];
            }
            """);

        Assert.All(at[0], gap => Assert.InRange(gap, 10, 14));   // the cells' 12px of padding
        Assert.True(at[1][0] < at[1][1] && at[1][1] < at[1][2], string.Join(" < ", at[1]));
    }

    [SkippableFact]
    public async Task Pinned_cells_scroll_under_the_header_and_the_footer()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/grid", ".dx-grid");

        // What a click on the pinned ID column would hit at the header and at the footer.
        string hit = await page.EvaluateAsync<string>(
            """
            async () => {
              const grid = document.querySelector('.dx-grid-pinnable');
              grid.scrollIntoView({ block: 'center' });
              grid.scrollTop = 1015;
              await new Promise(r => setTimeout(r, 500));
              const x = grid.querySelector('.dx-grid-th.dx-grid-pinned').getBoundingClientRect().left + 20;
              return ['.dx-grid-header', '.dx-grid-footer'].map(part => {
                const box = grid.querySelector(part).getBoundingClientRect();
                return !!document.elementFromPoint(x, box.top + box.height / 2).closest(part);
              }).join();
            }
            """);

        Assert.Equal("true,true", hit);
    }

    // A grid removes a row that scrolls out of view, and the focused control in it. The dialog around it keeps focus
    // then, without scrolling back (DX-37). No demo has a grid in a dialog, so one is made of the grid's parent.
    [SkippableFact]
    public async Task A_grid_in_a_dialog_scrolls_past_the_row_that_has_focus()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/grid", ".dx-grid");

        string[] state = await page.EvaluateAsync<string[]>(
            """
            async () => {
              const { open } = await import('/_content/BlazorDX.Interop/dx/overlay.js');
              const grid = document.querySelector('.dx-grid');
              grid.parentElement.id = 'modal';
              open('modal', '', true, false, false, false, () => {});
              grid.querySelectorAll('.dx-grid-row .dx-grid-select')[2].focus();
              for (let i = 0; i < 12; i++) {
                grid.scrollTop += 100;
                await new Promise(r => setTimeout(r, 200));
              }
              return [document.activeElement.id, grid.scrollTop > 1000 ? 'down' : 'back at ' + grid.scrollTop];
            }
            """);

        Assert.Equal(["modal", "down"], state);
    }
}
