using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DX-17: Escape, or choosing an item, closes a popup and hands focus back to what opened it (WCAG
/// 2.4.3, the WAI-ARIA dialog, menu button and combobox patterns); the panel went with focus in it,
/// so focus fell to the page body. Tab on an open DxSelect chooses the focused option, then moves on.
/// The overlay bridge moves focus in the browser, which bUnit cannot see.
/// </summary>
[Collection("e2e")]
public sealed class PopupFocusReturnE2ETests(PlaywrightFixture fx)
{
    [SkippableTheory]
    [InlineData("/select", ".dx-select-trigger", ".dx-select-panel")]
    [InlineData("/menu", ".dx-menu-trigger", ".dx-menu-panel")]
    [InlineData("/elements", ".dx-split-button .dx-menu-trigger", ".dx-menu-panel")]
    [InlineData("/pickers", ".dx-date-trigger", ".dx-date-panel")]
    [InlineData("/pickers", ".dx-daterange .dx-date-trigger", ".dx-date-panel")]
    [InlineData("/dialog", ".dx-btn-primary", ".dx-dialog-panel")]
    [InlineData("/overlays", ".dx-btn-primary", ".dx-sheet-panel")]
    [InlineData("/command", ".dx-btn-primary", ".dx-cmdk-panel")]
    [InlineData("/hotkeys", ".dx-btn-primary", ".dx-keys-panel")]
    public async Task Escape_and_choosing_return_focus_to_the_opener(string route, string openerSelector, string panelSelector)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}", openerSelector);
        ILocator opener = page.Locator(openerSelector).First;
        ILocator panel = page.Locator(panelSelector);

        await OpenFromAsync(page, opener, panelSelector);
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(panel).ToHaveCountAsync(0);
        await Assertions.Expect(opener).ToBeFocusedAsync();

        // Enter chooses the option, item, day or command (or presses the dialog's first button).
        await OpenFromAsync(page, opener, panelSelector);
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(panel).ToHaveCountAsync(0);
        await Assertions.Expect(opener).ToBeFocusedAsync();
    }

    // A click on a popup's text moves focus to the nearest focusable ancestor, here the <main
    // tabindex="-1"> DxSkipLink asks for, outside the panel: Escape still hands focus back.
    [SkippableTheory]
    [InlineData("/dialog", ".dx-btn-primary", ".dx-dialog-panel", ".dx-dialog-panel p")]
    [InlineData("/overlays", ".dx-btn-primary", ".dx-sheet-panel", ".dx-sheet-panel p")]
    [InlineData("/pickers", ".dx-date-trigger", ".dx-date-panel", ".dx-date-month")]
    public async Task Escape_after_a_click_on_the_popups_text_returns_focus_to_the_opener(
        string route, string openerSelector, string panelSelector, string textSelector)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}", openerSelector);
        ILocator opener = page.Locator(openerSelector).First;

        await OpenFromAsync(page, opener, panelSelector);
        await page.Locator(textSelector).First.ClickAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator(panelSelector)).ToHaveCountAsync(0);
        await Assertions.Expect(opener).ToBeFocusedAsync();
    }

    // Escape on a popup inside a dialog closes only the popup: its own handler used to close it before
    // the shared Escape listener ran, which then found the dialog topmost and closed that too.
    [SkippableTheory]
    [InlineData(".dx-select-trigger", ".dx-select-panel")]
    [InlineData(".dx-date-trigger", ".dx-date-panel")]
    public async Task Escape_on_a_popup_in_a_dialog_closes_only_the_popup(string triggerSelector, string panelSelector)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/dialog", ".dx-btn-primary");
        ILocator dialog = page.Locator(".dx-dialog-panel");
        ILocator trigger = dialog.Locator(triggerSelector);

        await OpenFromAsync(page, page.GetByRole(AriaRole.Button, new() { Name = "Edit project", Exact = true }), ".dx-dialog-panel");
        await OpenFromAsync(page, trigger, panelSelector);
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator(panelSelector)).ToHaveCountAsync(0);
        await Assertions.Expect(trigger).ToBeFocusedAsync();
        await Assertions.Expect(dialog).ToHaveCountAsync(1);
    }

    [SkippableFact]
    public async Task Escape_on_a_month_button_closes_the_calendar_on_its_trigger()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/pickers", ".dx-date-trigger");
        ILocator trigger = page.Locator(".dx-date-trigger").First;

        await OpenFromAsync(page, trigger, ".dx-date-panel");
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Next month" })).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator(".dx-date-panel")).ToHaveCountAsync(0);
        await Assertions.Expect(trigger).ToBeFocusedAsync();
    }

    [SkippableFact]
    public async Task Escape_and_choosing_return_focus_to_what_had_it_when_the_context_menu_opened()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/overlays", ".dx-ctx-region");

        // A focusable row inside the region, as a consumer's grid or list would have.
        ILocator row = page.Locator(".dx-ctx-region > *").First;
        await row.EvaluateAsync("el => el.tabIndex = 0");
        ILocator first = page.GetByRole(AriaRole.Menuitem, new() { Name = "Cut" });

        await row.FocusAsync();   // WebKit's right-click may not focus it
        await row.ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(first).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator(".dx-ctx-menu")).ToHaveCountAsync(0);
        await Assertions.Expect(row).ToBeFocusedAsync();

        await row.FocusAsync();
        await row.ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(first).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.Locator(".dx-ctx-menu")).ToHaveCountAsync(0);
        await Assertions.Expect(row).ToBeFocusedAsync();
    }

    [SkippableFact]
    public async Task Tab_on_an_open_select_chooses_the_focused_option_and_moves_on()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/select", ".dx-select-trigger");
        ILocator trigger = page.Locator(".dx-select-trigger");

        await trigger.FocusAsync();
        await page.Keyboard.PressAsync("ArrowDown");   // open on Austin
        await page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(page.GetByRole(AriaRole.Option, new() { Name = "Berlin" })).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Tab");

        await Assertions.Expect(page.Locator(".dx-select-panel")).ToHaveCountAsync(0);
        await Assertions.Expect(trigger).ToContainTextAsync("Berlin");
        await page.WaitForFunctionAsync(
            "() => document.activeElement !== document.body && !document.activeElement.closest('.dx-select-root')",
            null,
            new PageWaitForFunctionOptions { Timeout = 10_000 });
    }

    // A press on DxComboBox's list outside an option (here its padding) took focus off the input. Choosing an
    // option then handed focus back to the input as the list left, and the input reopens on focus: aria-expanded
    // stayed "true", with aria-controls and aria-activedescendant naming a list no longer in the document.
    [SkippableFact]
    public async Task A_press_on_the_combo_lists_padding_keeps_focus_in_the_input_and_choosing_closes_it()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/pickers", ".dx-combo-input");
        ILocator input = page.Locator(".dx-combo-input");
        ILocator list = page.Locator(".dx-combo-root .dx-select-panel");

        await input.ClickAsync();
        var box = (await list.BoundingBoxAsync())!;
        await page.Mouse.ClickAsync(box.X + box.Width - 2, box.Y + (box.Height / 2));
        await Assertions.Expect(input).ToBeFocusedAsync();
        await list.GetByRole(AriaRole.Option).Nth(1).ClickAsync();

        await Assertions.Expect(list).ToHaveCountAsync(0);
        await Assertions.Expect(input).ToHaveAttributeAsync("aria-expanded", "false");
        Assert.Null(await input.GetAttributeAsync("aria-controls"));
        await Assertions.Expect(input).ToBeFocusedAsync();
    }

    /// <summary>Opens the popup from the keyboard and waits until focus is inside its panel.</summary>
    private static async Task OpenFromAsync(IPage page, ILocator opener, string panelSelector)
    {
        await opener.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await page.WaitForFunctionAsync(
            "(sel) => !!document.activeElement.closest(sel)",
            panelSelector,
            new PageWaitForFunctionOptions { Timeout = 10_000 });
    }
}
