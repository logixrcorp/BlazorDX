using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>What a <see cref="DxSmallMultiples{TRow}"/> hands each multiple's chart.</summary>
/// <param name="Facet">The facet's value ("North"): the multiple's heading.</param>
/// <param name="Points">The facet's rows as points, in row order.</param>
/// <param name="Min">The lowest <see cref="ChartPoint.Y"/> across every facet: pass it to the chart's <c>Min</c>.</param>
/// <param name="Max">The highest <see cref="ChartPoint.Y"/> across every facet: pass it to the chart's <c>Max</c>.</param>
public readonly record struct SmallMultipleContext(string Facet, IReadOnlyList<ChartPoint> Points, double Min, double Max);

/// <summary>
/// Small multiples: one chart per facet (region, product, year), on one shared value scale so the
/// charts compare at a glance. It splits <see cref="Rows"/> by <see cref="Facet"/> in first-seen
/// order and renders <see cref="ChildContent"/> once per facet, under a heading with the facet's
/// value, in a responsive grid that fills a row before starting the next, so reading order, Tab
/// order and the layout agree (right to left under <c>dir="rtl"</c>). Each multiple is a group
/// named by its heading. The child gets the facet's points and the shared <c>Min</c> and
/// <c>Max</c>, which <see cref="DxBarChart"/> and <see cref="DxLineChart"/> take. Styling:
/// dx-small-multiples.css (column width <c>--dx-small-multiple-size</c>, 240px by default).
/// </summary>
/// <typeparam name="TRow">The row type.</typeparam>
public sealed class DxSmallMultiples<TRow> : ComponentBase
{
    private readonly string id = $"dx-sm-{Guid.NewGuid():N}";
    private List<(string Facet, IReadOnlyList<ChartPoint> Points)> facets = [];
    private double min;
    private double max;

    /// <summary>The rows; facets and each facet's points keep first-seen order, so pass them sorted.</summary>
    [Parameter, EditorRequired] public IEnumerable<TRow> Rows { get; set; } = [];

    /// <summary>A row's facet: the multiple it belongs to.</summary>
    [Parameter, EditorRequired] public Func<TRow, string> Facet { get; set; } = _ => string.Empty;

    /// <summary>A row as a chart point (usually <see cref="ChartPoint.Category"/> or <see cref="ChartPoint.X"/>, and <see cref="ChartPoint.Y"/>).</summary>
    [Parameter, EditorRequired] public Func<TRow, ChartPoint> Point { get; set; } = _ => default;

    /// <summary>One multiple's chart, given its facet, points and the shared scale.</summary>
    [Parameter] public RenderFragment<SmallMultipleContext>? ChildContent { get; set; }

    /// <summary>The level of each facet's heading, 3 (<c>h3</c>) by default; set it to follow the page's outline.</summary>
    [Parameter] public int HeadingLevel { get; set; } = 3;

    [Parameter] public string? Class { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxSmallMultiplesResources>? s;

    private DxStrings<DxSmallMultiplesResources> S => s ??= new(Services);

    protected override void OnParametersSet()
    {
        facets = [.. Rows.GroupBy(Facet, StringComparer.Ordinal)
            .Select(g => (g.Key, (IReadOnlyList<ChartPoint>)[.. g.Select(Point)]))];
        double[] ys = [.. facets.SelectMany(f => f.Points).Select(p => p.Y)];
        (min, max) = ys.Length == 0 ? (0, 0) : (ys.Min(), ys.Max());
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-small-multiples {Class}".TrimEnd());

        if (facets.Count > 0)
        {
            builder.OpenElement(2, "p");
            builder.AddAttribute(3, "class", "dx-small-multiples-note");
            builder.AddContent(4, S["SharedScale", "Every chart here shares one scale."]);
            builder.CloseElement();
        }

        builder.OpenElement(5, "div");
        builder.AddAttribute(6, "class", "dx-small-multiples-grid");
        string heading = $"h{Math.Clamp(HeadingLevel, 1, 6)}";
        for (int i = 0; i < facets.Count; i++)
        {
            (string facet, IReadOnlyList<ChartPoint> points) = facets[i];
            builder.OpenElement(7, "div");
            builder.SetKey(facet);
            builder.AddAttribute(8, "class", "dx-small-multiple");
            builder.AddAttribute(9, "role", "group");
            builder.AddAttribute(10, "aria-labelledby", $"{id}-{i}");

            builder.OpenElement(11, heading);
            builder.AddAttribute(12, "id", $"{id}-{i}");
            builder.AddAttribute(13, "class", "dx-small-multiple-title");
            builder.AddContent(14, facet);
            builder.CloseElement();

            builder.AddContent(15, ChildContent?.Invoke(new SmallMultipleContext(facet, points, min, max)));
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }
}

/// <summary>
/// Resource-name anchor for <see cref="DxSmallMultiples{TRow}"/>, which is generic: the default
/// localizer factory derives a resource name from the closed type.
/// </summary>
public sealed class DxSmallMultiplesResources;
