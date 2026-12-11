using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DX-6: the combo chart's signed axis as a real browser lays it out. bUnit checks the tick text;
/// only a browser applies bidi, which shows "-20" as "20-" in a right-to-left paragraph. DX-18: every
/// chart's SVG text sits under RTL where it does in LTR.
/// </summary>
[Collection("e2e")]
public sealed class ComboChartE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task A_negative_tick_keeps_its_minus_on_the_left_under_rtl()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}/charts-multi?dir=rtl", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });

        // The left edge of the minus sign and of the first digit, in one in-page call.
        double[] lefts = await page.EvaluateAsync<double[]>(
            """
            () => {
              const tick = [...document.querySelectorAll('.dx-combo-axis-end > span')].find(s => s.textContent.startsWith('-'));
              const range = document.createRange();
              return [0, 1].map(i => {
                range.setStart(tick.firstChild, i);
                range.setEnd(tick.firstChild, i + 1);
                return range.getBoundingClientRect().left;
              });
            }
            """);

        Assert.True(lefts[0] < lefts[1], $"minus at {lefts[0]}, first digit at {lefts[1]}");
    }

    // DxBarChart's value labels are SVG text, where RTL also flips what text-anchor "end" means: the
    // horizontal chart's "-15" would read "15-" and lie over its own bar.
    [SkippableFact]
    public async Task A_negative_bar_value_keeps_its_minus_on_the_left_and_clear_of_its_bar_under_rtl()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}/charts-multi?dir=rtl", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });

        // [minus x, first digit x, label's right edge, its bar's left edge]; its bar is the one in its row.
        double[] at = await page.EvaluateAsync<double[]>(
            """
            () => {
              const label = [...document.querySelectorAll('.dx-bar-value')].find(t => t.textContent.startsWith('-'));
              const box = label.getBBox(), y = label.y.baseVal.getItem(0).value;
              const bar = [...label.ownerSVGElement.querySelectorAll('rect.dx-bar-rect')]
                .find(r => r.y.baseVal.value <= y && y <= r.y.baseVal.value + r.height.baseVal.value);
              return [label.getStartPositionOfChar(0).x, label.getStartPositionOfChar(1).x,
                      box.x + box.width, bar.x.baseVal.value];
            }
            """);

        Assert.True(at[0] < at[1], $"minus at {at[0]}, first digit at {at[1]}");
        Assert.True(at[2] <= at[3], $"label ends at {at[2]}, its bar starts at {at[3]}");
    }

    // The category labels flip the same way: anchored "end" before the bars, under RTL each began at
    // its anchor and ran on to the right, over the bars when no value is negative (a negative value's
    // padding happened to leave room). Where a label sits does not depend on the values.
    [SkippableTheory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public async Task A_horizontal_bar_category_label_ends_before_the_bars_and_reads_in_the_page_direction(string dir)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoAsync($"{fx.BaseUrl}/charts-multi?dir={dir}", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });

            // Per label: [box left, box right, its anchor x, the bars' left edge, 1 when it reads RTL].
            double[][] labels = await page.EvaluateAsync<double[][]>(
                """
                () => {
                  const svg = document.querySelector('[aria-labelledby="negative-bars"] svg');
                  const bars = Math.min(...[...svg.querySelectorAll('.dx-bar-rect')].map(r => r.x.baseVal.value));
                  return [...svg.querySelectorAll('.dx-bar-label')].map(t => {
                    const box = t.getBBox();
                    return [box.x, box.x + box.width, t.x.baseVal[0].value, bars, getComputedStyle(t).direction === 'rtl' ? 1 : 0];
                  });
                }
                """);

            Assert.Equal(6, labels.Length);
            Assert.All(labels, l =>
            {
                Assert.True(Math.Abs(l[1] - l[2]) < 1 && l[0] < l[2], $"label {l[0]}..{l[1]}, anchored at {l[2]}");
                Assert.True(l[1] <= l[3], $"label ends at {l[1]}, the bars start at {l[3]}");
                Assert.Equal(dir == "rtl" ? 1 : 0, l[4]);
            });
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // Under RTL the plot is mirrored and its first category is at the right, so ArrowLeft moves to the next mark, which is
    // drawn to the left, and ArrowRight back: each arrow moves the active mark the way it points (BlazorDX.Components.lib.module.js).
    [SkippableTheory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public async Task The_arrow_keys_move_the_active_mark_the_way_they_point(string dir)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts-multi?dir={dir}", ".dx-combo-plot[role=application]");
            ILocator plot = page.Locator(".dx-combo-plot[role=application]").First;
            const string ActiveX = "() => { const r = document.querySelector('.dx-combo-plot .dx-chart-mark-active').getBoundingClientRect(); return r.x + (r.width / 2); }";
            string next = dir == "rtl" ? "ArrowLeft" : "ArrowRight", back = dir == "rtl" ? "ArrowRight" : "ArrowLeft";

            await plot.FocusAsync();
            await page.Keyboard.PressAsync("Home");
            await Assertions.Expect(plot).ToHaveAttributeAsync("aria-activedescendant", new Regex("."));
            string first = (await plot.GetAttributeAsync("aria-activedescendant"))!;
            double firstX = await page.EvaluateAsync<double>(ActiveX);

            await page.Keyboard.PressAsync(next);
            await Assertions.Expect(plot).Not.ToHaveAttributeAsync("aria-activedescendant", first);
            double nextX = await page.EvaluateAsync<double>(ActiveX);
            Assert.True(dir == "rtl" ? nextX < firstX : nextX > firstX, $"{next} moved the active mark from x {firstX} to {nextX}");

            await page.Keyboard.PressAsync(back);
            await Assertions.Expect(plot).ToHaveAttributeAsync("aria-activedescendant", first);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // SVG text takes the page's direction, which flips the edge text-anchor "start" and "end" name, so a
    // label placed by one edge ran the other way: over its marks or off the chart. dx-chart.css swaps those
    // anchors under :dir(rtl) (DX-6, DX-14). No chart on these pages mirrors its SVG, so under RTL every
    // text of all 25 chart types and the gauges must sit where it does in LTR. "Inside the svg" misses a
    // label that turns back over the marks, as an inner Sankey node's or treemap cell's does.
    [SkippableTheory]
    [InlineData("/charts")]
    [InlineData("/charts-multi")]
    public async Task Every_chart_text_sits_under_rtl_where_it_does_in_ltr(string route)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);

        // Per text: its content, its box's left and its width, in its svg's units.
        string[][] boxes = new string[2][];
        string[] dirs = ["ltr", "rtl"];
        for (int d = 0; d < 2; d++)
        {
            IPage page = await fx.NewPageAsync();
            try
            {
                // The client render, once the draw-ins it started end: Chromium measures a text under a running transform
                // differently (a word cloud's last word 1.6 px narrower), and a slow runner at NetworkIdle shows the prerender.
                // A chart that renders again after an async compute (histogram, box plot) may still animate; its marks hold no text.
                await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}?dir={dirs[d]}", ".dx-chart-svg");
                boxes[d] = await page.EvaluateAsync<string[]>(
                    "() => [...document.querySelectorAll('svg text')].map(t => { const b = t.getBBox(); return [t.textContent, b.x, b.width].join('|'); })");
            }
            finally
            {
                await PlaywrightFixture.CloseAsync(page);
            }
        }

        Assert.NotEmpty(boxes[0]);
        Assert.Equal(boxes[0].Length, boxes[1].Length);
        for (int i = 0; i < boxes[0].Length; i++)
        {
            double[] ltr = Box(boxes[0][i]), rtl = Box(boxes[1][i]);
            Assert.True(Math.Abs(ltr[0] - rtl[0]) < 0.5 && Math.Abs(ltr[1] - rtl[1]) < 0.5, $"LTR {boxes[0][i]}, RTL {boxes[1][i]}");
        }

        static double[] Box(string s) => [.. s.Split('|')[^2..].Select(v => double.Parse(v, CultureInfo.InvariantCulture))];
    }

    // A number, and a barcode's line of its encoded value, reads left to right under RTL too: taking the page's
    // direction, "-26" showed as "26-" and "123-ABC" as "ABC-123". A box comparison cannot see it (both strings
    // fill the same box), so this reads the characters' order. The demos show no such value, so each text gets one
    // as its component renders it (DxHeatmap's Num, DxRadialGauge's Value.ToString, DxTileMap's ValueText, Value).
    [SkippableTheory]
    [InlineData("/charts", ".dx-heatmap-cell-value", "-26")]
    [InlineData("/charts", ".dx-gauge-readout", "-72")]
    [InlineData("/maps", ".dx-map-tile-value", "-2.5")]
    [InlineData("/barcodes", ".dx-barcode text", "123-ABC")]
    public async Task A_number_or_barcode_value_in_an_svg_reads_left_to_right_under_rtl(string route, string selector, string value)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoAsync($"{fx.BaseUrl}{route}?dir=rtl", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });

            // One in-page call, polled. NetworkIdle can come before the WebAssembly render replaces the prerendered
            // SVG; a text found by one call and measured by the next was then detached, with no characters to measure
            // ("charnum (0)" on the slow CI runner). null keeps polling until the text is laid out with its own text
            // and then with the value.
            IJSHandle shown = await page.WaitForFunctionAsync(
                """
                ([sel, v]) => {
                  const t = document.querySelector(sel);
                  if (!t || t.getNumberOfChars() === 0) return null;
                  t.textContent = v;
                  if (t.getNumberOfChars() !== v.length) return null;
                  return [...v].map((c, i) => [t.getExtentOfChar(i).x, c]).sort((a, b) => a[0] - b[0]).map(p => p[1]).join('');
                }
                """,
                new[] { selector, value },
                new PageWaitForFunctionOptions { Timeout = 30_000 });
            Assert.Equal(value, await shown.JsonValueAsync<string>());
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
