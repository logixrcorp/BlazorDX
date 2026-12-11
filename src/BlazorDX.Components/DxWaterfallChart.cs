using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A waterfall chart: bars float from a running total to show how a sequence of positive/negative
/// deltas add up to a final value. Reuses the shared <see cref="ChartPoint"/> model — a point's
/// <see cref="ChartPoint.Y"/> is a delta added to the running total (positive or negative), unless
/// <see cref="ChartPoint.Y2"/> is set, in which case the point is an absolute "total" bar (drawn
/// from zero) that resets the running total to <see cref="ChartPoint.Y2"/>. Pure SVG; styling via
/// dx-chart.css.
/// </summary>
/// <remarks>
/// The chart is one tab stop, as a Power BI visual is (see <see cref="DxBarChart"/>'s remarks): the arrow keys,
/// Home and End move between the bars, each a named image, and the active or hovered bar shows its tooltip
/// (<see cref="ShowTooltips"/>). Wiring <see cref="OnPointSelected"/> makes the bars buttons that a click, Enter or
/// Space select. Until the page is interactive (static rendering, or before hydration), and inside another chart's
/// tooltip, the chart is an image whose bars keep their SVG titles.
/// </remarks>
public sealed class DxWaterfallChart : ComponentBase
{
    private const double Gap = 8;

    private readonly ChartSelectionPrimitive selection = new();
    private readonly string chartId = $"dx-waterfall-{Guid.NewGuid():N}";

    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 260;

    /// <summary>Color for a positive delta bar.</summary>
    [Parameter] public string UpColor { get; set; } = "#16a34a";

    /// <summary>Color for a negative delta bar.</summary>
    [Parameter] public string DownColor { get; set; } = "#dc2626";

    /// <summary>Color for an absolute "total" bar (a point with <see cref="ChartPoint.Y2"/> set).</summary>
    [Parameter] public string TotalColor { get; set; } = "#2563eb";

    [Parameter] public bool Gradient { get; set; }

    /// <summary>
    /// Print each bar's change above it with its sign ("+85", "-32"), and a total bar's total, in the
    /// current culture. The bars shorten a little to make room. Off by default.
    /// </summary>
    [Parameter] public bool ShowValues { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a bar is the active (keyboard-focused) point; Ctrl+click, Ctrl+Enter and
    /// Ctrl+Space raise it with <see cref="ChartPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    /// <inheritdoc cref="DxBarChart.Highlight"/>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <inheritdoc cref="DxBarChart.Selected"/>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a bar, over its point (see <see cref="DxBarChart.TooltipTemplate"/>). It opens on
    /// hover, when the arrow keys make the bar active, and on Ctrl+H; unset, the tooltip shows the bar's label (its
    /// category, change and running total, or a total bar's total).
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a bar shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named bars; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a bar shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>
    /// and <see cref="ChartField.Y"/>, its change or a total bar's total ("Month: May, Profit: +85 (running total 310)").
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

    public DxWaterfallChart() => tip = new(selection, $"{chartId}-tip");

    protected override void OnParametersSet() => selection.ClampTo(Points.Count);

    private readonly record struct Bar(double From, double To, bool IsTotal);

    private List<Bar> BuildBars()
    {
        List<Bar> bars = new(Points.Count);
        double running = 0;
        foreach (ChartPoint p in Points)
        {
            if (p.Y2 is { } total)
            {
                bars.Add(new Bar(0, total, true));
                running = total;
            }
            else
            {
                bars.Add(new Bar(running, running + p.Y, false));
                running += p.Y;
            }
        }

        return bars;
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        List<Bar> bars = BuildBars();

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        tip.Target(builder, 5, this, () => RendererInfo, InTooltip, ShowTooltips, bars.Count, PointId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null);
        builder.AddAttribute(12, "aria-label", S["WaterfallChartLabel", "Waterfall chart with {0} bars", Points.Count]);

        if (bars.Count > 0)
        {
            BuildChart(builder, bars);
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, ChartSeries.NameOf(Points));
        builder.CloseElement();
    }

    private void BuildChart(RenderTreeBuilder builder, List<Bar> bars)
    {
        double min = Math.Min(0, bars.Min(b => Math.Min(b.From, b.To)));
        double max = Math.Max(0, bars.Max(b => Math.Max(b.From, b.To)));
        double span = Math.Max(1e-9, max - min);
        double labelSpace = 22;
        double plotH = Height - labelSpace;
        double valueSpace = ShowValues ? 16 : 0;   // above the highest bar, for its value

        double Y(double v) => plotH - ((v - min) / span * (plotH - valueSpace));

        double slot = (double)Width / bars.Count;
        double barWidth = Math.Max(1, slot - Gap);

        if (Gradient)
        {
            IEnumerable<string> colors = Points.Select((p, i) => p.Color ?? ColorFor(bars[i]));
            ChartGradients.RenderDefs(builder, 60, chartId, colors);
        }

        for (int i = 0; i < bars.Count; i++)
        {
            Bar bar = bars[i];
            double x = (i * slot) + (Gap / 2);
            double top = Y(Math.Max(bar.From, bar.To));
            double bottom = Y(Math.Min(bar.From, bar.To));
            double h = Math.Max(1, bottom - top);
            string color = Points[i].Color ?? ColorFor(bar);
            string fill = Gradient ? ChartGradients.Url(chartId, color) : color;
            string label = Points[i].Category ?? string.Empty;
            string value = bar.IsTotal
                ? Num(bar.To)
                : $"{(bar.To >= bar.From ? "+" : string.Empty)}{Num(bar.To - bar.From)}";
            string title = ChartSeries.Label(S, FieldNames, (ChartField.Category, label), (ChartField.Y, bar.IsTotal ? S["WaterfallTotal", "total {0}", value] : value));
            if (!bar.IsTotal)
            {
                title = S["WaterfallRunningTotal", "{0} (running total {1})", title, Num(bar.To)];
            }

            // Dashed connector from this bar's end to the next bar's start.
            if (i < bars.Count - 1)
            {
                Connector(builder, x + barWidth, Y(bar.To), x + slot + (Gap / 2), Y(bar.To));
            }

            Rect(builder, i, x, top, barWidth, h, fill, title);
            Text(builder, x + (barWidth / 2), Height - 4, "dx-bar-label", label);
            if (ShowValues)
            {
                // Above a falling bar too: a connector meets a bar at its top or bottom edge, never over it.
                Text(builder, x + (barWidth / 2), top - 4, "dx-bar-value", value);
            }
        }
    }

    private string ColorFor(Bar bar) => bar.IsTotal ? TotalColor : bar.To >= bar.From ? UpColor : DownColor;

    private void Connector(RenderTreeBuilder builder, double x1, double y, double x2, double y2)
    {
        builder.OpenElement(50, "line");
        builder.AddAttribute(51, "class", "dx-waterfall-connector");
        builder.AddAttribute(52, "x1", F(x1));
        builder.AddAttribute(53, "y1", F(y));
        builder.AddAttribute(54, "x2", F(x2));
        builder.AddAttribute(55, "y2", F(y2));
        builder.CloseElement();
    }

    private void Rect(RenderTreeBuilder builder, int index, double x, double y, double w, double h, string fill, string title)
    {
        builder.OpenElement(30, "rect");
        builder.SetKey(index);
        builder.AddAttribute(31, "class", "dx-waterfall-rect dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, ChartSeries.Key(Points[index]), Points[index].Series) + tip.State(index));
        builder.AddAttribute(32, "x", F(x));
        builder.AddAttribute(33, "y", F(y));
        builder.AddAttribute(34, "width", F(Math.Max(0, w)));
        builder.AddAttribute(35, "height", F(Math.Max(0, h)));
        builder.AddAttribute(36, "rx", "3");
        builder.AddAttribute(37, "fill", fill);
        builder.AddAttribute(38, "style", $"animation-delay:{index * 25}ms");
        bool titled = tip.Point(builder, 139, this, index, PointId(index), Points[index], title, TooltipTemplate is not null);
        if (tip.Selects)
        {
            ChartSeries.Pressed(builder, 240, Selected, ChartSeries.Key(Points[index]), Points[index].Series);
        }

        if (titled)
        {
            builder.OpenElement(44, "title");
            builder.AddContent(45, title);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static void Text(RenderTreeBuilder builder, double x, double y, string cssClass, string content)
    {
        builder.OpenElement(70, "text");
        builder.AddAttribute(71, "class", cssClass);
        builder.AddAttribute(72, "x", F(x));
        builder.AddAttribute(73, "y", F(y));
        builder.AddAttribute(74, "text-anchor", "middle");
        builder.AddContent(75, content);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    // ---- Interaction ----

    private string PointId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(int index, bool multi) =>
        OnPointSelected.InvokeAsync(new ChartPointEventArgs(index, Points[index]) { MultiSelect = multi });

    private Task HoverAsync(int index) =>
        OnPointHovered.InvokeAsync(new ChartPointEventArgs(index, index >= 0 && index < Points.Count ? Points[index] : default));
}
