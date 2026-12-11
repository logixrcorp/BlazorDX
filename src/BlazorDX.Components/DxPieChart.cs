using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A pie or donut chart rendered as SVG arc segments with a legend. Reuses the shared
/// <see cref="ChartPoint"/> data model (<see cref="ChartPoint.Category"/> + <see cref="ChartPoint.Y"/>).
/// Set <see cref="Donut"/> for a donut. Styling is token-driven (see dx-chart.css).
/// </summary>
/// <remarks>
/// The chart is one tab stop, as a Power BI visual is (see <see cref="DxBarChart"/>'s remarks): the
/// arrow keys, Home and End move between the slices, each a named image, and the active or hovered
/// slice shows its tooltip (<see cref="ShowTooltips"/>). Wiring <see cref="OnPointSelected"/> makes
/// the slices buttons that a click, Enter or Space select. The legend is always click/keyboard-operable,
/// its buttons tab stops after the chart's — clicking an entry hides that slice
/// (redistributing the circle over what remains) and raises <see cref="OnLegendToggled"/>; this
/// does not require wiring <see cref="OnPointSelected"/>. Until the page is interactive (static rendering, or
/// before hydration), and inside another chart's tooltip, the chart is an image whose slices keep their SVG titles.
/// </remarks>
public sealed class DxPieChart : ComponentBase
{
    private readonly ChartSelectionPrimitive selection = new();
    private readonly string chartId = $"dx-pie-{Guid.NewGuid():N}";
    private readonly HashSet<string> hidden = new(StringComparer.Ordinal);

    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    [Parameter] public bool Donut { get; set; }

    [Parameter] public int Size { get; set; } = 240;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a slice is the active (keyboard-focused) point; Ctrl+click, Ctrl+Enter and
    /// Ctrl+Space raise it with <see cref="ChartPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    /// <summary>Raised when a legend entry's visibility is toggled (the chart already hides the slice itself).</summary>
    [Parameter] public EventCallback<ChartLegendToggledEventArgs> OnLegendToggled { get; set; }

    /// <inheritdoc cref="DxBarChart.Highlight"/>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <inheritdoc cref="DxBarChart.Selected"/>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a slice, over its point (see <see cref="DxBarChart.TooltipTemplate"/>). It opens on
    /// hover, when the arrow keys make the slice active, and on Ctrl+H; unset, the tooltip shows the slice's label
    /// (its category and share).
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a slice shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named slices; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a slice shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>
    /// and <see cref="ChartField.Y"/>, its value with its share of the whole after it ("Region: East, Sales: 10 (25%)").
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

    public DxPieChart() => tip = new(selection, $"{chartId}-tip");

    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    // The slices this render draws, in drawing (and keyboard) order, each with its Points index.
    private List<(int Index, ChartPoint Point)> slices = [];

    protected override void OnParametersSet() => selection.ClampTo(Visible().Count);

    // The slices actually drawn: everything not hidden via the legend, in original index order,
    // paired with each entry's original Points index (selection/events report the real index).
    private List<(int Index, ChartPoint Point)> Visible()
    {
        List<(int, ChartPoint)> visible = new(Points.Count);
        for (int i = 0; i < Points.Count; i++)
        {
            if (Points[i].Category is not { } cat || !hidden.Contains(cat))
            {
                visible.Add((i, Points[i]));
            }
        }

        return visible;
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        List<(int Index, ChartPoint Point)> visible = Visible();

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart dx-pie-chart {Class}".TrimEnd());

        double total = visible.Sum(s => Math.Max(0, s.Point.Y));
        double cx = Size / 2.0;
        double cy = Size / 2.0;
        double r = (Size / 2.0) - 4;

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-pie-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Size} {Size}");
        builder.AddAttribute(5, "width", Size);
        builder.AddAttribute(6, "height", Size);
        // A pie with nothing to share out (no slice above zero) draws no slice.
        slices = total > 0 ? visible : [];
        tip.Target(builder, 7, this, () => RendererInfo, InTooltip, ShowTooltips, slices.Count, PointId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null);
        builder.AddAttribute(14, "aria-label", S["PieChartLabel", "Pie chart with {0} slices", visible.Count]);

        double angle = -Math.PI / 2; // start at 12 o'clock
        for (int m = 0; m < slices.Count; m++)
        {
            (int index, ChartPoint point) = slices[m];
            double fraction = Math.Max(0, point.Y) / total;
            double sweep = fraction * 2 * Math.PI;
            double end = angle + sweep;
            string color = point.Color ?? Palette[index % Palette.Length];
            // Named, Y gives its own value with the share after it ("Sales: 10 (25%)"), not the share under its name.
            string label = ChartSeries.Label(S, FieldNames, (ChartField.Category, point.Category ?? string.Empty),
                (ChartField.Y, FieldNames is null ? Pct(fraction) : $"{Num(point.Y)} ({Pct(fraction)})"));

            builder.OpenElement(20, "path");
            builder.SetKey(index);
            builder.AddAttribute(21, "class", "dx-pie-slice dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, ChartSeries.Key(point), point.Series) + tip.State(m));
            builder.AddAttribute(22, "d", Arc(cx, cy, r, angle, end, fraction));
            builder.AddAttribute(23, "fill", color);
            builder.AddAttribute(123, "style", $"animation-delay:{index * 30}ms");
            bool titled = tip.Point(builder, 124, this, m, PointId(m), point, label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 225, Selected, ChartSeries.Key(point), point.Series);
            }

            if (titled)
            {
                builder.OpenElement(29, "title");
                builder.AddContent(30, label);
                builder.CloseElement();
            }

            builder.CloseElement();

            angle = end;
        }

        if (Donut && slices.Count > 0)
        {
            builder.OpenElement(31, "circle");
            builder.AddAttribute(32, "class", "dx-pie-hole");
            builder.AddAttribute(33, "cx", F(cx));
            builder.AddAttribute(34, "cy", F(cy));
            builder.AddAttribute(35, "r", F(r * 0.58));
            builder.CloseElement();
        }

        builder.CloseElement();

        BuildLegend(builder, total);
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, ChartSeries.NameOf(Points));

        builder.CloseElement();
    }

    private void BuildLegend(RenderTreeBuilder builder, double total)
    {
        builder.OpenElement(40, "ul");
        builder.AddAttribute(41, "class", "dx-pie-legend");
        for (int i = 0; i < Points.Count; i++)
        {
            string category = Points[i].Category ?? string.Empty;
            bool isHidden = hidden.Contains(category);
            string color = Points[i].Color ?? Palette[i % Palette.Length];

            builder.OpenElement(42, "li");
            builder.SetKey(i);
            builder.AddAttribute(43, "class", isHidden ? "dx-pie-legend-item dx-pie-legend-hidden" : "dx-pie-legend-item");

            builder.OpenElement(44, "button");
            builder.AddAttribute(45, "type", "button");
            builder.AddAttribute(46, "class", "dx-pie-legend-btn");
            builder.AddAttribute(47, "aria-pressed", isHidden ? "false" : "true");
            ChartSeries.LegendButton(builder, 147, InTooltip is not null);
            builder.AddAttribute(48, "onclick", EventCallback.Factory.Create(this, () => ToggleLegendAsync(category)));

            builder.OpenElement(49, "span");
            builder.AddAttribute(50, "class", "dx-pie-swatch");
            builder.AddAttribute(51, "style", $"background:{color}");
            builder.AddAttribute(52, "aria-hidden", "true");
            builder.CloseElement();

            string pct = !isHidden && total > 0 ? $" — {Pct(Math.Max(0, Points[i].Y) / total)}" : string.Empty;
            builder.AddContent(53, $"{category}{pct}");
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    // A pie slice path; a full-circle slice is drawn as two arcs to avoid the
    // degenerate same-point arc that SVG renders as nothing.
    private static string Arc(double cx, double cy, double r, double start, double end, double fraction)
    {
        if (fraction >= 0.9999)
        {
            string top = Point(cx, cy, r, start);
            string opposite = Point(cx, cy, r, start + Math.PI);
            return $"M {top} A {F(r)} {F(r)} 0 1 1 {opposite} A {F(r)} {F(r)} 0 1 1 {top} Z";
        }

        string p1 = Point(cx, cy, r, start);
        string p2 = Point(cx, cy, r, end);
        int largeArc = end - start > Math.PI ? 1 : 0;
        return $"M {F(cx)} {F(cy)} L {p1} A {F(r)} {F(r)} 0 {largeArc} 1 {p2} Z";
    }

    private static string Point(double cx, double cy, double r, double angle) =>
        $"{F(cx + (r * Math.Cos(angle)))} {F(cy + (r * Math.Sin(angle)))}";

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private string Pct(double fraction) => fraction.ToString("0.#%", Culture ?? CultureInfo.CurrentCulture);

    // ---- Interaction ----

    private string PointId(int index) => $"{chartId}-p{index}";

    // index is a draw-order position; the event reports the Points index it stands for.
    private Task SelectAsync(int index, bool multi) =>
        OnPointSelected.InvokeAsync(new ChartPointEventArgs(slices[index].Index, slices[index].Point) { MultiSelect = multi });

    private Task HoverAsync(int index)
    {
        bool valid = index >= 0 && index < slices.Count;
        return OnPointHovered.InvokeAsync(new ChartPointEventArgs(valid ? slices[index].Index : index, valid ? slices[index].Point : default));
    }

    private Task ToggleLegendAsync(string category)
    {
        bool nowVisible = hidden.Contains(category);
        if (nowVisible)
        {
            hidden.Remove(category);
        }
        else
        {
            hidden.Add(category);
        }

        return OnLegendToggled.HasDelegate
            ? OnLegendToggled.InvokeAsync(new ChartLegendToggledEventArgs(category, nowVisible))
            : Task.CompletedTask;
    }
}
