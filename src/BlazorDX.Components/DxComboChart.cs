using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// Bars and lines over one category axis: every <see cref="ChartPoint.Series"/> named in
/// <see cref="LineSeries"/> draws as a line, every other series as clustered bars. With
/// <see cref="SecondaryAxis"/>, the lines read against a second value axis on the chart's
/// inline-end side. Points are placed by <see cref="ChartPoint.Category"/> (first-seen order).
/// Each value axis is signed: it spans zero and the data, a bar grows up or down from zero and a
/// line dips below it, and a negative value draws a zero line. With a second axis and a negative
/// value both axes take the same number of steps above zero and below it, so they share the zero
/// line and gridlines; with no negative value each axis keeps its own steps.
/// Styling is token-driven (see dx-chart.css).
/// </summary>
/// <remarks>
/// The value axes and category labels are HTML laid out with logical CSS around a marks-only SVG,
/// so under <c>dir="rtl"</c> the whole chart mirrors: categories run right to left, the primary
/// axis sits on the right and the second axis on the left. The plot is one <c>role="application"</c>
/// with a summary label, a tab stop whose arrow keys walk its marks (<see cref="TooltipTemplate"/>). The legend hides or restores a series and raises
/// <see cref="OnLegendToggled"/>, as <see cref="DxStackedBarChart"/>'s does; a series on the second
/// axis says so in its legend entry, and each line has its own dash pattern.
/// </remarks>
public sealed class DxComboChart : ComponentBase
{
    private const double Gap = 10;

    private readonly HashSet<string> hiddenSeries = new(StringComparer.Ordinal);

    /// <summary>The points to plot; grouped by <see cref="ChartPoint.Series"/>, placed by <see cref="ChartPoint.Category"/>.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    /// <summary>The series drawn as lines; every other series is drawn as bars.</summary>
    [Parameter] public IReadOnlyList<string> LineSeries { get; set; } = [];

    /// <summary>Scale the line series against a second value axis on the inline-end side.</summary>
    [Parameter] public bool SecondaryAxis { get; set; }

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 240;

    [Parameter] public string? Class { get; set; }

    [Parameter] public EventCallback<ChartLegendToggledEventArgs> OnLegendToggled { get; set; }

    /// <summary>
    /// The bars and line markers to highlight, by the keys <see cref="DxBarChart.Highlight"/> takes.
    /// The combo chart is a single image with no selection, so it takes no <c>Selected</c>.
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>
    /// The tooltip's content for a bar or line marker, over its point (see
    /// <see cref="DxHistogram.TooltipTemplate"/>): the plot is a tab stop whose arrow keys walk the
    /// bars, then each line's markers. Unset, the tooltip shows the mark's label.
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly string chartId = $"dx-combo-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ChartPoint> tip;
    private int mark;   // the marks drawn so far this render, which the arrow keys walk

    public DxComboChart() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        List<string> names = ChartSeries.Names(Points);
        List<string> categories = ChartSeries.Categories(Points);
        Dictionary<(string Series, string Category), int> lookup = ChartSeries.Index(Points);
        List<string> allLines = names.Where(LineSeries.Contains).ToList();
        List<string> bars = names.Where(n => !allLines.Contains(n) && !hiddenSeries.Contains(n)).ToList();
        List<string> lines = allLines.Where(n => !hiddenSeries.Contains(n)).ToList();
        bool second = SecondaryAxis && lines.Count > 0;

        List<string> primary = second ? bars : [.. bars, .. lines];
        (double step, int up, int down) = Scale(Min(primary), Max(primary));
        (double lineStep, int lineUp, int lineDown) = second ? Scale(Min(lines), Max(lines)) : (step, up, down);
        if (down > 0 || lineDown > 0)
        {
            // One zero line for both axes: each takes the larger step count above zero and below it.
            // Without a negative value each axis keeps its own steps, so neither reaches past its data.
            up = lineUp = Math.Max(up, lineUp);
            down = lineDown = Math.Max(down, lineDown);
        }

        int steps = up + down;
        double zero = Height * (double)up / steps;   // the zero line's y, the same on both axes

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart dx-combo-chart {Class}".TrimEnd());

        builder.OpenElement(2, "div");
        builder.AddAttribute(3, "class", "dx-combo-plot");
        builder.AddAttribute(4, "role", InTooltip is null ? "application" : "img");
        builder.AddAttribute(5, "aria-label", second
            ? S["ComboChartSecondAxisLabel", "Combo chart, {0} bar series and {1} line series on a second axis, across {2} categories", bars.Count, lines.Count, categories.Count]
            : S["ComboChartLabel", "Combo chart, {0} bar series and {1} line series across {2} categories", bars.Count, lines.Count, categories.Count]);
        if (InTooltip is null)
        {
            tip.Keys(builder, 6, this, lookup.Keys.Count(k => !hiddenSeries.Contains(k.Series)), MarkId);   // a mark per visible point
        }

        mark = 0;

        Axis(builder, "dx-combo-axis", step, up, down);

        builder.OpenElement(10, "svg");
        builder.AddAttribute(11, "class", "dx-chart-svg dx-combo-svg");
        builder.AddAttribute(12, "viewBox", $"0 0 {Width} {Height}");

        for (int k = 1; k < steps; k++)
        {
            if (k == up)
            {
                continue;   // the zero line, drawn over the bars below
            }

            builder.OpenElement(13, "line");
            builder.AddAttribute(14, "class", "dx-combo-grid");
            builder.AddAttribute(15, "x1", "0");
            builder.AddAttribute(16, "x2", Width);
            builder.AddAttribute(17, "y1", F(Height * (double)k / steps));
            builder.AddAttribute(18, "y2", F(Height * (double)k / steps));
            builder.CloseElement();
        }

        double slot = (double)Width / Math.Max(1, categories.Count);
        double sub = Math.Max(1, slot - Gap) / Math.Max(1, bars.Count);
        for (int c = 0; c < categories.Count; c++)
        {
            for (int b = 0; b < bars.Count; b++)
            {
                if (lookup.TryGetValue((bars[b], categories[c]), out int i))
                {
                    double h = Math.Abs(Points[i].Y) / (step * steps) * Height;
                    builder.OpenElement(20, "rect");
                    builder.AddAttribute(21, "class", "dx-bar-rect dx-chart-drawin" + ChartSeries.Emphasis(Highlight, null, ChartSeries.Key(Points[i]), bars[b]) + State());
                    builder.AddAttribute(22, "x", F((c * slot) + (Gap / 2) + (b * sub)));
                    builder.AddAttribute(23, "y", F(Points[i].Y < 0 ? zero : zero - h));
                    builder.AddAttribute(24, "width", F(Math.Max(1, sub - 1)));
                    builder.AddAttribute(25, "height", F(h));
                    builder.AddAttribute(26, "fill", ChartSeries.Color(Points, names, bars[b]));
                    Title(builder, Points[i], $"{bars[b]}, {categories[c]}: {ChartSeries.Num(Points[i].Y)}");
                    builder.CloseElement();
                }
            }
        }

        if (down > 0)
        {
            ChartSeries.ZeroLine(builder, 0, zero, Width, zero);
        }

        foreach (string line in lines)
        {
            string color = ChartSeries.Color(Points, names, line);
            List<(string X, string Y, string Title, string Css, ChartPoint Point)> marks = [];
            for (int c = 0; c < categories.Count; c++)
            {
                if (lookup.TryGetValue((line, categories[c]), out int i))
                {
                    marks.Add((F((c + 0.5) * slot), F(zero - (Points[i].Y / (lineStep * (lineUp + lineDown)) * Height)),
                        $"{line}, {categories[c]}: {ChartSeries.Num(Points[i].Y)}", "dx-combo-marker" + ChartSeries.Emphasis(Highlight, null, ChartSeries.Key(Points[i]), line), Points[i]));
                }
            }

            builder.OpenElement(30, "polyline");
            builder.AddAttribute(31, "class", "dx-combo-line");
            builder.AddAttribute(32, "stroke", color);
            string dash = ChartSeries.Dash(allLines.IndexOf(line));
            if (dash.Length > 0)
            {
                builder.AddAttribute(33, "stroke-dasharray", dash);
            }

            builder.AddAttribute(34, "points", string.Join(' ', marks.Select(m => $"{m.X},{m.Y}")));
            builder.CloseElement();

            foreach ((string x, string y, string title, string css, ChartPoint point) in marks)
            {
                builder.OpenElement(35, "circle");
                builder.AddAttribute(36, "class", css + State());
                builder.AddAttribute(37, "cx", x);
                builder.AddAttribute(38, "cy", y);
                builder.AddAttribute(39, "r", "4");
                builder.AddAttribute(40, "stroke", color);
                Title(builder, point, title);
                builder.CloseElement();
            }
        }

        builder.CloseElement();

        if (second)
        {
            Axis(builder, "dx-combo-axis dx-combo-axis-end", lineStep, lineUp, lineDown);
        }

        builder.OpenElement(50, "div");
        builder.AddAttribute(51, "class", "dx-combo-categories");
        foreach (string category in categories)
        {
            builder.OpenElement(52, "span");
            builder.SetKey(category);
            builder.AddContent(53, category);
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();

        ChartSeries.RenderLegend(builder, this,
            [.. names.Select(n => allLines.Contains(n)
                ? (n, SecondaryAxis ? S["ComboSecondAxisSeries", "{0} (second axis)", n] : n, ChartSeries.Color(Points, names, n), (string?)ChartSeries.Dash(allLines.IndexOf(n)))
                : (n, n, ChartSeries.Color(Points, names, n), null))],
            hiddenSeries, key => ChartSeries.ToggleAsync(hiddenSeries, key, OnLegendToggled), InTooltip is not null);
        ChartSeries.Announce(builder, 990, null, Highlight, ChartSeries.NameOf(Points));

        tip.Render(builder, 980, this, MarkId(selection.TipIndex), TooltipTemplate);
        builder.CloseElement();
    }

    private IEnumerable<double> Values(List<string> series) =>
        Points.Where(p => p.Series is not null && series.Contains(p.Series)).Select(p => p.Y).DefaultIfEmpty(0);

    private double Min(List<string> series) => Values(series).Min();

    private double Max(List<string> series) => Values(series).Max();

    /// <summary>
    /// A 1-2-5 step of about a quarter of the signed range [min(0, <paramref name="lo"/>),
    /// max(0, <paramref name="hi"/>)], and the whole steps it takes to cover the range above zero
    /// and below it, so 0 is always a tick.
    /// </summary>
    private static (double Step, int Up, int Down) Scale(double lo, double hi)
    {
        lo = Math.Min(0, lo);
        hi = Math.Max(0, hi);
        if (hi - lo <= 0)
        {
            hi = 1;
        }

        double raw = (hi - lo) / 4;
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double step = (raw / magnitude) switch { <= 1 => 1, <= 2 => 2, <= 5 => 5, _ => 10 } * magnitude;
        return (step, (int)Math.Ceiling((hi / step) - 1e-9), (int)Math.Ceiling((-lo / step) - 1e-9));
    }

    // Tick labels top to bottom; the column stretches to the plot's height and spreads them evenly,
    // each a zero-height box so its text centres on its gridline. A 1-2-5 step has one significant
    // digit, so as many decimals as that digit's place keep every label distinct (0.001 -> 3).
    private static void Axis(RenderTreeBuilder builder, string cssClass, double step, int up, int down)
    {
        string format = "0." + new string('#', Math.Max(0, -(int)Math.Floor(Math.Log10(step))));
        builder.OpenElement(60, "div");
        builder.AddAttribute(61, "class", cssClass);
        for (int k = up; k >= -down; k--)
        {
            builder.OpenElement(62, "span");
            builder.SetKey(k);
            builder.AddContent(63, (step * k).ToString(format, CultureInfo.InvariantCulture));
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private string MarkId(int index) => $"{chartId}-p{index}";

    // The active and hovered classes of the mark about to be drawn.
    private string State() => tip.State(mark);

    // A mark's id, name and hover, and its title unless its tooltip is open or templated; counts the mark.
    private void Title(RenderTreeBuilder builder, ChartPoint point, string title)
    {
        if (tip.Point(builder, 72, this, mark, MarkId(mark), point, title, TooltipTemplate is not null))
        {
            builder.OpenElement(70, "title");
            builder.AddContent(71, title);
            builder.CloseElement();
        }

        mark++;
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
