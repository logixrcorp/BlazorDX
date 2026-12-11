using System.Globalization;
using System.Xml.Linq;
using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// DxChartExport and DxPrintRegion in a real browser (<c>/export</c>): the downloaded SVG carries
/// its styles, the PNG is painted at the device pixel ratio, and printing hides everything outside
/// the region. bUnit has no canvas, no download and no print media, so these can only run here.
/// </summary>
[Collection("e2e")]
public sealed class ExportE2ETests(PlaywrightFixture fx)
{
    private const string Ready = ".dx-chartexport svg";

    [SkippableFact]
    public async Task Download_SVG_saves_a_chart_whose_text_carries_its_own_styles()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export", Ready);

            IDownload download = await page.RunAndWaitForDownloadAsync(() =>
                page.GetByRole(AriaRole.Button, new() { Name = "Download SVG" }).First.ClickAsync());

            Assert.Equal("tickets-per-day.svg", download.SuggestedFilename);
            XDocument svg = XDocument.Load((await download.PathAsync())!);
            XNamespace ns = "http://www.w3.org/2000/svg";
            List<XElement> texts = [.. svg.Descendants(ns + "text")];

            // dx-chart.css gives the bar labels their fill and 11px size; without the inlining
            // they would render black at the viewer's default size.
            Assert.NotEmpty(texts);
            Assert.All(texts, t => Assert.Contains("fill:rgb(", t.Attribute("style")?.Value ?? ""));
            Assert.All(texts, t => Assert.Contains("font-size:11px", t.Attribute("style")?.Value ?? ""));
            Assert.Equal("rect", svg.Root!.Elements().First().Name.LocalName);   // the page background
            await Assertions.Expect(page.Locator(".dx-chartexport [role=status]").First)
                .ToHaveTextAsync("Downloaded tickets-per-day.svg");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task Download_SVG_draws_a_pie_charts_HTML_legend_without_its_hidden_slices()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export", Ready);
            ILocator pie = page.Locator(".dx-chartexport").Filter(new() { Has = page.Locator(".dx-pie-chart") });
            ILocator download = pie.GetByRole(AriaRole.Button, new() { Name = "Download SVG" });

            // The legend is HTML beside the pie and the only place its slices are named, so an
            // export of the svg alone would be unlabelled wedges.
            Assert.Equal(new[] { "Email — 40%", "Chat — 25%", "Phone — 20%", "Portal — 15%" }, await SvgTextsAsync(page, download));

            // A slice hidden from the legend is not drawn, so the export leaves its entry out too.
            await pie.GetByRole(AriaRole.Button, new() { Name = "Portal" }).ClickAsync();
            await Assertions.Expect(pie.GetByRole(AriaRole.Button, new() { Name = "Portal" })).ToHaveAttributeAsync("aria-pressed", "false");
            Assert.Equal(new[] { "Email — 47.1%", "Chat — 29.4%", "Phone — 23.5%" }, await SvgTextsAsync(page, download));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task Download_SVG_keys_each_line_series_by_its_colour_and_dash()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export", Ready);
            ILocator chart = page.Locator(".dx-chartexport").Filter(new() { Has = page.Locator(".dx-series-swatch-line"), HasNot = page.Locator(".dx-combo-chart") });
            IDownload download = await page.RunAndWaitForDownloadAsync(() =>
                chart.GetByRole(AriaRole.Button, new() { Name = "Download SVG" }).ClickAsync());

            // The export is the page background, the chart, then a key and a text per legend row.
            XNamespace ns = "http://www.w3.org/2000/svg";
            List<XElement> rows = [.. XDocument.Load((await download.PathAsync())!).Root!.Elements().Skip(2)];
            Assert.Equal(new[] { "Email", "Chat", "Phone" }, rows.Where(e => e.Name == ns + "text").Select(t => t.Value));

            // A line series' key is a stroke in its colour and dash pattern; without it (a bare
            // name) the image cannot say which line is which.
            List<XElement> keys = [.. rows.Where(e => e.Name != ns + "text")];
            Assert.Equal(3, keys.Count);
            Assert.All(keys, k => Assert.StartsWith("rgb(", k.Attribute("stroke")?.Value ?? k.Attribute("fill")?.Value ?? "none"));
            Assert.Equal(3, keys.Select(k => $"{k.Attribute("stroke")?.Value} {k.Attribute("stroke-dasharray")?.Value}").Distinct().Count());
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableTheory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public async Task Download_SVG_draws_the_legend_on_the_side_the_page_shows_it(string dir)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export?dir={dir}", Ready);
            ILocator chart = page.Locator(".dx-chartexport").Filter(new() { Has = page.Locator(".dx-series-swatch-line"), HasNot = page.Locator(".dx-combo-chart") });

            // On the page each key sits at the inline start of its entry: right of its text under RTL.
            bool keyRight = await chart.Locator(".dx-pie-legend-item button").First.EvaluateAsync<bool>(
                "b => { const k = b.querySelector('svg').getBoundingClientRect(), r = b.getBoundingClientRect(); return k.left > r.left + r.width / 2; }");
            Assert.Equal(dir == "rtl", keyRight);

            IDownload download = await page.RunAndWaitForDownloadAsync(() =>
                chart.GetByRole(AriaRole.Button, new() { Name = "Download SVG" }).ClickAsync());
            string markup = await File.ReadAllTextAsync((await download.PathAsync())!);

            // Laid out as a standalone file would be (LTR unless a text says otherwise), per legend
            // row: [text left, text right, key left, key right, canvas width]. The image's legend was
            // LTR whatever the page's direction.
            double[][] rows = await page.EvaluateAsync<double[][]>("""
                (markup) => {
                  const host = document.createElement('div');
                  host.dir = 'ltr';
                  host.innerHTML = markup;
                  document.body.append(host);
                  const svg = host.querySelector('svg');
                  const keys = [...svg.querySelectorAll(':scope > line')];
                  const rows = [...svg.querySelectorAll(':scope > text')].map((t, i) => {
                    const a = t.getBBox(), k = keys[i].getBBox();
                    return [a.x, a.x + a.width, k.x, k.x + k.width, svg.width.baseVal.value];
                  });
                  host.remove();
                  return rows;
                }
                """, markup);

            Assert.Equal(3, rows.Length);
            Assert.All(rows, r =>
            {
                Assert.True(keyRight ? r[1] <= r[2] : r[0] >= r[3], $"text {r[0]}..{r[1]}, key {r[2]}..{r[3]}");
                Assert.Equal(keyRight ? r[4] - 8 : 8, keyRight ? r[3] : r[2], 0.5);   // the key at the canvas's inline start
            });
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableTheory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public async Task Download_SVG_draws_a_combo_charts_HTML_axes_and_categories_where_the_page_shows_them(string dir)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export?dir={dir}", Ready);
            ILocator chart = page.Locator(".dx-chartexport").Filter(new() { Has = page.Locator(".dx-combo-chart") });
            IReadOnlyList<string> shown = await chart.Locator(".dx-combo-axis > span, .dx-combo-categories > span").AllTextContentsAsync();
            IReadOnlyList<string> categories = await chart.Locator(".dx-combo-categories > span").AllTextContentsAsync();
            IDownload download = await page.RunAndWaitForDownloadAsync(() =>
                chart.GetByRole(AriaRole.Button, new() { Name = "Download SVG" }).ClickAsync());

            // The value axes' ticks and the month labels are HTML around the combo chart's svg, so
            // an export of the svg alone had bars and a line against no scale and no months.
            XNamespace ns = "http://www.w3.org/2000/svg";
            XElement root = XDocument.Load((await download.PathAsync())!).Root!;
            List<XElement> texts = [.. root.Descendants(ns + "text")];
            Assert.Equal(shown, texts.Take(shown.Count).Select(t => t.Value));

            // Drawn where the page shows them: the months run with the reading direction, and the
            // marks mirror with them under RTL as they do on screen.
            double X(string month) => double.Parse(texts.First(t => t.Value == month).Attribute("x")!.Value, CultureInfo.InvariantCulture);
            Assert.Equal(dir == "rtl", X(categories[0]) > X(categories[^1]));
            Assert.Equal(dir == "rtl", root.Descendants(ns + "g").Any(g => (g.Attribute("transform")?.Value ?? "").Contains("scale(-1 1)", StringComparison.Ordinal)));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // The image copies each text's anchor and direction, so it is right where the page is. Under RTL a
    // heatmap's and bullet chart's row labels and a treemap's first cell labels, anchored "start" by their
    // LTR left edge, ran off the svg's left, and a Sankey node's label off its right; the image cut them.
    [SkippableTheory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public async Task Each_heatmap_bullet_treemap_and_Sankey_label_stays_inside_its_chart(string dir)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            // The client render, once its draw-ins end: a bullet row's scale(0.96) holds its labels 24 px inside the svg.
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/charts?dir={dir}", ".dx-chart-svg");

            // Per label: its text, its box's left and right and its svg's, 1 when it reads RTL.
            string[] labels = await page.EvaluateAsync<string[]>(
                """
                () => [...document.querySelectorAll('.dx-heatmap-label, .dx-bullet-label, .dx-treemap-label, .dx-sankey-label')]
                  .map(t => {
                    const r = t.getBoundingClientRect(), s = t.ownerSVGElement.getBoundingClientRect();
                    return [t.textContent, r.left, r.right, s.left, s.right, getComputedStyle(t).direction === 'rtl' ? 1 : 0].join('|');
                  })
                """);

            Assert.Equal(25, labels.Length);
            Assert.All(labels, l =>
            {
                double[] at = [.. l.Split('|').Skip(1).Select(v => double.Parse(v, CultureInfo.InvariantCulture))];
                Assert.True(at[0] >= at[2] - 0.5 && at[1] <= at[3] + 0.5, $"{l}: the label lies outside its svg");
                Assert.Equal(dir == "rtl" ? 1 : 0, at[4]);
            });
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    [SkippableFact]
    public async Task Download_PNG_paints_the_chart_at_the_device_pixel_ratio()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage probe = await fx.NewPageAsync();
        IBrowser browser = probe.Context.Browser!;
        await PlaywrightFixture.CloseAsync(probe);
        IBrowserContext context = await browser.NewContextAsync(new() { DeviceScaleFactor = 2 });
        try
        {
            IPage page = await context.NewPageAsync();
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export", Ready);
            int[] device = await page.EvaluateAsync<int[]>(
                "() => { const r = document.querySelector('.dx-chartexport svg').getBoundingClientRect(); return [devicePixelRatio, Math.round(r.width * 2), Math.round(r.height * 2)]; }");
            Assert.Equal(2, device[0]);

            IDownload download = await page.RunAndWaitForDownloadAsync(() =>
                page.GetByRole(AriaRole.Button, new() { Name = "Download PNG" }).First.ClickAsync());

            Assert.Equal("tickets-per-day.png", download.SuggestedFilename);
            byte[] png = await File.ReadAllBytesAsync((await download.PathAsync())!);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);   // PNG signature
            Assert.Equal(device[1], BigEndian(png, 16));   // IHDR width: the chart's CSS width x 2
            Assert.Equal(device[2], BigEndian(png, 20));   // IHDR height

            // Decoded back in the page: an opaque background, and the bars and labels cover a
            // real share of it (an unstyled or failed draw leaves it blank).
            double[] paint = await page.EvaluateAsync<double[]>("""
                async (b64) => {
                  const image = new Image();
                  image.src = 'data:image/png;base64,' + b64;
                  await image.decode();
                  const canvas = document.createElement('canvas');
                  canvas.width = image.width;
                  canvas.height = image.height;
                  const context = canvas.getContext('2d');
                  context.drawImage(image, 0, 0);
                  const d = context.getImageData(0, 0, canvas.width, canvas.height).data;
                  let inked = 0;
                  for (let i = 0; i < d.length; i += 4) {
                    if (Math.abs(d[i] - d[0]) + Math.abs(d[i + 1] - d[1]) + Math.abs(d[i + 2] - d[2]) > 60) inked++;
                  }
                  return [d[3], inked / (d.length / 4)];
                }
                """, Convert.ToBase64String(png));
            Assert.Equal(255, paint[0]);
            Assert.True(paint[1] > 0.05, $"Only {paint[1]:P1} of the PNG differs from its background.");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [SkippableFact]
    public async Task Print_shows_only_the_region_and_not_its_button()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/export", Ready);
            await page.EmulateMediaAsync(new() { Media = Media.Print });

            // Stand in for the print dialog: record what print media shows at the moment it opens.
            await page.EvaluateAsync("""
                () => {
                  const shown = (sel) => getComputedStyle(document.querySelector(sel)).display !== 'none';
                  window.print = () => {
                    window.__printed = [
                      'nav', shown('nav.dx-nav'), 'h1', shown('h1'), 'intro', shown('.dx-demo-meta'), 'region', shown('.dx-printregion'),
                      'heading', shown('.dx-printregion h2'), 'chart', shown('.dx-printregion svg'),
                      'button', shown('.dx-printregion-actions'),
                    ].join(' ');
                  };
                  document.querySelector('.dx-printregion-actions button').click();
                }
                """);
            await page.WaitForFunctionAsync("() => window.__printed !== undefined");
            Assert.Equal(
                "nav false h1 false intro false region true heading true chart true button false",
                await page.EvaluateAsync<string>("() => window.__printed"));

            // Attribute selectors only: a browser without :has() (Firefox before 121, Safari before
            // 15.4) ignored the whole rule and printed the page.
            string[] rules = await page.EvaluateAsync<string[]>(
                "() => [...document.styleSheets].filter(s => (s.href ?? '').includes('dx-export')).flatMap(s => [...s.cssRules].map(r => r.cssText))");
            Assert.Contains(rules, r => r.Contains("[data-dx-print-path]", StringComparison.Ordinal));
            Assert.DoesNotContain(rules, r => r.Contains(":has(", StringComparison.Ordinal));

            // After the dialog closes the page prints whole again.
            bool cleared = await page.EvaluateAsync<bool>(
                "() => { window.dispatchEvent(new Event('afterprint')); return document.querySelector('[data-dx-print-target], [data-dx-print-path]') === null; }");
            Assert.True(cleared);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    private static async Task<List<string>> SvgTextsAsync(IPage page, ILocator button)
    {
        IDownload download = await page.RunAndWaitForDownloadAsync(() => button.ClickAsync());
        XNamespace ns = "http://www.w3.org/2000/svg";
        return [.. XDocument.Load((await download.PathAsync())!).Descendants(ns + "text").Select(t => t.Value)];
    }

    private static int BigEndian(byte[] bytes, int at) =>
        (bytes[at] << 24) | (bytes[at + 1] << 16) | (bytes[at + 2] << 8) | bytes[at + 3];
}
