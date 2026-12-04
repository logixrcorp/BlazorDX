using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DX-41: in the week view a click on an event selects it, and dragging still moves one or sweeps out a new one.
/// The grid captured the pointer on every press, so the browser sent the click to the grid and nothing was selected.
/// </summary>
[Collection("e2e")]
public sealed class SchedulerMouseE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task A_click_selects_an_event_and_a_drag_moves_one_or_creates_one()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/scheduler", ".dx-sched-event");
            ILocator lastAction = page.GetByText("Last action:");

            // The first column (Monday) is empty in its lower half. Until the drag script has loaded a sweep does nothing.
            LocatorBoundingBoxResult monday = await BoxAsync(page.Locator(".dx-sched-col").First);
            for (int i = 0; i < 20 && !(await lastAction.InnerTextAsync()).Contains("Created event", StringComparison.Ordinal); i++)
            {
                await DragAsync(page, monday.X + (monday.Width / 2), monday.Y + (monday.Height * 0.6f), 60);
                await page.WaitForTimeoutAsync(250);
            }

            await Assertions.Expect(lastAction).ToContainTextAsync("Created event");

            ILocator retro = page.Locator(".dx-sched-event", new PageLocatorOptions { HasText = "Retro" });
            await retro.ClickAsync();
            await Assertions.Expect(lastAction).ToContainTextAsync("Selected \"Retro\"");

            LocatorBoundingBoxResult box = await BoxAsync(retro);
            await DragAsync(page, box.X + (box.Width / 2), box.Y + (box.Height / 2), -2 * box.Height);
            await Assertions.Expect(lastAction).ToContainTextAsync("Moved \"Retro\"");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    private static async Task<LocatorBoundingBoxResult> BoxAsync(ILocator locator)
    {
        await locator.ScrollIntoViewIfNeededAsync();
        return (await locator.BoundingBoxAsync())!;
    }

    private static async Task DragAsync(IPage page, float x, float y, float by)
    {
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x, y + by, new MouseMoveOptions { Steps = 6 });
        await page.Mouse.UpAsync();
    }
}
