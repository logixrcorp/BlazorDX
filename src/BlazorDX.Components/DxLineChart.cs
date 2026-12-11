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
/// A line chart that renders a large (x, y) series as a single SVG polyline,
/// LTTB-downsampled by the compute backend (Rust in the browser) to keep the
/// visual shape while drawing only a few hundred points. Styling is CSS-variable
/// driven (see dx-layout.css).
/// </summary>
/// <remarks>
/// Zoom/pan is a progressive enhancement, opt in via <see cref="Zoomable"/> — wheel to zoom
/// (center-anchored), drag to pan, keyboard alternative (Shift+arrows pan, +/-/Ctrl+ArrowUp/Down zoom,
/// Shift+Home/0 reset; the plain arrows move between points, see <see cref="TooltipTemplate"/>). See <c>docs/adr/0017-chart-zoom-pan-strategy.md</c> for the design: it re-crops
/// the SVG <c>viewBox</c> rather than reprojecting points (this chart already sets
/// <c>preserveAspectRatio="none"</c> and <c>vector-effect="non-scaling-stroke"</c>, which is
/// exactly what a viewBox crop needs), never re-downsamples past the initial LTTB pass, and only
/// zooms the X axis — Y always covers the full dataset's range. With <see cref="Zoomable"/> false
/// (the default), it takes no wheel, drag or zoom key, and its viewBox is the whole plot.
/// <para>
/// Two or more distinct <see cref="ChartPoint.Series"/> names draw one polyline per series, each
/// LTTB-downsampled on its own to <see cref="Threshold"/>, over a shared X domain and a Y range
/// fitted to the visible series. Each line has its own colour and dash pattern, and a legend
/// hides or restores a series and raises <see cref="OnLegendToggled"/>, as
/// <see cref="DxStackedBarChart"/>'s does. One series (or none) draws a plain single-series line chart, with no legend.
/// </para>
/// </remarks>
public sealed class DxLineChart : ComponentBase
{
    private const double Padding = 8;

    private readonly ChartZoomPrimitive zoom = new();
    private readonly string chartId = $"dx-line-{Guid.NewGuid():N}";

    private double[] xValues = [];
    private double[] yValues = [];
    private int[] selected = [];
    private ChartPoint[] snapshot = [];   // the points the arrays above were built from
    private int? builtThreshold;

    // Two or more series: each one's own values and downsample, in first-seen order.
    private List<Line> lines = [];
    private List<string> names = [];
    private readonly HashSet<string> hiddenSeries = new(StringComparer.Ordinal);

    private bool isLive;
    private bool isPanning;
    private double panStartClientX;
    private double panLastClientX;
    private double panStartMeasuredWidth;
    private double panAppliedDelta;

    /// <summary>The series to plot, reading <see cref="ChartPoint.X"/> + <see cref="ChartPoint.Y"/>.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    /// <summary>Approximate number of points to draw.</summary>
    [Parameter] public int Threshold { get; set; } = 300;

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 220;

    /// <summary>
    /// The bottom of the Y scale; unset, the lowest Y drawn. With <see cref="Max"/> it lets several
    /// charts share one scale (<see cref="DxSmallMultiples{TRow}"/>); a Y beyond them runs off the plot.
    /// </summary>
    [Parameter] public double? Min { get; set; }

    /// <summary>The top of the Y scale; unset, the highest Y drawn. See <see cref="Min"/>.</summary>
    [Parameter] public double? Max { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>Opts into wheel-zoom, drag-pan, and keyboard zoom/pan. Off by default, so a chart
    /// leaves the mouse wheel to scroll the page unless asked.</summary>
    [Parameter] public bool Zoomable { get; set; }

    /// <summary>Raised whenever the visible X range changes from a zoom/pan gesture or a reset.</summary>
    [Parameter] public EventCallback<ChartZoomChangedEventArgs> OnZoomChanged { get; set; }

    /// <summary>Raised when a legend entry hides or restores a series (two or more series only).</summary>
    [Parameter] public EventCallback<ChartLegendToggledEventArgs> OnLegendToggled { get; set; }

    /// <summary>
    /// The tooltip's content for a drawn point, over its <see cref="ChartPoint"/> (see
    /// <see cref="DxBarChart.TooltipTemplate"/>): each point the downsample keeps gets a round target,
    /// and the pointer on it, the arrow keys (Home, End) on the chart, or Ctrl+H open its tooltip. With
    /// <see cref="Zoomable"/>, Shift+arrows pan and Shift+Home resets. Unset, the tooltip shows the
    /// point's label (its series, category or X, and Y).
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
    /// where the point has one, <see cref="ChartField.Category"/> or, for a point without one, <see cref="ChartField.X"/>,
    /// and <see cref="ChartField.Y"/> ("Month: 3, Sales: 820").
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
    private double[] markX = [];   // each drawn point's X, in drawing order (BuildTargets)
    private readonly ChartTip<ChartPoint> tip;

    public DxLineChart() => tip = new(selection, $"{chartId}-tip");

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
        double[] xs = [.. data.Select(p => p.X)];
        double[] ys = [.. data.Select(p => p.Y)];

        // Built aside and swapped in whole: a render between the awaits shows the old lines, not half the new.
        List<string> seriesNames = ChartSeries.Names(data);
        List<Line> built = [];
        int[] chosen = [];
        if (seriesNames.Count > 1)
        {
            foreach (string name in seriesNames)
            {
                ChartPoint[] source = [.. data.Where(p => p.Series == name)];
                double[] sx = [.. source.Select(p => p.X)];
                double[] sy = [.. source.Select(p => p.Y)];
                built.Add(new Line(name, sx, sy, await Compute.DownsampleAsync(sx, sy, Threshold), source));
            }
        }
        else if (xs.Length > 0)
        {
            chosen = await Compute.DownsampleAsync(xs, ys, Threshold);
        }

        (snapshot, builtThreshold, xValues, yValues, selected, names, lines) =
            (data, Threshold, xs, ys, chosen, seriesNames, built);
        zoom.SetDomain(xs.Length > 0 ? xs.Min() : 0, xs.Length > 0 ? xs.Max() : 0);
        StateHasChanged();
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    // Set after the first interactive render: OnAfterRender never runs while prerendering.
    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender && Zoomable)
        {
            isLive = true;
            StateHasChanged();
        }
    }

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
        builder.AddAttribute(6, "width", Width);
        builder.AddAttribute(7, "height", Height);
        builder.AddAttribute(8, "preserveAspectRatio", "none");
        List<Line> visible = lines.Where(l => !hiddenSeries.Contains(l.Name)).ToList();
        int drawn = lines.Count > 0 ? visible.Sum(l => l.Selected.Length) : selected.Length;
        if (lines.Count > 0)
        {
            builder.AddAttribute(10, "aria-label", zoomed
                ? S["LineChartSeriesZoomedLabel", "Line chart, {0} series, {1} downsampled points, zoomed in", visible.Count, drawn]
                : S["LineChartSeriesLabel", "Line chart, {0} series, {1} downsampled points", visible.Count, drawn]);
        }
        else
        {
            builder.AddAttribute(10, "aria-label",
                zoomed
                    ? $"Line chart of {selected.Length} downsampled points, zoomed in"
                    : $"Line chart of {selected.Length} downsampled points");
        }

        if (zooms)
        {
            builder.AddAttribute(12, "onwheel", EventCallback.Factory.Create<WheelEventArgs>(this, OnWheel));
            builder.AddEventPreventDefaultAttribute(13, "onwheel", true);
            builder.AddAttribute(14, "onpointerdown",
                EventCallback.Factory.Create<PointerEventArgs>(this, StartPanAsync));
            builder.AddAttribute(17, "ondblclick", EventCallback.Factory.Create(this, ResetAsync));
            // The overlay below takes over once it is in the DOM; until then (a slow machine, or
            // Server rendering's round trip) the chart itself has to see the drag and its end.
            builder.AddAttribute(171, "onpointermove",
                EventCallback.Factory.Create<PointerEventArgs>(this, OnPointerMovePan));
            builder.AddAttribute(172, "onpointerup",
                EventCallback.Factory.Create<PointerEventArgs>(this, EndPan));
            // Tells a test the chart is live rather than prerendered (E2E ChartZoomE2ETests).
            if (isLive)
            {
                builder.AddAttribute(173, "data-dx-interactive", "true");
            }
        }

        // After every other attribute of the svg, numbered above them: the diff takes them in rising order (ADR 0022).
        tip.Target(builder, 174, this, () => RendererInfo, InTooltip, ShowTooltips, drawn, PointId, onKey: zooms ? OnKeyDownAsync : null);

        if (lines.Count == 0)
        {
            builder.OpenElement(20, "polyline");
            builder.AddAttribute(21, "class", "dx-chart-line dx-chart-reveal");
            builder.AddAttribute(22, "fill", "none");
            builder.AddAttribute(23, "vector-effect", "non-scaling-stroke");
            builder.AddAttribute(24, "points", BuildPoints(xValues, yValues, selected, yValues));
            builder.CloseElement();
        }
        else
        {
            double[] range = [.. visible.SelectMany(l => l.Y)];
            foreach (Line line in visible)
            {
                builder.OpenElement(180, "polyline");
                builder.SetKey(line.Name);
                builder.AddAttribute(181, "class", "dx-chart-line dx-chart-reveal");
                builder.AddAttribute(182, "fill", "none");
                builder.AddAttribute(183, "vector-effect", "non-scaling-stroke");
                builder.AddAttribute(184, "style", $"stroke:{ChartSeries.Color(snapshot, names, line.Name)}");
                string dash = ChartSeries.Dash(names.IndexOf(line.Name));
                if (dash.Length > 0)
                {
                    builder.AddAttribute(185, "stroke-dasharray", dash);
                }

                builder.AddAttribute(186, "points", BuildPoints(line.X, line.Y, line.Selected, range));
                builder.CloseElement();
            }
        }

        BuildTargets(builder, visible);

        builder.CloseElement();

        if (isPanning)
        {
            // A full-window overlay so the pan gesture keeps tracking even if the cursor leaves
            // the (typically narrow) chart element — same technique as DxDataGrid's column resize.
            builder.OpenElement(25, "div");
            builder.AddAttribute(26, "class", "dx-chart-pan-overlay");
            builder.AddAttribute(27, "onpointermove",
                EventCallback.Factory.Create<PointerEventArgs>(this, OnPointerMovePan));
            builder.AddAttribute(28, "onpointerup", EventCallback.Factory.Create<PointerEventArgs>(this, EndPan));
            builder.AddAttribute(29, "onpointerleave", EventCallback.Factory.Create<PointerEventArgs>(this, EndPan));
            builder.CloseElement();
        }

        if (lines.Count > 0)
        {
            ChartSeries.RenderLegend(builder, this,
                [.. names.Select((n, i) => (n, n, ChartSeries.Color(snapshot, names, n), (string?)ChartSeries.Dash(i)))],
                hiddenSeries, key => ChartSeries.ToggleAsync(hiddenSeries, key, OnLegendToggled), InTooltip is not null);
        }

        builder.OpenElement(30, "div");
        builder.AddAttribute(31, "class", "dx-chart-caption");
        builder.AddContent(32, S["PointsCaption", "{0:N0} of {1:N0} points · {2}", drawn, snapshot.Length, Compute.Backend]);

        if (zoomed)
        {
            builder.OpenElement(33, "button");
            builder.AddAttribute(34, "type", "button");
            builder.AddAttribute(35, "class", "dx-chart-zoom-reset");
            builder.AddAttribute(36, "onclick", EventCallback.Factory.Create(this, ResetAsync));
            builder.AddContent(37, S["ResetZoom", "Reset zoom"]);
            builder.CloseElement();
        }

        builder.CloseElement();

        if (zoomed)
        {
            builder.OpenElement(38, "div");
            builder.AddAttribute(39, "class", "dx-chart-sr");
            builder.AddAttribute(40, "role", "status");
            builder.AddAttribute(41, "aria-live", "polite");
            builder.AddContent(42, S["ZoomStatus", "Zoomed to {0}–{1} of {2}–{3}", F(zoom.VisibleMin), F(zoom.VisibleMax), F(zoom.DataMin), F(zoom.DataMax)]);
            builder.CloseElement();
        }

        // Last, so its sequence number follows every sibling's: before them, opening or closing it re-created
        // the legend and the Reset zoom button, and a focused one lost focus to the page.
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        builder.CloseElement();
    }

    // Projects the selected indices of one series; yRange is every Y the shared Y scale covers.
    private string BuildPoints(double[] xs, double[] ys, int[] chosen, double[] yRange)
    {
        if (chosen.Length == 0)
        {
            return string.Empty;
        }

        (double minY, double spanY) = YScale(yRange);

        StringBuilder points = new(chosen.Length * 12);
        foreach (int index in chosen)
        {
            double px = ProjectX(xs[index]);
            double py = ProjectY(ys[index], minY, spanY);
            points.Append(px.ToString("0.#", CultureInfo.InvariantCulture));
            points.Append(',');
            points.Append(py.ToString("0.#", CultureInfo.InvariantCulture));
            points.Append(' ');
        }

        return points.ToString().TrimEnd();
    }

    // Min and Max, when set, stand in for the data's own extremes.
    private (double Min, double Span) YScale(double[] yRange)
    {
        double minY = Min ?? yRange.Min();
        double maxY = Max ?? yRange.Max();
        return (minY, maxY - minY <= 0 ? 1 : maxY - minY);
    }

    private double ProjectY(double y, double minY, double spanY) =>
        (Height - Padding) - ((y - minY) / spanY * (Height - (2 * Padding)));

    // A round target on every drawn point (a zero-length line with a round cap, so the
    // stretched plot and the zoom keep it round), numbered across the visible series in drawing order.
    private void BuildTargets(RenderTreeBuilder builder, List<Line> visible)
    {
        (ChartPoint Point, double X, double Y)[] drawn = lines.Count == 0
            ? [.. selected.Select(i => (snapshot[i], xValues[i], yValues[i]))]
            : [.. visible.SelectMany(l => l.Selected.Select(i => (l.Source[i], l.X[i], l.Y[i])))];
        markX = [.. drawn.Select(d => d.X)];
        if (drawn.Length == 0)
        {
            return;
        }

        (double minY, double spanY) = YScale(lines.Count == 0 ? yValues : [.. visible.SelectMany(l => l.Y)]);
        for (int m = 0; m < drawn.Length; m++)
        {
            (ChartPoint point, double x, double y) = drawn[m];
            string px = F(ProjectX(x));
            string py = F(ProjectY(y, minY, spanY));
            builder.OpenElement(190, "line");
            builder.SetKey(m);
            builder.AddAttribute(191, "class", "dx-chart-hit" + tip.State(m));
            builder.AddAttribute(192, "x1", px);
            builder.AddAttribute(193, "y1", py);
            builder.AddAttribute(194, "x2", px);
            builder.AddAttribute(195, "y2", py);
            builder.AddAttribute(196, "vector-effect", "non-scaling-stroke");
            string label = ChartSeries.Label(S, FieldNames, (ChartField.Series, point.Series),
                point.Category is null ? (ChartField.X, ChartSeries.Name(x)) : (ChartField.Category, point.Category), (ChartField.Y, Num(y)));
            if (tip.Point(builder, 197, this, m, PointId(m), point, label, TooltipTemplate is not null))
            {
                builder.OpenElement(205, "title");
                builder.AddContent(206, label);
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }

    private string PointId(int index) => $"{chartId}-p{index}";

    /// <summary>Projects a data-space X onto the padded plotting area, [Padding, Width - Padding]
    /// over the FULL data domain — unchanged by zoom, exactly as before this feature existed.
    /// Point coordinates are always computed against the full domain; only the viewBox crops.</summary>
    private double ProjectX(double x) =>
        Padding + ((x - zoom.DataMin) / (zoom.DataMax - zoom.DataMin) * (Width - (2 * Padding)));

    /// <summary>Projects a data-space X onto the *unpadded* full SVG canvas, [0, Width] over the
    /// full data domain — used only for the viewBox crop, so that at full zoom-out the viewBox
    /// exactly reduces to "0 0 Width Height" (unpadded), matching this chart's original static
    /// viewBox byte-for-byte.</summary>
    private double ViewBoxX(double x) => (x - zoom.DataMin) / (zoom.DataMax - zoom.DataMin) * Width;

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
            // Measurement unavailable (server/prerender, or the element isn't in the DOM yet) —
            // the gesture simply doesn't start rather than computing a garbage pixel-to-data ratio.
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
        // Dragging right reveals earlier data — the direct-manipulation "grab and drag the
        // content" convention, so the sign is negated.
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
                // A modified key no zoom uses moves the active point, as on a chart without zoom. Any other key (a bare
                // Shift or Ctrl, which comes before every Shift+arrow, or Tab) leaves the view where a pan put it.
                if (tip.Key(e))
                {
                    await RevealAsync();
                }

                return;
        }

        await RaiseZoomChangedAsync();
    }

    // A key made a point active that the zoom leaves outside the view: pan to it. A point's place on the zoom's axis is
    // where the viewBox reads its drawn x (ProjectX pads the plot, the viewBox does not).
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

    private readonly record struct Line(string Name, double[] X, double[] Y, int[] Selected, ChartPoint[] Source);
}
