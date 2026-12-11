using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>One level of a <see cref="DxDrillDown{TRow}"/> hierarchy.</summary>
/// <param name="Name">The level's name ("Quarter"): announced, and the filter field it writes in a <see cref="DxFilterScope"/>.</param>
/// <param name="Key">A row's value at this level ("Q2"): its chart category.</param>
public sealed record DrillLevel<TRow>(string Name, Func<TRow, string> Key);

/// <summary>What a <see cref="DxDrillDown{TRow}"/> hands its child chart.</summary>
/// <param name="Level">The name of the level shown.</param>
/// <param name="Points">One point per value at that level: <see cref="ChartPoint.Category"/> the value, <see cref="ChartPoint.Y"/> the aggregate.</param>
/// <param name="OnPointSelected">Pass to the chart's <c>OnPointSelected</c>: it drills into the selected category.</param>
public readonly record struct DrillDownContext(
    string Level, IReadOnlyList<ChartPoint> Points, EventCallback<ChartPointEventArgs> OnPointSelected);

/// <summary>
/// Steps a chart down a hierarchy (Year &gt; Quarter &gt; Month) and back. It aggregates the rows
/// inside the drilled path into one point per value of the current level, the child chart's
/// selection drills into a value, and a <see cref="DxBreadcrumbs"/> trail climbs back. Each level
/// change is announced in a polite live region. Inside a <see cref="DxFilterScope"/> it writes the
/// path there (one field per drilled level, named after it), so the other visuals filter to it.
/// Climbing clears only what drilling wrote: a filter a slicer, a chart, a bookmark or the URL set
/// on a level's field stays. A level the scope no longer holds (a removed chip) climbs it.
/// Styling: dx-drilldown.css with dx-structure.css's breadcrumbs.
/// </summary>
/// <typeparam name="TRow">The row type.</typeparam>
public sealed class DxDrillDown<TRow> : ComponentBase
{
    private readonly List<string> path = [];

    // What drilling wrote to the scope, by field: the value, and the selection it made there.
    private readonly Dictionary<string, (string Value, IReadOnlySet<string> Selection)> written = [];
    private string announcement = string.Empty;

    /// <summary>The rows to aggregate; values appear in first-seen order, so pass them sorted.</summary>
    [Parameter, EditorRequired] public IEnumerable<TRow> Rows { get; set; } = [];

    /// <summary>The hierarchy, top level first. The last level does not drill.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<DrillLevel<TRow>> Levels { get; set; } = [];

    /// <summary>A row's value.</summary>
    [Parameter, EditorRequired] public Func<TRow, double> Value { get; set; } = _ => 0;

    /// <summary>Folds a value's rows into its point; the sum by default.</summary>
    [Parameter] public Func<IEnumerable<double>, double> Aggregate { get; set; } = values => values.Sum();

    /// <summary>The chart, given the level's points and the selection handler that drills.</summary>
    [Parameter] public RenderFragment<DrillDownContext>? ChildContent { get; set; }

    /// <summary>The first breadcrumb's text; "All" by default.</summary>
    [Parameter] public string? RootLabel { get; set; }

    [Parameter] public string? Class { get; set; }

    [CascadingParameter] private FilterState? Filters { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxDrillDownResources>? s;

    private DxStrings<DxDrillDownResources> S => s ??= new(Services);

    /// <summary>The drilled values, top level first; empty at the top.</summary>
    public IReadOnlyList<string> Path => path;

    protected override void OnParametersSet()
    {
        if (Levels.Count == 0)
        {
            throw new InvalidOperationException($"{nameof(DxDrillDown<TRow>)} needs at least one level.");
        }

        // Keep the drilled levels the scope still holds (and the levels still exist).
        int keep = Enumerable.Range(0, Math.Min(path.Count, Levels.Count - 1))
            .TakeWhile(i => Filters is null || (Filters.Values(Levels[i].Name) is { Count: 1 } v && v.Contains(path[i])))
            .Count();
        if (keep < path.Count)
        {
            Climb(keep);
        }
    }

    private void Drill(ChartPointEventArgs selected)
    {
        if (path.Count >= Levels.Count - 1 || selected.Point.Category is not { } value)
        {
            return;
        }

        string field = Levels[path.Count].Name;
        IReadOnlySet<string>? before = Filters?.Values(field);
        path.Add(value);
        Announce();
        Filters?.Set(field, [value]);
        if (Filters?.Values(field) is { } selection && !ReferenceEquals(selection, before))
        {
            written[field] = (value, selection);
        }
    }

    private void Climb(int depth)
    {
        path.RemoveRange(depth, path.Count - depth);
        Announce();
        foreach (string field in written.Keys.Except(Levels.Take(depth).Select(l => l.Name)).ToArray())
        {
            // The same set, so no one has set the field since (even to the same value), and no Toggle has changed it.
            if (written.Remove(field, out (string Value, IReadOnlySet<string> Selection) own)
                && ReferenceEquals(Filters?.Values(field), own.Selection) && own.Selection.SetEquals([own.Value]))
            {
                Filters.Clear(field);
            }
        }
    }

    private void Announce() => announcement = path.Count == 0
        ? S["Showing", "Showing {0}", Levels[0].Name]
        : S["ShowingIn", "Showing {0} in {1}", Levels[path.Count].Name, string.Join(", ", path)];

    private List<ChartPoint> Points()
    {
        Func<TRow, string> key = Levels[path.Count].Key;
        return [.. Rows
            .Where(row => Enumerable.Range(0, path.Count).All(i => Levels[i].Key(row) == path[i]))
            .GroupBy(key, StringComparer.Ordinal)
            .Select(g => new ChartPoint(Category: g.Key, Y: Aggregate(g.Select(Value))))];
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-drilldown {Class}".TrimEnd());

        builder.OpenComponent<DxBreadcrumbs>(2);
        builder.AddComponentParameter(3, nameof(DxBreadcrumbs.Items), (IReadOnlyList<BreadcrumbItem>)
            [new(RootLabel ?? S["All", "All"]), .. path.Select(v => new BreadcrumbItem(v))]);
        builder.AddComponentParameter(4, nameof(DxBreadcrumbs.AriaLabel), S["PathLabel", "Drill-down path"]);
        builder.AddComponentParameter(5, nameof(DxBreadcrumbs.OnItemSelected), EventCallback.Factory.Create<int>(this, Climb));
        builder.CloseComponent();

        builder.AddContent(6, ChildContent?.Invoke(new DrillDownContext(
            Levels[path.Count].Name, Points(), EventCallback.Factory.Create<ChartPointEventArgs>(this, Drill))));

        builder.OpenElement(7, "div");
        builder.AddAttribute(8, "class", "dx-drilldown-sr");
        builder.AddAttribute(9, "role", "status");
        builder.AddAttribute(10, "aria-live", "polite");
        builder.AddContent(11, announcement);
        builder.CloseElement();

        builder.CloseElement();
    }
}

/// <summary>
/// Resource-name anchor for <see cref="DxDrillDown{TRow}"/>, which is generic: the default localizer
/// factory derives a resource name from the closed type.
/// </summary>
public sealed class DxDrillDownResources;
