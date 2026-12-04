using System.IO.Compression;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DxChartExport's "More options" menu on <c>/export</c> (DX-21): the real CSV and workbook
/// downloads, the table reached from the keyboard with focus back on the menu button and no axe
/// finding, and a negative value that reads "-4" under RTL. bUnit has no download, focus or layout.
/// </summary>
[Collection("e2e")]
public sealed class ChartDataE2ETests(PlaywrightFixture fx)
{
    private const string Ready = ".dx-chartexport .dx-menu-trigger";

    private static ILocator Chart(IPage page) =>
        page.Locator(".dx-chartexport").Filter(new() { Has = page.Locator(".dx-menu-trigger") });

    private static async Task<IDownload> ChooseAsync(IPage page, string item)
    {
        await Chart(page).Locator(".dx-menu-trigger").ClickAsync();
        return await page.RunAndWaitForDownloadAsync(() =>
            page.GetByRole(AriaRole.Menuitem, new() { Name = item }).ClickAsync());
    }

    [SkippableFact]
    public async Task Download_CSV_and_Excel_save_the_charts_points()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export", Ready);

            IDownload csv = await ChooseAsync(page, "Download CSV");
            Assert.Equal("backlog-change.csv", csv.SuggestedFilename);
            Assert.Equal(
                "Day,Change\r\nMon,6\r\nTue,-4\r\nWed,2.5\r\nThu,-11\r\nFri,-3\r\nSat,8\r\nSun,1\r\n",
                await File.ReadAllTextAsync((await csv.PathAsync())!));

            IDownload xlsx = await ChooseAsync(page, "Download Excel");
            Assert.Equal("backlog-change.xlsx", xlsx.SuggestedFilename);
            using ZipArchive zip = ZipFile.OpenRead((await xlsx.PathAsync())!);
            using StreamReader sheet = new(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
            string xml = await sheet.ReadToEndAsync();
            Assert.Contains("<c r=\"B4\"><v>2.5</v></c>", xml, StringComparison.Ordinal);   // Wed, a number
            await Assertions.Expect(Chart(page).Locator("[role=status]")).ToHaveTextAsync("Downloaded backlog-change.xlsx");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task Show_as_table_from_the_keyboard_lists_the_points_and_gives_focus_back_to_the_menu_button()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export", Ready);
            ILocator trigger = Chart(page).Locator(".dx-menu-trigger");

            await trigger.FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            await Assertions.Expect(page.GetByRole(AriaRole.Menuitem, new() { Name = "Download CSV" })).ToBeFocusedAsync();
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");
            await Assertions.Expect(page.GetByRole(AriaRole.Menuitem, new() { Name = "Show as table" })).ToBeFocusedAsync();
            await page.Keyboard.PressAsync("Enter");

            ILocator table = Chart(page).GetByRole(AriaRole.Table, new() { Name = "Change in open tickets per day" });
            await Assertions.Expect(table).ToBeVisibleAsync();
            Assert.Equal(["Day", "Change"], await table.Locator("thead th").AllTextContentsAsync());
            await Assertions.Expect(table.Locator("tbody tr")).ToHaveCountAsync(7);
            await Assertions.Expect(trigger).ToBeFocusedAsync();
            await Assertions.Expect(Chart(page).Locator("[role=status]")).ToHaveTextAsync("Table shown below the chart");

            // The sweep's WCAG 2.2 AA tags, on the page with the table shown.
            AxeResult axe = await page.RunAxe(new AxeRunOptions
            {
                RunOnly = new RunOnlyOptions
                {
                    Type = "tag",
                    Values = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22a", "wcag22aa", "best-practice"],
                },
            });
            Assert.Empty(axe.Violations.Where(v => v.Impact is "serious" or "critical").Select(v => v.Id));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableTheory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public async Task A_negative_value_in_the_table_reads_minus_first_and_the_columns_follow_the_page(string dir)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export?dir={dir}", Ready);
            await Chart(page).Locator(".dx-menu-trigger").ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Show as table" }).ClickAsync();
            ILocator table = Chart(page).Locator("table.dx-charttable");

            // Each character's box: the sign stays left of the digit it belongs to, in either direction.
            double[] chars = await table.Locator("td", new() { HasText = "-4" }).EvaluateAsync<double[]>("""
                td => [0, 1].map(i => { const r = document.createRange(); r.setStart(td.firstChild, i); r.setEnd(td.firstChild, i + 1); return r.getBoundingClientRect().left; })
                """);
            Assert.True(chars[0] < chars[1], $"'-' at {chars[0]}, '4' at {chars[1]}");

            // The day names the row and sits at the inline start: right of the value under RTL.
            double[] heads = await table.EvaluateAsync<double[]>(
                "t => [...t.querySelectorAll('thead th')].map(th => th.getBoundingClientRect().left)");
            Assert.Equal(dir == "rtl", heads[0] > heads[1]);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
