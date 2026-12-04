using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// A categorical bar chart rendered as scaled SVG rectangles with value and
/// category labels. Vertical columns by default; set <see cref="Horizontal"/> for
/// a horizontal bar chart. Styling is token-driven (see dx-chart.css).
/// </summary>
/// <remarks>
/// Selection is a progressive enhancement: wiring <see cref="OnPointSelected"/> and/or
/// <see cref="OnPointHovered"/> turns the chart into a keyboard-navigable widget
/// (<c>role="application"</c>, roving <c>aria-activedescendant</c>, arrow/Home/End, Enter/Space to
/// select) — mirroring the DataGrid/Scheduler/Calendar active-cell pattern via
/// <see cref="ChartSelectionPrimitive"/>. With neither wired, the chart stays exactly the
/// pre-existing decorative <c>role="img"</c> with no behavior change.
/// <para>
/// Two or more distinct <see cref="ChartPoint.Series"/> names draw clustered bars: one band per
/// <see cref="ChartPoint.Category"/> (first-seen order), the series side by side inside it in
/// legend order, and a legend that hides or restores a series and raises
/// <see cref="OnLegendToggled"/>, as <see cref="DxStackedBarChart"/>'s does. One series (or none)
/// renders exactly as before.
/// </para>
/// <para>
/// A negative value grows its bar down (leftward when <see cref="Horizontal"/>) from a zero line,
/// with room left for its value label; with no negative value there is no zero line and the
/// layout is unchanged.
/// </para>
/// </remarks>
public sealed class DxBarChart : ComponentBase
{
    private const double Gap = 8;

    private readonly ChartSelectionPrimitive selection = new();
    private readonly string chartId = $"dx-bar-{Guid.NewGuid():N}";
    private readonly HashSet<string> hiddenSeries = new(StringComparer.Ordinal);

    private List<string> names = [];
    private List<string> categories = [];
    private Dictionary<(string Series, string Category), int> lookup = [];

    // Points indices in draw (and keyboard) order: Points itself for one series; category-major,
    // visible-series-minor for several, skipping a series with no point in a category.
    private int[] marks = [];

    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    [Parameter] public bool Horizontal { get; set; }

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 240;

    /// <summary>
    /// The value scale's lower end; unset, the lowest value. The scale always holds zero, so only a
    /// negative <c>Min</c> moves it. With <see cref="Max"/> it lets several charts share one scale
    /// (<see cref="DxSmallMultiples{TRow}"/>); a value beyond them runs off the plot.
    /// </summary>
    [Parameter] public double? Min { get; set; }

    /// <summary>The value scale's upper end; unset, the highest value. See <see cref="Min"/>.</summary>
    [Parameter] public double? Max { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>Fill each bar with a top-to-bottom fade of its own color instead of a flat fill.</summary>
    [Parameter] public bool Gradient { get; set; }

    /// <summary>Raised on click or Enter/Space when a bar is the active (keyboard-focused) point.</summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    /// <summary>Raised when the pointer enters/leaves a bar (leaving reports index -1).</summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    /// <summary>Raised when a legend entry hides or restores a series (two or more series only).</summary>
    [Parameter] public EventCallback<ChartLegendToggledEventArgs> OnLegendToggled { get; set; }

    /// <summary>
    /// The marks to highlight (Power BI's cross-highlight): every other mark fades, and these are
    /// outlined, so the two read apart by more than colour. A mark matches when the set holds its
    /// point's string <see cref="ChartPoint.Tag"/>, else its <see cref="ChartPoint.Category"/>, or its
    /// <see cref="ChartPoint.Series"/>. Null (the default) changes nothing. Inside a
    /// <see cref="DxFilterScope"/>, <see cref="FilterState.Highlight{T}"/> computes it.
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>
    /// The selected marks, by the same keys as <see cref="Highlight"/>: outlined, with
    /// <c>aria-pressed="true"</c> on an interactive chart's marks (<c>"false"</c> on the rest), and a
    /// polite status that names the selection when it changes. Null (the default) renders no
    /// selection state; a chart that filters a <see cref="FilterState"/> field passes
    /// <see cref="FilterState.Values"/> of it.
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a mark, over its point (whose <see cref="ChartPoint.Tag"/> can carry
    /// your own record): any markup or component, a small chart included (Power BI's report-page
    /// tooltip). A tooltip opens when the pointer is on a mark or the arrow keys make one active, stays
    /// while the pointer is on it, closes on Escape, and never takes focus. Unset, an interactive chart's
    /// tooltip shows the mark's label. A template makes the chart interactive (focusable, the arrow keys
    /// move between marks) even with no callback wired.
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly ChartTip<ChartPoint> tip;

    public DxBarChart() => tip = new(selection, $"{chartId}-tip");

    private bool Interactive => OnPointSelected.HasDelegate || OnPointHovered.HasDelegate || TooltipTemplate is not null;

    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    private bool Multi => names.Count > 1;

    protected override void OnParametersSet()
    {
        names = ChartSeries.Names(Points);
        categories = ChartSeries.Categories(Points);
        lookup = ChartSeries.Index(Points);
        Layout();
    }

    private List<string> Visible() => names.Where(n => !hiddenSeries.Contains(n)).ToList();

    private void Layout()
    {
        if (!Multi)
        {
            marks = [.. Enumerable.Range(0, Points.Count)];
        }
        else
        {
            List<string> visible = Visible();
            List<int> order = [];
            foreach (string category in categories)
            {
                foreach (string series in visible)
                {
                    if (lookup.TryGetValue((series, category), out int i))
                    {
                        order.Add(i);
                    }
                }
            }

            marks = [.. order];
        }

        selection.ClampTo(marks.Length);
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        bool interactive = Interactive;

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        builder.AddAttribute(5, "role", interactive ? "application" : "img");
        builder.AddAttribute(6, "aria-label", Multi
            ? S["GroupedBarChartLabel", "Grouped bar chart, {0} series across {1} categories", Visible().Count, categories.Count]
            : S["BarChartLabel", "Bar chart with {0} categories", Points.Count]);

        if (interactive)
        {
            builder.AddAttribute(7, "tabindex", "0");
            if (selection.HasActive)
            {
                builder.AddAttribute(8, "aria-activedescendant", PointId(selection.ActiveIndex));
            }

            builder.AddAttribute(9, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnKeyDownAsync));
            builder.AddAttribute(10, "data-dx-nav-keys", string.Empty);
            tip.Focus(builder, 11, this);
        }

        if (Gradient)
        {
            IEnumerable<string> colors = Multi
                ? Visible().Select(n => ChartSeries.Color(Points, names, n))
                : Points.Select((p, i) => p.Color ?? Palette[i % Palette.Length]);
            ChartGradients.RenderDefs(builder, 15, chartId, colors);
        }

        // The value domain [lo, lo + span] holds zero; with no negative value lo is 0 and span the max.
        // Min and Max, when set, stand in for the data's own extremes.
        double lo = Math.Min(0, Min ?? (marks.Length == 0 ? 0 : marks.Min(i => Points[i].Y)));
        double span = Math.Max(1e-9, Max ?? (marks.Length == 0 ? 1 : marks.Max(i => Points[i].Y))) - lo;
        if (Multi)
        {
            BuildClustered(builder, lo, span, interactive);
        }
        else if (Horizontal)
        {
            BuildHorizontal(builder, lo, span, interactive);
        }
        else
        {
            BuildVertical(builder, lo, span, interactive);
        }

        builder.CloseElement();

        if (Multi)
        {
            ChartSeries.RenderLegend(builder, this,
                [.. names.Select(n => (n, n, ChartSeries.Color(Points, names, n), (string?)null))], hiddenSeries, ToggleAsync, InTooltip is not null);
        }

        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, ChartSeries.NameOf(Points));

        builder.CloseElement();
    }

    // One band per category, the visible series side by side inside it, in Layout()'s order.
    private void BuildClustered(RenderTreeBuilder builder, double lo, double span, bool interactive)
    {
        const double labelW = 96;
        List<string> visible = Visible();
        double axis = Height - 22;
        double len = Horizontal ? Width - labelW - 40 : axis - 16;
        double zero = Horizontal ? labelW + (-lo / span * len) : axis - (-lo / span * len);
        double slot = (Horizontal ? Height : Width) / (double)Math.Max(1, categories.Count);
        double band = Math.Max(1, slot - Gap);
        double sub = band / Math.Max(1, visible.Count);
        string[] colors = [.. visible.Select(n => ChartSeries.Color(Points, names, n))];
        int m = 0;

        for (int c = 0; c < categories.Count; c++)
        {
            double start = (c * slot) + (Gap / 2);
            for (int s = 0; s < visible.Count; s++)
            {
                if (!lookup.TryGetValue((visible[s], categories[c]), out int i))
                {
                    continue;
                }

                double y = Points[i].Y;
                string fill = Gradient ? ChartGradients.Url(chartId, colors[s]) : colors[s];
                string title = $"{visible[s]}, {categories[c]}: {ChartSeries.Num(y)}";
                double pos = start + (s * sub);
                double thick = Math.Max(1, sub - 1);
                double size = Math.Abs(y) / span * len;
                if (Horizontal)
                {
                    Rect(builder, m++, y < 0 ? zero - size : zero, pos, size, thick, fill, title, interactive);
                }
                else
                {
                    Rect(builder, m++, pos, y < 0 ? zero : zero - size, thick, size, fill, title, interactive);
                }
            }

            if (Horizontal)
            {
                Text(builder, labelW - 6, start + (band / 2) + 4, "dx-bar-label", categories[c], "end");
            }
            else
            {
                Text(builder, start + (band / 2), Height - 6, "dx-bar-label", categories[c], "middle");
            }
        }

        if (lo < 0)
        {
            ChartSeries.ZeroLine(builder, Horizontal ? zero : 0, Horizontal ? 0 : zero, Horizontal ? zero : Width, Horizontal ? Height : zero);
        }
    }

    private void BuildVertical(RenderTreeBuilder builder, double lo, double span, bool interactive)
    {
        double axis = Height - 22 - (lo < 0 ? 16 : 0);   // leave room for category labels, and a negative bar's value
        double zero = axis - (-lo / span * (axis - 16));
        double slot = (double)Width / Math.Max(1, Points.Count);
        double barWidth = Math.Max(1, slot - Gap);

        for (int i = 0; i < Points.Count; i++)
        {
            ChartPoint bar = Points[i];
            double h = Math.Abs(bar.Y) / span * (axis - 16);
            double x = (i * slot) + (Gap / 2);
            double y = bar.Y < 0 ? zero : zero - h;
            string color = bar.Color ?? Palette[i % Palette.Length];
            string label = bar.Category ?? string.Empty;
            string fill = Gradient ? ChartGradients.Url(chartId, color) : color;

            Rect(builder, i, x, y, barWidth, h, fill, $"{label}: {ChartSeries.Num(bar.Y)}", interactive);
            Text(builder, x + (barWidth / 2), bar.Y < 0 ? y + h + 12 : y - 4, "dx-bar-value", ChartSeries.Num(bar.Y), "middle");
            Text(builder, x + (barWidth / 2), Height - 6, "dx-bar-label", label, "middle");
        }

        if (lo < 0)
        {
            ChartSeries.ZeroLine(builder, 0, zero, Width, zero);
        }
    }

    private void BuildHorizontal(RenderTreeBuilder builder, double lo, double span, bool interactive)
    {
        double labelW = 96;
        double pad = lo < 0 ? 40 : 0;   // room for a negative bar's value before it
        double len = Width - labelW - 40 - pad;
        double zero = labelW + pad + (-lo / span * len);
        double slot = (double)Height / Math.Max(1, Points.Count);
        double barHeight = Math.Max(1, slot - Gap);

        for (int i = 0; i < Points.Count; i++)
        {
            ChartPoint bar = Points[i];
            double w = Math.Abs(bar.Y) / span * len;
            double y = (i * slot) + (Gap / 2);
            string color = bar.Color ?? Palette[i % Palette.Length];
            string label = bar.Category ?? string.Empty;
            string fill = Gradient ? ChartGradients.Url(chartId, color) : color;
            bool negative = bar.Y < 0;

            Text(builder, labelW - 6, y + (barHeight / 2) + 4, "dx-bar-label", label, "end");
            Rect(builder, i, negative ? zero - w : zero, y, w, barHeight, fill, $"{label}: {ChartSeries.Num(bar.Y)}", interactive);
            Text(builder, negative ? zero - w - 4 : zero + w + 4, y + (barHeight / 2) + 4, "dx-bar-value", ChartSeries.Num(bar.Y), negative ? "end" : "start");
        }

        if (lo < 0)
        {
            ChartSeries.ZeroLine(builder, zero, 0, zero, Height);
        }
    }

    private void Rect(
        RenderTreeBuilder builder, int index, double x, double y, double w, double h, string fill, string title,
        bool interactive)
    {
        ChartPoint point = Points[marks[index]];
        bool titled = true;
        string css = "dx-bar-rect dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, ChartSeries.Key(point), point.Series);
        if (interactive && selection.IsActive(index))
        {
            css += " dx-chart-mark-active";
        }

        if (interactive && selection.IsHovered(index))
        {
            css += " dx-chart-mark-hovered";
        }

        builder.OpenElement(30, "rect");
        builder.SetKey(index);
        builder.AddAttribute(31, "class", css);
        builder.AddAttribute(32, "x", F(x));
        builder.AddAttribute(33, "y", F(y));
        builder.AddAttribute(34, "width", F(Math.Max(0, w)));
        builder.AddAttribute(35, "height", F(Math.Max(0, h)));
        builder.AddAttribute(36, "rx", "3");
        builder.AddAttribute(37, "fill", fill);
        builder.AddAttribute(137, "style", $"animation-delay:{index * 22}ms");

        if (interactive)
        {
            int captured = index;
            builder.AddAttribute(38, "id", PointId(index));
            builder.AddAttribute(138, "role", "button");
            builder.AddAttribute(39, "aria-label", title);
            ChartSeries.Pressed(builder, 139, Selected, ChartSeries.Key(point), point.Series);
            builder.AddAttribute(40, "onclick", EventCallback.Factory.Create(this, () => SelectAsync(captured)));
            builder.AddAttribute(41, "onmouseover", EventCallback.Factory.Create(this, () => HoverAsync(captured)));
            builder.AddAttribute(42, "onmouseout", EventCallback.Factory.Create(this, () => HoverAsync(-1)));
            titled = tip.Mark(builder, 142, index, point, title, TooltipTemplate is not null);
        }

        if (titled)
        {
            builder.OpenElement(43, "title");
            builder.AddContent(44, title);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static void Text(
        RenderTreeBuilder builder, double x, double y, string cssClass, string content, string anchor)
    {
        builder.OpenElement(50, "text");
        builder.AddAttribute(51, "class", cssClass);
        builder.AddAttribute(52, "x", F(x));
        builder.AddAttribute(53, "y", F(y));
        builder.AddAttribute(54, "text-anchor", anchor);
        builder.AddContent(55, content);
        builder.CloseElement();
    }

    // ---- Interaction ----

    private string PointId(int index) => $"{chartId}-p{index}";

    private async Task OnKeyDownAsync(KeyboardEventArgs args)
    {
        if (tip.Escape(args) || selection.MoveActive(args.Key, marks.Length))
        {
            StateHasChanged();
            return;
        }

        if ((args.Key is "Enter" or " ") && selection.HasActive)
        {
            await SelectAsync(selection.ActiveIndex);
        }
    }

    // index is a draw-order position; the event reports the Points index it stands for.
    private Task SelectAsync(int index)
    {
        selection.SetActive(index, marks.Length);
        return OnPointSelected.HasDelegate
            ? OnPointSelected.InvokeAsync(new ChartPointEventArgs(marks[index], Points[marks[index]]))
            : Task.CompletedTask;
    }

    private Task HoverAsync(int index)
    {
        selection.SetHovered(index);
        bool valid = index >= 0 && index < marks.Length;
        return OnPointHovered.HasDelegate
            ? OnPointHovered.InvokeAsync(new ChartPointEventArgs(valid ? marks[index] : index, valid ? Points[marks[index]] : default))
            : Task.CompletedTask;
    }

    private Task ToggleAsync(string series)
    {
        Task raised = ChartSeries.ToggleAsync(hiddenSeries, series, OnLegendToggled);
        Layout();
        return raised;
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
