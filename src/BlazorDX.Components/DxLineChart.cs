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
/// (the default), rendering is byte-for-byte identical to before this feature existed.
/// <para>
/// Two or more distinct <see cref="ChartPoint.Series"/> names draw one polyline per series, each
/// LTTB-downsampled on its own to <see cref="Threshold"/>, over a shared X domain and a Y range
/// fitted to the visible series. Each line has its own colour and dash pattern, and a legend
/// hides or restores a series and raises <see cref="OnLegendToggled"/>, as
/// <see cref="DxStackedBarChart"/>'s does. One series (or none) renders exactly as before.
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
    private object? lastSeries;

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
    /// and the pointer on it or the arrow keys (Home, End) on the chart open its tooltip. With
    /// <see cref="Zoomable"/>, Shift+arrows pan and Shift+Home resets. Unset, the tooltip shows the
    /// point's label (its series, category or X, and Y).
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ChartPoint> tip;

    public DxLineChart() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IGridCompute Compute { get; set; } = default!;

    [Inject] private IChartZoomInterop ChartZoomInterop { get; set; } = default!;

    protected override async Task OnParametersSetAsync()
    {
        // Re-downsample only when the series changes (keyed on Points's identity).
        if (!ReferenceEquals(lastSeries, Points))
        {
            lastSeries = Points;
            xValues = new double[Points.Count];
            yValues = new double[Points.Count];
            for (int i = 0; i < Points.Count; i++)
            {
                xValues[i] = Points[i].X;
                yValues[i] = Points[i].Y;
            }

            // Built aside and swapped in whole: a render between the awaits shows the old lines, not half the new.
            List<string> seriesNames = ChartSeries.Names(Points);
            List<Line> built = [];
            if (seriesNames.Count > 1)
            {
                foreach (string name in seriesNames)
                {
                    ChartPoint[] source = [.. Points.Where(p => p.Series == name)];
                    double[] xs = [.. source.Select(p => p.X)];
                    double[] ys = [.. source.Select(p => p.Y)];
                    built.Add(new Line(name, xs, ys, await Compute.DownsampleAsync(xs, ys, Threshold), source));
                }

                selected = [];
            }
            else
            {
                selected = xValues.Length > 0
                    ? await Compute.DownsampleAsync(xValues, yValues, Threshold)
                    : [];
            }

            (names, lines) = (seriesNames, built);

            zoom.SetDomain(
                xValues.Length > 0 ? xValues.Min() : 0,
                xValues.Length > 0 ? xValues.Max() : 0);

            StateHasChanged();
        }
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
        builder.AddAttribute(4, "class", Zoomable ? "dx-chart-svg dx-chart-zoomable" : "dx-chart-svg");
        builder.AddAttribute(5, "viewBox", ViewBox());
        builder.AddAttribute(6, "width", Width);
        builder.AddAttribute(7, "height", Height);
        builder.AddAttribute(8, "preserveAspectRatio", "none");
        builder.AddAttribute(9, "role", Zoomable || InTooltip is null ? "application" : "img");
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

        if (Zoomable)
        {
            builder.AddAttribute(11, "tabindex", "0");
            builder.AddAttribute(12, "onwheel", EventCallback.Factory.Create<WheelEventArgs>(this, OnWheel));
            builder.AddEventPreventDefaultAttribute(13, "onwheel", true);
            builder.AddAttribute(14, "onpointerdown",
                EventCallback.Factory.Create<PointerEventArgs>(this, StartPanAsync));
            builder.AddAttribute(15, "onkeydown",
                EventCallback.Factory.Create<KeyboardEventArgs>(this, OnKeyDownAsync));
            builder.AddAttribute(16, "data-dx-nav-keys", string.Empty);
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

            tip.Active(builder, 174, drawn, PointId);
            tip.Focus(builder, 175, this);
        }
        else if (InTooltip is null)
        {
            tip.Keys(builder, 177, this, drawn, PointId);
        }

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
                builder.AddAttribute(184, "style", $"stroke:{ChartSeries.Color(Points, names, line.Name)}");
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
                [.. names.Select((n, i) => (n, n, ChartSeries.Color(Points, names, n), (string?)ChartSeries.Dash(i)))],
                hiddenSeries, key => ChartSeries.ToggleAsync(hiddenSeries, key, OnLegendToggled), InTooltip is not null);
        }

        builder.OpenElement(30, "div");
        builder.AddAttribute(31, "class", "dx-chart-caption");
        builder.AddContent(32, S["PointsCaption", "{0:N0} of {1:N0} points · {2}", drawn, Points.Count, Compute.Backend]);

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
            ? [.. selected.Select(i => (Points[i], xValues[i], yValues[i]))]
            : [.. visible.SelectMany(l => l.Selected.Select(i => (l.Source[i], l.X[i], l.Y[i])))];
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
            string value = $"{point.Category ?? ChartSeries.Name(x)}: {ChartSeries.Num(y)}";
            string label = point.Series is null ? value : $"{point.Series}, {value}";
            tip.Point(builder, 197, this, m, PointId(m), point, label, TooltipTemplate is not null);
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
        if (!e.ShiftKey && !e.CtrlKey && tip.Key(e))
        {
            return;   // the points' keys; Shift+arrows pan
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
                return;
        }

        await RaiseZoomChangedAsync();
    }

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
