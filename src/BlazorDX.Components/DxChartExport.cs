using System.Globalization;
using BlazorDX.Interop;
using BlazorDX.Primitives.Grid;
using BlazorDX.Primitives.Overlays;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorDX.Components;

/// <summary>
/// Wraps a chart with Download SVG and Download PNG buttons. The export takes the first
/// <c>svg</c> in the wrapper, so it works for any BlazorDX chart (or any content holding an svg).
/// The SVG carries the computed styles of <c>dx-chart.css</c> inline, so it renders on its own;
/// the PNG is drawn on a canvas at the device pixel ratio. Both download through a blob URL.
/// A polite live region reports the result, since a download gives a screen reader no cue.
/// Given the chart's <see cref="Points"/>, the buttons become one "More options" menu, as on a
/// Power BI visual: export the data as CSV or Excel, show it as a table, or export the image.
/// </summary>
public sealed class DxChartExport : ComponentBase
{
    // The table's number format, the one DxMap's table uses.
    private const string TableNumber = "#,0.##";

    private readonly string id = $"dx-chartexport-{Guid.NewGuid():N}";
    private string status = "";
    private bool menuOpen;
    private bool showTable;
    private Action? csv, xlsx, svg, png;

    /// <summary>The chart to export.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// The downloaded file's name without extension; <c>.svg</c>, <c>.png</c>, <c>.csv</c> or
    /// <c>.xlsx</c> is added.
    /// </summary>
    [Parameter] public string FileName { get; set; } = "chart";

    /// <summary>Extra CSS classes appended to the wrapper.</summary>
    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// The points the wrapped chart draws. When set, a "More options" menu replaces the two
    /// buttons: Download CSV and Download Excel export the points, Show as table lists them in a
    /// table under the chart (a row per point, and a column per field any point sets: Series,
    /// Category or else X, Value, then Y2 to Y4), and Download SVG and Download PNG export the image.
    /// </summary>
    [Parameter] public IReadOnlyList<ChartPoint>? Points { get; set; }

    /// <summary>
    /// Column headings by field for the table and the data export, such as
    /// <c>{ [ChartField.Category] = "Day", [ChartField.Y] = "Tickets" }</c>; a field not named keeps
    /// its default heading.
    /// </summary>
    [Parameter] public IReadOnlyDictionary<ChartField, string>? ColumnLabels { get; set; }

    /// <summary>The table's caption; "Chart data" when not set.</summary>
    [Parameter] public string? Caption { get; set; }

    [Inject] private IExportInterop Interop { get; set; } = default!;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartExport>? s;

    private DxStrings<DxChartExport> S => s ??= new(Services);

    private async Task ExportAsync(string extension)
    {
        string name = $"{FileName}.{extension}";
        bool done = extension == "png"
            ? await Interop.ExportPngAsync(id, name)
            : await Interop.ExportSvgAsync(id, name);
        status = done ? S["Downloaded", "Downloaded {0}", name] : S["Failed", "Could not export {0}", name];
    }

    // DxDataGrid's own writers: numbers go as invariant text, which the workbook stores as numbers,
    // and the CSV neutralizes a text cell a spreadsheet would run as a formula.
    private async Task DownloadDataAsync(string extension)
    {
        string name = $"{FileName}.{extension}";
        List<ChartField> fields = Fields();
        List<string> headers = [.. fields.Select(Heading)];
        List<IReadOnlyList<string>> rows =
            [.. Points!.Select(p => (IReadOnlyList<string>)[.. fields.Select(f => Text(p, f, null, CultureInfo.InvariantCulture) ?? "")])];

        // Resolved here rather than injected, so a wrapper without Points needs no grid bridge.
        IGridDomInterop dom = Services.GetRequiredService<IGridDomInterop>();
        if (extension == "csv")
        {
            await dom.DownloadTextAsync(name, CsvWriter.MimeType, CsvWriter.Write(headers, rows));
        }
        else
        {
            await dom.DownloadBytesAsync(name, XlsxWriter.MimeType, XlsxWriter.Write(headers, rows));
        }

        status = S["Downloaded", "Downloaded {0}", name];
    }

    private void ToggleTable()
    {
        showTable = !showTable;
        status = showTable ? S["TableShown", "Table shown below the chart"] : S["TableHidden", "Table hidden"];
    }

    // A menu item's action is synchronous, so an export runs on after the menu closes and renders
    // its status when done; a failure reaches the renderer as an event handler's would.
    private Action Later(Func<Task> work) => () => _ = InvokeAsync(async () =>
    {
        try
        {
            await work();
            StateHasChanged();
        }
        catch (Exception ex)
        {
            await DispatchExceptionAsync(ex);
        }
    });

    // A field is a column when any point sets it; X when no point has a category, or when any X is
    // not 0 (a labelled scatter or bubble plots X and names its point by Category).
    private List<ChartField> Fields()
    {
        IReadOnlyList<ChartPoint> points = Points!;
        List<ChartField> fields = [];
        if (points.Any(p => p.Series is not null))
        {
            fields.Add(ChartField.Series);
        }

        bool categorised = points.Any(p => p.Category is not null);
        if (categorised)
        {
            fields.Add(ChartField.Category);
        }

        if (!categorised || points.Any(p => p.X != 0))
        {
            fields.Add(ChartField.X);
        }

        fields.Add(ChartField.Y);
        if (points.Any(p => p.Y2 is not null))
        {
            fields.Add(ChartField.Y2);
        }

        if (points.Any(p => p.Y3 is not null))
        {
            fields.Add(ChartField.Y3);
        }

        if (points.Any(p => p.Y4 is not null))
        {
            fields.Add(ChartField.Y4);
        }

        return fields;
    }

    private string Heading(ChartField field) =>
        ColumnLabels is not null && ColumnLabels.TryGetValue(field, out string? label) ? label : field switch
        {
            ChartField.Series => S["ColumnSeries", "Series"],
            ChartField.Category => S["ColumnCategory", "Category"],
            ChartField.X => S["ColumnX", "X"],
            ChartField.Y => S["ColumnValue", "Value"],
            _ => S["ColumnValueN", "Value {0}", (int)field - (int)ChartField.Y + 1],
        };

    private static string? Text(ChartPoint p, ChartField field, string? format, CultureInfo culture) => field switch
    {
        ChartField.Series => p.Series,
        ChartField.Category => p.Category,
        ChartField.X => p.X.ToString(format, culture),
        ChartField.Y => p.Y.ToString(format, culture),
        ChartField.Y2 => p.Y2?.ToString(format, culture),
        ChartField.Y3 => p.Y3?.ToString(format, culture),
        _ => p.Y4?.ToString(format, culture),
    };

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", id);
        builder.AddAttribute(2, "class", $"dx-chartexport {Class}".TrimEnd());

        builder.OpenElement(3, "div");
        builder.AddAttribute(4, "class", "dx-chartexport-actions");
        if (Points is null)
        {
            builder.AddAttribute(5, "role", "group");
            builder.AddAttribute(6, "aria-label", S["Actions", "Export chart"]);
            Button(builder, 10, S["DownloadSvg", "Download SVG"], "svg");
            Button(builder, 20, S["DownloadPng", "Download PNG"], "png");
        }
        else
        {
            builder.OpenComponent<DxMenu>(25);
            builder.AddComponentParameter(26, nameof(DxMenu.Items), MenuItems());
            builder.AddComponentParameter(27, nameof(DxMenu.Trigger), (RenderFragment)RenderTrigger);
            builder.AddComponentParameter(28, nameof(DxMenu.Open), menuOpen);
            builder.AddComponentParameter(29, nameof(DxMenu.OpenChanged),
                EventCallback.Factory.Create<bool>(this, open => menuOpen = open));
            builder.CloseComponent();
        }

        builder.CloseElement();

        builder.AddContent(30, ChildContent);

        builder.OpenElement(31, "div");
        builder.AddAttribute(32, "class", "dx-export-sr");
        builder.AddAttribute(33, "role", "status");
        builder.AddAttribute(34, "aria-live", "polite");
        builder.AddContent(35, status);
        builder.CloseElement();

        if (Points is not null && showTable)
        {
            BuildTable(builder);
        }

        builder.CloseElement();
    }

    // Power BI's order: export the data, show it as a table, export the image. The actions are
    // built once: DxMenu keys each item's button by its MenuItem, delegate included, so a new
    // closure on every render would replace the focused button and drop focus to <body>.
    private List<MenuItem> MenuItems() =>
    [
        new(S["DownloadCsv", "Download CSV"], csv ??= Later(() => DownloadDataAsync("csv"))),
        new(S["DownloadXlsx", "Download Excel"], xlsx ??= Later(() => DownloadDataAsync("xlsx"))),
        new(showTable ? S["HideTable", "Hide table"] : S["ShowTable", "Show as table"], ToggleTable),
        new(S["DownloadSvg", "Download SVG"], svg ??= Later(() => ExportAsync("svg"))),
        new(S["DownloadPng", "Download PNG"], png ??= Later(() => ExportAsync("png"))),
    ];

    // Named by its visible text (WCAG 2.5.3); DxMenu's own button carries the menu semantics.
    private void RenderTrigger(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "span");
        builder.AddAttribute(1, "class", "dx-btn dx-btn-secondary");
        builder.AddContent(2, S["MoreOptions", "More options"]);
        builder.CloseElement();
    }

    // ponytail: a row per point, unpaged; page it (DxPager) when a chart of thousands of points wants the table.
    private void BuildTable(RenderTreeBuilder builder)
    {
        List<ChartField> fields = Fields();
        builder.OpenElement(50, "table");
        builder.AddAttribute(51, "class", "dx-charttable");
        builder.OpenElement(52, "caption");
        builder.AddContent(53, Caption ?? S["TableCaption", "Chart data"]);
        builder.CloseElement();
        builder.OpenElement(54, "thead");
        builder.OpenElement(55, "tr");
        foreach (ChartField field in fields)
        {
            Cell(builder, "th", "col", Heading(field), numeric: false);
        }

        builder.CloseElement();
        builder.CloseElement();
        builder.OpenElement(56, "tbody");
        foreach (ChartPoint point in Points!)
        {
            builder.OpenElement(57, "tr");
            foreach (ChartField field in fields)
            {
                // Series and category (or X, without one) name the row; the values are its data.
                bool key = field is ChartField.Series or ChartField.Category || (field is ChartField.X && !fields.Contains(ChartField.Category));
                Cell(builder, key ? "th" : "td", key ? "row" : null,
                    Text(point, field, TableNumber, CultureInfo.CurrentCulture),
                    numeric: field is not (ChartField.Series or ChartField.Category));
            }

            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }

    // dir="ltr" keeps a number's sign where it is written under dir="rtl" ("-26", not "26-").
    private static void Cell(RenderTreeBuilder builder, string tag, string? scope, string? text, bool numeric)
    {
        builder.OpenElement(60, tag);
        builder.AddAttribute(61, "scope", scope);
        builder.AddAttribute(62, "dir", numeric ? "ltr" : null);
        builder.AddContent(63, text);
        builder.CloseElement();
    }

    private void Button(RenderTreeBuilder builder, int seq, string text, string extension)
    {
        builder.OpenElement(seq, "button");
        builder.AddAttribute(seq + 1, "type", "button");
        builder.AddAttribute(seq + 2, "class", "dx-btn dx-btn-secondary");
        builder.AddAttribute(seq + 3, "onclick", EventCallback.Factory.Create(this, () => ExportAsync(extension)));
        builder.AddContent(seq + 4, text);
        builder.CloseElement();
    }
}
