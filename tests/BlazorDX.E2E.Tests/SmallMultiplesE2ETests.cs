using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DxSmallMultiples' grid fills a row before starting the next, left to right, or right to left under
/// dir="rtl", and Tab moves through its charts in that order (WCAG 1.3.2, 2.4.3, DX-24). Its columns
/// are the charts' Width, so each draws at its own size, and on a phone they stack in one column
/// without the page scrolling sideways. Only a browser lays the grid out.
/// </summary>
[Collection("e2e")]
public sealed class SmallMultiplesE2ETests(PlaywrightFixture fx)
{
    // The first DxSmallMultiples' multiples, in DOM order, as [inline start, top, inline end] in px.
    private const string Boxes = """
        (rtl) => [...document.querySelector('.dx-small-multiples').querySelectorAll('.dx-small-multiple')]
          .map(e => { const r = e.getBoundingClientRect(); return rtl ? [-r.right, r.top, -r.left] : [r.left, r.top, r.right]; })
        """;

    // Each chart's drawing (its content box: the svg's 1px border is outside it) over its Width.
    private const string Scales = """
        () => [...document.querySelectorAll('.dx-small-multiple .dx-chart-svg')].map(s => s.clientWidth / s.viewBox.baseVal.width)
        """;

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_multiples_fill_each_row_in_reading_order_and_Tab_follows_them(bool rtl)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync(
                $"{fx.BaseUrl}/small-multiples{(rtl ? "?dir=rtl" : string.Empty)}", ".dx-small-multiple svg[role=application]");

            double[][] boxes = await page.EvaluateAsync<double[][]>(Boxes, rtl);
            Assert.Equal(4, boxes.Length);
            Assert.All(await page.EvaluateAsync<double[]>(Scales), k => Assert.Equal(1.0, k, 3));
            Assert.Equal(boxes[0][1], boxes[1][1], 1);   // at 1280 px the first row holds more than one
            for (int i = 1; i < boxes.Length; i++)
            {
                if (Math.Abs(boxes[i][1] - boxes[i - 1][1]) < 1)
                {
                    Assert.True(boxes[i][0] >= boxes[i - 1][2], $"Multiple {i} is not after multiple {i - 1} in its row.");
                }
                else
                {
                    Assert.True(boxes[i][1] > boxes[i - 1][1], $"Multiple {i} is above multiple {i - 1}.");
                    Assert.Equal(boxes[0][0], boxes[i][0], 1);   // a new row starts at the inline start
                }
            }

            ILocator charts = page.Locator(".dx-small-multiples").First.Locator(".dx-small-multiple svg[role=application]");
            await charts.First.FocusAsync();
            for (int i = 1; i < boxes.Length; i++)
            {
                await page.Keyboard.PressAsync("Tab");
                await Assertions.Expect(charts.Nth(i)).ToBeFocusedAsync();
            }
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task On_a_phone_the_multiples_stack_in_one_column_at_their_own_size()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.SetViewportSizeAsync(375, 812);
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/small-multiples", ".dx-small-multiple svg[role=application]");

            double[][] boxes = await page.EvaluateAsync<double[][]>(Boxes, false);
            Assert.All(boxes, b => Assert.Equal(boxes[0][0], b[0], 1));
            Assert.All(await page.EvaluateAsync<double[]>(Scales), k => Assert.Equal(1.0, k, 3));
            Assert.True(
                await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth"),
                "/small-multiples scrolls sideways on a phone.");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
