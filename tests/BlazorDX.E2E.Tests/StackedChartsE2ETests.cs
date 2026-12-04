using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DX-25: a 100% stacked bar chart's percent axis as a real browser lays it out. bUnit checks the tick
/// text; only a browser applies bidi, which shows "100 %" as "% 100" in a right-to-left paragraph, and
/// RTL's flip of what text-anchor "end" means, which runs a tick label on over the bars.
/// </summary>
[Collection("e2e")]
public sealed class StackedChartsE2ETests(PlaywrightFixture fx)
{
    [SkippableTheory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public async Task Percent_ticks_read_left_to_right_and_end_before_the_bars(string dir)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts-stacked?dir={dir}", ".dx-stacked-tick");

            // Per tick: [box left, box right, first char x, last char x, the first bar's left edge], in svg units.
            double[][] ticks = await page.EvaluateAsync<double[][]>(
                """
                () => {
                  const chart = document.querySelector('.dx-stacked-chart');
                  const bar = chart.querySelector('rect.dx-bar-rect').x.baseVal.value;
                  return [...chart.querySelectorAll('text.dx-stacked-tick')].map(t => {
                    const box = t.getBBox();
                    return [box.x, box.x + box.width, t.getStartPositionOfChar(0).x,
                            t.getStartPositionOfChar(t.getNumberOfChars() - 1).x, bar];
                  });
                }
                """);

            Assert.Equal(5, ticks.Length);
            Assert.All(ticks, t =>
            {
                Assert.True(t[0] >= 0, $"a tick starts at {t[0]}, off the chart");
                Assert.True(t[1] <= t[4], $"a tick ends at {t[1]}, over the bars from {t[4]}");
                Assert.True(t[2] < t[3], $"a tick's first character is at {t[2]}, its last at {t[3]}");
            });
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
