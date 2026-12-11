using System.Globalization;
using System.Text;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A radar (spider) chart: one polygon per series over a shared set of <see cref="Axes"/>.
/// Reuses the shared <see cref="ChartPoint"/> model: each point's <see cref="ChartPoint.Category"/>
/// matches one of <see cref="Axes"/> and its <see cref="ChartPoint.Series"/> groups it into a
/// named series. Drawn as SVG; styling via dx-chart.css.
/// </summary>
/// <remarks>
/// A small vertex dot is drawn at each (series, axis) intersection as the chart's mark. The chart is
/// one tab stop, as a Power BI visual is: the arrow keys, Home and End move between the vertices,
/// series by series, and the active or hovered vertex shows its tooltip. Wiring
/// <see cref="OnPointSelected"/> makes the vertices buttons that a click, Enter or Space select;
/// otherwise each is a named image. Until the page is interactive (static rendering, or before
/// hydration), and inside another chart's tooltip, the chart is an image whose vertices keep their SVG titles. The legend's buttons are
/// tab stops of their own, after the chart's — clicking a series name hides its polygon and vertices
/// and raises <see cref="OnLegendToggled"/>.
/// </remarks>
public sealed class DxRadarChart : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    private readonly ChartSelectionPrimitive selection = new();
    private readonly string chartId = $"dx-radar-{Guid.NewGuid():N}";
    private readonly HashSet<string> hiddenSeries = new(StringComparer.Ordinal);

    /// <summary>Axis labels (one per spoke); points align to these by <see cref="ChartPoint.Category"/>.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<string> Axes { get; set; } = [];

    /// <summary>The points to plot; grouped by <see cref="ChartPoint.Series"/>, placed by <see cref="ChartPoint.Category"/>.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    /// <summary>Axis maximum; 0 (default) auto-scales to the largest value.</summary>
    [Parameter] public double Max { get; set; }

    /// <summary>Number of concentric grid rings.</summary>
    [Parameter] public int Rings { get; set; } = 4;

    [Parameter] public int Width { get; set; } = 360;

    [Parameter] public int Height { get; set; } = 360;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a vertex is the active one; Ctrl+click, Ctrl+Enter and Ctrl+Space raise it with
    /// <see cref="ChartPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    [Parameter] public EventCallback<ChartLegendToggledEventArgs> OnLegendToggled { get; set; }

    /// <summary>
    /// The series to highlight, by name: every other series' outline and vertices fade, and these
    /// are drawn thicker. A vertex also matches by its axis, which fades no series: the vertices off it
    /// fade and its label is underlined (see <see cref="DxBarChart.Highlight"/>).
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected vertices, by axis or series name (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a vertex, over its point (see <see cref="DxBarChart.TooltipTemplate"/>). It opens on
    /// hover, when the arrow keys make the vertex active, and on Ctrl+H; unset, the tooltip shows the vertex's series,
    /// axis and value.
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a vertex shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named vertices; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a vertex shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Series"/>,
    /// <see cref="ChartField.Category"/>, its axis, and <see cref="ChartField.Y"/>, its value ("Team: A, Skill: Speed, Score: 7").
    /// Null (the default) shows the values ("A, Speed: 7").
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

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop, and its legend's
    // buttons take no tab stop either.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly ChartTip<ChartPoint> tip;

    public DxRadarChart() => tip = new(selection, $"{chartId}-tip");

    protected override void OnParametersSet() => selection.ClampTo(VisibleSeriesNames().Count * Axes.Count);

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        int n = Axes.Count;
        IReadOnlyList<string> all = AllSeriesNames();
        IReadOnlyList<string> names = VisibleSeriesNames();
        double cx = Width / 2.0;
        double cy = Height / 2.0;
        double radius = (Math.Min(Width, Height) / 2.0) - 44;   // leave room for labels
        double max = Max > 0 ? Max : Math.Max(1e-9, MaxValue());

        builder.OpenElement(0, "svg");
        builder.AddAttribute(1, "xmlns", "http://www.w3.org/2000/svg");
        builder.AddAttribute(2, "class", $"dx-chart-svg dx-radar {Class}".TrimEnd());
        builder.AddAttribute(3, "viewBox", Inv($"0 0 {Width} {Height}"));
        // Fewer than three axes draw no vertices.
        tip.Target(builder, 4, this, () => RendererInfo, InTooltip, ShowTooltips, n >= 3 ? names.Count * n : 0, PointId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null);
        builder.AddAttribute(11, "aria-label", S["RadarChartLabel", "Radar chart of {0} series over {1} axes", names.Count, n]);

        if (n >= 3)
        {
            // Concentric grid rings.
            for (int ring = 1; ring <= Rings; ring++)
            {
                double r = radius * ring / Rings;
                Polygon(builder, 20, RingPoints(cx, cy, r, n), "none", "var(--dx-border, #cbd5e1)", 1, 1);
            }

            // Spokes + axis labels.
            for (int i = 0; i < n; i++)
            {
                (double sx, double sy) = Point(cx, cy, radius, i, n);
                Line(builder, 40, cx, cy, sx, sy, "var(--dx-border, #cbd5e1)");
                (double lx, double ly) = Point(cx, cy, radius + 16, i, n);
                Text(builder, 60, lx, ly, Axes[i], ChartSeries.Holds(Highlight, Axes[i]) ? "dx-chart-hl" : null);
            }

            // A highlighted axis holds a vertex of every series, so it fades no series: the vertices off it
            // fade instead, and its label is bold and underlined.
            bool byAxis = Axes.Any(a => ChartSeries.Holds(Highlight, a));

            // Series polygons + vertex dots.
            for (int s = 0; s < names.Count; s++)
            {
                string color = ColorOf(s, names[s]);
                builder.OpenElement(80, "g");
                builder.SetKey(names[s]);
                IReadOnlySet<string>? seriesHighlight = byAxis && !ChartSeries.Holds(Highlight, names[s]) ? null : Highlight;
                builder.AddAttribute(180, "class", "dx-chart-drawin" + ChartSeries.Emphasis(seriesHighlight, null, names[s]));
                builder.AddAttribute(181, "style", Inv($"animation-delay:{s * 60}ms"));
                // The pointer passes through to the earlier series' vertices that this fill lies over.
                Polygon(builder, 82, SeriesPoints(cx, cy, radius, max, names[s], n), color, color, 2, 0.18, "none");
                BuildVertices(builder, cx, cy, radius, max, names[s], s, n);

                builder.CloseElement();
            }
        }

        builder.CloseElement();

        BuildLegend(builder, all);
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight);
    }

    private void BuildVertices(RenderTreeBuilder builder, double cx, double cy, double radius, double max, string series, int seriesIndex, int n)
    {
        for (int i = 0; i < n; i++)
        {
            double value = ValueAt(series, Axes[i]);
            (double x, double y) = Point(cx, cy, radius * value / max, i, n);
            int index = (seriesIndex * n) + i;

            string label = ChartSeries.Label(S, FieldNames, (ChartField.Series, series), (ChartField.Category, Axes[i]), (ChartField.Y, Num(value)));

            builder.OpenElement(90, "circle");
            builder.SetKey(index);
            builder.AddAttribute(91, "class", "dx-radar-vertex dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, Axes[i], series) + tip.State(index));
            builder.AddAttribute(92, "cx", Inv($"{x:0.#}"));
            builder.AddAttribute(93, "cy", Inv($"{y:0.#}"));
            builder.AddAttribute(94, "r", "4");
            builder.AddAttribute(194, "style", Inv($"animation-delay:{(seriesIndex * n + i) * 20}ms"));
            bool titled = tip.Point(builder, 195, this, index, PointId(index), new(Category: Axes[i], Y: value, Series: series), label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 296, Selected, Axes[i], series);
            }

            if (titled)
            {
                builder.OpenElement(100, "title");
                builder.AddContent(101, label);
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }

    // Distinct series names in first-seen order — drives colour assignment and the legend.
    private IReadOnlyList<string> AllSeriesNames()
    {
        List<string> names = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (ChartPoint p in Points)
        {
            if (p.Series is { Length: > 0 } s && seen.Add(s))
            {
                names.Add(s);
            }
        }

        return names;
    }

    // The series actually drawn (a legend click can hide one), in the same stable order.
    private IReadOnlyList<string> VisibleSeriesNames() =>
        AllSeriesNames().Where(n => !hiddenSeries.Contains(n)).ToList();

    private double ValueAt(string series, string axis)
    {
        foreach (ChartPoint p in Points)
        {
            if (p.Series == series && p.Category == axis)
            {
                return p.Y;
            }
        }

        return 0;
    }

    private string ColorOf(int seriesIndex, string series)
    {
        foreach (ChartPoint p in Points)
        {
            if (p.Series == series && p.Color is not null)
            {
                return p.Color;
            }
        }

        return Palette[seriesIndex % Palette.Length];
    }

    private double MaxValue()
    {
        double max = 0;
        foreach (ChartPoint p in Points)
        {
            max = Math.Max(max, p.Y);
        }

        return max;
    }

    private static (double X, double Y) Point(double cx, double cy, double r, int axisIndex, int n)
    {
        double angle = (-Math.PI / 2) + (axisIndex * 2 * Math.PI / n);
        return (cx + (r * Math.Cos(angle)), cy + (r * Math.Sin(angle)));
    }

    private static string RingPoints(double cx, double cy, double r, int n)
    {
        StringBuilder sb = new();
        for (int i = 0; i < n; i++)
        {
            (double x, double y) = Point(cx, cy, r, i, n);
            Append(sb, x, y);
        }

        return sb.ToString().TrimEnd();
    }

    private string SeriesPoints(double cx, double cy, double radius, double max, string series, int n)
    {
        StringBuilder sb = new();
        for (int i = 0; i < n; i++)
        {
            double value = ValueAt(series, Axes[i]);
            (double x, double y) = Point(cx, cy, radius * value / max, i, n);
            Append(sb, x, y);
        }

        return sb.ToString().TrimEnd();
    }

    private static void Append(StringBuilder sb, double x, double y) =>
        sb.Append(string.Create(CultureInfo.InvariantCulture, $"{x:0.#},{y:0.#} "));

    private static void Polygon(
        RenderTreeBuilder builder, int seq, string points, string fill, string stroke, double strokeWidth, double fillOpacity, string? pointerEvents = null)
    {
        builder.OpenElement(seq, "polygon");
        builder.AddAttribute(seq + 1, "points", points);
        builder.AddAttribute(seq + 2, "fill", fill);
        builder.AddAttribute(seq + 3, "fill-opacity", Inv($"{fillOpacity}"));
        builder.AddAttribute(seq + 4, "stroke", stroke);
        builder.AddAttribute(seq + 5, "stroke-width", Inv($"{strokeWidth}"));
        builder.AddAttribute(seq + 6, "pointer-events", pointerEvents);
        builder.CloseElement();
    }

    private static void Line(RenderTreeBuilder builder, int seq, double x1, double y1, double x2, double y2, string stroke)
    {
        builder.OpenElement(seq, "line");
        builder.AddAttribute(seq + 1, "x1", Inv($"{x1:0.#}"));
        builder.AddAttribute(seq + 2, "y1", Inv($"{y1:0.#}"));
        builder.AddAttribute(seq + 3, "x2", Inv($"{x2:0.#}"));
        builder.AddAttribute(seq + 4, "y2", Inv($"{y2:0.#}"));
        builder.AddAttribute(seq + 5, "stroke", stroke);
        builder.CloseElement();
    }

    private static void Text(RenderTreeBuilder builder, int seq, double x, double y, string content, string? css)
    {
        builder.OpenElement(seq, "text");
        builder.AddAttribute(seq + 1, "class", css);
        builder.AddAttribute(seq + 2, "x", Inv($"{x:0.#}"));
        builder.AddAttribute(seq + 3, "y", Inv($"{y:0.#}"));
        builder.AddAttribute(seq + 4, "text-anchor", "middle");
        builder.AddAttribute(seq + 5, "dominant-baseline", "middle");
        builder.AddAttribute(seq + 6, "font-size", "11");
        builder.AddAttribute(seq + 7, "fill", "var(--dx-muted, #64748b)");
        builder.AddContent(seq + 8, content);
        builder.CloseElement();
    }

    private void BuildLegend(RenderTreeBuilder builder, IReadOnlyList<string> names)
    {
        builder.OpenElement(110, "div");
        builder.AddAttribute(111, "class", "dx-pie-legend");
        for (int s = 0; s < names.Count; s++)
        {
            bool isHidden = hiddenSeries.Contains(names[s]);
            string color = ColorOf(s, names[s]);
            builder.OpenElement(112, "span");
            builder.SetKey(s);
            builder.AddAttribute(113, "class", isHidden ? "dx-pie-legend-item dx-pie-legend-hidden" : "dx-pie-legend-item");

            builder.OpenElement(114, "button");
            builder.AddAttribute(115, "type", "button");
            builder.AddAttribute(116, "class", "dx-pie-legend-btn");
            builder.AddAttribute(117, "aria-pressed", isHidden ? "false" : "true");
            string name = names[s];
            builder.AddAttribute(118, "onclick", EventCallback.Factory.Create(this, () => ToggleLegendAsync(name)));
            ChartSeries.LegendButton(builder, 123, InTooltip is not null);

            builder.OpenElement(119, "span");
            builder.AddAttribute(120, "class", "dx-pie-legend-swatch");
            builder.AddAttribute(121, "style", $"background:{color}");
            builder.CloseElement();
            builder.AddContent(122, names[s]);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static string Inv(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

    // ---- Interaction ----

    private string PointId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(int index, bool multi) =>
        VertexAt(index) is { } point
            ? OnPointSelected.InvokeAsync(new ChartPointEventArgs(index, point) { MultiSelect = multi })
            : Task.CompletedTask;

    private Task HoverAsync(int index) =>
        OnPointHovered.InvokeAsync(VertexAt(index) is { } point ? new ChartPointEventArgs(index, point) : new ChartPointEventArgs(-1, default));

    // The vertex at a draw-order position (series by series, then axis), or null where none is drawn: the pointer
    // leaving one (-1), or a series hidden since.
    private ChartPoint? VertexAt(int index)
    {
        IReadOnlyList<string> names = VisibleSeriesNames();
        if (index < 0 || Axes.Count == 0 || index / Axes.Count >= names.Count)
        {
            return null;
        }

        string axis = Axes[index % Axes.Count];
        string series = names[index / Axes.Count];
        return new(Category: axis, Y: ValueAt(series, axis), Series: series);
    }

    private Task ToggleLegendAsync(string series)
    {
        bool nowVisible = hiddenSeries.Contains(series);
        if (nowVisible)
        {
            hiddenSeries.Remove(series);
        }
        else
        {
            hiddenSeries.Add(series);
        }

        return OnLegendToggled.HasDelegate
            ? OnLegendToggled.InvokeAsync(new ChartLegendToggledEventArgs(series, nowVisible))
            : Task.CompletedTask;
    }
}
