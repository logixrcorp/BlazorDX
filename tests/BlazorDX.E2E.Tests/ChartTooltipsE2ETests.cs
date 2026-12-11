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

            // A template's own link keeps its click but is no tab stop: Tab goes past the panel, not into it, where the
            // chart's blur would close the panel and drop focus to the body.
            await tip.EvaluateAsync("t => t.insertAdjacentHTML('beforeend', '<a href=\"#field-names\">Details</a>')");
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

    // DX-20, Power BI's key: Ctrl+H shows and hides the tooltip. The browser's own Ctrl+H (Chromium's history page,
    // Firefox's history sidebar) is cancelled on the chart, and only there.
    [SkippableFact]
    public async Task Ctrl_H_shows_and_hides_the_tooltip_and_does_not_open_the_browsers_history()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/chart-tooltips", Ready);
            await page.EvaluateAsync(
                "() => { window.__dxPrevented = {}; addEventListener('keydown', e => { window.__dxPrevented[e.key] = e.defaultPrevented; }); }");
            ILocator chart = page.Locator(Ready).First;
            ILocator tip = page.Locator(".dx-chart-tip");
            string url = page.Url;

            await chart.FocusAsync();
            await page.Keyboard.PressAsync("Control+h");
            await Assertions.Expect(tip).ToContainTextAsync("North");   // the first bar, made active
            Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['h'] === true"), "Ctrl+H reached the browser.");
            await Assertions.Expect(chart).ToBeFocusedAsync();
            Assert.True(await page.EvaluateAsync<bool>("() => document.hasFocus()"), "Something outside the page took focus.");

            await page.Keyboard.PressAsync("Control+h");
            await Assertions.Expect(tip).ToHaveCountAsync(0);
            Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['h'] === true"));
            Assert.Equal(url, page.Url);

            // Off the chart the key stays the browser's: a synthetic one, which no browser acts on, shows it is not cancelled.
            // Not on the page, and not on a control whose arrow keys the module cancels (a tab), which it still does.
            const string Cancelled =
                "(e, key) => !e.dispatchEvent(new KeyboardEvent('keydown', { key, ctrlKey: key === 'h', bubbles: true, cancelable: true }))";
            Assert.False(await page.Locator("body").EvaluateAsync<bool>(Cancelled, "h"));
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/layout", "[role=tab][data-dx-nav-keys]");
            ILocator tab = page.Locator("[role=tab][data-dx-nav-keys]").First;
            Assert.False(await tab.EvaluateAsync<bool>(Cancelled, "h"), "Ctrl+H was cancelled on a tab.");
            Assert.True(await tab.EvaluateAsync<bool>(Cancelled, "End"));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // WCAG 4.1.2: Escape leaves a chart's marks, which takes the active mark's attributes off the chart, and every chart
    // and map keeps its own name. Blazor's diff takes an element's attributes in rising sequence order, so a name
    // numbered below ChartTip.Target's but written after them went with them; bUnit draws its markup without the diff, so
    // only a browser shows it (ChartKeyboardTooltipFactsTests.Each_elements_attributes_are_numbered_in_the_order_they_are_written
    // checks the numbers). Every chart on these pages is checked, so a new one is too.
    [SkippableFact]
    public async Task Escape_leaves_the_marks_and_every_chart_keeps_its_name()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            System.Text.RegularExpressions.Regex any = new(".");
            foreach (string route in new[] { "/charts", "/charts-multi", "/charts-stacked", "/maps", "/sales" })
            {
                await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}", Ready);
                ILocator charts = page.Locator(":is(svg, .dx-combo-plot)[role=application]");
                int count = await charts.CountAsync();
                Assert.True(count > 0, route);
                for (int i = 0; i < count; i++)
                {
                    ILocator chart = charts.Nth(i);
                    await chart.EvaluateAsync("e => e.scrollIntoView({ block: 'center' })");
                    string name = (await chart.GetAttributeAsync("aria-label"))!;
                    Assert.False(string.IsNullOrEmpty(name), $"{route} #{i}");

                    await chart.FocusAsync();
                    await page.Keyboard.PressAsync("ArrowRight");
                    await Assertions.Expect(chart).ToHaveAttributeAsync("aria-activedescendant", any);
                    await page.Keyboard.PressAsync("Escape");
                    await Assertions.Expect(chart).Not.ToHaveAttributeAsync("aria-activedescendant", any);

                    await Assertions.Expect(chart).ToHaveAttributeAsync("aria-label", name);
                    await Assertions.Expect(chart).ToBeFocusedAsync();
                }
            }
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // The pointer cursor says a click does something: it shows on a bar a click selects, not on a treemap cell, which
    // only shows its tooltip. /charts draws a funnel, a waterfall and a candlestick with nothing to select, and /sales a
    // waterfall that selects.
    [SkippableFact]
    public async Task Only_a_mark_a_click_selects_shows_the_pointer_cursor()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            foreach ((string route, string selector, string cursor) in new[]
            {
                ("/chart-tooltips", "rect.dx-bar-rect[role=button]", "pointer"), ("/chart-tooltips", ".dx-treemap-cell[role=img]", "auto"),
                ("/charts", ".dx-funnel-stage[role=img]", "auto"), ("/charts", ".dx-waterfall-rect[role=img]", "auto"),
                ("/charts", ".dx-candle[role=img]", "auto"),
                ("/sales", ".dx-waterfall-rect[role=button]", "pointer"),
            })
            {
                if (!page.Url.EndsWith(route, StringComparison.Ordinal))
                {
                    await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}", Ready);
                }

                ILocator mark = page.Locator(selector).First;
                await mark.ScrollIntoViewIfNeededAsync();
                await mark.HoverAsync();
                await Assertions.Expect(mark).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dx-chart-mark-hovered"));
                Assert.Equal(cursor, await mark.EvaluateAsync<string>("e => getComputedStyle(e).cursor"));
            }
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // The same on /charts' plain radar, bubble chart, heatmap and bullet chart, which select nothing: their marks are images
    // a click does nothing to, and each shows its tooltip on hover. The radar's first series has its Power vertex under
    // the second series' polygon, which lets the pointer through; nothing is drawn over the last bubble.
    [SkippableFact]
    public async Task A_plain_charts_marks_show_their_tooltip_on_hover_and_no_pointer_cursor()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", ".dx-radar-vertex[role=img]");
            foreach ((ILocator mark, string cursor) in new[]
            {
                (page.Locator(".dx-radar-vertex[role=img][aria-label='Model A, Power: 55']"), "auto"),
                (page.Locator(".dx-bubble-dot[role=img]").Last, "auto"),
                (page.Locator(".dx-heatmap-cell[role=img]").First, "auto"), (page.Locator(".dx-bullet-row[role=img]").First, "default"),
            })
            {
                await mark.ScrollIntoViewIfNeededAsync();
                await mark.HoverAsync();
                await Assertions.Expect(mark).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dx-chart-mark-hovered"));
                string label = (await mark.GetAttributeAsync("aria-label"))!;
                await Assertions.Expect(page.Locator(".dx-chart-tip").Filter(new() { HasText = label })).ToBeVisibleAsync();
                Assert.Equal(cursor, await mark.EvaluateAsync<string>("e => getComputedStyle(e).cursor"));
            }
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // A shape drawn over a mark with no tooltip of its own lets the pointer through to the mark: a box plot's median line
    // across its box, and a combo chart's line where it crosses a bar. They took the pointer, so no tooltip opened there
    // and an open one closed.
    [SkippableFact]
    public async Task The_pointer_on_a_box_plots_median_or_a_combo_line_over_a_bar_shows_that_marks_tooltip()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        // A point on the combo line inside a bar and clear of every marker, in the page's pixels, and the bar's name.
        const string LineOverBar = """
            () => {
              const line = document.querySelector('polyline.dx-combo-line');
              const m = line.getScreenCTM();
              const pts = line.getAttribute('points').trim().split(/\s+/).map(p => new DOMPoint(...p.split(',').map(Number)).matrixTransform(m));
              const bars = [...line.ownerSVGElement.querySelectorAll('rect.dx-bar-rect[aria-label]')].map(b => [b, b.getBoundingClientRect()]);
              const markers = [...line.ownerSVGElement.querySelectorAll('circle')].map(c => c.getBoundingClientRect());
              const inside = (r, x, y, pad) => x > r.left - pad && x < r.right + pad && y > r.top - pad && y < r.bottom + pad;
              for (let i = 1; i < pts.length; i++) {
                for (let t = 0.05; t < 1; t += 0.05) {
                  const [x, y] = [pts[i - 1].x + (pts[i].x - pts[i - 1].x) * t, pts[i - 1].y + (pts[i].y - pts[i - 1].y) * t];
                  const bar = bars.find(([, r]) => inside(r, x, y, -3));
                  if (bar && !markers.some(r => inside(r, x, y, 4))) {
                    return { x, y, label: bar[0].getAttribute('aria-label') };
                  }
                }
              }
              return null;
            }
            """;
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", "rect.dx-boxplot-box[role]");
            ILocator box = page.Locator("rect.dx-boxplot-box[role]").First;
            await box.ScrollIntoViewIfNeededAsync();
            LocatorBoundingBoxResult b = (await box.BoundingBoxAsync())!;
            LocatorBoundingBoxResult median = (await page.Locator("line.dx-boxplot-median").First.BoundingBoxAsync())!;
            float my = median.Y + (median.Height / 2);
            await page.Mouse.MoveAsync(b.X + (b.Width / 2), b.Y + 3);
            string label = (await box.GetAttributeAsync("aria-label"))!;
            ILocator tip = page.Locator(".dx-chart-tip").Filter(new() { HasText = label });
            await Assertions.Expect(tip).ToBeVisibleAsync();
            await page.Mouse.MoveAsync(b.X + (b.Width / 2), my, new MouseMoveOptions { Steps = 4 });
            await page.WaitForTimeoutAsync(700);   // past the grace that closes a tooltip the pointer has left
            await Assertions.Expect(tip).ToBeVisibleAsync();
            await page.Mouse.MoveAsync(1, 1);
            await Assertions.Expect(page.Locator(".dx-chart-tip")).ToHaveCountAsync(0);
            await page.Mouse.MoveAsync(b.X + (b.Width / 2), my);   // straight onto the median from outside the box
            await Assertions.Expect(tip).ToBeVisibleAsync();

            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts-multi", "polyline.dx-combo-line");
            await page.Locator("polyline.dx-combo-line").First.ScrollIntoViewIfNeededAsync();
            await page.Mouse.MoveAsync(1, 1);
            System.Text.Json.JsonElement at = await page.EvaluateAsync<System.Text.Json.JsonElement>(LineOverBar);
            Assert.Equal(System.Text.Json.JsonValueKind.Object, at.ValueKind);   // the case this guards
            await page.Mouse.MoveAsync((float)at.GetProperty("x").GetDouble(), (float)at.GetProperty("y").GetDouble());
            await Assertions.Expect(page.Locator(".dx-chart-tip").Filter(new() { HasText = at.GetProperty("label").GetString() })).ToBeVisibleAsync();
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // The same rule on the charts whose marks were each a tab stop: a network node the demo selects shows the pointer
    // as soon as it is drawn, before a hover has rendered, and a sunburst segment, Sankey node or chord arc,
    // which only shows its tooltip, does not.
    [SkippableFact]
    public async Task A_graph_charts_mark_shows_the_pointer_cursor_only_where_a_click_selects_it()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", ".dx-network-node[role=button]");
            foreach ((string selector, string cursor) in new[]
            {
                (".dx-network-node[role=button]", "pointer"), (".dx-sunburst-arc[role=img]", "auto"),
                (".dx-sankey-node[role=img]", "auto"), (".dx-chord-arc[role=img]", "auto"),
            })
            {
                ILocator mark = page.Locator(selector).First;
                Assert.DoesNotContain("dx-chart-mark-hovered", await mark.GetAttributeAsync("class") ?? string.Empty, StringComparison.Ordinal);
                Assert.Equal(cursor, await mark.EvaluateAsync<string>("e => getComputedStyle(e).cursor"));
            }
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // DX-20: a word a click selects shows the pointer before any hover, and a parallel coordinates line, which selects
    // nothing on /charts, does not.
    [SkippableFact]
    public async Task A_word_a_click_selects_shows_the_pointer_cursor_and_a_line_that_selects_nothing_does_not()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", ".dx-wordcloud-word[role=button]");
            Assert.Equal("pointer", await page.Locator(".dx-wordcloud-word[role=button]").First.EvaluateAsync<string>("e => getComputedStyle(e).cursor"));
            Assert.Equal("auto", await page.Locator(".dx-parallel-line[role=img]").First.EvaluateAsync<string>("e => getComputedStyle(e).cursor"));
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

    // The demo's own claims (DX-20): FieldNames names each value in the tooltip; a click selects one bar, Ctrl+click and
    // Ctrl+Space add one or take it out (the page's handler reads MultiSelect) and a plain click selects one again; and
    // ShowTooltips="false" shows no tooltip and no title while the arrow keys still move over the bars.
    [SkippableFact]
    public async Task The_demo_names_its_fields_selects_more_with_Ctrl_and_turns_tooltips_off()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/chart-tooltips", Ready);
            ILocator named = page.Locator("section").Filter(new() { Has = page.Locator("#field-names") });
            ILocator bars = named.Locator("rect.dx-bar-rect");
            ILocator picked = named.Locator("p strong");
            await bars.Nth(0).ScrollIntoViewIfNeededAsync();

            await bars.Nth(0).ClickAsync();
            await Assertions.Expect(picked).ToHaveTextAsync("North");
            await Assertions.Expect(named.Locator(".dx-chart-tip")).ToHaveTextAsync("Region: North, Revenue: 302");
            await bars.Nth(2).ClickAsync(new() { Modifiers = [KeyboardModifier.ControlOrMeta] });
            await Assertions.Expect(picked).ToHaveTextAsync("East, North");
            await page.Keyboard.PressAsync("ArrowLeft");   // South
            await Assertions.Expect(named.Locator(Ready)).ToHaveAttributeAsync("data-dx-nav-keys", new System.Text.RegularExpressions.Regex("select"));
            await page.Keyboard.PressAsync("Control+Space");
            await Assertions.Expect(picked).ToHaveTextAsync("East, North, South");
            await page.Keyboard.PressAsync("Control+Space");
            await Assertions.Expect(picked).ToHaveTextAsync("East, North");
            await bars.Nth(3).ClickAsync();
            await Assertions.Expect(picked).ToHaveTextAsync("West");

            ILocator off = page.Locator("section").Filter(new() { Has = page.Locator("#tooltips-off") });
            ILocator chart = off.Locator(Ready);
            await chart.FocusAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await Assertions.Expect(chart).ToHaveAttributeAsync("aria-activedescendant", new System.Text.RegularExpressions.Regex("."));
            await off.Locator("rect.dx-bar-rect").Nth(1).HoverAsync();
            await Assertions.Expect(off.Locator("rect.dx-chart-mark-hovered")).ToHaveCountAsync(1);
            Assert.Equal(0, await off.Locator(".dx-chart-tip, title").CountAsync());
            await Assertions.Expect(off.Locator("rect.dx-bar-rect[aria-label='South: 554']")).ToHaveCountAsync(1);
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

    // DX-44: the tooltip of a stack's bottom segment lies over the segments above it. The pointer can rest
    // there and it stays (WCAG 1.4.13), and a click there is the segment's.
    [SkippableFact]
    public async Task A_click_on_a_tooltip_selects_the_mark_behind_it()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts-stacked", Ready);
            ILocator bars = page.Locator("svg[role=application] rect.dx-bar-rect");
            ILocator tip = page.Locator(".dx-chart-tip");
            await bars.Nth(0).ClickAsync();
            await Assertions.Expect(page.GetByText("selected Stores, Q1: 120")).ToBeVisibleAsync();
            await Assertions.Expect(tip).ToBeVisibleAsync();   // hidden until it is placed

            LocatorBoundingBoxResult t = (await tip.BoundingBoxAsync())!;
            LocatorBoundingBoxResult partners = (await bars.Nth(1).BoundingBoxAsync())!;
            float x = partners.X + (partners.Width / 2);
            float y = partners.Y + (partners.Height / 2);
            Assert.InRange(y, t.Y, t.Y + t.Height);   // the case this guards
            await page.Mouse.MoveAsync(x, y, new MouseMoveOptions { Steps = 8 });
            await page.WaitForTimeoutAsync(700);
            await Assertions.Expect(tip).ToContainTextAsync("Stores, Q1");
            Assert.True(
                await page.EvaluateAsync<bool>("([x, y]) => !!document.elementFromPoint(x, y).closest('.dx-chart-tip')", new double[] { x, y }),
                "The pointer is on a mark behind the tooltip, so the browser's own tooltip of that mark opens beside it.");

            await page.Mouse.DownAsync();
            await page.Mouse.UpAsync();
            await Assertions.Expect(page.GetByText("selected Partners, Q1: 40")).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator(Ready).First).ToBeFocusedAsync();   // as a click on the mark itself
            await Assertions.Expect(tip).ToContainTextAsync("Partners, Q1");   // and the tooltip is the selected mark's

            t = (await tip.BoundingBoxAsync())!;
            await page.Mouse.MoveAsync(t.X + (t.Width / 2), t.Y + (t.Height / 2), new MouseMoveOptions { Steps = 8 });
            await page.WaitForTimeoutAsync(500);
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(500);
            await Assertions.Expect(tip).ToHaveCountAsync(0);   // nor does the tooltip of the mark it uncovered open

            // Drilling puts the pointer on the next level's first bar, whose tooltip lies over the trail that climbs back.
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/drilldown", ".dx-drilldown .dx-bar-rect");
            ILocator trail = page.Locator(".dx-drilldown .dx-breadcrumbs").First;
            await page.Locator(".dx-drilldown .dx-bar-rect").First.ClickAsync();
            await Assertions.Expect(tip).ToBeVisibleAsync();
            LocatorBoundingBoxResult crumb = (await trail.Locator(".dx-breadcrumb-link").First.BoundingBoxAsync())!;
            await page.Mouse.MoveAsync(crumb.X + (crumb.Width / 2), crumb.Y + (crumb.Height / 2), new MouseMoveOptions { Steps = 8 });
            await page.Mouse.DownAsync();
            await page.Mouse.UpAsync();
            await Assertions.Expect(trail.Locator(".dx-breadcrumb-link")).ToHaveCountAsync(0);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // A tooltip the keyboard opened stays while focus stays on the chart, and PageDown scrolls the page from a chart
    // (ADR 0022): once its mark has left the viewport the panel hides, rather than wait at the viewport's edge over other
    // content, and it shows again over the mark when the mark comes back.
    [SkippableFact]
    public async Task A_keyboard_tooltip_hides_while_its_mark_is_scrolled_away_and_shows_again_when_it_comes_back()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", Ready);
            ILocator chart = page.Locator(Ready).First;
            ILocator tip = page.Locator(".dx-chart-tip");
            const string Shown = "() => { const t = document.querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)'); return !!t && getComputedStyle(t).visibility === 'visible'; }";
            const string Hidden = "() => { const t = document.querySelector('.dx-chart-tip'); return !!t && getComputedStyle(t).visibility === 'hidden'; }";
            const string Settled = "() => new Promise(done => { let y = NaN; const look = () => scrollY === y ? done() : (y = scrollY, setTimeout(look, 100)); look(); })";

            await chart.FocusAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await page.WaitForFunctionAsync(Shown);

            for (int i = 0; i < 3; i++)
            {
                await page.Keyboard.PressAsync("PageDown");
            }

            await page.WaitForFunctionAsync("() => document.querySelector('.dx-chart-mark-active').getBoundingClientRect().bottom < 0");
            await page.EvaluateAsync(Settled);   // Chromium animates a key's scroll
            await page.WaitForFunctionAsync(Hidden);
            await Assertions.Expect(chart).ToBeFocusedAsync();
            await Assertions.Expect(tip).ToHaveCountAsync(1);   // hidden, not closed

            await page.EvaluateAsync("() => document.querySelector('.dx-chart-mark-active').scrollIntoView({ block: 'center' })");
            await page.EvaluateAsync(Settled);
            await page.WaitForFunctionAsync(Shown);
            LocatorBoundingBoxResult t = (await tip.BoundingBoxAsync())!;
            LocatorBoundingBoxResult m = (await page.Locator(".dx-chart-mark-active").BoundingBoxAsync())!;
            // The mark's centre: Chromium's box of a line chart's round target takes in its 24px stroke, Firefox's does not.
            double centre = m.Y + (m.Height / 2);
            Assert.True(t.Y + t.Height <= centre, $"The tooltip ({t.Y}..{t.Y + t.Height}) is not back above its mark ({centre}).");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // A chart keeps focus and moves aria-activedescendant, so the browser does not scroll to the active mark as it scrolls
    // to a focused one: the module does (ADR 0022). The radar on /charts is taller than the viewport; with its first
    // vertex above the viewport, the arrow key that makes that vertex active scrolls it into view, and its tooltip shows.
    [SkippableFact]
    public async Task A_key_scrolls_the_mark_it_makes_active_into_view_where_its_tooltip_shows()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", Ready);
            await page.Mouse.MoveAsync(1, 1);   // off every chart, so no hover tooltip takes over as the page scrolls
            ILocator radar = page.Locator("svg[role=application][aria-label^='Radar chart']");
            double above = await radar.EvaluateAsync<double>("""
                svg => { svg.focus({ preventScroll: true }); svg.scrollIntoView({ block: 'center' });
                  scrollBy(0, svg.querySelector("[id$='-p0']").getBoundingClientRect().bottom + 40);
                  return svg.querySelector("[id$='-p0']").getBoundingClientRect().bottom; }
                """);
            Assert.True(above < 0, $"The first vertex ({above}) is not above the viewport.");

            await page.Keyboard.PressAsync("ArrowRight");
            await Assertions.Expect(radar).ToHaveAttributeAsync("aria-activedescendant", new System.Text.RegularExpressions.Regex("-p0$"));
            // Within a pixel: Firefox scrolls to a whole pixel and leaves the vertex's box 0.4 px over the top edge.
            await page.WaitForFunctionAsync("() => { const r = document.querySelector('.dx-chart-mark-active').getBoundingClientRect(); return r.top >= -1 && r.bottom <= innerHeight + 1; }");
            await page.WaitForFunctionAsync("() => { const t = document.querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)'); return !!t && getComputedStyle(t).visibility === 'visible'; }");
            await Assertions.Expect(radar).ToBeFocusedAsync();
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // A key the chart takes on an active mark the page has scrolled away scrolls it back, where no new mark becomes active
    // for the round-5 scroll to follow: Ctrl+H, and End on the last mark. Ctrl+H there shows the mark's tooltip rather
    // than close an open one nobody can see, as on a zoomed chart's mark a pan left outside (ADR 0022). PageDown, which
    // the chart leaves to the page, scrolls the radar's active vertex away each time.
    [SkippableFact]
    public async Task A_key_on_an_active_mark_scrolled_away_scrolls_it_back_and_Ctrl_H_shows_its_tooltip()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        const string Mark = "document.getElementById(document.activeElement.getAttribute('aria-activedescendant') ?? '')";
        const string InView = $"() => {{ const r = {Mark}?.getBoundingClientRect(); return !!r && r.top >= -1 && r.bottom <= innerHeight + 1; }}";
        const string Away = $"() => {{ const r = {Mark}.getBoundingClientRect(); return r.bottom < 0 || r.top > innerHeight; }}";
        const string Tip = "() => { const t = document.querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)'); return t ? getComputedStyle(t).visibility : 'none'; }";
        async Task ScrollAwayAsync(string tip)
        {
            // The key before (an arrow, Ctrl+H or End) scrolls its mark into view on the next frame: let that land first,
            // or it lands during the smooth scroll below and cancels it (WebKit, the no-SIMD build).
            await page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
            await page.Keyboard.PressAsync("PageDown");
            await page.Keyboard.PressAsync("PageDown");
            // Until the smooth scroll stops: ten frames without a change. A key during it scrolls the mark back, and the
            // rest of the scroll takes it away again.
            await page.EvaluateAsync("() => new Promise(done => { let y = scrollY, still = 0; const frame = () => { still = scrollY === y ? still + 1 : 0; "
                + "y = scrollY; if (still >= 10) { done(); } else { requestAnimationFrame(frame); } }; requestAnimationFrame(frame); })");
            await page.WaitForFunctionAsync(Away);
            await page.WaitForFunctionAsync($"() => ({Tip})() === '{tip}'");
        }

        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts", Ready);
            await page.Mouse.MoveAsync(1, 1);   // off every chart, so no hover tooltip takes over as the page scrolls
            ILocator radar = page.Locator("svg[role=application][aria-label^='Radar chart']");
            await radar.EvaluateAsync("svg => { svg.focus({ preventScroll: true }); svg.scrollIntoView({ block: 'center' }); }");
            await page.Keyboard.PressAsync("ArrowRight");
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'visible'");

            await ScrollAwayAsync("hidden");   // open, and hidden while its vertex is away
            await page.Keyboard.PressAsync("Control+h");
            await page.WaitForFunctionAsync(InView);
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'visible'");

            await page.Keyboard.PressAsync("Control+h");   // in sight, Ctrl+H hides it
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'none'");
            await ScrollAwayAsync("none");
            await page.Keyboard.PressAsync("Control+h");   // closed: it opens, over the vertex scrolled back
            await page.WaitForFunctionAsync(InView);
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'visible'");

            await page.Keyboard.PressAsync("End");
            await Assertions.Expect(radar).ToHaveAttributeAsync("aria-activedescendant", new System.Text.RegularExpressions.Regex("-p[1-9][0-9]*$"));
            await page.WaitForFunctionAsync(InView);
            await ScrollAwayAsync("hidden");
            await page.Keyboard.PressAsync("End");   // already the last vertex
            await page.WaitForFunctionAsync(InView);
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'visible'");
            await ScrollAwayAsync("hidden");
            await page.Keyboard.PressAsync("Shift+End");   // Shift with a key that is no pan
            await page.WaitForFunctionAsync(InView);
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'visible'");
            await Assertions.Expect(radar).ToBeFocusedAsync();
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // Power BI's report-page tooltip is not interactive: a press on a tooltip the keyboard opened, on a chart's legend in
    // it or on its text, moves no focus, so the chart keeps focus and the tooltip stays open. The demo's tooltip charts
    // have one series each, so the legend a two-series chart there draws (ChartSeries.RenderLegend's markup) is added
    // to it, and the panel is moved to the top of the page, where no chart lies behind it.
    [SkippableFact]
    public async Task A_press_on_a_keyboard_tooltip_or_a_legend_in_it_leaves_focus_on_the_chart_and_the_tooltip_open()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            // The page's first tooltip is hidden until its scripts load and place it, and a press on a hidden panel
            // reaches the page behind it. A slow line, as on main's Firefox CI, makes that wait long every time.
            await page.RouteAsync("**/dx/overlay.*js", async route =>
            {
                await Task.Delay(1500);
                await route.ContinueAsync();
            });
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/chart-tooltips", Ready);
            ILocator chart = page.Locator(Ready).First;
            ILocator tip = page.Locator(".dx-chart-tip");

            await chart.FocusAsync();
            await page.Keyboard.PressAsync("ArrowRight");
            await Assertions.Expect(tip).ToContainTextAsync("North");
            await Assertions.Expect(tip).ToBeVisibleAsync();
            await page.EvaluateAsync("""
                () => {
                  const tip = document.querySelector('.dx-chart-tip');
                  tip.insertAdjacentHTML('beforeend', '<ul class="dx-pie-legend dx-series-legend"><li class="dx-pie-legend-item">'
                    + '<button type="button" class="dx-pie-legend-btn" aria-pressed="true" tabindex="-1">S1</button></li></ul>');
                  tip.style.top = '0px';
                }
                """);

            foreach (ILocator target in new[] { tip.Locator(".dx-pie-legend-btn"), tip.Locator("strong") })
            {
                LocatorBoundingBoxResult b = (await target.BoundingBoxAsync())!;
                await page.Mouse.MoveAsync(b.X + (b.Width / 2), b.Y + (b.Height / 2));
                await page.Mouse.DownAsync();
                await page.Mouse.UpAsync();
                await page.WaitForTimeoutAsync(300);
                await Assertions.Expect(chart).ToBeFocusedAsync();
                await Assertions.Expect(tip).ToContainTextAsync("North");
            }
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
