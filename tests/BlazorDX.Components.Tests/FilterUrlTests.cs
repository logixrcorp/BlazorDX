using BlazorDX.Components;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Filter state in the URL, bookmarks and drill-through (DX-22).</summary>
public sealed class FilterUrlTests : AsyncBunitContext
{
    private readonly FilterState state = new();

    public FilterUrlTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    private BunitNavigationManager Nav => (BunitNavigationManager)Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<DxFilterScope> Scope(RenderFragment content, FilterState? filters = null) =>
        Render<DxFilterScope>(p => p.Add(s => s.State, filters ?? state).AddChildContent(content));

    private IRenderedComponent<DxFilterScope> Url(IReadOnlyCollection<string>? fields = null, FilterState? filters = null) =>
        Scope(b =>
        {
            b.OpenComponent<DxFilterUrl>(0);
            b.AddComponentParameter(1, nameof(DxFilterUrl.Fields), fields);
            b.CloseComponent();
        }, filters);

    // ---- FilterState.ToQuery / LoadQuery ----

    [Fact]
    public void ToQuery_round_trips_values_ranges_and_separators_inside_a_value()
    {
        state.Set("Region", ["North", "East"]);
        state.Toggle("Note", "a:b;c,d~e%f");
        state.SetRange("Amount", "420", "700");
        state.SetRange("Date", "2026-02-01", string.Empty);
        string query = state.ToQuery();
        Assert.Equal("Amount~420–700;Date~2026-02-01–;Note:a%3Ab%3Bc%2Cd%7Ee%25f;Region:East,North", query);

        FilterState copy = new();
        int changes = 0;
        copy.Changed += () => changes++;
        copy.LoadQuery(query);
        copy.LoadQuery(query);
        Assert.Equal(query, copy.ToQuery());
        Assert.Equal(["a:b;c,d~e%f"], copy.Values("Note"));
        Assert.Equal(1, changes); // the same selection again changes nothing

        // The ranges come back as ranges, not as labels no value equals.
        Assert.Equal(["450", "700"], copy.Apply(["300", "450", "700", "800"], new Dictionary<string, Func<string, string>> { ["Amount"] = v => v }));
        Assert.Equal(["2026-02-01", "2026-03-05"], copy.Apply(["2026-01-31", "2026-02-01", "2026-03-05"], new Dictionary<string, Func<string, string>> { ["Date"] = v => v }));

        copy.LoadQuery(null);
        Assert.Empty(copy.Fields);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void LoadQuery_drops_what_does_not_fit_rather_than_guessing()
    {
        FilterState s = new();
        string longValue = new('a', 201);
        s.LoadQuery(
            $"Region:East;Secret:x;Amount~zz–yy;Label~not a range;:nameless;NoSeparator;Long:{longValue};Bidi:‮evil;Control:a%00b",
            fields: ["Region", "Amount", "Label", "NoSeparator", "Long", "Bidi", "Control"]);
        Assert.Equal("Region:East", s.ToQuery());

        s.LoadQuery("Region:" + string.Join(',', Enumerable.Range(0, 300)));
        Assert.Equal(200, s.Values("Region").Count);

        s.LoadQuery(string.Join(';', Enumerable.Range(0, 40).Select(i => $"F{i}:x")));
        Assert.Equal(32, s.Fields.Count);

        s.LoadQuery("Region:" + string.Join(',', Enumerable.Range(0, 1000).Select(i => $"v{i}"))); // over 4096 characters
        Assert.Empty(s.Fields);
    }

    [Fact]
    public void A_value_from_the_url_renders_as_text_never_as_markup()
    {
        Nav.NavigateTo("/report?filter=" + Uri.EscapeDataString("Region:<img src=x onerror=alert(1)>"));
        IRenderedComponent<DxFilterScope> cut = Scope(b =>
        {
            b.OpenComponent<DxFilterUrl>(0);
            b.CloseComponent();
            b.OpenComponent<DxFilterBar>(1);
            b.CloseComponent();
        });

        Assert.Equal("Region: <img src=x onerror=alert(1)>", cut.Find(".dx-chip-label").TextContent);
        Assert.Empty(cut.FindAll("img"));
    }

    // ---- DxFilterUrl ----

    [Fact]
    public void The_url_loads_on_render_drops_undeclared_fields_and_is_then_rewritten_clean()
    {
        Nav.NavigateTo("/report?dir=rtl&filter=" + Uri.EscapeDataString("Region:East;Secret:x"));
        Url(["Region"]);

        Assert.Equal("Region:East", state.ToQuery());
        Assert.Equal("http://localhost/report?dir=rtl&filter=Region%3AEast", Nav.Uri);
    }

    [Fact]
    public async Task Each_change_replaces_the_url_and_adds_no_history_entry()
    {
        Nav.NavigateTo("/report?dir=rtl");
        IRenderedComponent<DxFilterScope> cut = Url();
        int entries = Nav.History.Count;

        await cut.InvokeAsync(() => state.Toggle("Region", "North"));
        Assert.Equal("http://localhost/report?dir=rtl&filter=Region%3ANorth", Nav.Uri);
        Assert.True(Nav.History.First().Options.ReplaceHistoryEntry);
        Assert.Equal(entries, Nav.History.Count);

        await cut.InvokeAsync(state.ClearAll);
        Assert.Equal("http://localhost/report?dir=rtl", Nav.Uri);
    }

    [Fact]
    public void A_url_without_the_parameter_keeps_an_app_level_state_and_shows_it()
    {
        state.Set("Region", ["West"]);
        Nav.NavigateTo("/orders");
        Url();

        Assert.Equal(["West"], state.Values("Region"));
        Assert.Equal("http://localhost/orders?filter=Region%3AWest", Nav.Uri);
    }

    [Fact]
    public async Task A_navigation_to_the_same_page_reads_the_url_again_and_one_to_another_page_does_not()
    {
        Nav.NavigateTo("/report?filter=Region%3AEast");
        IRenderedComponent<DxFilterScope> cut = Url();

        await cut.InvokeAsync(() => Nav.NavigateTo("/report?filter=Region%3AWest"));
        Assert.Equal(["West"], state.Values("Region"));

        await cut.InvokeAsync(() => Nav.NavigateTo("/other?filter=Region%3ANorth"));
        Assert.Equal(["West"], state.Values("Region"));

        await cut.InvokeAsync(() => Nav.NavigateTo("/report"));
        Assert.Empty(state.Fields);
    }

    [Fact]
    public void A_range_from_the_url_fills_its_slicer_and_filters_by_the_range()
    {
        Nav.NavigateTo("/report?filter=" + Uri.EscapeDataString("Amount~420–700"));
        IRenderedComponent<DxFilterScope> cut = Scope(b =>
        {
            b.OpenComponent<DxFilterUrl>(0);
            b.CloseComponent();
            b.OpenComponent<DxSlicer>(1);
            b.AddComponentParameter(2, nameof(DxSlicer.Field), "Amount");
            b.AddComponentParameter(3, nameof(DxSlicer.Items), new[] { "100", "420", "650", "900" });
            b.AddComponentParameter(4, nameof(DxSlicer.Mode), SlicerMode.NumberRange);
            b.CloseComponent();
        });

        Assert.Equal(["420", "700"], cut.FindAll(".dx-slicer-bound input").Select(i => i.GetAttribute("value")));
        Assert.Equal("2 of 4 selected", cut.Find(".dx-slicer-count").TextContent);
    }

    [Fact]
    public void Link_carries_the_filters_and_the_value_drilled_through_to_a_page_that_reads_them_back()
    {
        state.Set("Region", ["East", "North"]);
        state.SetRange("Amount", "420", string.Empty);

        string link = DxFilterUrl.Link("/orders?sort=date", state, "Region", "North");
        Assert.Equal("/orders?sort=date&filter=" + Uri.EscapeDataString("Amount~420–;Region:North"), link);
        Assert.Equal(["East", "North"], state.Values("Region")); // the page's own filters stay
        Assert.Equal("/orders", DxFilterUrl.Link("/orders", new FilterState()));

        FilterState detail = new();
        Nav.NavigateTo(link);
        Url(filters: detail);
        Assert.Equal("Amount~420–;Region:North", detail.ToQuery());
    }

    [Fact]
    public void A_repeated_parameter_reads_its_first_value_and_settles_in_one_rewrite()
    {
        Nav.NavigateTo("/report?filter=Region%3AWest&filter=Region%3AWest");
        int changes = 0;
        state.Changed += () => changes++;
        Url();

        Assert.Equal(1, changes);
        Assert.Equal("Region:West", state.ToQuery());
    }

    // FilterState.LoadQuery's early return on its own text: the write's LocationChanged rereads
    // "Amount~big", which is not a range, and would otherwise drop the app's own match.
    [Fact]
    public async Task An_apps_own_match_filter_keeps_its_values_after_the_url_write()
    {
        Nav.NavigateTo("/report");
        IRenderedComponent<DxFilterScope> cut = Url();

        await cut.InvokeAsync(() => state.SetMatch("Amount", "big", v => v.Length > 3));

        Assert.Equal("http://localhost/report?filter=Amount~big", Nav.Uri);
        Assert.Equal(["big"], state.Values("Amount"));
    }

    [Fact]
    public async Task A_same_page_navigation_drops_undeclared_fields_and_rewrites_the_url_clean()
    {
        Nav.NavigateTo("/report");
        IRenderedComponent<DxFilterScope> cut = Url(["Region"]);

        await cut.InvokeAsync(() => Nav.NavigateTo("/report?filter=" + Uri.EscapeDataString("Region:West;Secret:x")));

        Assert.Equal("Region:West", state.ToQuery());
        Assert.Equal("http://localhost/report?filter=Region%3AWest", Nav.Uri);
    }

    // Blazor Server: the browser confirms each write a round trip later.
    private sealed class SlowNavigation : NavigationManager
    {
        private readonly Queue<string> sent = new();

        public SlowNavigation() => Initialize("http://localhost/", "http://localhost/report");

        protected override void NavigateToCore(string uri, NavigationOptions options) => sent.Enqueue(uri);

        public void Confirm()
        {
            while (sent.TryDequeue(out string? uri))
            {
                Uri = ToAbsoluteUri(uri).AbsoluteUri;
                NotifyLocationChanged(isInterceptedLink: false);
            }
        }
    }

    [Fact]
    public async Task A_write_confirmed_late_does_not_undo_a_newer_change()
    {
        SlowNavigation slow = new();
        Services.AddSingleton<NavigationManager>(slow);
        IRenderedComponent<DxFilterScope> cut = Url();
        List<string> seen = [];
        state.Set("Year", ["2025"]);
        state.Set("Quarter", ["Q2"]);
        state.Changed += () => seen.Add(state.ToQuery());

        await cut.InvokeAsync(slow.Confirm);
        Assert.Empty(seen);   // the filters never flickered: DxDrillDown would climb, and lose track of what it wrote
        Assert.Equal("Quarter:Q2;Year:2025", state.ToQuery());

        // Ticked and unticked before the first write is back: the URL must end without it too.
        await cut.InvokeAsync(() =>
        {
            state.Toggle("Region", "East");
            state.Toggle("Region", "East");
            slow.Confirm();
        });
        Assert.Equal("Quarter:Q2;Year:2025", state.ToQuery());
        Assert.Equal("http://localhost/report?filter=Quarter%3AQ2%3BYear%3A2025", slow.Uri);

        await cut.InvokeAsync(() => slow.NavigateTo("/report?filter=Region%3AWest"));   // a link still reads
        await cut.InvokeAsync(slow.Confirm);
        Assert.Equal("Region:West", state.ToQuery());

        // A write made under another spelling of the path is off the list too, so Back to its filters reads them.
        await cut.InvokeAsync(() => slow.NavigateTo("/Report?filter=Region%3AWest"));
        await cut.InvokeAsync(slow.Confirm);
        await cut.InvokeAsync(() => state.Set("Region", ["North"]));
        await cut.InvokeAsync(() => state.Set("Region", ["South"]));
        await cut.InvokeAsync(slow.Confirm);
        await cut.InvokeAsync(() => slow.NavigateTo("/report?filter=Region%3ANorth"));
        await cut.InvokeAsync(slow.Confirm);
        Assert.Equal("Region:North", state.ToQuery());
    }

    // A prerender never runs OnAfterRender: a NavigateTo there is a 302 from the server, so the
    // undeclared field waits for the interactive render's rewrite.
    [Fact]
    public async Task Prerendering_reads_the_url_but_never_navigates()
    {
        const string Uri0 = "http://localhost/report?filter=Region%3AEast%3BBogus%3Ax";
        Nav.NavigateTo(Uri0);
        await using HtmlRenderer html = new(Services, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);

        await html.Dispatcher.InvokeAsync(() => html.RenderComponentAsync<DxFilterScope>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(DxFilterScope.State)] = state,
            [nameof(DxFilterScope.ChildContent)] = (RenderFragment)(b =>
            {
                b.OpenComponent<DxFilterUrl>(0);
                b.AddComponentParameter(1, nameof(DxFilterUrl.Fields), new[] { "Region" });
                b.CloseComponent();
            }),
        })));

        Assert.Equal("Region:East", state.ToQuery());
        Assert.Equal(Uri0, Nav.Uri);
    }

    [Theory]
    [InlineData("/orders#lines")]
    [InlineData("/orders?filter=Region%3AWest")]
    [InlineData("/orders?sort=date&filter=")]
    public void Link_refuses_a_page_with_a_fragment_or_the_parameter_already(string page) =>
        Assert.Throws<ArgumentException>(() => DxFilterUrl.Link(page, state, "Region", "North"));

    // ---- DxFilterBookmarks ----

    [Fact]
    public async Task Bookmarks_save_restore_replace_and_delete_named_snapshots_and_tell_the_app()
    {
        List<FilterBookmark> saved = [];
        int changes = 0;
        IRenderedComponent<DxFilterScope> cut = Scope(b =>
        {
            b.OpenComponent<DxFilterBookmarks>(0);
            b.AddComponentParameter(1, nameof(DxFilterBookmarks.Bookmarks), saved);
            b.AddComponentParameter(2, nameof(DxFilterBookmarks.BookmarksChanged), EventCallback.Factory.Create<IList<FilterBookmark>>(this, _ => changes++));
            b.CloseComponent();
        });
        string Status() => cut.Find("[role=status]").TextContent;
        string nameBox = cut.Find("input").GetAttribute("blazor:elementReference")!;   // bUnit writes it on the first render only

        Assert.Equal("Bookmarks", cut.Find("fieldset > legend").TextContent);
        Assert.Equal("Bookmark name", cut.Find("label").FirstChild!.TextContent);
        Assert.Equal("No bookmarks yet", cut.Find(".dx-slicer-empty").TextContent);

        await cut.InvokeAsync(() => state.Set("Region", ["East"]));
        cut.Find("input").Input("East only");
        cut.Find(".dx-filterbookmarks-save").Click();
        Assert.Equal([new FilterBookmark("East only", "Region:East")], saved);
        Assert.Equal("Saved bookmark East only", Status());
        Assert.Equal(string.Empty, cut.Find("input").GetAttribute("value"));

        await cut.InvokeAsync(state.ClearAll);
        cut.Find(".dx-filterbookmarks-save").Click(); // no name typed
        Assert.Equal("Bookmark 2", saved[1].Name);

        cut.FindAll(".dx-filterbookmarks-apply")[0].Click();
        Assert.Equal("Region:East", state.ToQuery());
        Assert.Equal("Applied bookmark East only", Status());

        await cut.InvokeAsync(() => state.Set("Region", ["West"]));
        cut.Find("input").Input("East only");
        cut.Find(".dx-filterbookmarks-save").Click(); // the same name replaces it
        Assert.Equal(["East only:Region:West", "Bookmark 2:"], saved.Select(b => $"{b.Name}:{b.Query}"));

        AngleSharp.Dom.IElement delete = cut.FindAll(".dx-filterbookmarks-delete")[0];
        Assert.Equal("Delete bookmark East only", delete.GetAttribute("aria-label"));
        delete.Click();
        Assert.Equal("Deleted bookmark East only", Status());
        Assert.Equal(nameBox, ((ElementReference)JSInterop.VerifyFocusAsyncInvoke().Arguments[0]!).Id);   // its button is gone (WCAG 2.4.3)

        cut.Find(".dx-filterbookmarks-save").Click(); // a default name skips the ones taken
        Assert.Equal(["Bookmark 2", "Bookmark 3"], saved.Select(b => b.Name));
        Assert.Equal(5, changes);
    }

    [Fact]
    public void Bookmarks_render_nothing_outside_a_scope()
    {
        IRenderedComponent<DxFilterBookmarks> cut = Render<DxFilterBookmarks>();
        Assert.Empty(cut.Markup);
        Assert.Empty(Render<DxFilterUrl>().Markup);
    }
}
