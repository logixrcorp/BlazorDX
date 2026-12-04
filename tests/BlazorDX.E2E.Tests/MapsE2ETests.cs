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

    // DX-23: what only a browser shows of the world map's Zoomable. The wheel zooms without
    // scrolling the page, a real drag (with the width measured through the interop) pans and
    // selects nothing, and the focus ring stays thin at any zoom: its copy of the shape lives in the
    // <use>'s shadow tree, which inherits the map's stroke effect but matches no selector through it.
    [SkippableFact]
    public async Task The_world_map_zooms_by_wheel_without_scrolling_pans_by_drag_and_keeps_its_ring_thin()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/maps", World);
        await KeysWorkAsync(page);
        ILocator map = page.Locator(World);
        await map.ScrollIntoViewIfNeededAsync();
        LocatorBoundingBoxResult box = (await map.BoundingBoxAsync())!;
        float cx = box.X + (box.Width / 2), cy = box.Y + (box.Height / 2);
        double scrolled = await page.EvaluateAsync<double>("() => scrollY");
        const string Changed = "([sel, old]) => document.querySelector(sel).getAttribute('viewBox') !== old";

        string? full = await map.GetAttributeAsync("viewBox");
        await page.Mouse.MoveAsync(cx, cy);
        await page.Mouse.WheelAsync(0, -300);
        await page.WaitForFunctionAsync(Changed, new object?[] { World, full });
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
