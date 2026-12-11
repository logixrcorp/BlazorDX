using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// Series bookkeeping and the toggle legend shared by the multi-series bar, line and combo charts:
/// distinct <see cref="ChartPoint.Series"/> names and categories in first-seen order, a stable
/// colour and dash per series, and the legend <see cref="DxStackedBarChart"/> draws (one
/// <c>aria-pressed</c> button per series; a hidden one is struck through, not only dimmed), and the zero line.
/// Also every discrete-mark chart's highlight and selection state (<see cref="Emphasis"/>, <see cref="Pressed"/>,
/// <see cref="Announce"/>).
/// </summary>
internal static class ChartSeries
{
    public static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    // A line's dash pattern, by series index: lines tell apart by more than their colour (WCAG 1.4.1).
    private static readonly string[] Dashes = ["", "6 3", "2 3", "8 3 2 3"];

    public static List<string> Names(IReadOnlyList<ChartPoint> points) =>
        Distinct(points.Select(p => p.Series));

    public static List<string> Categories(IReadOnlyList<ChartPoint> points) =>
        Distinct(points.Select(p => p.Category));

    /// <summary>The first point carrying an explicit colour for the series, else the palette colour of
    /// its index among every series (so hiding one never recolours the rest).</summary>
    public static string Color(IReadOnlyList<ChartPoint> points, IReadOnlyList<string> names, string series)
    {
        foreach (ChartPoint p in points)
        {
            if (p.Series == series && p.Color is not null)
            {
                return p.Color;
            }
        }

        int index = 0;
        while (index < names.Count && names[index] != series)
        {
            index++;
        }

        return Palette[index % Palette.Length];
    }

    public static string Dash(int seriesIndex) => Dashes[seriesIndex % Dashes.Length];

    /// <summary>The zero line a bar or combo chart draws over its bars when a negative value puts zero inside the plot.</summary>
    public static void ZeroLine(RenderTreeBuilder builder, double x1, double y1, double x2, double y2)
    {
        builder.OpenElement(890, "line");
        builder.AddAttribute(891, "class", "dx-chart-zero");
        builder.AddAttribute(892, "x1", F(x1));
        builder.AddAttribute(893, "y1", F(y1));
        builder.AddAttribute(894, "x2", F(x2));
        builder.AddAttribute(895, "y2", F(y2));
        builder.CloseElement();
    }

    /// <summary>The index into <paramref name="points"/> of the first point per (series, category).</summary>
    public static Dictionary<(string Series, string Category), int> Index(IReadOnlyList<ChartPoint> points)
    {
        Dictionary<(string, string), int> index = [];
        for (int i = 0; i < points.Count; i++)
        {
            if (points[i] is { Series.Length: > 0, Category: not null } p)
            {
                index.TryAdd((p.Series, p.Category), i);
            }
        }

        return index;
    }

    /// <summary>
    /// A <c>ul</c> of toggle buttons. <paramref name="dash"/> per entry: <c>null</c> draws a square
    /// swatch (a bar series), a pattern draws a short line in it (a line series). In a tooltip
    /// (<paramref name="inTooltip"/>) the buttons are no tab stop (<see cref="LegendButton"/>) and take no press (dx-chart.css).
    /// </summary>
    public static void RenderLegend(
        RenderTreeBuilder builder, object receiver, IReadOnlyList<(string Key, string Label, string Color, string? Dash)> entries,
        IReadOnlySet<string> hidden, Func<string, Task> toggle, bool inTooltip = false)
    {
        builder.OpenElement(900, "ul");
        builder.AddAttribute(901, "class", "dx-pie-legend dx-series-legend");
        foreach ((string key, string label, string color, string? dash) in entries)
        {
            bool isHidden = hidden.Contains(key);
            builder.OpenElement(902, "li");
            builder.SetKey(key);
            builder.AddAttribute(903, "class", isHidden ? "dx-pie-legend-item dx-pie-legend-hidden" : "dx-pie-legend-item");

            builder.OpenElement(904, "button");
            builder.AddAttribute(905, "type", "button");
            builder.AddAttribute(906, "class", "dx-pie-legend-btn");
            builder.AddAttribute(907, "aria-pressed", isHidden ? "false" : "true");
            builder.AddAttribute(908, "onclick", EventCallback.Factory.Create(receiver, () => toggle(key)));
            LegendButton(builder, 926, inTooltip);

            if (dash is null)
            {
                builder.OpenElement(909, "span");
                builder.AddAttribute(910, "class", "dx-pie-swatch");
                builder.AddAttribute(911, "style", $"background:{color}");
                builder.AddAttribute(912, "aria-hidden", "true");
                builder.CloseElement();
            }
            else
            {
                builder.OpenElement(913, "svg");
                builder.AddAttribute(914, "class", "dx-series-swatch-line");
                builder.AddAttribute(915, "viewBox", "0 0 24 12");
                builder.AddAttribute(916, "aria-hidden", "true");
                builder.OpenElement(917, "line");
                builder.AddAttribute(918, "x1", "1");
                builder.AddAttribute(919, "y1", "6");
                builder.AddAttribute(920, "x2", "23");
                builder.AddAttribute(921, "y2", "6");
                builder.AddAttribute(922, "stroke", color);
                builder.AddAttribute(923, "stroke-width", "2.5");
                if (dash.Length > 0)
                {
                    builder.AddAttribute(924, "stroke-dasharray", dash);
                }

                builder.CloseElement();
                builder.CloseElement();
            }

            builder.AddContent(925, label);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    /// <summary>
    /// A legend button inside another chart's tooltip: <c>tabindex="-1"</c>, since the panel never takes
    /// focus (WCAG 2.4.3); Tab from the chart would land in it, and the chart's blur then removes it.
    /// dx-chart.css lets it take no press either, which would move focus into the panel the same way.
    /// </summary>
    public static void LegendButton(RenderTreeBuilder builder, int sequence, bool inTooltip)
    {
        if (inTooltip)
        {
            builder.AddAttribute(sequence, "tabindex", "-1");
        }
    }

    /// <summary>
    /// A chart's selection of the app's own record, <paramref name="item"/> of a mark: the callback that passes the record
    /// alone, then <c>OnSelected</c>, which also says whether Ctrl was held. Null where neither is wired, so the marks are
    /// no buttons.
    /// </summary>
    public static Func<int, bool, Task>? Select<T>(EventCallback<T> plain, EventCallback<ChartItemEventArgs<T>> onSelected, Func<int, T> item) =>
        plain.HasDelegate || onSelected.HasDelegate
            ? async (i, multi) =>
            {
                T chosen = item(i);
                await plain.InvokeAsync(chosen);
                await onSelected.InvokeAsync(new ChartItemEventArgs<T>(chosen) { MultiSelect = multi });
            }
            : null;

    /// <summary>Flips <paramref name="key"/>'s membership of <paramref name="hidden"/> and raises the callback.</summary>
    public static Task ToggleAsync(
        HashSet<string> hidden, string key, EventCallback<ChartLegendToggledEventArgs> callback)
    {
        bool nowVisible = !hidden.Add(key);
        if (nowVisible)
        {
            hidden.Remove(key);
        }

        return callback.HasDelegate
            ? callback.InvokeAsync(new ChartLegendToggledEventArgs(key, nowVisible))
            : Task.CompletedTask;
    }

    /// <summary>
    /// The key a chart's <c>Highlight</c> and <c>Selected</c> sets name a point by, as
    /// <see cref="FilterState.Toggle(string, ChartPointEventArgs)"/> does: its string
    /// <see cref="ChartPoint.Tag"/>, else its <see cref="ChartPoint.Category"/>.
    /// </summary>
    public static string? Key(ChartPoint p) => p.Tag as string ?? p.Category;

    /// <summary>Whether <paramref name="set"/> holds any of <paramref name="keys"/>; false for no set.</summary>
    public static bool Holds(IReadOnlySet<string>? set, params ReadOnlySpan<string?> keys)
    {
        foreach (string? key in keys)
        {
            if (key is not null && set?.Contains(key) == true)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A mark's class suffix: <c>" dx-chart-hl"</c> (outlined) when the selection or the highlight
    /// holds one of its keys, <c>" dx-chart-dim"</c> (faded) when a highlight leaves it out, and
    /// nothing while the host passes neither, so a chart's markup is unchanged until it does.
    /// </summary>
    public static string Emphasis(IReadOnlySet<string>? highlight, IReadOnlySet<string>? selected, params ReadOnlySpan<string?> keys) =>
        Holds(selected, keys) || Holds(highlight, keys) ? " dx-chart-hl" : highlight is null ? string.Empty : " dx-chart-dim";

    /// <summary>A faded flow or ribbon (no outline: its width is its value) when a highlight leaves out both its ends.</summary>
    public static string Dim(IReadOnlySet<string>? highlight, params ReadOnlySpan<string?> keys) =>
        highlight is null || Holds(highlight, keys) ? string.Empty : " dx-chart-dim";

    /// <summary><c>aria-pressed</c> on a <c>role="button"</c> mark, once the host passes a selection.</summary>
    public static void Pressed(RenderTreeBuilder builder, int sequence, IReadOnlySet<string>? selected, params ReadOnlySpan<string?> keys)
    {
        if (selected is not null)
        {
            builder.AddAttribute(sequence, "aria-pressed", Holds(selected, keys) ? "true" : "false");
        }
    }

    /// <summary>
    /// The polite status naming the selection and the highlight, once the host passes either
    /// (<see cref="ChartSelectionStatus"/>), by the names their marks show: <paramref name="nameOf"/>
    /// gives a key's name, or null where the key is one. A highlighted key the selection holds is
    /// named once, as selected, so the status says which marks are outlined and, by omission, faded.
    /// </summary>
    public static void Announce(
        RenderTreeBuilder builder, int sequence, IReadOnlySet<string>? selected, IReadOnlySet<string>? highlight, Func<string, string?>? nameOf = null)
    {
        if (selected is null && highlight is null)
        {
            return;
        }

        List<string> NamesOf(IEnumerable<string> keys) => Distinct(keys.Select(k => nameOf?.Invoke(k) ?? k));
        List<string>? highlighted = highlight is null ? null : NamesOf(highlight.Where(k => !Holds(selected, k)));
        builder.OpenComponent<ChartSelectionStatus>(sequence);
        builder.AddComponentParameter(sequence + 1, nameof(ChartSelectionStatus.Selected), selected is null ? null : NamesOf(selected));
        builder.AddComponentParameter(sequence + 2, nameof(ChartSelectionStatus.Highlighted), highlighted is { Count: 0 } && highlight!.Count > 0 ? null : highlighted);
        builder.CloseComponent();
    }

    /// <summary>
    /// A <see cref="Key"/>'s name for <see cref="Announce"/>: the <see cref="ChartPoint.Category"/> of the
    /// point whose string <see cref="ChartPoint.Tag"/> it is (a bar labelled "North (42%)" keyed "r-01").
    /// </summary>
    // ponytail: scans the points once per selected key; index the Tags if selections grow to thousands.
    public static Func<string, string?> NameOf(IReadOnlyList<ChartPoint> points) =>
        key => points.FirstOrDefault(p => p.Tag as string == key).Category;

    /// <summary>
    /// A value as a mark's label and default tooltip read it, in the reader's culture ("3,450.5",
    /// "3.450,5"), as <c>Percent</c> and the map's values are; never <c>F</c>, the invariant coordinate format.
    /// </summary>
    public static string Num(double v) => Num(v, null, null);

    /// <summary>
    /// A value in a chart's <c>ValueFormat</c> and <c>Culture</c>: a null or blank <paramref name="format"/> is
    /// <c>#,0.##</c>, a null <paramref name="culture"/> the current culture.
    /// </summary>
    public static string Num(double v, string? format, CultureInfo? culture) =>
        v.ToString(string.IsNullOrWhiteSpace(format) ? "#,0.##" : format, culture ?? CultureInfo.CurrentCulture);

    /// <summary>A number standing in for a category's name (an unlabelled line or area point's X): the culture's decimal separator, no grouping, so a year reads "2020".</summary>
    public static string Name(double v) => v.ToString("0.##", CultureInfo.CurrentCulture);

    /// <summary>An (x, y) pair, split by the culture's list separator: "(4.5, 820)", "(4,5; 820)".</summary>
    public static string Pair(double x, double y) => Pair(x, y, null, null);

    /// <summary>An (x, y) pair with y in <paramref name="yFormat"/> (see <see cref="Num(double, string?, CultureInfo?)"/>), x in <c>#,0.##</c>, both in <paramref name="culture"/>.</summary>
    public static string Pair(double x, double y, string? yFormat, CultureInfo? culture) =>
        $"({Num(x, null, culture)}{(culture ?? CultureInfo.CurrentCulture).TextInfo.ListSeparator} {Num(y, yFormat, culture)})";

    /// <summary>
    /// A mark's label, which its name, title and default tooltip show: the values of the fields it uses, its measure
    /// last, a null value being a field it does not use (no series). Without <paramref name="names"/> it reads
    /// "S1, East: 10" as before; with a chart's <c>FieldNames</c> each value follows its field's name, as in Power BI's
    /// default tooltip ("Product: S1, Region: East, Sales: 10"), a field the map leaves out shows its value alone, and an
    /// empty value is left out, as a null one is (a point with no category reads "Sales: 10", not "Region: , Sales: 10").
    /// A mark with one field and no measure (a network node: its name) reads as that value alone. A name and its value
    /// are joined as the reader's language writes it (<see cref="Named"/>: French spaces the colon).
    /// </summary>
    public static string Label(
        DxStrings<DxChartResources> s, IReadOnlyDictionary<ChartField, string>? names, params ReadOnlySpan<(ChartField Field, string? Value)> fields)
    {
        List<string> parts = [];
        foreach ((ChartField field, string? value) in fields)
        {
            if (value is not null && (names is null || value.Length > 0))
            {
                parts.Add(names is not null && names.TryGetValue(field, out string? name) ? Named(s, name, value) : value);
            }
        }

        return names is null && parts.Count > 1 ? $"{string.Join(", ", parts[..^1])}: {parts[^1]}" : string.Join(", ", parts);
    }

    // S, as a chart names its own: LocalizedStringConsistencyTests reads S["Key", "English"] call sites.
    /// <summary>A field's name and its value, "Sales: 10", or "Ventes : 10" in French.</summary>
    public static string Named(DxStrings<DxChartResources> S, string name, string value) => S["ChartFieldValue", "{0}: {1}", name, value];

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    private static List<string> Distinct(IEnumerable<string?> values)
    {
        List<string> names = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (string? v in values)
        {
            if (v is { Length: > 0 } && seen.Add(v))
            {
                names.Add(v);
            }
        }

        return names;
    }
}

/// <summary>
/// A chart's visually hidden <c>role="status"</c>: "Selected: North, South" or "Nothing selected",
/// then "Highlighted: Widgets, Gadgets" (or "Nothing highlighted") while a highlight fades marks. A
/// live region speaks when its text changes, so a screen reader hears a selection or highlight made
/// by this chart, another visual or a filter chip, and nothing on load.
/// </summary>
internal sealed class ChartSelectionStatus : ComponentBase
{
    /// <summary>The selected marks' names; null without a selection.</summary>
    [Parameter] public IReadOnlyList<string>? Selected { get; set; }

    /// <summary>The highlighted marks' names the selection does not name; null to say nothing of it.</summary>
    [Parameter] public IReadOnlyList<string>? Highlighted { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        string?[] parts =
        [
            Selected is null ? null : Selected.Count == 0
                ? S["NothingSelected", "Nothing selected"]
                : S["SelectedMarks", "Selected: {0}", string.Join(", ", Selected)],
            Highlighted is null ? null : Highlighted.Count == 0
                ? S["NothingHighlighted", "Nothing highlighted"]
                : S["HighlightedMarks", "Highlighted: {0}", string.Join(", ", Highlighted)],
        ];
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "dx-chart-sr");
        builder.AddAttribute(2, "role", "status");
        builder.AddAttribute(3, "aria-live", "polite");
        builder.AddContent(4, string.Join(". ", parts.OfType<string>()));
        builder.CloseElement();
    }
}
