using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A bullet chart (Stephen Few's KPI design): one row per <see cref="BulletPoint"/>, each a measure
/// bar against a target tick, optionally over qualitative range bands. Doesn't use
/// <see cref="ChartPoint"/> — see <see cref="BulletPoint"/> for why. Pure SVG; styling via
/// dx-chart.css.
/// </summary>
/// <remarks>
/// The chart is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between
/// the rows, and the active or hovered row shows its tooltip. Wiring <see cref="OnPointSelected"/>
/// makes the rows buttons that a click, Enter or Space select; otherwise each is a named image.
/// Until the page is interactive (static rendering, or before hydration), and inside another chart's tooltip, the chart is an image whose
/// rows keep their SVG titles.
/// </remarks>
public sealed class DxBulletChart : ComponentBase
{
    private readonly ChartSelectionPrimitive selection = new();
    private readonly string chartId = $"dx-bullet-{Guid.NewGuid():N}";

    [Parameter, EditorRequired] public IReadOnlyList<BulletPoint> Points { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int RowHeight { get; set; } = 40;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a row is the active one; Ctrl+click, Ctrl+Enter and Ctrl+Space raise it with
    /// <see cref="BulletPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<BulletPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<BulletPointEventArgs> OnPointHovered { get; set; }

    /// <summary>The rows to highlight, by a row's string <see cref="BulletPoint.Tag"/>, else its <see cref="BulletPoint.Label"/> (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected rows, by the same keys as <see cref="Highlight"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a row, over its <see cref="BulletPoint"/> (see <see cref="DxBarChart.TooltipTemplate"/>).
    /// It opens on hover, when the arrow keys make the row active, and on Ctrl+H; unset, the tooltip shows the row's
    /// label, value, maximum and target.
    /// </summary>
    [Parameter] public RenderFragment<BulletPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a row shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named rows; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a row shows (see <see cref="DxBarChart.FieldNames"/>). A row is not a
    /// <see cref="ChartPoint"/>, so each field takes the nearest: <see cref="ChartField.Category"/> its
    /// <see cref="BulletPoint.Label"/>, <see cref="ChartField.Y2"/> its <see cref="BulletPoint.Target"/>,
    /// <see cref="ChartField.Y3"/> its <see cref="BulletPoint.Max"/> and <see cref="ChartField.Y"/> its
    /// <see cref="BulletPoint.Value"/>, last ("KPI: Revenue, Target: 90, Max: 100, Actual: 80"). Null (the default)
    /// keeps the label as it reads without names ("Revenue: 80 of 100, target 90").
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

    private readonly ChartTip<BulletPoint> tip;

    public DxBulletChart() => tip = new(selection, $"{chartId}-tip");

    private int Height => Math.Max(RowHeight, Points.Count * RowHeight);

    protected override void OnParametersSet() => selection.ClampTo(Points.Count);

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
        tip.Target(builder, 5, this, () => RendererInfo, InTooltip, ShowTooltips, Points.Count, RowId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null);
        builder.AddAttribute(12, "aria-label", S["BulletChartLabel", "Bullet chart with {0} KPIs", Points.Count]);

        for (int i = 0; i < Points.Count; i++)
        {
            BuildRow(builder, i);
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, RowId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, key => Points.Where(p => p.Tag as string == key).Select(p => p.Label).FirstOrDefault());
        builder.CloseElement();
    }

    private void BuildRow(RenderTreeBuilder builder, int index)
    {
        BulletPoint point = Points[index];
        double y0 = index * RowHeight;
        double labelW = 120;
        double trackX = labelW;
        double trackW = Math.Max(1, Width - labelW - 16);
        double trackY = y0 + (RowHeight * 0.3);
        double trackH = RowHeight * 0.4;
        double barY = y0 + (RowHeight * 0.36);
        double barH = RowHeight * 0.28;
        double max = Math.Max(1e-9, point.Max);

        double Scale(double v) => trackX + (Math.Clamp(v, 0, max) / max * trackW);

        string key = point.Tag as string ?? point.Label;
        // A row's value is its measure, last, as ChartSeries.Label reads a label; without names it reads as it always has.
        string title = FieldNames is null
            ? S["BulletPointLabel", "{0}: {1} of {2}, target {3}", point.Label, Num(point.Value), Num(point.Max), Num(point.Target)]
            : ChartSeries.Label(S, FieldNames, (ChartField.Category, point.Label), (ChartField.Y2, Num(point.Target)),
                (ChartField.Y3, Num(point.Max)), (ChartField.Y, Num(point.Value)));

        builder.OpenElement(10, "g");
        builder.SetKey(index);
        builder.AddAttribute(11, "class", "dx-bullet-row dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, key) + tip.State(index));
        builder.AddAttribute(12, "style", $"animation-delay:{index * 45}ms");
        bool titled = tip.Point(builder, 113, this, index, RowId(index), point, title, TooltipTemplate is not null);
        if (tip.Selects)
        {
            ChartSeries.Pressed(builder, 214, Selected, key);
        }

        Text(builder, 18, 4, y0 + (RowHeight / 2.0) + 4, "dx-bullet-label", point.Label, "start");

        BuildTrack(builder, point, trackX, trackY, trackW, trackH, max);

        // Measure bar.
        builder.OpenElement(30, "rect");
        builder.AddAttribute(31, "class", "dx-bullet-bar");
        builder.AddAttribute(32, "x", F(trackX));
        builder.AddAttribute(33, "y", F(barY));
        builder.AddAttribute(34, "width", F(Scale(point.Value) - trackX));
        builder.AddAttribute(35, "height", F(barH));
        if (point.Color is { } color)
        {
            builder.AddAttribute(36, "fill", color);
        }

        builder.CloseElement();

        // Target tick.
        double tx = Scale(point.Target);
        builder.OpenElement(40, "line");
        builder.AddAttribute(41, "class", "dx-bullet-target");
        builder.AddAttribute(42, "x1", F(tx));
        builder.AddAttribute(43, "y1", F(trackY - 2));
        builder.AddAttribute(44, "x2", F(tx));
        builder.AddAttribute(45, "y2", F(trackY + trackH + 2));
        builder.CloseElement();

        if (titled)
        {
            builder.OpenElement(46, "title");
            builder.AddContent(47, title);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static void BuildTrack(
        RenderTreeBuilder builder, BulletPoint point, double trackX, double trackY, double trackW, double trackH,
        double max)
    {
        if (point.Ranges is not { Count: > 0 } ranges)
        {
            builder.OpenElement(20, "rect");
            builder.AddAttribute(21, "class", "dx-bullet-track");
            builder.AddAttribute(22, "x", F(trackX));
            builder.AddAttribute(23, "y", F(trackY));
            builder.AddAttribute(24, "width", F(trackW));
            builder.AddAttribute(25, "height", F(trackH));
            builder.CloseElement();
            return;
        }

        double[] boundaries = [0, .. ranges, max];
        for (int i = 0; i < boundaries.Length - 1; i++)
        {
            double from = Math.Clamp(boundaries[i], 0, max);
            double to = Math.Clamp(boundaries[i + 1], 0, max);
            double x = trackX + (from / max * trackW);
            double w = Math.Max(0, (to - from) / max * trackW);

            builder.OpenElement(20, "rect");
            builder.SetKey(i);
            builder.AddAttribute(21, "class", i % 2 == 0 ? "dx-bullet-range-1" : "dx-bullet-range-2");
            builder.AddAttribute(22, "x", F(x));
            builder.AddAttribute(23, "y", F(trackY));
            builder.AddAttribute(24, "width", F(w));
            builder.AddAttribute(25, "height", F(trackH));
            builder.CloseElement();
        }
    }

    private static void Text(
        RenderTreeBuilder builder, int seq, double x, double y, string cssClass, string content, string anchor)
    {
        builder.OpenElement(seq, "text");
        builder.AddAttribute(seq + 1, "class", cssClass);
        builder.AddAttribute(seq + 2, "x", F(x));
        builder.AddAttribute(seq + 3, "y", F(y));
        builder.AddAttribute(seq + 4, "text-anchor", anchor);
        builder.AddContent(seq + 5, content);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    // ---- Interaction ----

    private string RowId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(int index, bool multi) =>
        OnPointSelected.InvokeAsync(new BulletPointEventArgs(index, Points[index]) { MultiSelect = multi });

    private Task HoverAsync(int index)
    {
        BulletPoint point = index >= 0 && index < Points.Count ? Points[index] : default;
        return OnPointHovered.InvokeAsync(new BulletPointEventArgs(index, point));
    }
}
