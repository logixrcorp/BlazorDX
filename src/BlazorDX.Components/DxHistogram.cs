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
public sealed class DxHistogram : ComponentBase
{
    private int[] counts = [];
    private double min;
    private double max;
    private object? lastSeries;

    [Parameter, EditorRequired] public IReadOnlyList<double> Values { get; set; } = [];

    [Parameter] public int Bins { get; set; } = 12;

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 240;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// The tooltip's content for a bin, over a <see cref="ChartPoint"/> whose <see cref="ChartPoint.X"/>
    /// is the bin's start, <see cref="ChartPoint.Y"/> its count and <see cref="ChartPoint.Category"/> its
    /// range (see <see cref="DxBarChart.TooltipTemplate"/>). The histogram is a tab stop whose
    /// arrow keys move between bins; unset, the tooltip shows the bin's range and count.
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly string chartId = $"dx-histogram-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ChartPoint> tip;

    public DxHistogram() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IGridCompute Compute { get; set; } = default!;

    protected override async Task OnParametersSetAsync()
    {
        if (!ReferenceEquals(lastSeries, Values))
        {
            lastSeries = Values;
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
        builder.AddAttribute(5, "role", InTooltip is null ? "application" : "img");
        builder.AddAttribute(6, "aria-label", S["HistogramLabel", "Histogram with {0} bins", counts.Length]);
        if (InTooltip is null)
        {
            tip.Keys(builder, 7, this, counts.Length, BinId);
        }

        if (counts.Length > 0)
        {
            BuildBars(builder);
        }

        builder.CloseElement();

        builder.OpenElement(20, "div");
        builder.AddAttribute(21, "class", "dx-chart-caption");
        builder.AddContent(22,
            S["HistogramCaption", "{0:N0} values · {1} bins · range {2}–{3} · {4}", Values.Count, counts.Length, ChartSeries.Num(min), ChartSeries.Num(max), Compute.Backend]);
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

            string label = $"{BinLabel(i)}: {counts[i]}";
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
        return $"{ChartSeries.Num(lo)}–{ChartSeries.Num(hi)}";
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
