using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DX-16: Tab and Shift+Tab leave DxScheduler and DxSpreadsheetViewer (WCAG 2.1.2), their
/// navigation keys still do not scroll the page, and Space selects a chart mark without scrolling, while a chart
/// leaves the page every key it does not use (DX-20).
/// A static <c>@onkeydown:preventDefault</c> cancelled every key; bUnit sees only the markup, so
/// only a browser shows that <c>data-dx-nav-keys</c> and its one listener cancel the right keys.
/// </summary>
[Collection("e2e")]
public sealed class KeyboardExitE2ETests(PlaywrightFixture fx)
{
    // The page's scroll position once it has stopped moving: ten frames without a change.
    private const string Settled =
        "() => new Promise(done => { let y = scrollY, still = 0; const frame = () => { still = scrollY === y ? still + 1 : 0; y = scrollY; "
        + "if (still >= 10) { done(y); } else { requestAnimationFrame(frame); } }; requestAnimationFrame(frame); })";

    // Read at the window, after every listener on the way has had its say.
    private const string RecordPrevented =
        "() => { window.__dxPrevented = {}; addEventListener('keydown', e => { window.__dxPrevented[e.key] = e.defaultPrevented; }); }";

    [SkippableFact]
    public async Task Tab_leaves_the_scheduler_view_switch_and_grid_and_their_keys_do_not_scroll()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/scheduler", ".dx-sched-body");
        await page.EvaluateAsync(RecordPrevented);

        ILocator selectedTab = page.Locator(".dx-sched-views [aria-selected=true]");
        await selectedTab.FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(selectedTab).ToHaveTextAsync("Month");
        await Assertions.Expect(selectedTab).ToBeFocusedAsync();   // focus follows the selection
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['ArrowRight'] === true"));

        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(selectedTab).Not.ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(selectedTab).ToBeFocusedAsync();

        ILocator grid = page.Locator(".dx-sched-month[role=grid]");
        await grid.FocusAsync();
        double scrollY = await page.EvaluateAsync<double>("() => window.scrollY");
        await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("PageDown");
        await page.Keyboard.PressAsync("End");
        await page.WaitForFunctionAsync("() => (document.querySelector('.dx-sched-month').getAttribute('aria-activedescendant') || '').endsWith('-r1c6')");
        Assert.Equal(scrollY, await page.EvaluateAsync<double>("() => window.scrollY"));

        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(grid).Not.ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(grid).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(grid).Not.ToBeFocusedAsync();
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['Tab'] === false"));
    }

    // The time grid keeps focus and moves aria-activedescendant, so the browser does not scroll to its active slot; the
    // module scrolls it into view, as it does a chart's active mark (DX-20, ADR 0022). At 500 px high the grid's body, at
    // most 60% of the viewport, scrolls, and the arrow keys move the active slot to its last row.
    [SkippableFact]
    public async Task The_scheduler_scrolls_its_active_slot_into_view()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.SetViewportSizeAsync(1280, 500);
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/scheduler", ".dx-sched-body");

        await page.Locator(".dx-sched-body").FocusAsync();
        for (int i = 0; i < 30; i++)
        {
            await page.Keyboard.PressAsync("ArrowDown");
        }

        await page.WaitForFunctionAsync("""
            () => { const body = document.querySelector('.dx-sched-body');
              const slot = document.getElementById(body.getAttribute('aria-activedescendant') ?? '');
              if (!slot || body.scrollTop === 0) { return false; }
              const [s, b] = [slot.getBoundingClientRect(), body.getBoundingClientRect()];
              return s.top >= b.top - 1 && s.bottom <= b.bottom + 1 && s.top >= -1 && s.bottom <= innerHeight + 1; }
            """);
    }

    [SkippableFact]
    public async Task A_key_on_a_scheduler_event_button_does_not_move_the_grid_out_of_sight()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/scheduler", ".dx-sched-event");

        await page.Locator(".dx-sched-event").First.FocusAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("PageDown");

        // Had the button's keys reached the grid, its active cell would be on the last row, and these
        // two grid arrows (seed, then one right) could never land on the first row's second cell.
        await page.Locator(".dx-sched-body").FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => (document.querySelector('.dx-sched-body').getAttribute('aria-activedescendant') || '').endsWith('-r0c1')");
    }

    [SkippableFact]
    public async Task Tab_leaves_the_sheet_tabs_and_the_cell_editor_still_takes_every_key()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/excel-edit", ".dx-sheet-grid-editable");
        await page.EvaluateAsync(RecordPrevented);

        ILocator selectedTab = page.Locator(".dx-sheet-tabs [aria-selected=true]");
        ILocator firstTab = page.Locator(".dx-sheet-tabs [role=tab]").First;
        await firstTab.FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(firstTab).Not.ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(selectedTab).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(firstTab).ToBeFocusedAsync();
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['ArrowLeft'] === true"));

        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(firstTab).Not.ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(firstTab).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(firstTab).Not.ToBeFocusedAsync();
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['Tab'] === false"));

        // The in-cell editor is an input without the marker: a letter opens it, and Space,
        // Backspace and the arrows edit its text rather than being cancelled.
        await page.Locator(".dx-sheet-cell-active").FocusAsync();
        await page.Keyboard.PressAsync("a");
        ILocator input = page.Locator(".dx-sheet-cell-input");
        await Assertions.Expect(input).ToBeFocusedAsync();
        await page.Keyboard.TypeAsync(" bc");
        await page.Keyboard.PressAsync("Backspace");
        await page.Keyboard.PressAsync("ArrowLeft");
        await page.Keyboard.PressAsync("Home");
        await page.Keyboard.TypeAsync("x");
        await Assertions.Expect(input).ToHaveValueAsync("xa b");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(input).ToHaveCountAsync(0);
    }

    [SkippableFact]
    public async Task Space_selects_a_chart_mark_without_scrolling_the_page()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", ".dx-wordcloud-word[role=button]");
        await page.EvaluateAsync(RecordPrevented);

        // Charts that are one tab stop whose arrow keys make a mark active (DX-20).
        foreach (string mark in new[] { ".dx-wordcloud-word", ".dx-treemap-cell", ".dx-network-node" })
        {
            ILocator target = page.Locator($"svg:has({mark})").First;
            await target.EvaluateAsync("e => e.scrollIntoView({ block: 'center' })");
            await target.FocusAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            // Space is the chart's once a mark is active, which the render after the arrow key says.
            await Assertions.Expect(target).ToHaveAttributeAsync("data-dx-nav-keys", "chart select tip");

            double scrollY = await page.EvaluateAsync<double>("() => window.scrollY");

            await page.Keyboard.PressAsync("Space");

            Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented[' '] === true"), mark);
            Assert.Equal(scrollY, await page.EvaluateAsync<double>("() => window.scrollY"));
            await Assertions.Expect(target).ToBeFocusedAsync();

            await page.Keyboard.PressAsync("Tab");   // and Tab still moves on
            await Assertions.Expect(target).Not.ToBeFocusedAsync();
        }

        // Space selected the word, the treemap's first cell and the graph's first node: the demo shows them.
        string word = await page.Locator(".dx-wordcloud-word[role=button]").First.EvaluateAsync<string>("e => e.firstChild.textContent");
        await Assertions.Expect(page.Locator("p.dx-demo-meta", new() { HasText = "OnWordSelected" })).ToContainTextAsync($"Selected: {word}");
        string cell = (await page.Locator(".dx-treemap-cell[role=button]").First.GetAttributeAsync("aria-label"))!.Split(':')[0];
        await Assertions.Expect(page.Locator("p.dx-demo-meta", new() { HasText = "Click a cell" })).ToContainTextAsync(cell);
        string node = (await page.Locator(".dx-network-node[role=button]").First.GetAttributeAsync("aria-label"))!;
        await Assertions.Expect(page.Locator("p.dx-demo-meta", new() { HasText = "force-directed" })).ToContainTextAsync($"Selected: {node}");
    }

    // DX-20: a chart cancels only the keys it uses. PageDown, and Space where nothing selects, scroll the page from a
    // chart as from anywhere, and so does Space on a chart that selects before any bar is active; once one is, Space
    // selects it and the page stays put.
    [SkippableFact]
    public async Task A_chart_leaves_the_page_the_scroll_keys_it_does_not_use()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", "svg[role=application]");
        await page.EvaluateAsync(RecordPrevented);
        ILocator line = page.Locator("svg[id^=dx-line-][role=application]").First;   // selects nothing
        ILocator bars = page.Locator("svg[role=application]:has(rect.dx-bar-rect[role=button])").First;

        foreach ((string press, string key) in new[] { ("PageDown", "PageDown"), ("Space", " ") })
        {
            await page.EvaluateAsync(Settled);   // a keyboard scroll is animated
            await page.EvaluateAsync("() => window.scrollTo(0, 0)");
            await line.FocusAsync();
            double top = await page.EvaluateAsync<double>(Settled);
            await page.Keyboard.PressAsync(press);
            await page.WaitForFunctionAsync("y => window.scrollY > y", top);
            Assert.True(await page.EvaluateAsync<bool>("k => window.__dxPrevented[k] === false", key), press);
            await Assertions.Expect(line).ToBeFocusedAsync();
        }

        // Tabbed to, no bar is active yet: Space has nothing to select, so it scrolls the page.
        await page.EvaluateAsync(Settled);
        await bars.EvaluateAsync("e => e.scrollIntoView({ block: 'start' })");
        await bars.FocusAsync();
        double before = await page.EvaluateAsync<double>(Settled);
        await page.Keyboard.PressAsync("Space");
        await page.WaitForFunctionAsync("y => window.scrollY > y", before);
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented[' '] === false"));
        await Assertions.Expect(page.Locator("p.dx-demo-meta", new() { HasText = "OnPointSelected" })).ToContainTextAsync("Selected: (none)");
        await Assertions.Expect(bars).ToBeFocusedAsync();

        // Escape leaves the bars, as Power BI's Esc leaves a visual: Space scrolls the page again and selects nothing.
        await page.EvaluateAsync(Settled);
        await bars.EvaluateAsync("e => e.scrollIntoView({ block: 'start' })");
        await page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(bars).ToHaveAttributeAsync("data-dx-nav-keys", "chart select tip");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(bars).ToHaveAttributeAsync("data-dx-nav-keys", "chart tip");
        Assert.Null(await bars.GetAttributeAsync("aria-activedescendant"));   // the same render as the attribute above
        double escaped = await page.EvaluateAsync<double>(Settled);
        await page.Keyboard.PressAsync("Space");
        await page.WaitForFunctionAsync("y => window.scrollY > y", escaped);
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented[' '] === false"));
        await Assertions.Expect(page.Locator("p.dx-demo-meta", new() { HasText = "OnPointSelected" })).ToContainTextAsync("Selected: (none)");
        await Assertions.Expect(bars).ToBeFocusedAsync();

        await page.EvaluateAsync(Settled);
        await bars.EvaluateAsync("e => e.scrollIntoView({ block: 'start' })");
        await page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(bars).ToHaveAttributeAsync("data-dx-nav-keys", "chart select tip");
        double scrollY = await page.EvaluateAsync<double>(Settled);
        await page.Keyboard.PressAsync("Space");
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented[' '] === true"));
        string bar = (await bars.Locator("rect.dx-bar-rect[role=button]").First.GetAttributeAsync("aria-label"))!.Split(':')[0];
        await Assertions.Expect(page.Locator("p.dx-demo-meta", new() { HasText = "OnPointSelected" })).ToContainTextAsync($"Selected: {bar} =");
        Assert.Equal(scrollY, await page.EvaluateAsync<double>(Settled));

        await page.Keyboard.PressAsync("PageDown");   // never the chart's, nor PageUp
        await page.WaitForFunctionAsync("y => window.scrollY > y", scrollY);
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['PageDown'] === false"));
        double down = await page.EvaluateAsync<double>(Settled);
        await page.Keyboard.PressAsync("PageUp");
        await page.WaitForFunctionAsync("y => window.scrollY < y", down);
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['PageUp'] === false"));
        await Assertions.Expect(bars).ToBeFocusedAsync();
    }
}
