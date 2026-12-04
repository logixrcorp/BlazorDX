using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DxMultiSelect's Space toggles the active option without leaving a space in the filter. Only a browser
/// shows the second half: the component drops the input event the Space raises and the renderer writes
/// the filter back over the input's text (SetUpdatesAttributeName), which bUnit's markup cannot see.
/// </summary>
[Collection("e2e")]
public sealed class MultiSelectE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task Space_toggles_the_active_option_without_typing_a_space()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/select", ".dx-ms-input");

        ILocator input = page.Locator(".dx-ms-input");
        await input.FocusAsync();
        await page.Keyboard.PressAsync("ArrowDown");   // open: Select all is active
        await page.Keyboard.PressAsync("ArrowDown");   // North America, chosen in the demo
        await page.Keyboard.PressAsync(" ");

        await page.WaitForFunctionAsync(
            "() => document.querySelectorAll('.dx-ms .dx-chip-label').length === 1", null,
            new PageWaitForFunctionOptions { Timeout = 10_000 });
        Assert.Equal(string.Empty, await input.InputValueAsync());
    }
}
