using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// The <c>/maps</c> demo's Natural Earth maps (DX-11): every country and state draws, the shapes
/// Natural Earth splits at the 180th meridian stay whole in both world projections, the keyboard
/// (alphabetical, with typeahead) and data table reach every region, the browser never fetches
/// the boundaries however it reaches the page, and the US map frames Alaska and Hawaii in insets.
/// </summary>
[Collection("e2e")]
public sealed class MapsE2ETests(PlaywrightFixture fx)
{
    private const string World = "svg.dx-map-svg[aria-label='Made-up score by country']";

    // What is wrong with the world map's shapes: a position outside the map (a pole Mercator
    // failed to clamp would be infinite), or an edge of a named region jumping across the map, as
    // one would if a shape crossing ±180° were drawn without Natural Earth's split.
    private const string Faults = """
        ([sel, names]) => {
          const svg = document.querySelector(sel);
          const { width, height } = svg.viewBox.baseVal;
          const bad = [], seen = new Set();
          for (const path of svg.querySelectorAll('path.dx-map-region')) {
            const name = path.getAttribute('aria-label').split(':')[0].trim();
            seen.add(name);
            for (const ring of path.getAttribute('d').split('Z').filter(s => s)) {
              const pts = ring.slice(1).split(/[ML]/).map(xy => xy.split(',').map(Number));
              pts.forEach(([x, y], i) => {
                if (!(x >= 0 && x <= width && y >= 0 && y <= height)) bad.push(`${name}: (${x}, ${y}) is outside the map`);
                if (i > 0 && names.includes(name) && Math.abs(x - pts[i - 1][0]) > width / 2) bad.push(`${name}: an edge spans the map`);
              });
            }
          }
          return bad.concat(names.filter(n => !seen.has(n)).map(n => `${n}: missing`));
        }
        """;

    [SkippableFact]
    public async Task Natural_Earth_countries_and_states_draw_whole_and_the_keyboard_and_table_reach_them()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/maps", World);
        object[] split = [World, new[] { "Russia", "Fiji" }];   // Antarctica's edge along the pole spans the map by right

        Assert.Equal(177, await page.Locator($"{World} path.dx-map-region").CountAsync());
        Assert.Equal(51, await page.Locator("svg.dx-map-svg[aria-label^='Active subscriptions by state,'] path.dx-map-region").CountAsync());
        Assert.Empty(await page.EvaluateAsync<string[]>(Faults, split));   // equirectangular

        string? before = await page.Locator($"{World} path").First.GetAttributeAsync("d");
        await page.GetByRole(AriaRole.Radio, new() { Name = "Web Mercator", Exact = true }).Last.ClickAsync();
        await page.WaitForFunctionAsync("([sel, d]) => document.querySelector(sel + ' path').getAttribute('d') !== d", new object?[] { World, before });
        Assert.Empty(await page.EvaluateAsync<string[]>(Faults, split));

        // The demo sorts the regions by name, so the keys go alphabetically; a letter jumps.
        ILocator status = page.Locator(".dx-map-status").Nth(2);
        await page.Locator(World).FocusAsync();
        await page.Keyboard.PressAsync("Home");   // the first key enters the map on its first region
        await page.Keyboard.PressAsync("End");
        Assert.StartsWith("Zimbabwe: ", await status.TextContentAsync(), StringComparison.Ordinal);
        await page.Keyboard.PressAsync("z");      // round to the first Z, then on
        Assert.StartsWith("Zambia: ", await status.TextContentAsync(), StringComparison.Ordinal);
        await page.Keyboard.PressAsync("z");
        Assert.StartsWith("Zimbabwe: ", await status.TextContentAsync(), StringComparison.Ordinal);
        await page.Keyboard.PressAsync("Home");
        await page.Keyboard.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => document.body.textContent.includes('Afghanistan (AFG): ')");

        ILocator table = page.Locator("details.dx-map-data").Nth(2);
        await table.Locator("summary").ClickAsync();
        Assert.Equal(177, await table.Locator("tbody th").CountAsync());
        Assert.Equal("No data", await table.Locator("tr:has(th:text-is('Antarctica')) td").TextContentAsync());
        await PlaywrightFixture.CloseAsync(page);
    }

    // DX-20: the pointer cursor only on a shape a click selects, and a shape's tooltip drawn by dx-map.css alone (over
    // the page, on its own surface), for a page that links no dx-chart.css.
    [SkippableFact]
    public async Task A_tile_shows_the_pointer_where_a_click_selects_and_its_tooltip_needs_no_chart_stylesheet()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/maps", "g.dx-map-tile[role=button]");
        ILocator tile = page.Locator("g.dx-map-tile[role=button]").First;

        Assert.Equal("pointer", await tile.EvaluateAsync<string>("e => getComputedStyle(e).cursor"));
        Assert.Equal("auto", await tile.EvaluateAsync<string>(
            "e => { e.setAttribute('role', 'img'); const c = getComputedStyle(e).cursor; e.setAttribute('role', 'button'); return c; }"));

        await page.EvaluateAsync("() => document.querySelector('link[href$=\"dx-chart.css\"]').remove()");
        await tile.HoverAsync();
        ILocator tip = page.Locator(".dx-chart-tip[role=tooltip]");
        await Assertions.Expect(tip).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^Alaska AK: "));
        Assert.Equal("1100", await tip.EvaluateAsync<string>("e => getComputedStyle(e).zIndex"));
        await PlaywrightFixture.CloseAsync(page);
    }

    // The browser used to fetch both files again, and the maps gave way to "Loading boundaries…"
    // as the page became interactive: on a page load until the prerender persisted the text, and
    // on a link or Back from a WebAssembly page (the runtime already running) until the static
    // page passed it as parameters. A blink is the world map gone while its section is on screen,
    // counted from the parsed page on: while the parser still builds it, its heading arrives before
    // the map (a slow runner's parser, or the network, can pause between the two).
    [SkippableFact]
    public async Task The_maps_never_fetch_or_blink_on_a_page_load_a_link_or_Back_and_the_US_map_has_insets()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        List<string> fetched = [];
        page.Request += (_, request) =>
        {
            if (request.Url.Contains("/geo/", StringComparison.Ordinal))
            {
                fetched.Add(request.Url);
            }
        };
        await page.AddInitScriptAsync($$"""
            window.__dxBlinks = 0;
            const check = () => {
              if (document.readyState !== 'loading' && location.pathname === '/maps' && document.body?.textContent.includes('Natural Earth boundaries') && !document.querySelector("{{World}}")) window.__dxBlinks++;
            };
            new MutationObserver(check).observe(document, { childList: true, subtree: true, characterData: true });
            document.addEventListener('DOMContentLoaded', check);
            """);
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/maps", World);

        Assert.Empty(fetched);
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__dxBlinks"));

        // From /charts, a WebAssembly page, by Back and by the header menu's link (enhanced navigation).
        async Task FollowAsync(string path)
        {
            await page.Locator("[popovertarget=nav-demos]").ClickAsync();
            await page.Locator($"#nav-demos a[href='{path}']").ClickAsync();
        }

        await FollowAsync("/charts");
        await page.WaitForSelectorAsync(World, new() { State = WaitForSelectorState.Detached });
        await page.GoBackAsync();
        await KeysWorkAsync(page);
        await FollowAsync("/charts");
        await page.WaitForSelectorAsync(World, new() { State = WaitForSelectorState.Detached });
        await FollowAsync("/maps");
        await KeysWorkAsync(page);

        Assert.Empty(fetched);
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__dxBlinks"));

        // Alaska and Hawaii each sit inside their own frame, at the lower left, and the lower 48
        // fill most of the width.
        string[] faults = await page.EvaluateAsync<string[]>("""
            () => {
              const svg = document.querySelector("svg.dx-map-svg[aria-label^='Active subscriptions by state,']");
              const frames = [...svg.querySelectorAll('rect.dx-map-inset')].map(r => r.getBBox());
              const box = name => [...svg.querySelectorAll('path')].find(p => p.getAttribute('aria-label').startsWith(name + ':')).getBBox();
              const inside = (b, f) => b.x >= f.x && b.y >= f.y && b.x + b.width <= f.x + f.width && b.y + b.height <= f.y + f.height;
              const bad = frames.length === 2 ? [] : [`${frames.length} frames`];
              ['Alaska', 'Hawaii'].forEach((n, i) => { if (!frames[i] || !inside(box(n), frames[i])) bad.push(`${n} is outside its frame`); });
              const texas = box('Texas'), washington = box('Washington'), maine = box('Maine');
              if (frames.some(f => f.x + f.width > texas.x + texas.width / 2)) bad.push('a frame is not at the lower left');
              if (maine.x + maine.width - washington.x < 0.75 * svg.viewBox.baseVal.width) bad.push('the lower 48 fill less than 75% of the width');
              return bad;
            }
            """);
        Assert.Empty(faults);
        await PlaywrightFixture.CloseAsync(page);
    }

    // DX-20: a key the map takes scrolls the page to its active region (ADR 0022), but not one that pans or zooms the
    // map: Shift+arrows pan and Ctrl+Up zooms with the page still, also once the region has left the map's view, where a
    // scroll to it would show nothing. Ctrl+H on that region then pans the map back to it with its tooltip showing,
    // rather than scroll the page.
    [SkippableFact]
    public async Task Keys_that_pan_or_zoom_the_world_map_leave_the_page_still_and_Ctrl_H_pans_back_to_the_region()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        const string Region = $"document.getElementById(document.querySelector(\"{World}\").getAttribute('aria-activedescendant') ?? '').getBoundingClientRect()";
        const string Tip = "() => { const t = document.querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)'); return t ? getComputedStyle(t).visibility : 'none'; }";
        // The page's scroll position once it has stopped moving: ten frames without a change.
        const string Settled =
            "() => new Promise(done => { let y = scrollY, still = 0; const frame = () => { still = scrollY === y ? still + 1 : 0; y = scrollY; "
            + "if (still >= 10) { done(y); } else { requestAnimationFrame(frame); } }; requestAnimationFrame(frame); })";
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/maps", World);
            await page.Mouse.MoveAsync(1, 1);   // off the map, so no hover tooltip takes over
            await page.Locator(World).EvaluateAsync("svg => { svg.focus({ preventScroll: true }); svg.scrollIntoView({ block: 'center' }); }");
            for (int i = 0; i < 4; i++)
            {
                await page.Keyboard.PressAsync("+");
            }

            await page.Keyboard.PressAsync("ArrowRight");   // Afghanistan, centred in the zoomed view
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'visible'");
            double y = await page.EvaluateAsync<double>(Settled);

            // The region crosses the viewport's top edge and leaves the view: about eight presses, where the map sits
            // in the page depends on the browser.
            for (int i = 0; i < 20 && !await page.EvaluateAsync<bool>($"() => {Region}.bottom < 0"); i++)
            {
                await page.Keyboard.PressAsync("Shift+ArrowDown");
            }

            await page.WaitForFunctionAsync($"() => {Region}.bottom < 0 && ({Tip})() === 'hidden'");
            Assert.Equal(y, await page.EvaluateAsync<double>(Settled));

            await page.Keyboard.PressAsync("Control+ArrowUp");
            await page.Keyboard.PressAsync("Control+ArrowUp");
            await page.WaitForFunctionAsync($"() => {Region}.bottom < -300");
            Assert.Equal(y, await page.EvaluateAsync<double>(Settled));

            await page.Keyboard.PressAsync("Control+h");
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'visible'");
            Assert.Equal(y, await page.EvaluateAsync<double>(Settled));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // DX-20: a zoom draws Russia larger than the map, and its box takes in parts the svg cuts off. A key that makes it
    // active, or a zoom key on it, scrolls the page only to show the part the map shows, which is in view here, so the
    // page stays still; and its tooltip goes beside that part's box, about 70 px from Russia's nearest drawn pixel, where
    // it lay over Spain, 320 px away.
    [SkippableFact]
    public async Task A_region_a_zoom_draws_larger_than_the_map_keeps_the_page_still_and_its_tooltip_beside_it()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        const string Tip = "() => { const t = document.querySelector('.dx-chart-tip:not(.dx-chart-tip-pending)'); return t ? getComputedStyle(t).visibility : 'none'; }";
        const string Settled =
            "() => new Promise(done => { let y = scrollY, still = 0; const frame = () => { still = scrollY === y ? still + 1 : 0; y = scrollY; "
            + "if (still >= 10) { done(y); } else { requestAnimationFrame(frame); } }; requestAnimationFrame(frame); })";
        // How far the tooltip lies from the nearest pixel the map draws of the active region.
        const string Gap = """
            svg => {
              const region = document.getElementById(svg.getAttribute('aria-activedescendant'));
              const tip = document.querySelector('.dx-chart-tip').getBoundingClientRect(), s = svg.getBoundingClientRect();
              let gap = Infinity;
              for (let x = Math.max(0, s.left) + 1; x < Math.min(innerWidth, s.right); x += 6) {
                for (let y = Math.max(0, s.top) + 1; y < Math.min(innerHeight, s.bottom); y += 6) {
                  if (document.elementsFromPoint(x, y).includes(region)) {
                    gap = Math.min(gap, Math.hypot(Math.max(tip.left - x, 0, x - tip.right), Math.max(tip.top - y, 0, y - tip.bottom)));
                  }
                }
              }
              return gap;
            }
            """;
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/maps", World);
            await page.Mouse.MoveAsync(1, 1);   // off the map, so no hover tooltip takes over
            ILocator map = page.Locator(World);
            await map.EvaluateAsync("svg => { svg.focus({ preventScroll: true }); svg.scrollIntoView({ block: 'center' }); }");
            for (int i = 0; i < 4; i++)
            {
                await page.Keyboard.PressAsync("+");
            }

            double y = await page.EvaluateAsync<double>(Settled);
            await page.Keyboard.PressAsync("r");
            await page.Keyboard.PressAsync("r");
            await Assertions.Expect(page.Locator(".dx-chart-tip")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("^Russia: "));
            await page.WaitForFunctionAsync($"() => ({Tip})() === 'visible'");
            Assert.True(await map.EvaluateAsync<bool>("""
                svg => { const m = document.getElementById(svg.getAttribute('aria-activedescendant')).getBoundingClientRect(), s = svg.getBoundingClientRect();
                  return m.left < s.left || m.right > s.right || m.top < s.top || m.bottom > s.bottom; }
                """), "Russia's box lies inside the map: not the case this guards.");
            Assert.Equal(y, await page.EvaluateAsync<double>(Settled));
            double gap = await map.EvaluateAsync<double>(Gap);
            Assert.True(gap < 100, $"The tooltip is {gap} px from Russia as the map draws it.");

            string? view = await map.GetAttributeAsync("viewBox");
            await page.Keyboard.PressAsync("Control+ArrowUp");
            await Assertions.Expect(map).Not.ToHaveAttributeAsync("viewBox", view!);
            Assert.Equal(y, await page.EvaluateAsync<double>(Settled));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // DX-23: what only a browser shows of the world map's Zoomable. The wheel zooms without
    // scrolling the page, a real drag (with the width measured through the interop) pans and
    // selects nothing, and the focus ring stays thin at any zoom: its copy of the shape lives in the
    // <use>'s shadow tree, which inherits the map's stroke effect but matches no selector through it.
    // DX-20: Escape first, which once took the map's name and the wheel's preventDefault with the active mark.
    [SkippableFact]
    public async Task The_world_map_zooms_by_wheel_without_scrolling_pans_by_drag_and_keeps_its_ring_thin()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/maps", World);
        await KeysWorkAsync(page);
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForFunctionAsync("() => !document.activeElement.hasAttribute('aria-activedescendant')");
        Assert.Equal("Made-up score by country", await page.EvaluateAsync<string?>("() => document.activeElement.getAttribute('aria-label')"));
        ILocator map = page.Locator(World);
        await map.ScrollIntoViewIfNeededAsync();
        LocatorBoundingBoxResult box = (await map.BoundingBoxAsync())!;
        float cx = box.X + (box.Width / 2), cy = box.Y + (box.Height / 2);
        double scrolled = await page.EvaluateAsync<double>("() => scrollY");
        const string Changed = "([sel, old]) => document.querySelector(sel).getAttribute('viewBox') !== old";

        string? full = await map.GetAttributeAsync("viewBox");
        // The page scrolls after the zoom has drawn, so scrollY alone can be read too soon: the wheel must be cancelled.
        await page.EvaluateAsync("() => addEventListener('wheel', e => { window.__dxWheelCancelled = e.defaultPrevented; })");
        await page.Mouse.MoveAsync(cx, cy);
        await page.Mouse.WheelAsync(0, -300);
        await page.WaitForFunctionAsync(Changed, new object?[] { World, full });
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxWheelCancelled === true"), "The wheel over the map scrolls the page too.");
        Assert.Equal(scrolled, await page.EvaluateAsync<double>("() => scrollY"));
        Assert.StartsWith("Zoom 135", await page.Locator(".dx-map-zoom-level").First.TextContentAsync(), StringComparison.Ordinal);

        string? zoomed = await map.GetAttributeAsync("viewBox");
        await page.Mouse.DownAsync();
        for (int k = 1; k <= 8; k++)
        {
            await page.Mouse.MoveAsync(cx - (k * 10), cy - (k * 5));
        }

        await page.Mouse.UpAsync();
        await page.WaitForFunctionAsync(Changed, new object?[] { World, zoomed });
        Assert.Equal("(none)", await page.Locator("p.dx-demo-meta strong").Nth(2).TextContentAsync());

        await map.FocusAsync();
        await page.Keyboard.PressAsync("End");   // after Escape the first key comes back in at the first country
        await page.Keyboard.PressAsync("End");
        await page.GetByRole(AriaRole.Button, new() { Name = "Zoom to Zimbabwe", Exact = true }).ClickAsync();
        await page.WaitForFunctionAsync("sel => document.querySelector(sel + ' use.dx-map-ring') && document.querySelector(sel).viewBox.baseVal.width < 100", World);
        Assert.Equal("non-scaling-stroke", await page.EvaluateAsync<string>(
            "sel => getComputedStyle(document.querySelector(sel + ' use.dx-map-ring')).getPropertyValue('--dx-map-stroke-effect').trim()", World));
        await PlaywrightFixture.CloseAsync(page);
    }

    // After enhanced navigation the prerendered copy shows first and ignores keys, so the maps are
    // interactive once Home on the world map names its first country.
    private static async Task KeysWorkAsync(IPage page)
    {
        // Firefox stops answering while the maps parse and draw: 3.6 s on a fast machine, 30 s and more on CI's (DX-39).
        page.SetDefaultTimeout(120_000);
        ILocator status = page.Locator(".dx-map-status").Nth(2);
        for (int i = 0; i < 240 && !((await status.TextContentAsync()) ?? "").StartsWith("Afghanistan: ", StringComparison.Ordinal); i++)
        {
            await page.Locator(World).FocusAsync();
            await page.Keyboard.PressAsync("Home");
            await page.WaitForTimeoutAsync(250);
        }

        Assert.StartsWith("Afghanistan: ", await status.TextContentAsync(), StringComparison.Ordinal);
    }
}
