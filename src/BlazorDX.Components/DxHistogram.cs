using System.Globalization;
using BlazorDX.Compute;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A histogram: bins a raw value series into equal-width buckets and draws the
/// per-bin counts as bars. The binning runs on the compute backend (Rust in the
/// browser, managed C# on the server), so large datasets bin off the UI thread.
/// Styling is token-driven (see dx-chart.css).
/// </summary>
/// <remarks>
/// Unlike the other charts with separate marks, it takes no <c>Highlight</c> or <c>Selected</c>
/// (see <see cref="DxBarChart.Highlight"/>): those name marks by a value in the caller's rows, as
/// <see cref="FilterState.Highlight{T}"/> does, and no row holds a bin's name. A bin is a range the
/// chart works out from the lowest and highest of <see cref="Values"/> and <see cref="Bins"/>, written
/// in the reader's culture, so a caller would have to repeat the binning to name one, and the ranges
/// change whenever a filter changes the lowest or highest value.
/// </remarks>
public sealed class DxHistogram : ComponentBase
{
    private int[] counts = [];
    private double min;
    private double max;
    private (object? Values, int Bins)? built;   // what counts was binned from (CH-01)

    [Parameter, EditorRequired] public IReadOnlyList<double> Values { get; set; } = [];

    [Parameter] public int Bins { get; set; } = 12;

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 240;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// The tooltip's content for a bin, over a <see cref="ChartPoint"/> whose <see cref="ChartPoint.X"/>
    /// is the bin's start, <see cref="ChartPoint.Y"/> its count and <see cref="ChartPoint.Category"/> its
    /// range (see <see cref="DxBarChart.TooltipTemplate"/>): the pointer on a bin, the arrow keys on the chart, or
    /// Ctrl+H open its tooltip. Unset, the tooltip shows the bin's range and count, with the field names
    /// <see cref="FieldNames"/> gives.
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a bin shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named bins; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a bin shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// its range, and <see cref="ChartField.Y"/>, its count ("Price: 10–20, Orders: 4").
    /// </summary>
    [Parameter] public IReadOnlyDictionary<ChartField, string>? FieldNames { get; set; }

    /// <summary>
    /// The .NET numeric format of the values the bins span, in their labels, caption and tooltips (counts stay whole), as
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

    private readonly string chartId = $"dx-histogram-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ChartPoint> tip;

    public DxHistogram() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IGridCompute Compute { get; set; } = default!;

    protected override async Task OnParametersSetAsync()
    {
        if (built != (Values, Bins))
        {
            built = (Values, Bins);
            if (Values.Count == 0 || Bins <= 0)
            {
                counts = [];
                return;
            }

            double[] data = Values.ToArray();
            min = data.Min();
            max = data.Max();
            counts = await Compute.HistogramAsync(data, Bins, min, max);
            StateHasChanged();
        }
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
        builder.AddAttribute(6, "aria-label", S["HistogramLabel", "Histogram with {0} bins", counts.Length]);
        // Last of the focus target's attributes: Blazor matches an element's attributes by sequence number, in order, so
        // the chart's name, numbered lower but written after Target, would leave the page with the active mark's on Escape.
        tip.Target(builder, 7, this, () => RendererInfo, InTooltip, ShowTooltips, counts.Length, BinId);

        if (counts.Length > 0)
        {
            BuildBars(builder);
        }

        builder.CloseElement();

        builder.OpenElement(20, "div");
        builder.AddAttribute(21, "class", "dx-chart-caption");
        builder.AddContent(22,
            S["HistogramCaption", "{0:N0} values · {1} bins · range {2}–{3} · {4}", Values.Count, counts.Length, Num(min), Num(max), Compute.Backend]);
        builder.CloseElement();

        // Last, so its sequence number follows the caption's (see DxLineChart).
        tip.Render(builder, 980, this, BinId(selection.TipIndex), TooltipTemplate);
        builder.CloseElement();
    }

    private void BuildBars(RenderTreeBuilder builder)
    {
        double axis = Height - 20;
        double slot = (double)Width / counts.Length;
        double barWidth = Math.Max(1, slot - 3);
        int peak = Math.Max(1, counts.Max());

        for (int i = 0; i < counts.Length; i++)
        {
            double h = counts[i] / (double)peak * (axis - 14);
            double x = (i * slot) + 1.5;
            double y = axis - h;

            string label = ChartSeries.Label(S, FieldNames, (ChartField.Category, BinLabel(i)), (ChartField.Y, counts[i].ToString(Culture ?? CultureInfo.CurrentCulture)));
            builder.OpenElement(10, "rect");
            builder.SetKey(i);
            builder.AddAttribute(11, "class", "dx-bar-rect dx-chart-drawin" + tip.State(i));
            builder.AddAttribute(12, "x", F(x));
            builder.AddAttribute(13, "y", F(y));
            builder.AddAttribute(14, "width", F(barWidth));
            builder.AddAttribute(15, "height", F(Math.Max(0, h)));
            builder.AddAttribute(16, "fill", "var(--dx-accent, #2563eb)");
            builder.AddAttribute(116, "style", $"animation-delay:{i * 12}ms");
            bool titled = tip.Point(builder, 117, this, i, BinId(i), new(X: min + (i * (max - min) / counts.Length), Y: counts[i], Category: BinLabel(i)), label, TooltipTemplate is not null);

            if (titled)
            {
                builder.OpenElement(17, "title");
                builder.AddContent(18, label);
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }

    private string BinId(int i) => $"{chartId}-p{i}";

    private string BinLabel(int i)
    {
        double width = (max - min) / counts.Length;
        double lo = min + (i * width);
        double hi = lo + width;
        return $"{Num(lo)}–{Num(hi)}";
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
