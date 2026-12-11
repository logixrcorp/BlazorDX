using System.Globalization;
using System.Text;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// An area chart: one series, or two or more stacked by <see cref="ChartPoint.Series"/>, rendered as
/// filled SVG polygons with a stroked top edge. Like <see cref="DxLineChart"/> it offloads LTTB downsampling to the
/// compute backend (Rust in the browser) so a huge series draws as a few hundred
/// points. Styling is token-driven (see dx-chart.css).
/// </summary>
/// <remarks>
/// Zoom/pan works exactly like <see cref="DxLineChart"/> (see its remarks and
/// <c>docs/adr/0017-chart-zoom-pan-strategy.md</c>), with one difference: this chart lays out
/// points evenly by *index*, not <see cref="ChartPoint.X"/>, so the zoom domain is
/// <c>[0, pointCount - 1]</c> point-index units rather than real X values.
/// <para>
/// Two or more distinct <see cref="ChartPoint.Series"/> names stack: the series are aligned by
/// <see cref="ChartPoint.X"/> (laid out evenly by the index of each distinct X, ascending), each
/// layer drawn from the top of the one below it in first-seen order, with its own colour and a
/// dashed top edge like <see cref="DxLineChart"/>'s lines. <see cref="Percent"/> stacks each X to
/// 100%. A legend hides or restores a series and raises <see cref="OnLegendToggled"/>. Each series is
/// LTTB-downsampled on its own and every layer is drawn at the union of the X they keep. One series
/// (or none) draws the plain area chart, with no stacking.
/// </para>
/// </remarks>
public sealed class DxAreaChart : ComponentBase
{
    private const double Padding = 8;

    private readonly ChartZoomPrimitive zoom = new();
    private readonly string chartId = $"dx-area-{Guid.NewGuid():N}";

    private double[] yValues = [];
    private int[] selected = [];
    private ChartPoint[] snapshot = [];   // the points the arrays below were built from
    private int? builtThreshold;

    // Two or more series: each one's Y at every distinct X (see OnParametersSetAsync), in first-seen order.
    private List<string> names = [];
    private double[][] layers = [];
    private ChartPoint[][] sources = [];   // the point behind each layer's value (a zero point where a series has none)
    private readonly HashSet<string> hiddenSeries = new(StringComparer.Ordinal);

    private bool isPanning;
    private double panStartClientX;
    private double panLastClientX;
    private double panStartMeasuredWidth;
    private double panAppliedDelta;

    /// <summary>
    /// The points to plot. <see cref="ChartPoint.Y"/> is read. With one series, points are laid out
    /// evenly by index in list order (matching the prior Values-only behavior) and
    /// <see cref="ChartPoint.X"/> is ignored. With two or more <see cref="ChartPoint.Series"/> names,
    /// X aligns the series: one column per distinct X, ascending.
    /// </summary>
    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    /// <summary>Approximate number of points to draw per series; a stacked chart draws the union of
    /// the points each series keeps.</summary>
    [Parameter] public int Threshold { get; set; } = 300;

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 220;

    [Parameter] public string? Class { get; set; }

    /// <summary>Opts into wheel-zoom, drag-pan, and keyboard zoom/pan. Off by default, so a chart
    /// leaves the mouse wheel to scroll the page unless asked.</summary>
    [Parameter] public bool Zoomable { get; set; }

    /// <summary>Raised whenever the visible index range changes from a zoom/pan gesture or a reset.</summary>
    [Parameter] public EventCallback<ChartZoomChangedEventArgs> OnZoomChanged { get; set; }

    /// <summary>
    /// The tooltip's content for a drawn point (see <see cref="DxLineChart.TooltipTemplate"/>): the pointer on it, the
    /// arrow keys (Home, End) on the chart, or Ctrl+H open its tooltip; stacked, a layer's point at that X (a series with
    /// none there gets a zero point). Unset, the tooltip shows the point's label, with the field names
    /// <see cref="FieldNames"/> gives.
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a point shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named points; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a point shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Series"/>
    /// with two series or more, <see cref="ChartField.Category"/> or, for a point without one, <see cref="ChartField.X"/>,
    /// and <see cref="ChartField.Y"/>, its value ("Month: 3, Sales: 820"), with <see cref="Percent"/> its share after it
    /// ("Sales: 10 (25.0%)").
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

    private readonly ChartSelectionPrimitive selection = new();
    private double[] markX = [];   // each drawn point's index, in drawing order (BuildTargets)
    private readonly ChartTip<ChartPoint> tip;

    public DxAreaChart() => tip = new(selection, $"{chartId}-tip");

    /// <summary>Two or more series: stack each X's visible series to 100% (a 100% stacked area chart).</summary>
    [Parameter] public bool Percent { get; set; }

    /// <summary>Raised when a legend entry hides or restores a series (two or more series only).</summary>
    [Parameter] public EventCallback<ChartLegendToggledEventArgs> OnLegendToggled { get; set; }

    [Inject] private IGridCompute Compute { get; set; } = default!;

    [Inject] private IChartZoomInterop ChartZoomInterop { get; set; } = default!;

    protected override async Task OnParametersSetAsync()
    {
        // Re-downsample only when what it reads changes: the points, compared by value so a list the page changed in
        // place counts, and Threshold (CH-01). Rendering reads the copy, never the live list, which can shrink first.
        // ponytail: an O(n) compare per parameter set; a version stamp on the data if a profile ever shows it.
        if (Threshold == builtThreshold && Points.SequenceEqual(snapshot))
        {
            return;
        }

        ChartPoint[] data = [.. Points];
        List<string> seriesNames = ChartSeries.Names(data);
        if (seriesNames.Count > 1)
        {
            await StackAsync(data, seriesNames);
        }
        else
        {
            double[] xs = [.. Enumerable.Range(0, data.Length).Select(i => (double)i)];
            double[] ys = [.. data.Select(p => p.Y)];
            int[] chosen = ys.Length > 0 ? await Compute.DownsampleAsync(xs, ys, Threshold) : [];

            // Swapped in whole after the await: a render during it shows the old chart, not half the new.
            (yValues, selected, names, layers, sources) = (ys, chosen, [], [], []);

            // Zoom domain is point-index units, not real X — this chart lays out evenly by index.
            zoom.SetDomain(0, Math.Max(0, ys.Length - 1));
        }

        (snapshot, builtThreshold) = (data, Threshold);
        StateHasChanged();
    }

    // ponytail: series align on equal X only. A series with no point at another's X adds 0 there (no
    // interpolation) and a repeated X keeps its first Y; interpolate when series sample different X.
    private async Task StackAsync(ChartPoint[] data, List<string> seriesNames)
    {
        double[] xs = [.. data.Where(p => p.Series is { Length: > 0 }).Select(p => p.X).Distinct().Order()];
        Dictionary<double, int> column = xs.Select((x, i) => (x, i)).ToDictionary(e => e.x, e => e.i);
        double[][] built = [.. seriesNames.Select(_ => new double[xs.Length])];
        ChartPoint[][] points = [.. seriesNames.Select(n => xs.Select(x => new ChartPoint(X: x, Y: 0, Series: n)).ToArray())];
        HashSet<(int, int)> filled = [];
        foreach (ChartPoint p in data)
        {
            int s = p.Series is null ? -1 : seriesNames.IndexOf(p.Series);
            if (s >= 0 && filled.Add((s, column[p.X])))
            {
                built[s][column[p.X]] = p.Y;
                points[s][column[p.X]] = p;
            }
        }

        double[] index = [.. Enumerable.Range(0, xs.Length).Select(i => (double)i)];
        SortedSet<int> keep = [];
        foreach (double[] layer in built)
        {
            keep.UnionWith(await Compute.DownsampleAsync(index, layer, Threshold));
        }

        // Swapped in whole after the awaits: a render between them shows the old chart, not half the new.
        (names, layers, sources, yValues, selected) = (seriesNames, built, points, [], [.. keep]);
        zoom.SetDomain(0, Math.Max(0, xs.Length - 1));
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        bool zoomed = zoom.IsZoomed;

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "id", chartId);
        bool zooms = Zoomable && InTooltip is null;   // a chart in a tooltip is a picture
        builder.AddAttribute(4, "class", zooms ? "dx-chart-svg dx-chart-zoomable" : "dx-chart-svg");
        builder.AddAttribute(5, "viewBox", ViewBox());
        // The size, as DxLineChart's: without it the svg's height followed the viewBox's shape, so each zoom step made it taller.
        builder.AddAttribute(6, "width", Width);
        builder.AddAttribute(7, "height", Height);
        builder.AddAttribute(8, "preserveAspectRatio", "none");
        List<int> visible = [.. Enumerable.Range(0, layers.Length).Where(s => !hiddenSeries.Contains(names[s]))];
        int drawn = layers.Length > 0 ? selected.Length * visible.Count : selected.Length;
        if (layers.Length > 0)
        {
            builder.AddAttribute(9, "aria-label", (Percent, zoomed) switch
            {
                (true, true) => S["AreaChartPercentZoomedLabel", "100% stacked area chart, {0} series, {1} downsampled points, zoomed in", visible.Count, drawn],
                (true, false) => S["AreaChartPercentLabel", "100% stacked area chart, {0} series, {1} downsampled points", visible.Count, drawn],
                (false, true) => S["AreaChartStackedZoomedLabel", "Stacked area chart, {0} series, {1} downsampled points, zoomed in", visible.Count, drawn],
                (false, false) => S["AreaChartStackedLabel", "Stacked area chart, {0} series, {1} downsampled points", visible.Count, drawn],
            });
        }
        else
        {
            builder.AddAttribute(9, "aria-label",
                zoomed
                    ? $"Area chart of {selected.Length} downsampled points, zoomed in"
                    : $"Area chart of {selected.Length} downsampled points");
        }

        if (zooms)
        {
            builder.AddAttribute(10, "onwheel", EventCallback.Factory.Create<WheelEventArgs>(this, OnWheel));
            builder.AddEventPreventDefaultAttribute(11, "onwheel", true);
            builder.AddAttribute(12, "onpointerdown",
                EventCallback.Factory.Create<PointerEventArgs>(this, StartPanAsync));
            builder.AddAttribute(15, "ondblclick", EventCallback.Factory.Create(this, ResetAsync));
            // The overlay below takes over once it is in the DOM; until then (a slow machine, or
            // Server rendering's round trip) the chart itself has to see the drag and its end.
            builder.AddAttribute(151, "onpointermove",
                EventCallback.Factory.Create<PointerEventArgs>(this, OnPointerMovePan));
            builder.AddAttribute(152, "onpointerup",
                EventCallback.Factory.Create<PointerEventArgs>(this, EndPan));
        }

        // Last of the focus target's attributes: Blazor matches an element's attributes by sequence number, in order, so
        // the chart's name, numbered lower but written after Target, would leave the page with the active mark's on Escape.
        tip.Target(builder, 153, this, () => RendererInfo, InTooltip, ShowTooltips, drawn, PointId, onKey: zooms ? OnKeyDownAsync : null);

        if (layers.Length == 0)
        {
            (string line, string area) = BuildPaths();

            builder.OpenElement(16, "polygon");
            builder.AddAttribute(17, "class", "dx-area-fill dx-chart-reveal");
            builder.AddAttribute(18, "points", area);
            builder.CloseElement();

            builder.OpenElement(19, "polyline");
            builder.AddAttribute(20, "class", "dx-chart-line dx-chart-reveal");
            builder.AddAttribute(21, "fill", "none");
            builder.AddAttribute(22, "vector-effect", "non-scaling-stroke");
            builder.AddAttribute(23, "points", line);
            builder.CloseElement();

            if (selected.Length > 0)
            {
                double minY = yValues.Min();
                double spanY = yValues.Max() - minY == 0 ? 1 : yValues.Max() - minY;
                BuildTargets(builder, [.. selected.Select(i => (snapshot[i], i, ProjectY(yValues[i], minY, spanY), ChartSeries.Label(S, FieldNames,
                    snapshot[i].Category is null ? (ChartField.X, ChartSeries.Name(snapshot[i].X)) : (ChartField.Category, snapshot[i].Category),
                    (ChartField.Y, Num(snapshot[i].Y)))))]);
            }
        }
        else
        {
            BuildLayers(builder, visible);
        }

        builder.CloseElement();

        if (isPanning)
        {
            builder.OpenElement(24, "div");
            builder.AddAttribute(25, "class", "dx-chart-pan-overlay");
            builder.AddAttribute(26, "onpointermove",
                EventCallback.Factory.Create<PointerEventArgs>(this, OnPointerMovePan));
            builder.AddAttribute(27, "onpointerup", EventCallback.Factory.Create<PointerEventArgs>(this, EndPan));
            builder.AddAttribute(28, "onpointerleave", EventCallback.Factory.Create<PointerEventArgs>(this, EndPan));
            builder.CloseElement();
        }

        if (layers.Length > 0)
        {
            ChartSeries.RenderLegend(builder, this,
                [.. names.Select((n, i) => (n, n, ChartSeries.Color(snapshot, names, n), (string?)ChartSeries.Dash(i)))],
                hiddenSeries, key => ChartSeries.ToggleAsync(hiddenSeries, key, OnLegendToggled), InTooltip is not null);
        }

        builder.OpenElement(29, "div");
        builder.AddAttribute(30, "class", "dx-chart-caption");
        builder.AddContent(31, S["PointsCaption", "{0:N0} of {1:N0} points · {2}", drawn, snapshot.Length, Compute.Backend]);

        if (zoomed)
        {
            builder.OpenElement(32, "button");
            builder.AddAttribute(33, "type", "button");
            builder.AddAttribute(34, "class", "dx-chart-zoom-reset");
            builder.AddAttribute(35, "onclick", EventCallback.Factory.Create(this, ResetAsync));
            builder.AddContent(36, S["ResetZoom", "Reset zoom"]);
            builder.CloseElement();
        }

        builder.CloseElement();

        if (zoomed)
        {
            builder.OpenElement(37, "div");
            builder.AddAttribute(38, "class", "dx-chart-sr");
            builder.AddAttribute(39, "role", "status");
            builder.AddAttribute(40, "aria-live", "polite");
            builder.AddContent(41, S["ZoomStatusPoint", "Zoomed to point {0}–{1} of {2}–{3}", F(zoom.VisibleMin), F(zoom.VisibleMax), F(zoom.DataMin), F(zoom.DataMax)]);
            builder.CloseElement();
        }

        // Last, so its sequence number follows every sibling's: before them, opening or closing it re-created
        // the legend and the Reset zoom button, and a focused one lost focus to the page.
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        builder.CloseElement();
    }

    private (string Line, string Area) BuildPaths()
    {
        if (selected.Length == 0)
        {
            return (string.Empty, string.Empty);
        }

        double minY = yValues.Min();
        double maxY = yValues.Max();
        double spanY = maxY - minY == 0 ? 1 : maxY - minY;
        double baseline = Height - Padding;

        StringBuilder line = new(selected.Length * 12);
        foreach (int index in selected)
        {
            line.Append(F(ProjectX(index))).Append(',').Append(F(ProjectY(yValues[index], minY, spanY))).Append(' ');
        }

        string linePoints = line.ToString().TrimEnd();

        // Close the polygon down to the baseline at both ends for the fill. These use the FULL
        // domain's edges (index 0 and the last index), same as before this feature — when
        // zoomed in, they simply fall outside the cropped viewBox, which renders correctly.
        double firstX = ProjectX(0);
        double lastX = ProjectX(selected[^1]);
        string areaPoints = $"{F(firstX)},{F(baseline)} {linePoints} {F(lastX)},{F(baseline)}";
        return (linePoints, areaPoints);
    }

    private double ProjectY(double y, double minY, double spanY) =>
        (Height - Padding) - ((y - minY) / spanY * (Height - (2 * Padding)));

    // A round target on every drawn point, as DxLineChart draws them, numbered in drawing order: the one
    // series' points, or each visible layer's top edge in stacking order.
    private void BuildTargets(RenderTreeBuilder builder, (ChartPoint Point, int Index, double Y, string Label)[] drawn)
    {
        markX = [.. drawn.Select(d => (double)d.Index)];
        for (int m = 0; m < drawn.Length; m++)
        {
            (ChartPoint point, int index, double y, string label) = drawn[m];
            string px = F(ProjectX(index));
            string py = F(y);
            builder.OpenElement(42, "line");
            builder.SetKey(m);
            builder.AddAttribute(43, "class", "dx-chart-hit" + tip.State(m));
            builder.AddAttribute(44, "x1", px);
            builder.AddAttribute(45, "y1", py);
            builder.AddAttribute(46, "x2", px);
            builder.AddAttribute(47, "y2", py);
            builder.AddAttribute(48, "vector-effect", "non-scaling-stroke");
            if (tip.Point(builder, 49, this, m, PointId(m), point, label, TooltipTemplate is not null))
            {
                builder.OpenElement(57, "title");
                builder.AddContent(58, label);
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }

    // Each visible layer as a filled band from the top of the one below it (the zero line for the
    // first) to its own top, which is stroked in the series' colour and dash.
    // ponytail: a negative value stacks downward over the band below it; stack losses below zero to show one.
    private void BuildLayers(RenderTreeBuilder builder, List<int> visible)
    {
        double[] sum = new double[selected.Length];
        double[][] tops = new double[visible.Count][];
        for (int v = 0; v < visible.Count; v++)
        {
            tops[v] = new double[selected.Length];
            for (int j = 0; j < selected.Length; j++)
            {
                sum[j] += layers[visible[v]][selected[j]];
                tops[v][j] = sum[j];
            }
        }

        if (Percent)
        {
            foreach (double[] top in tops)
            {
                for (int j = 0; j < top.Length; j++)
                {
                    top[j] = sum[j] == 0 ? 0 : top[j] / sum[j];
                }
            }
        }

        double minY = Math.Min(0, tops.SelectMany(t => t).DefaultIfEmpty().Min());
        double maxY = Math.Max(0, tops.SelectMany(t => t).DefaultIfEmpty().Max());
        double spanY = maxY - minY == 0 ? 1 : maxY - minY;
        string Edge(double[]? top, bool reverse)
        {
            IEnumerable<int> order = Enumerable.Range(0, selected.Length);
            return string.Join(' ', (reverse ? order.Reverse() : order).Select(j =>
                $"{F(ProjectX(selected[j]))},{F(ProjectY(top?[j] ?? 0, minY, spanY))}"));
        }

        for (int v = 0; v < visible.Count; v++)
        {
            string name = names[visible[v]];
            string color = ChartSeries.Color(snapshot, names, name);
            string top = Edge(tops[v], false);

            builder.OpenElement(300, "g");
            builder.SetKey(name);
            builder.OpenElement(301, "polygon");
            builder.AddAttribute(302, "class", "dx-area-layer dx-chart-reveal");
            builder.AddAttribute(303, "style", $"fill:{color}");
            builder.AddAttribute(304, "points", $"{top} {Edge(v > 0 ? tops[v - 1] : null, true)}");
            builder.CloseElement();

            builder.OpenElement(305, "polyline");
            builder.AddAttribute(306, "class", "dx-chart-line dx-chart-reveal");
            builder.AddAttribute(307, "fill", "none");
            builder.AddAttribute(308, "vector-effect", "non-scaling-stroke");
            builder.AddAttribute(309, "style", $"stroke:{color}");
            string dash = ChartSeries.Dash(visible[v]);
            if (dash.Length > 0)
            {
                builder.AddAttribute(310, "stroke-dasharray", dash);
            }

            builder.AddAttribute(311, "points", top);
            builder.CloseElement();
            builder.CloseElement();
        }

        // Each layer's targets on its top edge, reading the series' own value (its share under Percent). Named, a share
        // follows the value it is of ("Sales: 10 (25.0%)"), as the 100% stacked bar's does.
        BuildTargets(builder, [.. visible.SelectMany((l, v) => selected.Select((i, j) =>
        {
            ChartPoint point = sources[l][i];
            string share = (sum[j] == 0 ? 0 : layers[l][i] / sum[j]).ToString("P1", Culture ?? CultureInfo.CurrentCulture);
            string value = !Percent ? Num(layers[l][i]) : FieldNames is null ? share : $"{Num(layers[l][i])} ({share})";
            return (point, i, ProjectY(tops[v][j], minY, spanY), ChartSeries.Label(S, FieldNames, (ChartField.Series, names[l]),
                point.Category is null ? (ChartField.X, ChartSeries.Name(point.X)) : (ChartField.Category, point.Category), (ChartField.Y, value)));
        }))]);
    }

    private string PointId(int index) => $"{chartId}-p{index}";

    /// <summary>Projects a point index onto the padded plotting area, over the full index domain —
    /// unchanged by zoom, exactly as before this feature existed.</summary>
    private double ProjectX(double index) =>
        Padding + ((index - zoom.DataMin) / (zoom.DataMax - zoom.DataMin) * (Width - (2 * Padding)));

    /// <summary>Projects a point index onto the *unpadded* full SVG canvas — used only for the
    /// viewBox crop, so full zoom-out exactly reduces to the original static viewBox.</summary>
    private double ViewBoxX(double index) => (index - zoom.DataMin) / (zoom.DataMax - zoom.DataMin) * Width;

    private string ViewBox()
    {
        // Until the first downsample sets the domain, it is still [0, 0]: 0/0 would make "NaN 0 NaN h".
        if (zoom.DataMax <= zoom.DataMin)
        {
            return $"0 0 {Width} {Height}";
        }

        double x0 = ViewBoxX(zoom.VisibleMin);
        double w = ViewBoxX(zoom.VisibleMax) - x0;
        return $"{F(x0)} 0 {F(w)} {Height}";
    }

    // ---- Zoom / pan interaction ----

    private Task OnWheel(WheelEventArgs e)
    {
        if (e.DeltaY < 0)
        {
            zoom.ZoomIn();
        }
        else
        {
            zoom.ZoomOut();
        }

        return RaiseZoomChangedAsync();
    }

    private async Task StartPanAsync(PointerEventArgs e)
    {
        // The pan starts before the width is measured, and the overlay goes up with it, so
        // nothing of the drag is lost to the wait: moves are recorded and applied once the width
        // is known, and a release during it ends the pan. Started after the await, a slow machine
        // dropped quick drags, and could raise the overlay after the release, where it stayed.
        isPanning = true;
        panStartClientX = e.ClientX;
        panLastClientX = e.ClientX;
        panStartMeasuredWidth = 0;
        panAppliedDelta = 0;

        double width = await ChartZoomInterop.MeasureWidthAsync(chartId);
        if (width <= 0)
        {
            isPanning = false;
            StateHasChanged();
            return;
        }

        panStartMeasuredWidth = width;
        if (panLastClientX != panStartClientX)
        {
            ApplyPan();
            StateHasChanged();
            await RaiseZoomChangedAsync();
        }
    }

    private Task OnPointerMovePan(PointerEventArgs e)
    {
        if (!isPanning)
        {
            return Task.CompletedTask;
        }

        panLastClientX = e.ClientX;
        if (panStartMeasuredWidth <= 0)
        {
            return Task.CompletedTask; // applied when the measurement lands
        }

        ApplyPan();
        StateHasChanged();
        return RaiseZoomChangedAsync();
    }

    private void ApplyPan()
    {
        double totalPixelDelta = panLastClientX - panStartClientX;
        double totalDataDelta = -(totalPixelDelta * (zoom.VisibleSpan / panStartMeasuredWidth));
        zoom.PanBy(totalDataDelta - panAppliedDelta);
        panAppliedDelta = totalDataDelta;
    }

    private void EndPan(PointerEventArgs e)
    {
        if (!isPanning)
        {
            return;
        }

        panLastClientX = e.ClientX;
        isPanning = false;
        StateHasChanged();
    }

    private async Task OnKeyDownAsync(KeyboardEventArgs e)
    {
        if (tip.Toggle(e) || (!e.ShiftKey && !e.CtrlKey && tip.Key(e)))
        {
            await RevealAsync();   // the points' keys; Shift+arrows pan
            return;
        }

        switch (e.Key)
        {
            case "ArrowLeft":
                zoom.PanByFraction(-0.1);
                break;
            case "ArrowRight":
                zoom.PanByFraction(0.1);
                break;
            case "+" or "=":
                zoom.ZoomIn();
                break;
            case "ArrowUp" when e.CtrlKey:
                zoom.ZoomIn();
                break;
            case "-" or "_":
                zoom.ZoomOut();
                break;
            case "ArrowDown" when e.CtrlKey:
                zoom.ZoomOut();
                break;
            case "Home" or "0":
                zoom.Reset();
                break;
            default:
                if (tip.Key(e))   // a modified key no zoom uses moves the active point, as DxLineChart's does
                {
                    await RevealAsync();
                }

                return;
        }

        await RaiseZoomChangedAsync();
    }

    // A key made a point active that the zoom leaves outside the view: pan to it, as DxLineChart does.
    private Task RevealAsync() =>
        tip.Reveal(zoom, m => zoom.DataMin + (ProjectX(markX[m]) / Width * (zoom.DataMax - zoom.DataMin))) ? RaiseZoomChangedAsync() : Task.CompletedTask;

    private Task ResetAsync()
    {
        zoom.Reset();
        return RaiseZoomChangedAsync();
    }

    private Task RaiseZoomChangedAsync() =>
        OnZoomChanged.HasDelegate
            ? OnZoomChanged.InvokeAsync(new ChartZoomChangedEventArgs(zoom.VisibleMin, zoom.VisibleMax, zoom.IsZoomed))
            : Task.CompletedTask;

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
