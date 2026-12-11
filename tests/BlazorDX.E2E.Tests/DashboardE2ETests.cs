using System.Globalization;
using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// The <c>/dashboard</c> grid stays in step with its filter bar (DX-7). DxDataGrid has no
/// parameter for its ticks, so the page restarts it when the Order filter is cleared outside it;
/// this drives the real page by keyboard to prove the ticks go with the chip and Clear all.
/// </summary>
[Collection("e2e")]
public sealed class DashboardE2ETests(PlaywrightFixture fx)
{
    private const string Chips = "() => [...document.querySelectorAll('.dx-filterbar-list .dx-chip-label')].map(e => e.textContent).join('|')";
    private const string Ticked = "() => [...document.querySelectorAll('.dx-grid input.dx-grid-select')].filter(c => c.checked).length";

    [SkippableFact]
    public async Task Removing_the_Order_chip_or_Clear_all_unticks_the_grid_and_its_own_ticks_keep_focus()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/dashboard", ".dx-grid input.dx-grid-select");

        await TickAsync(page, 1); // nth 0 is select-all
        Assert.Equal("Order: SO-1001", await page.EvaluateAsync<string>(Chips));
        Assert.True(await page.EvaluateAsync<bool>("() => document.activeElement.matches('input.dx-grid-select')"));

        await page.Locator(".dx-filterbar .dx-chip-remove").First.PressAsync("Enter");
        await page.WaitForFunctionAsync($"() => ({Chips})() === '' && ({Ticked})() === 0");

        await TickAsync(page, 3);
        Assert.Equal("Order: SO-1003", await page.EvaluateAsync<string>(Chips)); // SO-1001 stays gone

        await page.Locator(".dx-filterbar-clear").PressAsync("Enter");
        await page.WaitForFunctionAsync($"() => ({Chips})() === '' && ({Ticked})() === 0");
    }

    [SkippableFact]
    public async Task Tab_and_Shift_Tab_leave_the_bar_and_the_pie_chart_and_arrows_do_not_scroll()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/dashboard", ".dx-grid input.dx-grid-select");

        foreach (string chart in new[] { ".dx-chart-svg", ".dx-pie-svg" })
        {
            string isChart = $"() => document.activeElement.matches('{chart}')";
            await page.Locator(chart).First.FocusAsync();   // the bar's: the box plot's svg is a .dx-chart-svg too
            // Wholly in view first. Firefox's focus leaves the chart cut by the viewport, and a key that makes a cut-off mark
            // active scrolls it into view (ADR 0022); this test is about the key's own page scroll, which stays cancelled.
            await page.Locator(chart).First.EvaluateAsync("e => e.scrollIntoView({ block: 'center' })");
            double scrollY = await page.EvaluateAsync<double>("() => window.scrollY");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("End");
            Assert.Equal(scrollY, await page.EvaluateAsync<double>("() => window.scrollY"));

            await page.Keyboard.PressAsync("Tab");
            Assert.False(await page.EvaluateAsync<bool>(isChart));
            await page.Keyboard.PressAsync("Shift+Tab");
            Assert.True(await page.EvaluateAsync<bool>(isChart));
            await page.Keyboard.PressAsync("Shift+Tab");
            Assert.False(await page.EvaluateAsync<bool>(isChart));
        }
    }

    // DX-20: an open tooltip follows its bar when a cross-filter redraws the bars. It stayed where it was placed, so a
    // selection that changed the bar's height left the tooltip high above the bar or over it. The pointer rests low on
    // the bar, which stays under it, and the pie selects by keyboard.
    [SkippableFact]
    public async Task A_bars_open_tooltip_follows_it_when_a_pie_selection_redraws_the_bars()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        // The panel sits 8 px above its bar.
        const string Gap = """
            () => { const bar = document.querySelector('.dx-bar-rect');
              const tip = bar.closest('.dx-chart').querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)');
              return !!tip && getComputedStyle(tip).visibility === 'visible'
                && Math.abs(bar.getBoundingClientRect().top - tip.getBoundingClientRect().bottom - 8) <= 1; }
            """;
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/dashboard", ".dx-grid input.dx-grid-select");
            ILocator bar = page.Locator(".dx-bar-rect").First;
            await bar.EvaluateAsync("e => e.scrollIntoView({ block: 'center' })");
            LocatorBoundingBoxResult b = (await bar.BoundingBoxAsync())!;
            string height = (await bar.GetAttributeAsync("height"))!;
            await page.Mouse.MoveAsync(b.X + (b.Width / 2), b.Y + b.Height - 3);
            await page.WaitForFunctionAsync(Gap);

            await page.Locator(".dx-pie-svg").FocusAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await page.Keyboard.PressAsync("Enter");   // Widgets: the bars hold its orders alone
            await Assertions.Expect(bar).Not.ToHaveAttributeAsync("height", height);
            await page.WaitForFunctionAsync(Gap);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // DX-19: only a browser computes the two cues (opacity, outline) and moves keyboard focus.
    [SkippableFact]
    public async Task A_selection_outlines_and_presses_its_bar_fades_the_rest_and_highlight_mode_fades_the_pie()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/dashboard", ".dx-grid input.dx-grid-select");
        const string Marks = "(css) => [...document.querySelectorAll(css)].map(e => `${e.getAttribute('aria-pressed')} ${getComputedStyle(e).opacity} ${getComputedStyle(e).strokeWidth}`).join('|')";
        const string Status = "(n) => document.querySelectorAll('.dx-chart-sr[role=status]')[n].textContent";

        await page.Locator(".dx-chart-svg").First.FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("Enter");   // North
        await page.WaitForFunctionAsync($"() => ({Marks})('.dx-bar-rect').endsWith('false 0.3 1px')");
        Assert.Equal("true 1 2px|false 0.3 1px|false 0.3 1px|false 0.3 1px", await page.EvaluateAsync<string>(Marks, ".dx-bar-rect"));
        Assert.Equal("Selected: North", await page.EvaluateAsync<string>(Status, 0));
        // The box plot leaves out the product North does not sell, so its name and its boxes agree (the pie keeps it, a 0% slice).
        await page.WaitForFunctionAsync("""
            () => { const svg = document.querySelector('.dx-boxplot-box')?.closest('svg');
              return `${svg?.getAttribute('aria-label')}|${[...svg?.querySelectorAll('.dx-bar-label') ?? []].map(e => e.textContent)}|${svg?.querySelectorAll('.dx-boxplot-box').length}`
                === 'Box plot with 3 groups|Widgets,Gadgets,Gizmos|3'; }
            """);
        // The pie's opacity eases back over 120 ms; a slow runner read one slice at 0.999988 (#36's CI).
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('.dx-pie-slice')].every(e => e.getAnimations().length === 0)");
        Assert.Equal("false 1 1.5px|false 1 1.5px|false 1 1.5px|false 1 1.5px", await page.EvaluateAsync<string>(Marks, ".dx-pie-slice"));   // filtered, nothing faded

        await page.Locator(".dx-radio[aria-checked=true]").PressAsync("ArrowDown");   // Highlight
        await page.WaitForFunctionAsync("() => document.querySelector('.dx-filterbar-sr').textContent === 'Highlighting Region: North'");
        await page.WaitForFunctionAsync($"() => ({Marks})('.dx-pie-slice').endsWith('false 0.3 1.5px')");
        Assert.Equal("false 1 2px|false 1 2px|false 1 2px|false 0.3 1.5px", await page.EvaluateAsync<string>(Marks, ".dx-pie-slice"));   // North sells no Sprockets
        Assert.Contains("Showing 10 of 40 orders", await page.Locator("main").InnerTextAsync());   // the grid stays filtered
    }

    // DX-19: only a browser says the box's thicker outline wins over the box plot's own stroke width,
    // and that a faded box's whiskers and median fade with it.
    [SkippableFact]
    public async Task A_pie_selection_outlines_its_box_in_the_box_plot_and_fades_the_other_boxes_with_their_whiskers()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        // A box the client drew: the box plot draws its boxes once the compute kernel has sorted the groups, after the
        // page is interactive, which a slow browser or runner (Firefox's unoptimized wasm, holos1) makes later.
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/dashboard", ".dx-boxplot-box");
        const string Shapes = "(css) => [...document.querySelectorAll(css)].map(e => `${getComputedStyle(e).opacity} ${getComputedStyle(e).strokeWidth}`).join('|')";
        const string Status = "() => document.querySelector('.dx-boxplot-box').closest('.dx-chart').querySelector('[role=status]').textContent";

        Assert.Equal("Nothing selected", await page.EvaluateAsync<string>(Status));
        await page.Locator(".dx-pie-svg").FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("Enter");   // Widgets
        await page.WaitForFunctionAsync($"() => ({Status})() === 'Selected: Widgets'");
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('.dx-boxplot-box, .dx-boxplot-whisker, .dx-boxplot-median')].every(e => e.getAnimations().length === 0)");

        Assert.Equal("1 3.5px|0.3 2px|0.3 2px|0.3 2px", await page.EvaluateAsync<string>(Shapes, ".dx-boxplot-box"));
        Assert.Equal("1 2px|0.3 2px|0.3 2px|0.3 2px", await page.EvaluateAsync<string>(Shapes, ".dx-boxplot-median"));
        Assert.Equal(string.Join('|', ["1 1.5px", "1 1.5px", .. Enumerable.Repeat("0.3 1.5px", 6)]), await page.EvaluateAsync<string>(Shapes, ".dx-boxplot-whisker"));
    }

    // DX-19: a radar vertex the selection or an axis highlight holds stays at full opacity inside the
    // series group a highlight fades. No route draws an interactive radar with a Highlight, so this
    // draws its markup's shape (ChartHighlightTests) against the page's own dx-chart.css.
    [SkippableFact]
    public async Task An_outlined_vertex_inside_a_faded_radar_series_keeps_full_opacity()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}/dashboard", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });
        string opacities = await page.EvaluateAsync<string>("""
            () => {
              const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
              svg.innerHTML = '<g class="dx-chart-dim"><polygon points="0,0 9,9 0,9" fill="red" stroke="red"></polygon>'
                + '<circle class="dx-radar-vertex dx-chart-hl" r="4"></circle><circle class="dx-radar-vertex dx-chart-dim" r="4"></circle></g>';
              document.body.append(svg);
              return [...svg.querySelectorAll('polygon, circle')].map(e => getComputedStyle(e).opacity).join(' ');
            }
            """);

        Assert.Equal("0.3 1 0.3", opacities);   // the series outline, the outlined vertex, a faded one
    }

    // DX-19: a faded word is text, so it keeps 4.5:1 (WCAG 1.4.3): it turns the muted text colour
    // instead of fading to 30 %. No route passes a word cloud a Highlight, so this draws the markup
    // ChartHighlightTests pins against the page's own dx-chart.css, on the light and the dark surface.
    [SkippableFact]
    public async Task A_faded_word_keeps_text_contrast_on_the_light_and_the_dark_surface()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}/dashboard", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });
        string ratios = await page.EvaluateAsync<string>("""
            () => {
              const rgb = s => s.match(/[\d.]+/g).slice(0, 3).map(Number);
              const lum = c => c.map(v => (v /= 255) <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)
                .reduce((sum, v, i) => sum + v * [0.2126, 0.7152, 0.0722][i], 0);
              return ['light', 'dark'].map(theme => {
                const box = document.createElement('div');
                box.setAttribute('data-dx-theme', theme);
                box.style.background = 'var(--dx-surface)';
                box.innerHTML = '<svg><text class="dx-wordcloud-word dx-chart-dim" fill="#2563eb">Widgets</text></svg>';
                document.body.append(box);
                const word = getComputedStyle(box.querySelector('text'));
                const alpha = Number(word.opacity), bg = rgb(getComputedStyle(box).backgroundColor);
                const seen = rgb(word.fill).map((v, i) => v * alpha + bg[i] * (1 - alpha));
                const [hi, lo] = [lum(seen), lum(bg)].sort((x, y) => y - x);
                return ((hi + 0.05) / (lo + 0.05)).toFixed(2);
              }).join(' ');
            }
            """);

        Assert.All(ratios.Split(' '), r => Assert.True(double.Parse(r, CultureInfo.InvariantCulture) >= 4.5, $"faded word contrast {ratios}"));
    }

    private static async Task TickAsync(IPage page, int nth)
    {
        string before = await page.EvaluateAsync<string>(Chips);
        await page.Locator(".dx-grid input.dx-grid-select").Nth(nth).PressAsync("Space");
        await page.WaitForFunctionAsync($"(b) => ({Chips})() !== b", before);
    }
}
