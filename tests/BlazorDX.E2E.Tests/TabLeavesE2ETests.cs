using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// Tab and Shift+Tab leave the roving widgets, or close their popup and move on (WCAG 2.1.2, DX-16).
/// A static keydown preventDefault cancelled Tab too, so focus could not leave them. The element that
/// holds focus carries data-dx-nav-keys now, and the library's one listener cancels only the keys that
/// would scroll the page; only a browser shows which keys were cancelled and where focus went.
/// </summary>
[Collection("e2e")]
public sealed class TabLeavesE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task Tab_and_Shift_Tab_leave_DxTabs_and_its_keys_do_not_scroll()
    {
        IPage page = await OpenAsync("/layout", "[role=tab]");
        ILocator selected = page.Locator("[role=tab][aria-selected=true]");
        await selected.FocusAsync();

        await NavigateAsync(page, "ArrowRight", "End", "Home");
        await Assertions.Expect(page.GetByRole(AriaRole.Tab, new() { Name = "Overview" })).ToBeFocusedAsync();

        await TabAsync(page, "Tab");
        await LeftAsync(page, ".dx-tablist");
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(selected).ToBeFocusedAsync();
        await TabAsync(page, "Shift+Tab");
        await LeftAsync(page, ".dx-tablist");
    }

    [SkippableFact]
    public async Task Tab_and_Shift_Tab_leave_DxListbox_and_its_keys_do_not_scroll()
    {
        IPage page = await OpenAsync("/pickers", ".dx-listbox [role=option]");
        ILocator active = page.Locator(".dx-listbox [role=option][tabindex='0']");
        await active.FocusAsync();

        await NavigateAsync(page, "ArrowDown", "End", "Space");
        await page.Keyboard.PressAsync("g");   // no typeahead here, but a letter is never cancelled
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['g'] === false"));

        await TabAsync(page, "Tab");
        await LeftAsync(page, ".dx-listbox");
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(active).ToBeFocusedAsync();
        await TabAsync(page, "Shift+Tab");
        await LeftAsync(page, ".dx-listbox");
    }

    // The two below: a list that scrolls and has no focusable child is a Tab stop in Chromium (DX-17).
    // Focus belongs in the combobox input, which reaches the options through aria-activedescendant.
    [SkippableFact]
    public async Task Tab_and_Shift_Tab_close_DxComboBox_and_move_on_never_to_its_list()
    {
        IPage page = await OpenAsync("/pickers", ".dx-combo-input");
        ILocator input = page.Locator(".dx-combo-input");
        ILocator list = page.Locator(".dx-combo-root [role=listbox]");
        await input.FocusAsync();   // opens the list
        Assert.True(await list.EvaluateAsync<bool>("e => e.scrollHeight > e.clientHeight"));

        await TabAsync(page, "Tab");
        await LeftAsync(page, ".dx-combo-root");
        await Assertions.Expect(list).ToHaveCountAsync(0);

        await TabAsync(page, "Shift+Tab");   // back in the input, which opens the list again
        await Assertions.Expect(input).ToBeFocusedAsync();
        await Assertions.Expect(list).ToHaveCountAsync(1);
        await TabAsync(page, "Shift+Tab");
        await LeftAsync(page, ".dx-combo-root");
        await Assertions.Expect(list).ToHaveCountAsync(0);
    }

    [SkippableFact]
    public async Task Tab_closes_DxMultiSelect_and_moves_on_never_to_its_list()
    {
        IPage page = await OpenAsync("/select", ".dx-ms-input");
        ILocator input = page.Locator(".dx-ms-input");
        ILocator list = page.Locator(".dx-ms [role=listbox]");
        await page.Locator(".dx-ms-clear").ClickAsync();   // nothing chosen: no Clear button after the input
        await Assertions.Expect(input).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        Assert.True(await list.EvaluateAsync<bool>("e => e.scrollHeight > e.clientHeight"));

        await TabAsync(page, "Tab");
        await LeftAsync(page, ".dx-ms");
        await Assertions.Expect(list).ToHaveCountAsync(0);
    }

    [SkippableFact]
    public async Task Tab_and_Shift_Tab_leave_DxSelect_or_close_its_listbox_and_its_keys_do_not_scroll()
    {
        IPage page = await OpenAsync("/select", ".dx-select-trigger");
        ILocator trigger = page.Locator(".dx-select-trigger");
        await trigger.FocusAsync();

        await TabAsync(page, "Tab");
        await LeftAsync(page, ".dx-select-root");
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(trigger).ToBeFocusedAsync();

        // Open: focus is on an option. APG: Tab closes the listbox and focus moves on.
        await NavigateAsync(page, "ArrowDown");
        await Assertions.Expect(page.GetByRole(AriaRole.Option, new() { Name = "Austin" })).ToBeFocusedAsync();
        await NavigateAsync(page, "ArrowDown", "End");
        await Assertions.Expect(page.GetByRole(AriaRole.Option, new() { Name = "Edinburgh" })).ToBeFocusedAsync();
        await TabAsync(page, "Tab");
        await Assertions.Expect(page.Locator(".dx-select-panel")).ToHaveCountAsync(0);
        await LeftAsync(page, ".dx-select-root");

        // Shift+Tab closes it too and lands on the trigger, the previous stop. It opens on Edinburgh,
        // which Tab chose (DX-17).
        await trigger.FocusAsync();
        await NavigateAsync(page, "ArrowDown");
        await Assertions.Expect(page.GetByRole(AriaRole.Option, new() { Name = "Edinburgh" })).ToBeFocusedAsync();
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(page.Locator(".dx-select-panel")).ToHaveCountAsync(0);
        await Assertions.Expect(trigger).ToBeFocusedAsync();
    }

    [SkippableFact]
    public async Task Tab_and_Shift_Tab_close_DxMenu_and_move_on_and_its_keys_do_not_scroll()
    {
        IPage page = await OpenAsync("/menu", ".dx-menu-trigger");
        ILocator trigger = page.Locator(".dx-menu-trigger");
        ILocator first = page.GetByRole(AriaRole.Menuitem, new() { Name = "Rename" });

        await trigger.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(first).ToBeFocusedAsync();
        await NavigateAsync(page, "ArrowDown", "End");
        await Assertions.Expect(page.GetByRole(AriaRole.Menuitem, new() { Name = "Delete" })).ToBeFocusedAsync();
        await TabAsync(page, "Tab");
        await Assertions.Expect(page.Locator(".dx-menu-panel")).ToHaveCountAsync(0);
        await LeftAsync(page, ".dx-menu-root");

        await trigger.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(first).ToBeFocusedAsync();
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(page.Locator(".dx-menu-panel")).ToHaveCountAsync(0);
        await Assertions.Expect(trigger).ToBeFocusedAsync();
    }

    [SkippableFact]
    public async Task Tab_and_Shift_Tab_close_DxContextMenu_and_move_on_and_its_keys_do_not_scroll()
    {
        IPage page = await OpenAsync("/overlays", ".dx-ctx-region");
        ILocator region = page.Locator(".dx-ctx-region");
        ILocator first = page.GetByRole(AriaRole.Menuitem, new() { Name = "Cut" });

        await region.ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(first).ToBeFocusedAsync();
        await NavigateAsync(page, "ArrowDown", "End");
        await Assertions.Expect(page.GetByRole(AriaRole.Menuitem, new() { Name = "Delete" })).ToBeFocusedAsync();
        await TabAsync(page, "Tab");
        await Assertions.Expect(page.Locator(".dx-ctx-menu")).ToHaveCountAsync(0);
        await LeftAsync(page, ".dx-ctx-menu");

        await region.ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(first).ToBeFocusedAsync();
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(page.Locator(".dx-ctx-menu")).ToHaveCountAsync(0);
        await LeftAsync(page, ".dx-ctx-menu");
    }

    [SkippableFact]
    public async Task Tab_and_Shift_Tab_leave_DxDatePicker_or_close_its_calendar_and_its_keys_do_not_scroll()
    {
        IPage page = await OpenAsync("/pickers", ".dx-date-trigger");
        ILocator root = page.Locator(".dx-date-root").First;
        ILocator trigger = root.Locator(".dx-date-trigger");
        ILocator grid = root.Locator("[role=grid]");
        await trigger.FocusAsync();

        await TabAsync(page, "Tab");
        await LeftAsync(page, ".dx-date-root");
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(trigger).ToBeFocusedAsync();

        // Open: the grid holds focus. The grid is the popup's last stop, so Tab closes it and moves on.
        await NavigateAsync(page, "ArrowDown");
        await Assertions.Expect(grid).ToBeFocusedAsync();
        await NavigateAsync(page, "ArrowDown", "PageDown", "Home", "End", "ArrowLeft");
        await TabAsync(page, "Tab");
        await Assertions.Expect(root.Locator(".dx-date-panel")).ToHaveCountAsync(0);
        await LeftAsync(page, ".dx-date-root");

        // Shift+Tab walks back through the month buttons, and leaving them closes it on the trigger.
        await trigger.FocusAsync();
        await NavigateAsync(page, "ArrowDown");
        await Assertions.Expect(grid).ToBeFocusedAsync();
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(root.GetByRole(AriaRole.Button, new() { Name = "Next month" })).ToBeFocusedAsync();
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(root.GetByRole(AriaRole.Button, new() { Name = "Previous month" })).ToBeFocusedAsync();
        await TabAsync(page, "Shift+Tab");
        await Assertions.Expect(root.Locator(".dx-date-panel")).ToHaveCountAsync(0);
        await Assertions.Expect(trigger).ToBeFocusedAsync();
    }

    private async Task<IPage> OpenAsync(string route, string readySelector)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}", readySelector);

        // Read at the window, after every listener on the way has had its say.
        await page.EvaluateAsync(
            "() => { window.__dxPrevented = {}; addEventListener('keydown', e => { window.__dxPrevented[e.key] = e.defaultPrevented; }); }");
        return page;
    }

    /// <summary>Presses each key; each must be cancelled, and the page must not scroll.</summary>
    private static async Task NavigateAsync(IPage page, params string[] keys)
    {
        double scrollY = await page.EvaluateAsync<double>("() => window.scrollY");
        foreach (string key in keys)
        {
            await page.Keyboard.PressAsync(key);
            string recorded = key == "Space" ? " " : key;
            Assert.True(await page.EvaluateAsync<bool>("(k) => window.__dxPrevented[k] === true", recorded), key);
        }

        Assert.Equal(scrollY, await page.EvaluateAsync<double>("() => window.scrollY"));
    }

    private static async Task TabAsync(IPage page, string key)
    {
        await page.Keyboard.PressAsync(key);
        Assert.True(await page.EvaluateAsync<bool>("() => window.__dxPrevented['Tab'] === false"), key);
    }

    /// <summary>Waits until focus is on an element outside <paramref name="widget"/> (not the body).</summary>
    private static Task LeftAsync(IPage page, string widget) =>
        page.WaitForFunctionAsync(
            "(sel) => document.activeElement !== document.body && !document.activeElement.closest(sel)",
            widget,
            new PageWaitForFunctionOptions { Timeout = 10_000 });
}
