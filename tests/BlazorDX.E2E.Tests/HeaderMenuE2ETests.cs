using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// The site header's 2 menus (DX-35). They hold every demo page's link, so they have to
/// work before WebAssembly loads and without JavaScript, and to get out of the way again.
/// </summary>
[Collection("e2e")]
public sealed class HeaderMenuE2ETests(PlaywrightFixture fx)
{
    private const string Button = "[popovertarget=nav-demos]";
    private const string Open = "#nav-demos:popover-open";
    private const string TreeGrid = "#nav-demos a[href='/tree']";

    // What the header and the footer linked before the menus.
    private const string Linked = """
        / /app /barcodes /calendar /chart-tooltips /charts /charts-multi /charts-stacked /chat /command /controls
        /dashboard /dialog /docs /docviewer /drilldown /ecm /elements /errors /excel /excel-edit /export /faq
        /feedback /files /filter-url /formatting /forms /gantt /grid /hotkeys /hr /htmx /htmx/doc /imageeditor
        /kanban /keyboard /kpi /layout /mail /maps /markdown /menu /overlays /paging /pickers /pivot /popover
        /powerbi /privacy /query /rating /remote /reports /richtext /sales /scheduler /select /select#multi-select
        /slicers /small-multiples /sortable /structure /support /theme /tiles /transfer /tree /virtualize /wizard
        /word /word-edit https://github.com/logixrcorp/BlazorDX
        """;

    [SkippableFact]
    public async Task The_header_is_one_row_and_the_server_still_sends_every_link()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            IResponse? response = await page.GotoAsync($"{fx.BaseUrl}/faq", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });
            string html = await response!.TextAsync();
            Assert.DoesNotContain(
                Linked.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries),
                href => !html.Contains($"href=\"{href}\"", StringComparison.Ordinal));

            foreach (int width in new[] { 320, 390, 768, 1280, 1920 })
            {
                await page.SetViewportSizeAsync(width, 800);
                Assert.Equal(string.Empty, await page.EvaluateAsync<string>("""
                    () => {
                        const items = [...document.querySelectorAll('.dx-nav > :is(a, button)')].map(e => e.getBoundingClientRect());
                        const row = new Set(items.map(r => Math.round(r.top))).size === 1 && document.querySelector('.dx-nav').offsetHeight < 60;
                        return row && items.length === 5 && items.every(r => r.width > 20 && r.right <= innerWidth) ? '' : `${innerWidth} px: ${JSON.stringify(items)}`;
                    }
                    """));
            }
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task A_followed_link_closes_the_menu_though_enhanced_navigation_keeps_the_document()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoAsync($"{fx.BaseUrl}/faq", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });
            await page.WaitForFunctionAsync("() => !!window.Blazor", null, new PageWaitForFunctionOptions { Timeout = 60_000 });
            // The menu has to be gone by the end of the click, not when the new page gets focus: until WebAssembly has
            // started, the new page can keep the browser from painting for seconds.
            await page.EvaluateAsync("""
                () => {
                    document.addEventListener('click', () => { window.openAfterClick = !!document.querySelector(':popover-open'); });
                    document.addEventListener('focusin', e => { window.focused = e.target.tagName; });
                }
                """);

            await page.Locator(Button).ClickAsync();
            await page.Locator(TreeGrid).ClickAsync();
            await page.WaitForFunctionAsync("() => location.pathname === '/tree' && document.querySelector('h1').textContent.includes('TreeGrid')");

            // Both variables also show that this is still the first page's document. A closing menu gives focus back to
            // its button, and the new page's h1 gets it after that.
            Assert.False(await page.EvaluateAsync<bool?>("() => window.openAfterClick"));
            await page.WaitForFunctionAsync("() => window.focused === 'H1'");

            // A link to the page already open navigates nowhere, so nothing else would close the menu.
            await page.Locator(Button).ClickAsync();
            await page.Locator(TreeGrid).ClickAsync();
            await Assertions.Expect(page.Locator(Open)).ToHaveCountAsync(0);

            // Opening a link in a new tab leaves the menu open for the next one.
            await page.Locator(Button).ClickAsync();
            await page.Locator(TreeGrid).ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.ControlOrMeta] });
            await Assertions.Expect(page.Locator(Open)).ToHaveCountAsync(1);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task The_keyboard_opens_the_menu_Escape_gives_focus_back_and_moving_on_closes_it()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoAsync($"{fx.BaseUrl}/faq", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });

            await page.Locator(Button).PressAsync("Enter");
            await page.Locator(TreeGrid).FocusAsync();
            await page.Keyboard.PressAsync("Escape");
            await Assertions.Expect(page.Locator(Open)).ToHaveCountAsync(0);
            await Assertions.Expect(page.Locator(Button)).ToBeFocusedAsync();

            await page.Keyboard.PressAsync("Enter");
            await Assertions.Expect(page.Locator(Open)).ToHaveCountAsync(1);
            await page.Locator("#nav-demos a").Last.PressAsync("Tab");
            await Assertions.Expect(page.Locator(Open)).ToHaveCountAsync(0);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task Forced_colors_keep_the_menu_arrows_and_mark_the_current_item()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.EmulateMediaAsync(new PageEmulateMediaOptions { ForcedColors = ForcedColors.Active });
            await page.GotoAsync($"{fx.BaseUrl}/app", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });

            // The browser drops shadows and paints transparent borders, so neither can be the mark or the arrow.
            Assert.Equal(string.Empty, await page.EvaluateAsync<string>("""
                () => {
                    const look = (s, part) => { const c = getComputedStyle(document.querySelector(s), part); return `${c.boxShadow} ${c.borderWidth}`; };
                    return [
                        look('.dx-nav > [popovertarget=nav-apps]') === look('.dx-nav > [popovertarget=nav-demos]') && 'header',
                        look('.app-nav > .active') === look('.app-nav > a:not(.active)') && 'app nav',
                        !look('.dx-nav > [popovertarget=nav-apps]', '::after').endsWith(' 0px') && 'arrow',
                    ].filter(Boolean).join();
                }
                """));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task The_menu_works_on_a_phone_without_JavaScript()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage scripted = await fx.NewPageAsync();
        IPage page = await scripted.Context.Browser!.NewPageAsync(new BrowserNewPageOptions { JavaScriptEnabled = false, ViewportSize = new() { Width = 390, Height = 700 } });
        try
        {
            await page.GotoAsync($"{fx.BaseUrl}/faq", new PageGotoOptions { Timeout = 60_000 });
            await Assertions.Expect(page.Locator(TreeGrid)).ToBeHiddenAsync();
            await page.Locator(Button).ClickAsync();
            await page.Locator("#nav-demos a").Last.ClickAsync();
            await page.WaitForURLAsync("**/powerbi");
            await Assertions.Expect(page.Locator(TreeGrid)).ToBeHiddenAsync();
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
            await PlaywrightFixture.CloseAsync(scripted);
        }
    }
}
