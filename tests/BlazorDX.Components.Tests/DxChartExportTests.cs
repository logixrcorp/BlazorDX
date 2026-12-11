using System.IO.Compression;
using BlazorDX.Components;
using BlazorDX.Interop;
using BlazorDX.Primitives.Grid;
using BlazorDX.Primitives.Overlays;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DxChartExport and DxPrintRegion: the buttons, what they hand the browser bridge, and the live
/// region. The canvas, the download and the print CSS run in a real browser (ExportE2ETests).
/// </summary>
public sealed class DxChartExportTests : AsyncBunitContext
{
    private readonly RecordingExport export = new();

    private readonly RecordingDom dom = new();

    public DxChartExportTests()
    {
        Services.AddScoped<IExportInterop>(_ => export);
        Services.AddScoped<IGridDomInterop>(_ => dom);
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
    }

    // Records the last data download.
    private sealed class RecordingDom : IGridDomInterop
    {
        public string? File { get; private set; }
        public string? Mime { get; private set; }
        public string? Text { get; private set; }
        public byte[]? Bytes { get; private set; }

        public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;
        public ValueTask<(double, double, double)> MeasureViewportAsync(string id) => ValueTask.FromResult<(double, double, double)>((0, 0, 0));
        public ValueTask<(double, double, double, double)> MeasureViewport2dAsync(string id) => ValueTask.FromResult<(double, double, double, double)>((0, 0, 0, 0));
        public ValueTask SubscribeScrollAsync(string id, Action onScroll) => ValueTask.CompletedTask;
        public ValueTask FocusFirstAsync(string id) => ValueTask.CompletedTask;
        public ValueTask FocusElementAsync(string id) => ValueTask.CompletedTask;
        public ValueTask<bool> WriteClipboardAsync(string text) => ValueTask.FromResult(true);
        public ValueTask ScrollToAsync(string elementId, double top) => ValueTask.CompletedTask;
        public ValueTask SuppressArrowKeysAsync(string elementId) => ValueTask.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask DownloadTextAsync(string filename, string mime, string content)
        {
            (File, Mime, Text) = (filename, mime, content);
            return ValueTask.CompletedTask;
        }

        public ValueTask DownloadBytesAsync(string filename, string mime, byte[] content)
        {
            (File, Mime, Bytes) = (filename, mime, content);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RecordingExport : IExportInterop
    {
        public bool Result { get; set; } = true;

        public List<string> Calls { get; } = [];

        public ValueTask<bool> ExportSvgAsync(string containerId, string fileName)
        {
            Calls.Add($"svg {containerId} {fileName}");
            return ValueTask.FromResult(Result);
        }

        public ValueTask<bool> ExportPngAsync(string containerId, string fileName)
        {
            Calls.Add($"png {containerId} {fileName}");
            return ValueTask.FromResult(Result);
        }

        public ValueTask PrintAsync(string regionId)
        {
            Calls.Add($"print {regionId}");
            return ValueTask.CompletedTask;
        }
    }

    private static readonly RenderFragment Chart = b =>
    {
        b.OpenElement(0, "svg");
        b.AddAttribute(1, "class", "dx-chart-svg");
        b.CloseElement();
    };

    private IRenderedComponent<DxChartExport> RenderExport() =>
        Render<DxChartExport>(p => p.Add(c => c.FileName, "sales").Add(c => c.ChildContent, Chart));

    [Fact]
    public void Wraps_the_chart_with_two_named_buttons_in_a_labelled_group_and_an_empty_live_region()
    {
        IRenderedComponent<DxChartExport> cut = RenderExport();

        Assert.NotNull(cut.Find(".dx-chartexport svg.dx-chart-svg"));
        Assert.Equal("Export chart", cut.Find("[role=group]").GetAttribute("aria-label"));
        Assert.Equal(["Download SVG", "Download PNG"], cut.FindAll("button").Select(b => b.TextContent));
        Assert.All(cut.FindAll("button"), b => Assert.Equal("button", b.GetAttribute("type")));
        Assert.Equal("polite", cut.Find("[role=status]").GetAttribute("aria-live"));
        Assert.Empty(cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public void Download_SVG_exports_the_wrapper_by_id_and_announces_the_file()
    {
        IRenderedComponent<DxChartExport> cut = RenderExport();
        string id = cut.Find(".dx-chartexport").Id!;

        cut.FindAll("button")[0].Click();

        Assert.Equal([$"svg {id} sales.svg"], export.Calls);
        Assert.Equal("Downloaded sales.svg", cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public void Download_PNG_exports_a_png_and_a_failure_is_announced()
    {
        export.Result = false;
        IRenderedComponent<DxChartExport> cut = RenderExport();
        string id = cut.Find(".dx-chartexport").Id!;

        cut.FindAll("button")[1].Click();

        Assert.Equal([$"png {id} sales.png"], export.Calls);
        Assert.Equal("Could not export sales.png", cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public void Two_wrappers_have_distinct_ids()
    {
        string first = RenderExport().Find(".dx-chartexport").Id!;
        string second = RenderExport().Find(".dx-chartexport").Id!;

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Print_region_prints_itself_by_id_and_keeps_its_content()
    {
        IRenderedComponent<DxPrintRegion> cut = Render<DxPrintRegion>(p => p.Add(c => c.ChildContent, Chart));
        string id = cut.Find(".dx-printregion").Id!;

        cut.Find(".dx-printregion-actions button").Click();

        Assert.Equal("Print or save as PDF", cut.Find("button").TextContent);
        Assert.NotNull(cut.Find(".dx-printregion > svg"));
        Assert.Equal([$"print {id}"], export.Calls);
    }

    [Fact]
    public void Off_the_browser_the_null_bridge_reports_the_export_as_failed()
    {
        Services.AddScoped<IExportInterop, NullExportInterop>();
        IRenderedComponent<DxChartExport> cut = RenderExport();

        cut.FindAll("button")[0].Click();

        Assert.Equal("Could not export sales.svg", cut.Find("[role=status]").TextContent);
    }

    [Theory]
    [InlineData("de-DE", "SVG herunterladen", "sales.svg heruntergeladen", "Drucken oder als PDF speichern")]
    [InlineData("fr-FR", "Télécharger en SVG", "sales.svg téléchargé", "Imprimer ou enregistrer en PDF")]
    public void Strings_resolve_in_German_and_French(string culture, string button, string done, string print)
    {
        Services.AddLocalization();
        using CultureScope _ = CultureScope.For(culture);

        IRenderedComponent<DxChartExport> cut = RenderExport();
        cut.FindAll("button")[0].Click();

        Assert.Equal(button, cut.FindAll("button")[0].TextContent);
        Assert.Equal(done, cut.Find("[role=status]").TextContent);
        Assert.Equal(print, Render<DxPrintRegion>().Find("button").TextContent);
    }

    // Two series, a value with a fraction and thousands, a negative, and a category a spreadsheet
    // would run as a formula.
    private static readonly ChartPoint[] Sales =
    [
        new(Category: "North", Y: 1234.5, Series: "2025"),
        new(Category: "=cmd", Y: -26, Series: "2026"),
    ];

    private IRenderedComponent<DxChartExport> RenderData(IReadOnlyList<ChartPoint>? points = null, Action<ComponentParameterCollectionBuilder<DxChartExport>>? more = null) =>
        Render<DxChartExport>(p =>
        {
            p.Add(c => c.FileName, "sales").Add(c => c.ChildContent, Chart).Add(c => c.Points, points ?? Sales);
            more?.Invoke(p);
        });

    private static void Choose(IRenderedComponent<DxChartExport> cut, string item)
    {
        cut.Find(".dx-menu-trigger").Click();
        cut.FindAll("[role=menuitem]").Single(i => i.TextContent == item).Click();
    }

    [Fact]
    public void Given_points_one_More_options_menu_offers_the_data_the_table_and_the_image_in_Power_BIs_order()
    {
        IRenderedComponent<DxChartExport> cut = RenderData();

        Assert.Empty(cut.FindAll("[role=group]"));
        AngleSharp.Dom.IElement trigger = Assert.Single(cut.FindAll("button"));
        Assert.Equal("More options", trigger.TextContent);
        Assert.Equal("menu", trigger.GetAttribute("aria-haspopup"));
        Assert.Empty(cut.FindAll("table"));

        trigger.Click();

        Assert.Equal(["Download CSV", "Download Excel", "Show as table", "Download SVG", "Download PNG"],
            cut.FindAll("[role=menu] [role=menuitem]").Select(i => i.TextContent));
    }

    [Fact]
    public void Show_as_table_lists_every_point_under_the_chart_with_headed_rows_and_says_so()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxChartExport> cut = RenderData();

        Choose(cut, "Show as table");

        Assert.NotNull(cut.Find(".dx-chartexport svg.dx-chart-svg ~ table.dx-charttable"));
        Assert.Equal("Chart data", cut.Find("table > caption").TextContent);
        Assert.All(cut.FindAll("thead th"), th => Assert.Equal("col", th.GetAttribute("scope")));
        Assert.Equal(["Series", "Category", "Value"], cut.FindAll("thead th").Select(th => th.TextContent));
        Assert.Equal(
            ["th row 2025", "th row North", "td ltr 1,234.5", "th row 2026", "th row =cmd", "td ltr -26"],
            cut.FindAll("tbody tr > *").Select(c => $"{c.LocalName} {c.GetAttribute("scope") ?? c.GetAttribute("dir")} {c.TextContent}"));
        Assert.Equal("Table shown below the chart", cut.Find("[role=status]").TextContent);

        Choose(cut, "Hide table");

        Assert.Empty(cut.FindAll("table"));
        Assert.Equal("Table hidden", cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public void Download_CSV_writes_the_grids_CSV_of_the_points_and_announces_it()
    {
        IRenderedComponent<DxChartExport> cut = RenderData();

        Choose(cut, "Download CSV");

        // The export runs after the menu closes (DxChartExport.Later), so wait for it before reading the file.
        cut.WaitForAssertion(() => Assert.Equal("Downloaded sales.csv", cut.Find("[role=status]").TextContent));
        Assert.Equal("sales.csv", dom.File);
        Assert.Equal(CsvWriter.MimeType, dom.Mime);
        Assert.Equal("Series,Category,Value\r\n2025,North,1234.5\r\n2026,'=cmd,-26\r\n", dom.Text);
    }

    [Fact]
    public void Download_Excel_writes_a_workbook_whose_values_are_numbers()
    {
        IRenderedComponent<DxChartExport> cut = RenderData();

        Choose(cut, "Download Excel");

        cut.WaitForAssertion(() => Assert.Equal("Downloaded sales.xlsx", cut.Find("[role=status]").TextContent));
        Assert.Equal("sales.xlsx", dom.File);
        Assert.Equal(XlsxWriter.MimeType, dom.Mime);
        using ZipArchive zip = new(new MemoryStream(dom.Bytes!));
        string sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();
        Assert.Contains("<c r=\"C2\"><v>1234.5</v></c>", sheet, StringComparison.Ordinal);
        Assert.Contains("<c r=\"C3\"><v>-26</v></c>", sheet, StringComparison.Ordinal);
        Assert.Contains("<t xml:space=\"preserve\">=cmd</t>", sheet, StringComparison.Ordinal);   // a text cell: never run
    }

    [Fact]
    public void The_image_downloads_stay_in_the_menu()
    {
        IRenderedComponent<DxChartExport> cut = RenderData();
        string id = cut.Find(".dx-chartexport").Id!;

        Choose(cut, "Download PNG");

        Assert.Equal([$"png {id} sales.png"], export.Calls);
        cut.WaitForAssertion(() => Assert.Equal("Downloaded sales.png", cut.Find("[role=status]").TextContent));
    }

    // DxMenu keys each item button by its MenuItem, delegate included: an item whose action is a
    // new closure on every render gets a new button, and the focused one takes focus to <body>.
    [Fact]
    public void A_host_re_render_hands_DxMenu_equal_items_so_the_focused_item_keeps_its_button()
    {
        IRenderedComponent<DxChartExport> cut = RenderData();
        cut.Find(".dx-menu-trigger").Click();
        IReadOnlyList<MenuItem> before = cut.FindComponent<DxMenu>().Instance.Items;

        cut.Render(p => p.Add(c => c.FileName, "sales"));

        Assert.Equal(before, cut.FindComponent<DxMenu>().Instance.Items);
    }

    [Fact]
    public void X_and_Y2_to_Y4_are_columns_only_when_set_and_ColumnLabels_and_Caption_name_them()
    {
        ChartPoint[] candles = [new(X: 1, Y: 10, Y2: 12, Y3: 9, Y4: 11), new(X: 2, Y: 11, Y2: 13, Y3: 10, Y4: 12)];
        IRenderedComponent<DxChartExport> cut = RenderData(candles, p => p
            .Add(c => c.Caption, "Prices")
            .Add(c => c.ColumnLabels, new Dictionary<ChartField, string> { [ChartField.Y] = "Open", [ChartField.Y3] = "Low" }));

        Choose(cut, "Show as table");

        Assert.Equal("Prices", cut.Find("caption").TextContent);
        Assert.Equal(["X", "Open", "Value 2", "Low", "Value 4"], cut.FindAll("thead th").Select(th => th.TextContent));
        Assert.Equal(["1", "10", "12", "9", "11"], cut.FindAll("tbody tr")[0].Children.Select(c => c.TextContent));
        Assert.Equal("row", cut.Find("tbody th").GetAttribute("scope"));

        Choose(cut, "Download CSV");

        cut.WaitForAssertion(() => Assert.Equal("X,Open,Value 2,Low,Value 4\r\n1,10,12,9,11\r\n2,11,13,10,12\r\n", dom.Text));
    }

    // A scatter plots X and Y and names its point by Category (/chart-tooltips): both numbers stay.
    [Fact]
    public void A_labelled_scatter_keeps_its_X_beside_the_category_named_rows()
    {
        using CultureScope _ = CultureScope.For("en-US");
        ChartPoint[] products = [new(X: 4.5, Y: 820, Category: "Pens"), new(X: 12, Y: 410, Category: "Notebooks")];
        IRenderedComponent<DxChartExport> cut = RenderData(products);

        Choose(cut, "Show as table");

        Assert.Equal(["Category", "X", "Value"], cut.FindAll("thead th").Select(th => th.TextContent));
        Assert.Equal(["th row Pens", "td ltr 4.5", "td ltr 820"],
            cut.FindAll("tbody tr")[0].Children.Select(c => $"{c.LocalName} {c.GetAttribute("scope") ?? c.GetAttribute("dir")} {c.TextContent}"));

        Choose(cut, "Download CSV");

        cut.WaitForAssertion(() => Assert.Equal("Category,X,Value\r\nPens,4.5,820\r\nNotebooks,12,410\r\n", dom.Text));
    }

    [Theory]
    [InlineData("de-DE", "Weitere Optionen", "Als Tabelle anzeigen", "Reihe|Kategorie|Wert", "1.234,5")]
    [InlineData("fr-FR", "Plus d’options", "Afficher sous forme de tableau", "Série|Catégorie|Valeur", null)]
    public void The_menu_and_table_read_in_German_and_French(string culture, string trigger, string show, string headers, string? number)
    {
        Services.AddLocalization();
        using CultureScope _ = CultureScope.For(culture);
        IRenderedComponent<DxChartExport> cut = RenderData();

        Assert.Equal(trigger, cut.Find(".dx-menu-trigger").TextContent);
        Choose(cut, show);

        Assert.Equal(headers, string.Join('|', cut.FindAll("thead th").Select(th => th.TextContent)));
        if (number is not null)
        {
            Assert.Equal(number, cut.Find("tbody td").TextContent);
        }
    }
}
