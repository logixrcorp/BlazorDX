using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A heatmap: a grid of colored cells, one per (row, column) pair. Reuses the shared
/// <see cref="ChartPoint"/> model — <see cref="ChartPoint.Series"/> is the row key,
/// <see cref="ChartPoint.Category"/> is the column key, and <see cref="ChartPoint.Y"/> is the
/// cell's value. Intensity is drawn as <c>fill-opacity</c> on the chart's accent color (normalized
/// min→max across every cell), not a hand-rolled color scale — theme-safe, and colour is never the
/// only signal (the value is always in the cell's tooltip/label). Pure SVG; styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The heatmap is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between
/// the cells in <c>Points</c> order, and the active or hovered cell shows its tooltip. Wiring
/// <see cref="OnPointSelected"/> makes the cells buttons that a click, Enter or Space select;
/// otherwise each is a named image. Until the page is interactive (static rendering, or before
/// hydration), and inside another chart's tooltip, the heatmap is an image whose cells keep their SVG titles.
/// </remarks>
public sealed class DxHeatmap : ComponentBase
{
    private readonly ChartSelectionPrimitive selection = new();
    private readonly string chartId = $"dx-heatmap-{Guid.NewGuid():N}";

    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 320;

    /// <summary>Show each cell's value as text (in addition to the tooltip).</summary>
    [Parameter] public bool ShowValues { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a cell is the active one; Ctrl+click, Ctrl+Enter and Ctrl+Space raise it with
    /// <see cref="ChartPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    /// <inheritdoc cref="DxBarChart.Highlight"/>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <inheritdoc cref="DxBarChart.Selected"/>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a cell, over its point (see <see cref="DxBarChart.TooltipTemplate"/>). It opens on
    /// hover, when the arrow keys make the cell active, and on Ctrl+H; unset, the tooltip shows the cell's row,
    /// column and value.
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a cell shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the heatmap stays a tab stop
    /// whose arrow keys move between its named cells; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a cell shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Series"/>,
    /// its row, <see cref="ChartField.Category"/>, its column, and <see cref="ChartField.Y"/>, its value
    /// ("Team: A, Day: Mon, Tickets: 3"). Null (the default) shows the values as before ("A / Mon: 3").
    /// </summary>
    [Parameter] public IReadOnlyDictionary<ChartField, string>? FieldNames { get; set; }

    /// <summary>
    /// The .NET numeric format of the values the chart's data labels and default tooltips show, as
    /// <see cref="double.ToString(string, IFormatProvider)"/> reads it: "P1" shows 0.764 as "76.4%", "C0" a whole
    /// currency amount, "$#,0,,.0M" 1,200,000 as "$1.2M". Unset, <c>#,0.##</c>. A format .NET cannot read throws, as
    /// ToString does.
    /// </summary>
    [Parameter] public string? ValueFormat { get; set; }

    /// <summary>The culture the chart's values and shares are written in; unset, <see cref="CultureInfo.CurrentCulture"/>.</summary>
    [Parameter] public CultureInfo? Culture { get; set; }

    private string Num(double v) => ChartSeries.Num(v, ValueFormat, Culture);

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly ChartTip<ChartPoint> tip;

    public DxHeatmap() => tip = new(selection, $"{chartId}-tip");

    protected override void OnParametersSet() => selection.ClampTo(Points.Count);

    private static List<string> DistinctInOrder(IEnumerable<string?> values)
    {
        List<string> list = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (string? v in values)
        {
            string key = v ?? string.Empty;
            if (seen.Add(key))
            {
                list.Add(key);
            }
        }

        return list;
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        List<string> rows = DistinctInOrder(Points.Select(p => p.Series));
        List<string> cols = DistinctInOrder(Points.Select(p => p.Category));

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        // Every point is a cell: its row and column come from the points themselves.
        tip.Target(builder, 5, this, () => RendererInfo, InTooltip, ShowTooltips, Points.Count, PointId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null);
        builder.AddAttribute(12, "aria-label", S["HeatmapLabel", "Heatmap with {0} rows and {1} columns", rows.Count, cols.Count]);

        if (rows.Count > 0 && cols.Count > 0)
        {
            BuildGrid(builder, rows, cols);
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, ChartSeries.NameOf(Points));
        builder.CloseElement();
    }

    private void BuildGrid(RenderTreeBuilder builder, List<string> rows, List<string> cols)
    {
        double rowLabelW = 88;
        double colLabelH = 16;
        double gridW = Width - rowLabelW;
        double gridH = Height - colLabelH;
        double cellW = gridW / cols.Count;
        double cellH = gridH / rows.Count;

        double min = Points.Count == 0 ? 0 : Points.Min(p => p.Y);
        double max = Points.Count == 0 ? 1 : Points.Max(p => p.Y);
        double span = max - min == 0 ? 1 : max - min;

        for (int r = 0; r < rows.Count; r++)
        {
            Text(builder, 4, colLabelH + (r * cellH) + (cellH / 2) + 4, "dx-heatmap-label", rows[r], "start");
        }

        for (int c = 0; c < cols.Count; c++)
        {
            Text(builder, rowLabelW + (c * cellW) + (cellW / 2), colLabelH - 4, "dx-heatmap-label", cols[c], "middle");
        }

        for (int i = 0; i < Points.Count; i++)
        {
            ChartPoint point = Points[i];
            int r = rows.IndexOf(point.Series ?? string.Empty);
            int c = cols.IndexOf(point.Category ?? string.Empty);
            if (r < 0 || c < 0)
            {
                continue;
            }

            double x = rowLabelW + (c * cellW);
            double y = colLabelH + (r * cellH);
            double opacity = 0.12 + ((point.Y - min) / span * 0.88);
            string label = FieldNames is null
                ? $"{rows[r]} / {cols[c]}: {Num(point.Y)}"
                : ChartSeries.Label(S, FieldNames, (ChartField.Series, point.Series), (ChartField.Category, point.Category), (ChartField.Y, Num(point.Y)));

            builder.OpenElement(30, "rect");
            builder.SetKey(i);
            builder.AddAttribute(31, "class", "dx-heatmap-cell dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, ChartSeries.Key(point), point.Series) + tip.State(i));
            builder.AddAttribute(32, "x", F(x + 1));
            builder.AddAttribute(33, "y", F(y + 1));
            builder.AddAttribute(34, "width", F(Math.Max(0, cellW - 2)));
            builder.AddAttribute(35, "height", F(Math.Max(0, cellH - 2)));
            builder.AddAttribute(36, "fill", point.Color ?? "var(--dx-accent, #2563eb)");
            builder.AddAttribute(37, "fill-opacity", F(opacity));
            builder.AddAttribute(38, "style", $"animation-delay:{i * 10}ms");

            bool titled = tip.Point(builder, 140, this, i, PointId(i), point, label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 240, Selected, ChartSeries.Key(point), point.Series);
            }

            if (titled)
            {
                builder.OpenElement(44, "title");
                builder.AddContent(45, label);
                builder.CloseElement();
            }

            builder.CloseElement();

            if (ShowValues)
            {
                Text(builder, x + (cellW / 2), y + (cellH / 2) + 3, "dx-heatmap-cell-value", Num(point.Y), "middle");
            }
        }
    }

    private static void Text(
        RenderTreeBuilder builder, double x, double y, string cssClass, string content, string anchor)
    {
        builder.OpenElement(50, "text");
        builder.AddAttribute(51, "class", cssClass);
        builder.AddAttribute(52, "x", F(x));
        builder.AddAttribute(53, "y", F(y));
        builder.AddAttribute(54, "text-anchor", anchor);
        builder.AddContent(55, content);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    // ---- Interaction ----

    private string PointId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(int index, bool multi) =>
        OnPointSelected.InvokeAsync(new ChartPointEventArgs(index, Points[index]) { MultiSelect = multi });

    private Task HoverAsync(int index)
    {
        ChartPoint point = index >= 0 && index < Points.Count ? Points[index] : default;
        return OnPointHovered.InvokeAsync(new ChartPointEventArgs(index, point));
    }
}
