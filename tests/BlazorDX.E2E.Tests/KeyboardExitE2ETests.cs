using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DX-16: Tab and Shift+Tab leave DxScheduler and DxSpreadsheetViewer (WCAG 2.1.2), their
/// navigation keys still do not scroll the page, and Space selects a chart mark without scrolling.
/// A static <c>@onkeydown:preventDefault</c> cancelled every key; bUnit sees only the markup, so
/// only a browser shows that <c>data-dx-nav-keys</c> and its one listener cancel the right keys.
/// </summary>
[Collection("e2e")]
public sealed class KeyboardExitE2ETests(PlaywrightFixture fx)
{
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

        foreach (string mark in new[] { ".dx-wordcloud-word[role=button]", ".dx-treemap-cell[role=button]", ".dx-network-node[role=button]" })
        {
            ILocator target = page.Locator(mark).First;
            await target.EvaluateAsync("e => e.scrollIntoView({ block: 'center' })");
            await target.FocusAsync();
            double scrollY = await page.EvaluateAsync<double>("() => window.scrollY");

            await page.Keyboard.PressAsync("Space");

            Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented[' '] === true"), mark);
            Assert.Equal(scrollY, await page.EvaluateAsync<double>("() => window.scrollY"));
            await Assertions.Expect(target).ToBeFocusedAsync();

            await page.Keyboard.PressAsync("Tab");   // and Tab still moves on
            await Assertions.Expect(target).Not.ToBeFocusedAsync();
        }

        // Space selected the word: the demo shows it.
        string word = await page.Locator(".dx-wordcloud-word[role=button]").First.EvaluateAsync<string>("e => e.firstChild.textContent");
        await Assertions.Expect(page.Locator("p.dx-demo-meta", new() { HasText = "OnWordSelected" })).ToContainTextAsync($"Selected: {word}");
    }
}
