using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// A chart's SVG scales to its container, so a chart left at the full content width drew its labels
/// at up to 2.4 times their size (<c>/slicers</c>), one in a shrink-to-fit flex item at 0.7
/// (<c>/dashboard</c>), and on a 375 px phone a 720-wide chart at 0.46, with 5 px labels
/// (<c>/charts-multi</c>). Each page here gives its charts their own Width: at the default 1280 px
/// viewport every chart that draws text draws at exactly that size, and at 375 px at no less than
/// three quarters of it, its frame scrolling sideways rather than the page.
/// </summary>
[Collection("e2e")]
public sealed class DemoChartSizeE2ETests(PlaywrightFixture fx)
{
    // Rendered width over viewBox width, for each chart SVG that draws text. A DxMap and the combo
    // chart's SVG draw none (the combo's labels are HTML), so their scale leaves nothing unreadable.
    private const string Scales = """
        () => [...document.querySelectorAll('.dx-chart-svg, .dx-map-svg')].filter(s => s.querySelector('text'))
          .map(s => s.getBoundingClientRect().width / s.viewBox.baseVal.width)
        """;

    [SkippableTheory]
    [InlineData("/slicers")]
    [InlineData("/dashboard")]
    [InlineData("/maps")]
    [InlineData("/export")]
    [InlineData("/charts-multi")]
    [InlineData("/drilldown")]
    public async Task Each_chart_draws_at_its_own_Width(string route)
    {
        double[] scales = await ScalesAsync(route, phone: false);
        Assert.All(scales, k => Assert.Equal(1.0, k, 2));
    }

    [SkippableTheory]
    [InlineData("/slicers")]
    [InlineData("/dashboard")]
    [InlineData("/maps")]
    [InlineData("/export")]
    [InlineData("/charts-multi")]
    [InlineData("/drilldown")]
    public async Task On_a_phone_each_chart_keeps_three_quarters_of_its_Width(string route)
    {
        double[] scales = await ScalesAsync(route, phone: true);
        Assert.All(scales, k => Assert.True(k >= 0.75, $"A chart on {route} draws at {k:F2} of its Width."));
    }

    private async Task<double[]> ScalesAsync(string route, bool phone)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            if (phone)
            {
                await page.SetViewportSizeAsync(375, 812);
            }

            await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}", ".dx-chart-svg, .dx-map-svg");
            double[] scales = await page.EvaluateAsync<double[]>(Scales);
            Assert.NotEmpty(scales);
            Assert.True(
                await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth"),
                $"{route} scrolls sideways.");
            return scales;
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
