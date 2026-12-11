using System.Globalization;
using BlazorDX.Interop;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// A bubble chart: a scatter plot with a third dimension encoded as dot radius. Reuses the shared
/// <see cref="ChartPoint"/> model — <see cref="ChartPoint.X"/> + <see cref="ChartPoint.Y"/> place
/// the bubble, and <see cref="ChartPoint.Y2"/> (when set) sizes it, linearly mapped across the
/// series' own min/max into <see cref="MinRadius"/>..<see cref="MaxRadius"/>. A point with no
/// <see cref="ChartPoint.Y2"/> draws at <see cref="MinRadius"/>. Pure SVG; styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The chart is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between
/// the bubbles, and the active or hovered bubble shows its tooltip. Wiring
/// <see cref="OnPointSelected"/> makes the bubbles buttons that a click, Enter or Space select;
/// otherwise each is a named image. Until the page is interactive (static rendering, or before
/// hydration), and inside another chart's tooltip, the chart is an image whose bubbles keep their SVG titles. Rectangular
/// (both-axes) zoom/pan is a separate progressive enhancement — see <see cref="DxScatterChart"/>'s
/// remarks for the full design and its keys (this chart follows the identical pattern). Bubble radius is always
/// computed from the full, unfiltered <see cref="Points"/> list and is never affected by zoom —
/// only a bubble's center position, and which bubbles fall inside the cropped view, change.
/// </remarks>
public sealed class DxBubbleChart : ComponentBase
{
    private const double Pad = 14;
    private const double BrushThresholdPx = 6;

    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartRectZoomPrimitive zoom = new();
    private readonly string chartId = $"dx-bubble-{Guid.NewGuid():N}";

    private bool isPanning;
    private bool isBrushing;
    // The gesture's overlay is up while its measurements are awaited (see StartGestureAsync).
    private bool isStartingGesture;
    private double gestureLeft, gestureTop, gestureWidth, gestureHeight;
    private double gestureLastClientX, gestureLastClientY;
    private double panStartClientX, panStartClientY, panAppliedDeltaX, panAppliedDeltaY;
    private double brushStartLocalX, brushStartLocalY, brushCurrentLocalX, brushCurrentLocalY;

    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 320;

    [Parameter] public double MinRadius { get; set; } = 6;

    [Parameter] public double MaxRadius { get; set; } = 32;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a bubble is the active one; Ctrl+click, Ctrl+Enter and Ctrl+Space raise it with
    /// <see cref="ChartPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    /// <inheritdoc cref="DxBarChart.Highlight"/>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <inheritdoc cref="DxBarChart.Selected"/>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a bubble, over its point (see <see cref="DxBarChart.TooltipTemplate"/>). It opens on
    /// hover, when the arrow keys make the bubble active, and on Ctrl+H; unset, the tooltip shows the bubble's
    /// category where it has one, its X and Y, and its size.
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a bubble shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named bubbles; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a bubble shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>
    /// where it has one, <see cref="ChartField.X"/> and <see cref="ChartField.Y"/>, then <see cref="ChartField.Y2"/>, its
    /// size ("Store: Omaha, Price: 4.5, Sales: 820, Units: 30"). Null (the default) shows the same values without names
    /// ("Omaha (4.5, 820): size 30", or "(4.5, 820): size 30" for a bubble without a category).
    /// </summary>
    [Parameter] public IReadOnlyDictionary<ChartField, string>? FieldNames { get; set; }

    /// <summary>
    /// The .NET numeric format of the Y values the chart's labels and default tooltips show (X and size keep <c>#,0.##</c>), as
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

    public DxBubbleChart() => tip = new(selection, $"{chartId}-tip");

    /// <summary>Opts into wheel-zoom, brush-drag-zoom, shift-drag-pan, and keyboard zoom/pan.
    /// Off by default, so a chart leaves the mouse wheel to scroll the page unless asked.</summary>
    [Parameter] public bool Zoomable { get; set; }

    /// <summary>Raised whenever the visible X or Y range changes from a zoom/pan gesture or a reset.</summary>
    [Parameter] public EventCallback<ChartZoomChanged2DEventArgs> OnZoomChanged2D { get; set; }

    [Inject] private IChartZoomInterop ChartZoomInterop { get; set; } = default!;

    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    protected override void OnParametersSet()
    {
        selection.ClampTo(Points.Count);

        if (Points.Count > 0)
        {
            zoom.SetDomain(
                Points.Min(p => p.X), Points.Max(p => p.X),
                Points.Min(p => p.Y), Points.Max(p => p.Y));
        }
        else
        {
            zoom.SetDomain(0, 1, 0, 1);
        }
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        bool zoomed = zoom.IsZoomed;
        bool zooms = Zoomable && InTooltip is null;   // a chart in a tooltip is a picture

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "id", chartId);
        builder.AddAttribute(4, "class", zooms ? "dx-chart-svg dx-chart-zoomable" : "dx-chart-svg");
        builder.AddAttribute(5, "viewBox", ViewBox());
        builder.AddAttribute(6, "width", Width);
        builder.AddAttribute(7, "height", Height);
        builder.AddAttribute(8, "preserveAspectRatio", "none");
        builder.AddAttribute(10, "aria-label",
            zoomed ? $"Bubble chart of {Points.Count} points, zoomed in" : $"Bubble chart of {Points.Count} points");

        // Before Target: the attribute diff walks sequence numbers in rising order, so one written after Target's 109..115
        // is dropped in the browser when Target's attributes change (Escape drops aria-activedescendant).
        if (zooms)
        {
            builder.AddAttribute(15, "onwheel", EventCallback.Factory.Create<WheelEventArgs>(this, OnWheel));
            builder.AddEventPreventDefaultAttribute(16, "onwheel", true);
            builder.AddAttribute(17, "ondblclick", EventCallback.Factory.Create(this, ResetAsync));
        }

        tip.Target(builder, 109, this, () => RendererInfo, InTooltip, ShowTooltips, Points.Count, PointId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null, zooms ? OnKeyDownAsync : null);

        if (zooms)
        {
            builder.OpenElement(18, "rect");
            builder.AddAttribute(19, "class", "dx-chart-zoom-surface");
            builder.AddAttribute(20, "x", 0);
            builder.AddAttribute(21, "y", 0);
            builder.AddAttribute(22, "width", Width);
            builder.AddAttribute(23, "height", Height);
            builder.AddAttribute(24, "onpointerdown", EventCallback.Factory.Create<PointerEventArgs>(this, StartGestureAsync));
            // The overlay takes over once it is in the DOM; until then (a slow machine, or Server
            // rendering's round trip) the surface itself has to see the drag and its end.
            builder.AddAttribute(241, "onpointermove", EventCallback.Factory.Create<PointerEventArgs>(this, OnPointerMoveAsync));
            builder.AddAttribute(242, "onpointerup", EventCallback.Factory.Create<PointerEventArgs>(this, EndGestureAsync));
            builder.CloseElement();
        }

        if (Points.Count > 0)
        {
            BuildPoints(builder);
        }

        if (isBrushing)
        {
            (double x, double y, double w, double h) = BrushScreenRect();
            builder.OpenElement(25, "rect");
            builder.AddAttribute(26, "class", "dx-chart-brush");
            builder.AddAttribute(27, "x", F(x));
            builder.AddAttribute(28, "y", F(y));
            builder.AddAttribute(29, "width", F(w));
            builder.AddAttribute(30, "height", F(h));
            builder.CloseElement();
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, ChartSeries.NameOf(Points));
        builder.CloseElement();

        if (isPanning || isBrushing || isStartingGesture)
        {
            builder.OpenElement(40, "div");
            builder.AddAttribute(41, "class", "dx-chart-pan-overlay");
            builder.AddAttribute(42, "onpointermove", EventCallback.Factory.Create<PointerEventArgs>(this, OnPointerMoveAsync));
            builder.AddAttribute(43, "onpointerup", EventCallback.Factory.Create<PointerEventArgs>(this, EndGestureAsync));
            builder.AddAttribute(44, "onpointerleave", EventCallback.Factory.Create<PointerEventArgs>(this, EndGestureAsync));
            builder.CloseElement();
        }

        if (Zoomable)
        {
            builder.OpenElement(50, "div");
            builder.AddAttribute(51, "class", "dx-chart-caption");

            if (zoomed)
            {
                builder.OpenElement(52, "button");
                builder.AddAttribute(53, "type", "button");
                builder.AddAttribute(54, "class", "dx-chart-zoom-reset");
                builder.AddAttribute(55, "onclick", EventCallback.Factory.Create(this, ResetAsync));
                builder.AddContent(56, S["ResetZoom", "Reset zoom"]);
                builder.CloseElement();
            }

            builder.CloseElement();

            if (zoomed)
            {
                builder.OpenElement(57, "div");
                builder.AddAttribute(58, "class", "dx-chart-sr");
                builder.AddAttribute(59, "role", "status");
                builder.AddAttribute(60, "aria-live", "polite");
                builder.AddContent(61, S["ZoomStatusXY", "Zoomed to X {0}–{1}, Y {2}–{3}",
                    F(zoom.X.VisibleMin), F(zoom.X.VisibleMax), F(zoom.Y.VisibleMin), F(zoom.Y.VisibleMax)]);
                builder.CloseElement();
            }
        }
    }

    private void BuildPoints(RenderTreeBuilder builder)
    {
        // Radius is always computed from the FULL, unfiltered point list -- a third,
        // independent data dimension that zoom must never affect.
        double minSize = Points.Min(p => p.Y2 ?? MinRadius);
        double maxSize = Points.Max(p => p.Y2 ?? MinRadius);
        double spanSize = maxSize - minSize == 0 ? 1 : maxSize - minSize;

        for (int i = 0; i < Points.Count; i++)
        {
            ChartPoint point = Points[i];
            double cx = ProjectX(point.X);
            double cy = ProjectY(point.Y);
            double size = point.Y2 ?? minSize;
            double radius = MinRadius + ((size - minSize) / spanSize * (MaxRadius - MinRadius));

            string color = point.Color ?? Palette[i % Palette.Length];
            string label = Label(point);

            builder.OpenElement(70, "circle");
            builder.SetKey(i);
            builder.AddAttribute(71, "class", "dx-bubble-dot dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, ChartSeries.Key(point), point.Series) + tip.State(i));
            builder.AddAttribute(72, "cx", F(cx));
            builder.AddAttribute(73, "cy", F(cy));
            builder.AddAttribute(74, "r", F(radius));
            builder.AddAttribute(75, "fill", color);
            builder.AddAttribute(76, "style", $"animation-delay:{i * 10}ms");

            bool titled = tip.Point(builder, 177, this, i, PointId(i), point, label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 278, Selected, ChartSeries.Key(point), point.Series);
            }

            if (titled)
            {
                builder.OpenElement(82, "title");
                builder.AddContent(83, label);
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }

    // Every field a bubble uses, its size last: with FieldNames each named, without them "Omaha (1, 2): size 7".
    private string Label(ChartPoint point)
    {
        if (FieldNames is null)
        {
            string pair = ChartSeries.Pair(point.X, point.Y, ValueFormat, Culture);
            string name = point.Category is { } category ? $"{category} {pair}" : pair;
            return point.Y2 is { } size ? S["BubblePointLabel", "{0}: size {1}", name, ChartSeries.Num(size, null, Culture)] : name;
        }

        return ChartSeries.Label(S, FieldNames, (ChartField.Category, point.Category), (ChartField.X, ChartSeries.Num(point.X, null, Culture)),
            (ChartField.Y, Num(point.Y)), (ChartField.Y2, point.Y2 is { } y2 ? ChartSeries.Num(y2, null, Culture) : null));
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    // ---- Projection (mirrors DxScatterChart, using the Pad+MaxRadius margin this chart
    // already reserves so bubbles don't clip the plot edge) ----

    private double ProjectX(double x)
    {
        double area = Math.Max(1, Math.Min(Width, Height) - (2 * Pad) - (2 * MaxRadius));
        return Pad + MaxRadius + ((x - zoom.X.DataMin) / (zoom.X.DataMax - zoom.X.DataMin) * area);
    }

    private double ProjectY(double y)
    {
        double area = Math.Max(1, Math.Min(Width, Height) - (2 * Pad) - (2 * MaxRadius));
        return (Height - Pad - MaxRadius) - ((y - zoom.Y.DataMin) / (zoom.Y.DataMax - zoom.Y.DataMin) * area);
    }

    private double ViewBoxX(double x) => (x - zoom.X.DataMin) / (zoom.X.DataMax - zoom.X.DataMin) * Width;

    private double ViewBoxY(double y) => Height - ((y - zoom.Y.DataMin) / (zoom.Y.DataMax - zoom.Y.DataMin) * Height);

    private string ViewBox()
    {
        double x0 = ViewBoxX(zoom.X.VisibleMin);
        double w = ViewBoxX(zoom.X.VisibleMax) - x0;
        double y0 = ViewBoxY(zoom.Y.VisibleMax);
        double h = ViewBoxY(zoom.Y.VisibleMin) - y0;
        return $"{F(x0)} {F(y0)} {F(w)} {F(h)}";
    }

    // ---- Zoom / pan interaction (identical to DxScatterChart) ----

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

    private async Task StartGestureAsync(PointerEventArgs e)
    {
        // The overlay goes up before the measurements are awaited, and nothing of the gesture is
        // lost to the wait: moves are recorded and applied once they land, and a release during
        // them finishes the gesture. Started after them, a slow machine dropped quick drags, and
        // could raise the overlay after the release, where it stayed and blocked the page.
        isStartingGesture = true;
        gestureLastClientX = e.ClientX;
        gestureLastClientY = e.ClientY;
        double width = await ChartZoomInterop.MeasureWidthAsync(chartId);
        if (width <= 0)
        {
            isStartingGesture = false;
            return;
        }

        (double left, double top) = await ChartZoomInterop.MeasureOffsetAsync(chartId);
        bool releasedWhileMeasuring = !isStartingGesture;
        isStartingGesture = false;
        gestureWidth = width;
        gestureHeight = width * (Height / (double)Width);
        gestureLeft = left;
        gestureTop = top;

        if (e.ShiftKey)
        {
            isPanning = true;
            panStartClientX = e.ClientX;
            panStartClientY = e.ClientY;
            panAppliedDeltaX = 0;
            panAppliedDeltaY = 0;
        }
        else
        {
            isBrushing = true;
            brushStartLocalX = e.ClientX - left;
            brushStartLocalY = e.ClientY - top;
            brushCurrentLocalX = brushStartLocalX;
            brushCurrentLocalY = brushStartLocalY;
        }

        await ApplyGesturePositionAsync();
        if (releasedWhileMeasuring)
        {
            await FinishGestureAsync();
            return;
        }

        StateHasChanged();
    }

    private Task OnPointerMoveAsync(PointerEventArgs e)
    {
        gestureLastClientX = e.ClientX;
        gestureLastClientY = e.ClientY;
        return isStartingGesture ? Task.CompletedTask : ApplyGesturePositionAsync();
    }

    private Task ApplyGesturePositionAsync()
    {
        if (isPanning)
        {
            double totalPixelDeltaX = gestureLastClientX - panStartClientX;
            double totalPixelDeltaY = gestureLastClientY - panStartClientY;
            double totalDataDeltaX = -(totalPixelDeltaX * (zoom.X.VisibleSpan / gestureWidth));
            double totalDataDeltaY = totalPixelDeltaY * (zoom.Y.VisibleSpan / gestureHeight);
            zoom.X.PanBy(totalDataDeltaX - panAppliedDeltaX);
            zoom.Y.PanBy(totalDataDeltaY - panAppliedDeltaY);
            panAppliedDeltaX = totalDataDeltaX;
            panAppliedDeltaY = totalDataDeltaY;
            StateHasChanged();
            return RaiseZoomChangedAsync();
        }

        if (isBrushing)
        {
            brushCurrentLocalX = gestureLastClientX - gestureLeft;
            brushCurrentLocalY = gestureLastClientY - gestureTop;
            StateHasChanged();
        }

        return Task.CompletedTask;
    }

    private Task EndGestureAsync(PointerEventArgs e)
    {
        gestureLastClientX = e.ClientX;
        gestureLastClientY = e.ClientY;
        if (isStartingGesture)
        {
            isStartingGesture = false; // StartGestureAsync finishes it once measured
            return Task.CompletedTask;
        }

        return FinishGestureAsync();
    }

    private Task FinishGestureAsync()
    {
        if (isPanning)
        {
            isPanning = false;
            StateHasChanged();
            return Task.CompletedTask;
        }

        if (!isBrushing)
        {
            return Task.CompletedTask;
        }

        isBrushing = false;

        if (Math.Abs(brushCurrentLocalX - brushStartLocalX) < BrushThresholdPx
            && Math.Abs(brushCurrentLocalY - brushStartLocalY) < BrushThresholdPx)
        {
            StateHasChanged();
            return Task.CompletedTask;
        }

        double dataX0 = LocalToDataX(brushStartLocalX);
        double dataX1 = LocalToDataX(brushCurrentLocalX);
        double dataY0 = LocalToDataY(brushStartLocalY);
        double dataY1 = LocalToDataY(brushCurrentLocalY);
        zoom.ZoomToBox(Math.Min(dataX0, dataX1), Math.Max(dataX0, dataX1), Math.Min(dataY0, dataY1), Math.Max(dataY0, dataY1));

        StateHasChanged();
        return RaiseZoomChangedAsync();
    }

    private double LocalToDataX(double localX) =>
        zoom.X.VisibleMin + (localX * (zoom.X.VisibleSpan / gestureWidth));

    private double LocalToDataY(double localY) =>
        zoom.Y.VisibleMax - (localY * (zoom.Y.VisibleSpan / gestureHeight));

    private (double X, double Y, double W, double H) BrushScreenRect()
    {
        double sx0 = ViewBoxX(LocalToDataX(brushStartLocalX));
        double sx1 = ViewBoxX(LocalToDataX(brushCurrentLocalX));
        double sy0 = ViewBoxY(LocalToDataY(brushStartLocalY));
        double sy1 = ViewBoxY(LocalToDataY(brushCurrentLocalY));

        double x = Math.Min(sx0, sx1);
        double y = Math.Min(sy0, sy1);
        return (x, y, Math.Abs(sx1 - sx0), Math.Abs(sy1 - sy0));
    }

    // The bubbles' keys first, then the zoom's, as DxScatterChart.OnKeyDownAsync.
    private async Task OnKeyDownAsync(KeyboardEventArgs e)
    {
        if (tip.Toggle(e) || (!e.ShiftKey && !e.CtrlKey && tip.Key(e)))
        {
            await RevealAsync();
            return;
        }

        if (e.Key is "Enter" or " ")
        {
            await tip.KeyDownAsync(e);
            return;
        }

        switch (e.Key)
        {
            case "ArrowLeft" when e.ShiftKey: zoom.PanByFraction(-0.1, 0); break;
            case "ArrowRight" when e.ShiftKey: zoom.PanByFraction(0.1, 0); break;
            case "ArrowUp" when e.ShiftKey: zoom.PanByFraction(0, 0.1); break;
            case "ArrowDown" when e.ShiftKey: zoom.PanByFraction(0, -0.1); break;
            case "ArrowUp" when e.CtrlKey: zoom.ZoomIn(); break;
            case "ArrowDown" when e.CtrlKey: zoom.ZoomOut(); break;
            case "+" or "=": zoom.ZoomIn(); break;
            case "-" or "_": zoom.ZoomOut(); break;
            case "Home" when e.CtrlKey: zoom.Reset(); break;
            case "0": zoom.Reset(); break;
            default:   // a modified key no zoom uses moves the active mark, as DxLineChart's does
                if (tip.Key(e))
                {
                    await RevealAsync();
                }

                return;
        }

        await RaiseZoomChangedAsync();
    }

    // A key made a bubble active that the zoom leaves outside the view: pan to it, as DxLineChart does. Its place on each
    // axis is where the viewBox reads its drawn centre (the projection pads the plot, the viewBox does not); | pans both.
    private Task RevealAsync() =>
        tip.Reveal(zoom.X, i => zoom.X.DataMin + (ProjectX(Points[i].X) / Width * (zoom.X.DataMax - zoom.X.DataMin)))
            | tip.Reveal(zoom.Y, i => zoom.Y.DataMin + ((Height - ProjectY(Points[i].Y)) / Height * (zoom.Y.DataMax - zoom.Y.DataMin)))
            ? RaiseZoomChangedAsync()
            : Task.CompletedTask;

    private Task ResetAsync()
    {
        zoom.Reset();
        return RaiseZoomChangedAsync();
    }

    private Task RaiseZoomChangedAsync() =>
        OnZoomChanged2D.HasDelegate
            ? OnZoomChanged2D.InvokeAsync(new ChartZoomChanged2DEventArgs(
                zoom.X.VisibleMin, zoom.X.VisibleMax, zoom.Y.VisibleMin, zoom.Y.VisibleMax, zoom.IsZoomed))
            : Task.CompletedTask;

    // ---- Selection / hover ----

    private string PointId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(int index, bool multi) =>
        OnPointSelected.InvokeAsync(new ChartPointEventArgs(index, Points[index]) { MultiSelect = multi });

    private Task HoverAsync(int index)
    {
        ChartPoint point = index >= 0 && index < Points.Count ? Points[index] : default;
        return OnPointHovered.InvokeAsync(new ChartPointEventArgs(index, point));
    }
}
