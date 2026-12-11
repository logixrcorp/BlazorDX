using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A funnel chart: stacked, centered trapezoids whose widths are proportional to each
/// stage's value (reusing the shared <see cref="ChartPoint"/> model). Pure SVG; styling
/// via dx-chart.css.
/// </summary>
/// <remarks>
/// The chart is one tab stop, as a Power BI visual is (see <see cref="DxBarChart"/>'s remarks): the arrow keys,
/// Home and End move between the stages, each a named image, and the active or hovered stage shows its tooltip
/// (<see cref="ShowTooltips"/>). Wiring <see cref="OnPointSelected"/> makes the stages buttons that a click, Enter
/// or Space select. Until the page is interactive (static rendering, or before hydration), and inside another chart's
/// tooltip, the chart is an image whose stages keep their SVG titles.
/// </remarks>
public sealed class DxFunnelChart : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    private readonly ChartSelectionPrimitive selection = new();
    private readonly string chartId = $"dx-funnel-{Guid.NewGuid():N}";

    /// <summary>The funnel stages, top to bottom (<see cref="ChartPoint.Category"/> + <see cref="ChartPoint.Y"/>).</summary>
    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    [Parameter] public int Width { get; set; } = 380;

    [Parameter] public int Height { get; set; } = 260;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a stage is the active (keyboard-focused) point; Ctrl+click, Ctrl+Enter and
    /// Ctrl+Space raise it with <see cref="ChartPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    /// <inheritdoc cref="DxBarChart.Highlight"/>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <inheritdoc cref="DxBarChart.Selected"/>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a stage, over its point (see <see cref="DxBarChart.TooltipTemplate"/>). It opens on
    /// hover, when the arrow keys make the stage active, and on Ctrl+H; unset, the tooltip shows the stage's label
    /// (its category and value).
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a stage shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named stages; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a stage's tooltip, title and accessible name show (see <see cref="DxBarChart.FieldNames"/>):
    /// <see cref="ChartField.Category"/> and <see cref="ChartField.Y"/>, its value ("Step: Visits, Users: 1,200"). The
    /// text on the stage shows the values alone.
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

    public DxFunnelChart() => tip = new(selection, $"{chartId}-tip");

    protected override void OnParametersSet() => selection.ClampTo(Points.Count);

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        int n = Points.Count;
        double max = 1e-9;
        foreach (ChartPoint stage in Points)
        {
            max = Math.Max(max, stage.Y);
        }

        double cx = Width / 2.0;
        double usable = Width - 24;
        double bandH = n > 0 ? (double)Height / n : Height;

        builder.OpenElement(0, "svg");
        builder.AddAttribute(1, "xmlns", "http://www.w3.org/2000/svg");
        builder.AddAttribute(2, "class", $"dx-chart-svg dx-funnel {Class}".TrimEnd());
        builder.AddAttribute(3, "viewBox", Inv($"0 0 {Width} {Height}"));
        tip.Target(builder, 4, this, () => RendererInfo, InTooltip, ShowTooltips, n, PointId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null);
        builder.AddAttribute(11, "aria-label", S["FunnelChartLabel", "Funnel chart with {0} stages", n]);

        for (int i = 0; i < n; i++)
        {
            double topW = Points[i].Y / max * usable;
            double botW = (i < n - 1 ? Points[i + 1].Y : Points[i].Y) / max * usable;
            double yTop = i * bandH;
            double yBot = (i + 1) * bandH;
            string color = Points[i].Color ?? Palette[i % Palette.Length];
            string text = $"{Points[i].Category}: {Num(Points[i].Y)}";
            string label = ChartSeries.Label(S, FieldNames, (ChartField.Category, Points[i].Category ?? string.Empty), (ChartField.Y, Num(Points[i].Y)));

            string points = string.Create(CultureInfo.InvariantCulture,
                $"{cx - topW / 2:0.#},{yTop:0.#} {cx + topW / 2:0.#},{yTop:0.#} {cx + botW / 2:0.#},{yBot:0.#} {cx - botW / 2:0.#},{yBot:0.#}");

            builder.OpenElement(20, "polygon");
            builder.SetKey(i);
            builder.AddAttribute(21, "class", "dx-funnel-stage dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, ChartSeries.Key(Points[i]), Points[i].Series) + tip.State(i));
            builder.AddAttribute(22, "points", points);
            builder.AddAttribute(23, "fill", color);
            builder.AddAttribute(24, "fill-opacity", "0.85");
            builder.AddAttribute(124, "style", Inv($"animation-delay:{i * 40}ms"));
            bool titled = tip.Point(builder, 125, this, i, PointId(i), Points[i], label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 226, Selected, ChartSeries.Key(Points[i]), Points[i].Series);
            }

            if (titled)
            {
                builder.OpenElement(227, "title");
                builder.AddContent(228, label);
                builder.CloseElement();
            }

            builder.CloseElement();

            builder.OpenElement(30, "text");
            builder.AddAttribute(31, "x", Inv($"{cx:0.#}"));
            builder.AddAttribute(32, "y", Inv($"{yTop + bandH / 2:0.#}"));
            builder.AddAttribute(33, "text-anchor", "middle");
            builder.AddAttribute(34, "dominant-baseline", "middle");
            builder.AddAttribute(35, "font-size", "12");
            builder.AddContent(37, text);
            builder.CloseElement();
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, ChartSeries.NameOf(Points));
    }

    private static string Inv(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

    // ---- Interaction ----

    private string PointId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(int index, bool multi) =>
        OnPointSelected.InvokeAsync(new ChartPointEventArgs(index, Points[index]) { MultiSelect = multi });

    private Task HoverAsync(int index) =>
        OnPointHovered.InvokeAsync(new ChartPointEventArgs(index, index >= 0 && index < Points.Count ? Points[index] : default));
}
