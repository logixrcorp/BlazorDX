using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A multi-series bar chart, stacked by default or grouped side-by-side when
/// <see cref="Stacked"/> is false. Categories run along the x axis; a legend names
/// the series. Reuses the shared <see cref="ChartPoint"/> model: each point's
/// <see cref="ChartPoint.Category"/> places it on the category axis and its
/// <see cref="ChartPoint.Series"/> groups it into a named series. Pure SVG.
/// Styling is token-driven (see dx-chart.css).
/// </summary>
/// <remarks>
/// The chart is one tab stop, as a Power BI visual is (see <see cref="DxBarChart"/>'s remarks): the
/// arrow keys, Home and End move between the bars, each a named image, and the active or hovered bar
/// shows its tooltip (<see cref="ShowTooltips"/>). Wiring <see cref="OnPointSelected"/> makes the bars
/// buttons that a click, Enter or Space select. The legend is always click/keyboard-operable, its
/// buttons tab stops after the chart's — clicking a series name hides its bars across every category
/// and raises <see cref="OnLegendToggled"/>. <see cref="Percent"/> draws a 100% stacked bar chart. Until the page
/// is interactive (static rendering, or before hydration), and inside another chart's tooltip, the chart is an image
/// whose bars keep their SVG titles.
/// </remarks>
public sealed class DxStackedBarChart : ComponentBase
{
    private const double Gap = 10;

    // Room before the bars for the percent axis's widest tick, "100 %".
    private const double PercentGutter = 40;

    private readonly ChartSelectionPrimitive selection = new();
    private readonly string chartId = $"dx-stacked-{Guid.NewGuid():N}";
    private readonly HashSet<string> hiddenSeries = new(StringComparer.Ordinal);

    [Parameter, EditorRequired] public IReadOnlyList<string> Categories { get; set; } = [];

    /// <summary>The points to plot; grouped by <see cref="ChartPoint.Series"/>, placed by <see cref="ChartPoint.Category"/>.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    /// <summary>Stack the series (default) or draw them grouped side-by-side.</summary>
    [Parameter] public bool Stacked { get; set; } = true;

    /// <summary>
    /// 100% stacked: each category's visible series stack to 100%, whatever <see cref="Stacked"/> says.
    /// A bar reads its share of the category ("North, Q1: 25.0%") and a 0–100% axis runs along the
    /// plot's start, both formatted in the current culture. Hiding a series spreads the rest over 100%.
    /// </summary>
    [Parameter] public bool Percent { get; set; }

    /// <summary>
    /// Print each column's total above it, over the series the legend shows; with <see cref="Stacked"/> off,
    /// each bar's own value. In the current culture. <see cref="Percent"/> prints none. Off by default.
    /// </summary>
    [Parameter] public bool ShowValues { get; set; }

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 260;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a bar is the active (keyboard-focused) point; Ctrl+click, Ctrl+Enter and
    /// Ctrl+Space raise it with <see cref="ChartPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    [Parameter] public EventCallback<ChartLegendToggledEventArgs> OnLegendToggled { get; set; }

    /// <inheritdoc cref="DxBarChart.Highlight"/>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <inheritdoc cref="DxBarChart.Selected"/>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a bar, over its point (see <see cref="DxBarChart.TooltipTemplate"/>). It opens on
    /// hover, when the arrow keys make the bar active, and on Ctrl+H; unset, the tooltip shows the bar's label (its
    /// series, category and value, or share with <see cref="Percent"/>).
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a bar shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named bars; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a bar shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Series"/>,
    /// <see cref="ChartField.Category"/> and <see cref="ChartField.Y"/>, its value ("Product: Online, Region: East, Sales: 10"),
    /// with <see cref="Percent"/> its share after it ("Sales: 10 (25.0%)").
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

    public DxStackedBarChart() => tip = new(selection, $"{chartId}-tip");

    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    // Distinct series names in first-seen order — the same order drives colour assignment and
    // the legend, so both stay stable across renders for a given Points list.
    private IReadOnlyList<string> AllSeriesNames()
    {
        List<string> names = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (ChartPoint p in Points)
        {
            if (p.Series is { Length: > 0 } s && seen.Add(s))
            {
                names.Add(s);
            }
        }

        return names;
    }

    // The series actually drawn (a legend click can hide one), in the same stable order.
    private IReadOnlyList<string> VisibleSeriesNames() =>
        AllSeriesNames().Where(n => !hiddenSeries.Contains(n)).ToList();

    private double Value(string series, string category)
    {
        foreach (ChartPoint p in Points)
        {
            if (p.Series == series && p.Category == category)
            {
                return p.Y;
            }
        }

        return 0;
    }

    private string ColorOf(int seriesIndex, string series)
    {
        foreach (ChartPoint p in Points)
        {
            if (p.Series == series && p.Color is not null)
            {
                return p.Color;
            }
        }

        return Palette[seriesIndex % Palette.Length];
    }

    protected override void OnParametersSet() => selection.ClampTo(Categories.Count * VisibleSeriesNames().Count);

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart dx-stacked-chart {Class}".TrimEnd());

        IReadOnlyList<string> all = AllSeriesNames();
        IReadOnlyList<string> visible = VisibleSeriesNames();

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        tip.Target(builder, 5, this, () => RendererInfo, InTooltip, ShowTooltips, Categories.Count * visible.Count, PointId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null);
        builder.AddAttribute(12, "aria-label", Percent
            ? S["PercentStackedBarChartLabel", "100% stacked bar chart, {0} series across {1} categories", visible.Count, Categories.Count]
            : Stacked
            ? S["StackedBarChartLabel", "Stacked bar chart, {0} series across {1} categories", visible.Count, Categories.Count]
            : S["GroupedBarChartLabel", "Grouped bar chart, {0} series across {1} categories", visible.Count, Categories.Count]);

        if (Categories.Count > 0 && visible.Count > 0)
        {
            BuildBars(builder, visible);
        }

        builder.CloseElement();

        BuildLegend(builder, all);
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, ChartSeries.NameOf(Points));

        builder.CloseElement();
    }

    private void BuildBars(RenderTreeBuilder builder, IReadOnlyList<string> names)
    {
        double axis = Height - 20;
        double start = Percent ? PercentGutter : 0;
        bool values = ShowValues && !Percent;
        double plot = axis - (values ? 16 : 14);   // room above the highest bar for its value
        double max = Percent ? 1 : Math.Max(1e-9, Maximum(names));
        double slot = (Width - start) / Categories.Count;
        double barArea = Math.Max(1, slot - Gap);

        if (Percent)
        {
            PercentAxis(builder, start, axis);
        }

        List<(double X, double Y, string Text)> printed = [];   // after the bars, so none covers a value
        for (int c = 0; c < Categories.Count; c++)
        {
            double slotX = start + (c * slot) + (Gap / 2);
            string category = Categories[c];

            if (Stacked || Percent)
            {
                // ponytail: shares assume no negative value, as the stack always has; stack losses below zero to show one.
                double total = names.Sum(n => Value(n, category));
                double y = axis;
                double top = axis;
                for (int s = 0; s < names.Count; s++)
                {
                    double value = Value(names[s], category);
                    double shown = !Percent ? value : total == 0 ? 0 : value / total;
                    double h = shown / max * plot;
                    y -= h;
                    top = Math.Min(top, y);
                    int index = (c * names.Count) + s;
                    // Named, a share follows the value it is of ("Sales: 10 (25.0%)"), as the pie's does.
                    string share = shown.ToString("P1", Culture ?? CultureInfo.CurrentCulture);
                    string label = ChartSeries.Label(S, FieldNames, (ChartField.Series, names[s]), (ChartField.Category, category),
                        (ChartField.Y, !Percent ? Num(value) : FieldNames is null ? share : $"{Num(value)} ({share})"));
                    Rect(builder, index, slotX, y, barArea, h, ColorOf(s, names[s]), label, KeyOf(names[s], category), names[s], category);
                }

                if (values)
                {
                    printed.Add((slotX + (barArea / 2), top - 4, Num(total)));
                }
            }
            else
            {
                double subWidth = barArea / names.Count;
                for (int s = 0; s < names.Count; s++)
                {
                    double h = Value(names[s], category) / max * plot;
                    int index = (c * names.Count) + s;
                    string value = Num(Value(names[s], category));
                    string label = ChartSeries.Label(S, FieldNames, (ChartField.Series, names[s]), (ChartField.Category, category), (ChartField.Y, value));
                    Rect(builder, index, slotX + (s * subWidth), axis - h, Math.Max(1, subWidth - 1), h,
                        ColorOf(s, names[s]), label, KeyOf(names[s], category), names[s], category);
                    if (values)
                    {
                        printed.Add((slotX + ((s + 0.5) * subWidth), axis - Math.Max(0, h) - 4, value));
                    }
                }
            }

            Text(builder, slotX + (barArea / 2), Height - 6, "dx-bar-label", category);
        }

        foreach ((double x, double y, string text) in printed)
        {
            // A value that might run past the svg's edge is anchored to it instead, whatever the font's width
            // (.dx-bar-value is always LTR, so start is the left). ponytail: 8.4 px a character is wider than
            // any common sans at 11px semibold; measure the text if one is wider still.
            double half = text.Length * 4.2;
            string anchor = x - half < 0 ? "start" : x + half > Width ? "end" : "middle";
            Text(builder, anchor == "start" ? 3 : anchor == "end" ? Width - 3 : x, y, "dx-bar-value", text, anchor);
        }
    }

    private double Maximum(IReadOnlyList<string> names)
    {
        double max = 0;
        for (int c = 0; c < Categories.Count; c++)
        {
            string category = Categories[c];
            if (Stacked)
            {
                double sum = 0;
                for (int s = 0; s < names.Count; s++)
                {
                    sum += Value(names[s], category);
                }

                max = Math.Max(max, sum);
            }
            else
            {
                for (int s = 0; s < names.Count; s++)
                {
                    max = Math.Max(max, Value(names[s], category));
                }
            }
        }

        return max;
    }

    private void Rect(
        RenderTreeBuilder builder, int index, double x, double y, double w, double h, string fill, string label,
        string? key, string series, string category)
    {
        builder.OpenElement(10, "rect");
        builder.SetKey(index);
        builder.AddAttribute(11, "class", "dx-bar-rect dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, key, series) + tip.State(index));
        builder.AddAttribute(12, "x", F(x));
        builder.AddAttribute(13, "y", F(y));
        builder.AddAttribute(14, "width", F(Math.Max(0, w)));
        builder.AddAttribute(15, "height", F(Math.Max(0, h)));
        builder.AddAttribute(16, "fill", fill);
        builder.AddAttribute(116, "style", $"animation-delay:{index * 18}ms");
        ChartPoint point = index == selection.TipIndex ? FindPoint(series, category) ?? new(Category: category, Series: series) : default;
        bool titled = tip.Point(builder, 117, this, index, PointId(index), point, label, TooltipTemplate is not null);
        if (tip.Selects)
        {
            ChartSeries.Pressed(builder, 218, Selected, key, series);
        }

        if (titled)
        {
            builder.OpenElement(122, "title");
            builder.AddContent(123, label);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    // The 0–100% axis: a gridline and a tick label every 25%, in the gutter before the bars.
    private void PercentAxis(RenderTreeBuilder builder, double start, double axis)
    {
        for (int t = 0; t <= 4; t++)
        {
            double y = axis - (t / 4.0 * (axis - 14));
            builder.OpenElement(60, "line");
            builder.AddAttribute(61, "class", "dx-combo-grid");
            builder.AddAttribute(62, "x1", F(start));
            builder.AddAttribute(63, "y1", F(y));
            builder.AddAttribute(64, "x2", Width);
            builder.AddAttribute(65, "y2", F(y));
            builder.CloseElement();

            builder.OpenElement(66, "text");
            builder.AddAttribute(67, "class", "dx-stacked-tick");
            builder.AddAttribute(68, "x", F(start - 6));
            builder.AddAttribute(69, "y", F(y + 4));
            builder.AddAttribute(70, "text-anchor", "end");
            builder.AddContent(71, (t / 4.0).ToString("P0", Culture ?? CultureInfo.CurrentCulture));
            builder.CloseElement();
        }
    }

    private static void Text(RenderTreeBuilder builder, double x, double y, string cssClass, string content, string anchor = "middle")
    {
        builder.OpenElement(25, "text");
        builder.AddAttribute(26, "class", cssClass);
        builder.AddAttribute(27, "x", F(x));
        builder.AddAttribute(28, "y", F(y));
        builder.AddAttribute(29, "text-anchor", anchor);
        builder.AddContent(30, content);
        builder.CloseElement();
    }

    private void BuildLegend(RenderTreeBuilder builder, IReadOnlyList<string> names)
    {
        builder.OpenElement(40, "ul");
        builder.AddAttribute(41, "class", "dx-pie-legend");
        for (int s = 0; s < names.Count; s++)
        {
            bool isHidden = hiddenSeries.Contains(names[s]);
            builder.OpenElement(42, "li");
            builder.SetKey(s);
            builder.AddAttribute(43, "class", isHidden ? "dx-pie-legend-item dx-pie-legend-hidden" : "dx-pie-legend-item");

            builder.OpenElement(44, "button");
            builder.AddAttribute(45, "type", "button");
            builder.AddAttribute(46, "class", "dx-pie-legend-btn");
            builder.AddAttribute(47, "aria-pressed", isHidden ? "false" : "true");
            ChartSeries.LegendButton(builder, 147, InTooltip is not null);
            string name = names[s];
            builder.AddAttribute(48, "onclick", EventCallback.Factory.Create(this, () => ToggleLegendAsync(name)));

            builder.OpenElement(49, "span");
            builder.AddAttribute(50, "class", "dx-pie-swatch");
            builder.AddAttribute(51, "style", $"background:{ColorOf(s, names[s])}");
            builder.AddAttribute(52, "aria-hidden", "true");
            builder.CloseElement();

            builder.AddContent(53, names[s]);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    // ---- Interaction ----

    private string PointId(int index) => $"{chartId}-p{index}";

    // Resolves a flat (category, series) index back to the ChartPoint it represents.
    private Task SelectAsync(int index, bool multi)
    {
        IReadOnlyList<string> names = VisibleSeriesNames();
        int c = index / names.Count;
        int s = index % names.Count;
        string category = Categories[c];
        string series = names[s];
        ChartPoint point = FindPoint(series, category) ?? new ChartPoint(Category: category, Y: 0, Series: series);
        return OnPointSelected.InvokeAsync(new ChartPointEventArgs(index, point) { MultiSelect = multi });
    }

    private Task HoverAsync(int index)
    {
        IReadOnlyList<string> names = VisibleSeriesNames();
        if (index < 0 || names.Count == 0)
        {
            return OnPointHovered.InvokeAsync(new ChartPointEventArgs(-1, default));
        }

        int c = index / names.Count;
        int s = index % names.Count;
        ChartPoint point = FindPoint(names[s], Categories[c]) ?? default;
        return OnPointHovered.InvokeAsync(new ChartPointEventArgs(index, point));
    }

    private string KeyOf(string series, string category) =>
        FindPoint(series, category) is { } p ? ChartSeries.Key(p) ?? category : category;

    private ChartPoint? FindPoint(string series, string category)
    {
        foreach (ChartPoint p in Points)
        {
            if (p.Series == series && p.Category == category)
            {
                return p;
            }
        }

        return null;
    }

    private Task ToggleLegendAsync(string series)
    {
        bool nowVisible = hiddenSeries.Contains(series);
        if (nowVisible)
        {
            hiddenSeries.Remove(series);
        }
        else
        {
            hiddenSeries.Add(series);
        }

        return OnLegendToggled.HasDelegate
            ? OnLegendToggled.InvokeAsync(new ChartLegendToggledEventArgs(series, nowVisible))
            : Task.CompletedTask;
    }
}
