using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DX-31: /support jumped from its h1 to h3s and offered IP indemnification, and the
/// main nav linked 4 Insights pages that hold no posts. The Insights pages stay routable.
/// </summary>
[Collection("e2e")]
public sealed class SupportPageE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task Support_headings_never_skip_a_level_and_offer_no_indemnification()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}/support");

        int[] levels = await page.EvalOnSelectorAllAsync<int[]>(
            "main :is(h1, h2, h3, h4, h5, h6)", "hs => hs.map(h => Number(h.tagName[1]))");
        Assert.Equal(1, levels[0]);
        for (int i = 1; i < levels.Length; i++)
        {
            Assert.True(levels[i] <= levels[i - 1] + 1, $"/support headings skip a level: {string.Join(",", levels)}");
        }

        // The site-wide section label style made the h2s smaller than the h3 card titles below them.
        double[] sizes = await page.EvaluateAsync<double[]>(
            "() => ['h1', 'h2', 'h3'].flatMap(h => { const px = [...document.querySelectorAll('main ' + h)].map(e => parseFloat(getComputedStyle(e).fontSize)); return [Math.max(...px), Math.min(...px)]; })");
        Assert.True(sizes[1] > sizes[2] && sizes[3] > sizes[4], $"/support heading sizes (largest and smallest h1, h2, h3): {string.Join(", ", sizes)} px");

        Assert.DoesNotContain("indemnif", await page.InnerTextAsync("main"), StringComparison.OrdinalIgnoreCase);
        await PlaywrightFixture.CloseAsync(page);
    }

    [SkippableFact]
    public async Task Nav_and_footer_leave_out_the_empty_Insights_pages_which_stay_routable()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoAsync($"{fx.BaseUrl}/");

        Assert.Equal(0, await page.Locator("nav a[href^='/insights'], footer a[href^='/insights']").CountAsync());

        IResponse? insights = await page.GotoAsync($"{fx.BaseUrl}/insights");
        Assert.Equal(200, insights?.Status);
        await PlaywrightFixture.CloseAsync(page);
    }
}
