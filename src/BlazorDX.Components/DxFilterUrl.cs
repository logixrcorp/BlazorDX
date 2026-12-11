using System.Web;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace BlazorDX.Components;

/// <summary>
/// Keeps the enclosing <see cref="DxFilterScope"/>'s <see cref="FilterState"/> and the URL's
/// <see cref="Name"/> query parameter in step, so a filtered view can be shared, reloaded or kept as
/// a browser bookmark. On load the URL's filters replace the state's (a URL without the parameter
/// keeps the state, so an app-level one carries over, and then shows it); every change replaces the
/// URL, never pushes a history entry; a navigation to the same path (a link, Back or Forward) reads it
/// again, and one without the parameter clears it. The URL is untrusted:
/// <see cref="FilterState.LoadQuery"/> bounds it, and <see cref="Fields"/> drops the fields the page
/// does not have. Renders nothing.
/// </summary>
/// <remarks>
/// A navigation to another path is left alone, since the router is about to replace this page. A
/// page whose route values change under it (<c>/orders/5</c> to <c>/orders/6</c>) is another path
/// too: give the component a <c>@key</c> of the route value so it starts over and reads the new URL.
/// </remarks>
public sealed class DxFilterUrl : ComponentBase, IDisposable
{
    private const string DefaultName = "filter";

    // The queries written whose LocationChanged is still to come, oldest first: on Blazor Server it
    // takes a round trip, and Nav.Uri is behind until then.
    // ponytail: each DxFilterUrl knows only its own, so two on a page that write in one round trip lose one's filters.
    private readonly List<string> writes = [];
    private FilterState? subscribed;
    private string path = string.Empty;
    private bool rendered;

    [CascadingParameter] private FilterState? State { get; set; }

    /// <summary>The query parameter that holds the filters.</summary>
    [Parameter] public string Name { get; set; } = DefaultName;

    /// <summary>The fields this page filters by; others in the URL are ignored. Null keeps every field.</summary>
    [Parameter] public IReadOnlyCollection<string>? Fields { get; set; }

    [Inject] private NavigationManager Nav { get; set; } = default!;

    /// <summary>
    /// A link to <paramref name="page"/> carrying <paramref name="filters"/>, for a
    /// <see cref="DxFilterUrl"/> there to read back (drill-through). With <paramref name="field"/>
    /// and <paramref name="value"/>, the link filters that field to the value drilled through as well;
    /// <paramref name="filters"/> itself does not change.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="page"/> has a fragment (<c>#</c>) or already
    /// carries the <paramref name="name"/> parameter.</exception>
    public static string Link(string page, FilterState filters, string? field = null, string? value = null, string name = DefaultName)
    {
        // ponytail: refuses rather than rewrites such a page; merge into its query if a caller ever needs one.
        int q = page.IndexOf('?', StringComparison.Ordinal);
        if (page.Contains('#', StringComparison.Ordinal) || (q >= 0 && HttpUtility.ParseQueryString(page[q..]).GetValues(name) is not null))
        {
            throw new ArgumentException($"A drill-through page needs no fragment and no \"{name}\" parameter of its own.", nameof(page));
        }

        FilterState link = new();
        link.LoadQuery(filters.ToQuery());
        if (field is not null && value is not null)
        {
            link.Set(field, [value]);
        }

        string query = link.ToQuery();
        return query.Length == 0 ? page : $"{page}{(page.Contains('?', StringComparison.Ordinal) ? '&' : '?')}{Uri.EscapeDataString(name)}={Uri.EscapeDataString(query)}";
    }

    protected override void OnInitialized()
    {
        path = PathOf(Nav.Uri);
        Nav.LocationChanged += OnLocationChanged;
    }

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(subscribed, State))
        {
            return;
        }

        Unsubscribe();
        subscribed = State;
        if (subscribed is null)
        {
            return;
        }

        if (QueryOf(Nav.Uri) is string query)
        {
            subscribed.LoadQuery(query, Fields);
        }

        subscribed.Changed += Write;
        Write();
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender)
        {
            rendered = true; // never navigate while prerendering
            Write();
        }
    }

    private void Write()
    {
        if (!rendered || subscribed is null)
        {
            return;
        }

        // ponytail: under a static router (per-page interactivity) NavigateTo is an enhanced page
        // load, one server GET per change; switch to history.replaceState through JS interop if that
        // load ever shows.
        string query = subscribed.ToQuery();
        if (query != (writes.LastOrDefault() ?? QueryOf(Nav.Uri) ?? string.Empty))
        {
            writes.Add(query);
            Nav.NavigateTo(Nav.GetUriWithQueryParameter(Name, query.Length == 0 ? null : query), replace: true);
        }
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => _ = InvokeAsync(() => Read(e));

    private void Read(LocationChangedEventArgs e)
    {
        string? query = QueryOf(e.Location);
        int own = e.IsNavigationIntercepted ? -1 : writes.IndexOf(query ?? string.Empty);   // a link is never our own write
        writes.RemoveRange(0, own + 1);
        if (PathOf(e.Location) == path && (own < 0 || writes.Count == 0))   // else a newer write has replaced it: reading it would undo that one
        {
            subscribed?.LoadQuery(query, Fields);
        }
    }

    // The first value only: a NameValueCollection joins a repeated parameter with ',', a value no
    // write gives back, so each rewrite would read a longer one.
    private string? QueryOf(string uri) => HttpUtility.ParseQueryString(new Uri(uri).Query).GetValues(Name)?[0];

    private static string PathOf(string uri) => new Uri(uri).GetLeftPart(UriPartial.Path);

    private void Unsubscribe()
    {
        if (subscribed is not null)
        {
            subscribed.Changed -= Write;
        }

        subscribed = null;
    }

    public void Dispose()
    {
        Nav.LocationChanged -= OnLocationChanged;
        Unsubscribe();
    }
}
