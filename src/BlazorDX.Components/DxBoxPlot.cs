using System.Globalization;
using BlazorDX.Compute;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A box plot: one box-and-whisker per <see cref="BoxPlotGroup"/> — Q1/median/Q3 box, whiskers to
/// the nearest non-outlier min/max, and outlier dots beyond 1.5x IQR (Tukey's convention,
/// <see cref="BoxPlotStatistics"/>). Set <see cref="Violin"/> to also draw a density silhouette
/// behind each box, binned via the same compute backend as <see cref="DxHistogram"/> (Rust in the
/// browser) over the shared value axis so every group's silhouette aligns. Pure SVG; styling via
/// dx-chart.css.
/// </summary>
public sealed class DxBoxPlot : ComponentBase
{
    private const int ViolinBins = 14;

    private IReadOnlyList<BoxPlotStats> stats = [];
    private IReadOnlyList<int[]> violinBins = [];
    private double axisMin;
    private double axisMax = 1;
    private (object? Groups, bool Violin)? built;   // what stats and violinBins were computed from (CH-01)

    [Parameter, EditorRequired] public IReadOnlyList<BoxPlotGroup> Groups { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 300;

    /// <summary>Also draw a density silhouette (binned like <see cref="DxHistogram"/>) behind each box.</summary>
    [Parameter] public bool Violin { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// The tooltip's content for a group's box, over its <see cref="BoxPlotGroup"/> (see
    /// <see cref="DxBarChart.TooltipTemplate"/>; <see cref="BoxPlotStatistics.Compute"/> gives its
    /// quartiles): the pointer on a box, the arrow keys on the chart, or Ctrl+H open its tooltip. Unset, the
    /// tooltip shows the box's label (median, quartiles and range), with the field names <see cref="FieldNames"/> gives.
    /// </summary>
    [Parameter] public RenderFragment<BoxPlotGroup>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a box shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named boxes; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a box shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// its group's <see cref="BoxPlotGroup.Label"/>, and <see cref="ChartField.Y"/>, the values its median, quartiles
    /// and range sum up ("Region: East, Sales: median 3, Q1 2, Q3 4, range 1–5").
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

    /// <summary>
    /// The boxes to highlight, by their group's <see cref="BoxPlotGroup.Label"/>: the other boxes fade with their violin,
    /// whiskers, median and outliers, these draw a thicker outline, and a polite status names them (see
    /// <see cref="DxBarChart.Highlight"/>).
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>
    /// The selected boxes, by the same labels: a thicker outline, and named by a polite status (see
    /// <see cref="DxBarChart.Selected"/>; a box is an image inside the plot's one tab stop, so the status says it, not <c>aria-pressed</c>).
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly string chartId = $"dx-boxplot-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<BoxPlotGroup> tip;

    public DxBoxPlot() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IGridCompute Compute { get; set; } = default!;

    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    protected override async Task OnParametersSetAsync()
    {
        if (built == (Groups, Violin))
        {
            return;
        }

        built = (Groups, Violin);

        double min = double.PositiveInfinity;
        double max = double.NegativeInfinity;
        foreach (BoxPlotGroup g in Groups)
        {
            foreach (double v in g.Values)
            {
                if (double.IsNaN(v))
                {
                    continue;
                }

                min = Math.Min(min, v);
                max = Math.Max(max, v);
            }
        }

        if (double.IsPositiveInfinity(min))
        {
            min = 0;
            max = 1;
        }
        else if (min == max)
        {
            max = min + 1;   // guard a degenerate zero-span axis
        }

        axisMin = min;
        axisMax = max;

        BoxPlotStats[] computedStats = new BoxPlotStats[Groups.Count];
        int[][] computedBins = new int[Groups.Count][];
        for (int i = 0; i < Groups.Count; i++)
        {
            double[] values = Groups[i].Values.Where(v => !double.IsNaN(v)).ToArray();
            if (values.Length == 0)
            {
                computedStats[i] = new BoxPlotStats(0, 0, 0, 0, 0, []);
                computedBins[i] = [];
                continue;
            }

            int[] order = await Compute.SortAsync(values, descending: false);
            double[] sorted = order.Select(idx => values[idx]).ToArray();
            computedStats[i] = BoxPlotStatistics.Compute(sorted);
            computedBins[i] = Violin ? await Compute.HistogramAsync(values, ViolinBins, axisMin, axisMax) : [];
        }

        stats = computedStats;
        violinBins = computedBins;
        StateHasChanged();
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        builder.AddAttribute(6, "aria-label", S["BoxPlotLabel", "Box plot with {0} groups", Groups.Count]);
        // Last of the focus target's attributes: Blazor matches an element's attributes by sequence number, in order, so
        // the chart's name, numbered lower but written after Target, would leave the page with the active mark's on Escape.
        tip.Target(builder, 7, this, () => RendererInfo, InTooltip, ShowTooltips, Enumerable.Range(0, Groups.Count).Count(Drawn), BoxId);

        const double labelSpace = 22;
        double axisH = Height - labelSpace;
        double span = Math.Max(1e-9, axisMax - axisMin);
        double Y(double v) => axisH - ((v - axisMin) / span * (axisH - 10));

        double slot = Groups.Count == 0 ? Width : (double)Width / Groups.Count;
        double boxWidth = Math.Max(8, slot * 0.35);
        double maxViolinWidth = Math.Max(boxWidth, slot * 0.7);
        int box = 0;   // the boxes drawn, which the arrow keys walk

        for (int i = 0; i < Groups.Count; i++)
        {
            BoxPlotGroup group = Groups[i];
            Text(builder, (i * slot) + (slot / 2), Height - 4, group.Label);

            if (!Drawn(i))
            {
                continue;
            }

            double cx = (i * slot) + (slot / 2);
            string color = group.Color ?? Palette[i % Palette.Length];
            BoxPlotStats s = stats[i];
            string emphasis = ChartSeries.Emphasis(Highlight, Selected, group.Label);
            string fade = emphasis == " dx-chart-dim" ? emphasis : string.Empty;   // the box's other shapes fade with it

            if (Violin && violinBins.Count > i && violinBins[i].Length > 0)
            {
                BuildViolin(builder, i, violinBins[i], cx, Y, maxViolinWidth, axisMin, axisMax, color, fade);
            }

            Whisker(builder, cx, Y(s.Min), Y(s.Q1), boxWidth * 0.5, fade);
            Whisker(builder, cx, Y(s.Q3), Y(s.Max), boxWidth * 0.5, fade);

            // Without FieldNames the box keeps its one localized sentence (French spaces its colon); with them, each field is named.
            string label = FieldNames is null
                ? S["BoxPlotPointLabel", "{0}: median {1}, Q1 {2}, Q3 {3}, range {4}–{5}", group.Label, Num(s.Median), Num(s.Q1), Num(s.Q3), Num(s.Min), Num(s.Max)]
                : ChartSeries.Label(S, FieldNames, (ChartField.Category, group.Label), (ChartField.Y,
                    S["BoxPlotStatistics", "median {0}, Q1 {1}, Q3 {2}, range {3}–{4}", Num(s.Median), Num(s.Q1), Num(s.Q3), Num(s.Min), Num(s.Max)]));
            builder.OpenElement(30, "rect");
            builder.SetKey($"box{i}");
            builder.AddAttribute(31, "class", "dx-boxplot-box dx-chart-drawin" + emphasis + tip.State(box));
            builder.AddAttribute(32, "x", F(cx - (boxWidth / 2)));
            builder.AddAttribute(33, "y", F(Y(s.Q3)));
            builder.AddAttribute(34, "width", F(boxWidth));
            builder.AddAttribute(35, "height", F(Math.Max(1, Y(s.Q1) - Y(s.Q3))));
            builder.AddAttribute(36, "stroke", color);
            builder.AddAttribute(37, "style", $"animation-delay:{i * 30}ms");
            bool titled = tip.Point(builder, 137, this, box, BoxId(box), group, label, TooltipTemplate is not null);

            box++;
            if (titled)
            {
                builder.OpenElement(38, "title");
                builder.AddContent(39, label);
                builder.CloseElement();
            }

            builder.CloseElement();

            builder.OpenElement(40, "line");
            builder.AddAttribute(41, "class", "dx-boxplot-median" + fade);
            builder.AddAttribute(42, "x1", F(cx - (boxWidth / 2)));
            builder.AddAttribute(43, "y1", F(Y(s.Median)));
            builder.AddAttribute(44, "x2", F(cx + (boxWidth / 2)));
            builder.AddAttribute(45, "y2", F(Y(s.Median)));
            builder.CloseElement();

            for (int o = 0; o < s.Outliers.Count; o++)
            {
                builder.OpenElement(50, "circle");
                builder.SetKey($"out{i}-{o}");
                builder.AddAttribute(51, "class", "dx-boxplot-outlier" + fade);
                builder.AddAttribute(52, "cx", F(cx));
                builder.AddAttribute(53, "cy", F(Y(s.Outliers[o])));
                builder.AddAttribute(54, "r", "3");
                builder.CloseElement();
            }
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, BoxId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight);
        builder.CloseElement();
    }

    private string BoxId(int box) => $"{chartId}-p{box}";

    // Whether group i draws a box: not without data, or before the async compute pass has landed.
    private bool Drawn(int i) => Groups[i].Values.Count > 0 && i < stats.Count;

    private static void Whisker(RenderTreeBuilder builder, double cx, double yFrom, double yTo, double capHalfWidth, string fade)
    {
        builder.OpenElement(60, "line");
        builder.AddAttribute(61, "class", "dx-boxplot-whisker" + fade);
        builder.AddAttribute(62, "x1", F(cx));
        builder.AddAttribute(63, "y1", F(yFrom));
        builder.AddAttribute(64, "x2", F(cx));
        builder.AddAttribute(65, "y2", F(yTo));
        builder.CloseElement();

        builder.OpenElement(66, "line");
        builder.AddAttribute(67, "class", "dx-boxplot-whisker-cap" + fade);
        builder.AddAttribute(68, "x1", F(cx - capHalfWidth));
        builder.AddAttribute(69, "y1", F(yFrom));
        builder.AddAttribute(70, "x2", F(cx + capHalfWidth));
        builder.AddAttribute(71, "y2", F(yFrom));
        builder.CloseElement();
    }

    private static void BuildViolin(
        RenderTreeBuilder builder, int index, int[] bins, double cx, Func<double, double> y, double maxWidth,
        double axisMin, double axisMax, string color, string fade)
    {
        int peak = Math.Max(1, bins.Max());
        double binValueWidth = Math.Max(1e-9, axisMax - axisMin) / bins.Length;

        List<(double X, double Y)> left = [];
        List<(double X, double Y)> right = [];
        for (int b = 0; b < bins.Length; b++)
        {
            double loValue = axisMin + (b * binValueWidth);
            double hiValue = loValue + binValueWidth;
            double halfW = bins[b] / (double)peak * (maxWidth / 2);
            left.Add((cx - halfW, y(loValue)));
            left.Add((cx - halfW, y(hiValue)));
            right.Add((cx + halfW, y(loValue)));
            right.Add((cx + halfW, y(hiValue)));
        }

        right.Reverse();
        string points = string.Join(" ", left.Concat(right).Select(p => $"{F(p.X)},{F(p.Y)}"));

        builder.OpenElement(20, "polygon");
        builder.SetKey($"violin{index}");
        builder.AddAttribute(21, "class", "dx-boxplot-violin" + fade);
        builder.AddAttribute(22, "points", points);
        builder.AddAttribute(23, "fill", color);
        builder.CloseElement();
    }

    private static void Text(RenderTreeBuilder builder, double x, double y, string content)
    {
        builder.OpenElement(80, "text");
        builder.AddAttribute(81, "class", "dx-bar-label");
        builder.AddAttribute(82, "x", F(x));
        builder.AddAttribute(83, "y", F(y));
        builder.AddAttribute(84, "text-anchor", "middle");
        builder.AddContent(85, content);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
