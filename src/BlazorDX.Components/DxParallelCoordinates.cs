using System.Globalization;
using System.Text;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A parallel coordinates chart: one vertical axis per dimension, each row drawn as a polyline
/// crossing every axis at its own value (independently min/max-normalized per axis). Good for
/// spotting clusters and correlations across many dimensions at once — something no single 2-D
/// chart in the family shows. Pure SVG; styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The chart is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between the
/// rows' lines in list order, and the active or hovered line shows its tooltip. Wiring
/// <see cref="OnRowSelected"/> or <see cref="OnSelected"/> makes the lines buttons that a click, Enter or Space select
/// (with Ctrl, a multi-select); otherwise each
/// is a named image. Until the page is interactive (static rendering, or before hydration), and inside another chart's tooltip, the chart is an
/// image whose lines keep their SVG titles.
/// </remarks>
public sealed class DxParallelCoordinates : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    /// <summary>Dimension names, left to right; each <see cref="ParallelCoordinateRow.Values"/> must have one value per axis.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<string> Axes { get; set; } = [];

    [Parameter, EditorRequired] public IReadOnlyList<ParallelCoordinateRow> Rows { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 320;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a row's line is the active one, with the row as you listed it. It does not say
    /// whether Ctrl was held: <see cref="OnSelected"/> does.
    /// </summary>
    [Parameter] public EventCallback<ParallelCoordinateRow> OnRowSelected { get; set; }

    /// <summary>
    /// Raised after <see cref="OnRowSelected"/>, with the row in <see cref="ChartItemEventArgs{T}.Item"/>, and
    /// <see cref="ChartItemEventArgs{T}.MultiSelect"/> set for Ctrl+click, Ctrl+Enter and Ctrl+Space (Cmd+click on a Mac),
    /// Power BI's multi-select. Wiring either makes the lines buttons.
    /// </summary>
    [Parameter] public EventCallback<ChartItemEventArgs<ParallelCoordinateRow>> OnSelected { get; set; }

    /// <summary>The rows to highlight, by <see cref="ParallelCoordinateRow.Label"/>: the rest fade, these draw thicker (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected rows, by <see cref="ParallelCoordinateRow.Label"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a row's line, over its <see cref="ParallelCoordinateRow"/> (see <see cref="DxBarChart.TooltipTemplate"/>).
    /// It opens on hover, when the arrow keys make the line active, and on Ctrl+H; unset, the tooltip shows the row's
    /// label and its value on each axis ("Sedan, Price: 20,000, MPG: 30").
    /// </summary>
    [Parameter] public RenderFragment<ParallelCoordinateRow>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a row's line shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop whose
    /// arrow keys move between its named lines; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The name of the field a row's line shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// the row's label ("Model: Sedan, Price: 20,000, MPG: 30"). Each value is named by its axis whether this is set or not.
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

    private readonly string chartId = $"dx-parallel-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ParallelCoordinateRow> tip;

    public DxParallelCoordinates() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        int n = Axes.Count;

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        builder.AddAttribute(6, "aria-label", S["ParallelCoordinatesLabel", "Parallel coordinates chart of {0} rows over {1} axes", Rows.Count, n]);
        tip.Target(builder, 40, this, () => RendererInfo, InTooltip, ShowTooltips, n < 2 ? 0 : Rows.Count, RowId, ChartSeries.Select(OnRowSelected, OnSelected, i => Rows[i]));

        if (n < 2 || Rows.Count == 0)
        {
            builder.CloseElement();
            builder.CloseElement();
            return;
        }

        const double top = 16;
        const double bottom = 26;
        double plotH = Height - top - bottom;
        double left = 12;
        double right = Width - 12;

        double X(int a) => n == 1 ? left : left + (a * (right - left) / (n - 1));

        double[] min = new double[n];
        double[] max = new double[n];
        for (int a = 0; a < n; a++)
        {
            min[a] = Rows.Min(r => r.Values.Count > a ? r.Values[a] : 0);
            max[a] = Rows.Max(r => r.Values.Count > a ? r.Values[a] : 0);
            if (max[a] - min[a] < 1e-9)
            {
                max[a] = min[a] + 1;
            }
        }

        double Y(int a, double value) => top + plotH - ((value - min[a]) / (max[a] - min[a]) * plotH);

        for (int a = 0; a < n; a++)
        {
            builder.OpenElement(10, "line");
            builder.SetKey($"axis{a}");
            builder.AddAttribute(11, "class", "dx-parallel-axis");
            builder.AddAttribute(12, "x1", F(X(a)));
            builder.AddAttribute(13, "y1", F(top));
            builder.AddAttribute(14, "x2", F(X(a)));
            builder.AddAttribute(15, "y2", F(top + plotH));
            builder.CloseElement();

            builder.OpenElement(16, "text");
            builder.AddAttribute(17, "class", "dx-parallel-axis-label");
            builder.AddAttribute(18, "x", F(X(a)));
            builder.AddAttribute(19, "y", F(Height - 6));
            builder.AddAttribute(20, "text-anchor", "middle");
            builder.AddContent(21, Axes[a]);
            builder.CloseElement();
        }

        for (int r = 0; r < Rows.Count; r++)
        {
            ParallelCoordinateRow row = Rows[r];
            string color = row.Color ?? Palette[r % Palette.Length];
            StringBuilder points = new();
            for (int a = 0; a < n; a++)
            {
                double value = row.Values.Count > a ? row.Values[a] : min[a];
                points.Append(F(X(a))).Append(',').Append(F(Y(a, value))).Append(' ');
            }

            string css = "dx-parallel-line dx-chart-reveal" + ChartSeries.Emphasis(Highlight, Selected, row.Label) + tip.State(r);
            // Power BI's default tooltip names each field the visual uses: here each axis, by its name.
            string label = string.Join(", ", row.Values.Take(n).Select((v, a) => ChartSeries.Named(S, Axes[a], Num(v)))
                .Prepend(FieldNames is null ? row.Label : ChartSeries.Label(S, FieldNames, (ChartField.Category, row.Label))));
            builder.OpenElement(30, "polyline");
            builder.SetKey($"row{r}");
            builder.AddAttribute(31, "class", css);
            builder.AddAttribute(32, "points", points.ToString().TrimEnd());
            builder.AddAttribute(33, "fill", "none");
            builder.AddAttribute(34, "stroke", color);
            bool titled = tip.Point(builder, 140, this, r, RowId(r), row, label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 236, Selected, row.Label);
            }

            if (titled)
            {
                builder.OpenElement(38, "title");
                builder.AddContent(39, label);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, RowId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private string RowId(int index) => $"{chartId}-p{index}";
}
