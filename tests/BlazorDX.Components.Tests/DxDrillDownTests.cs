using AngleSharp.Dom;
using BlazorDX.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Chart drill-down: DxDrillDown and DxBreadcrumbs' in-page items (DX-15).</summary>
public sealed class DxDrillDownTests : AsyncBunitContext
{
    private sealed record Sale(string Year, string Quarter, string Month, double Amount);

    private static readonly Sale[] Sales =
    [
        new("2024", "Q1", "Jan", 10),
        new("2024", "Q1", "Feb", 20),
        new("2024", "Q2", "Apr", 5),
        new("2025", "Q1", "Jan", 1),
        new("2025", "Q2", "Apr", 2),
        new("2025", "Q2", "May", 3),
        new("2025", "Q2", "May", 4),
    ];

    private static readonly DrillLevel<Sale>[] Levels =
        [new("Year", s => s.Year), new("Quarter", s => s.Quarter), new("Month", s => s.Month)];

    private static readonly RenderFragment<DrillDownContext> Chart = context => b =>
    {
        b.OpenComponent<DxBarChart>(0);
        b.AddComponentParameter(1, nameof(DxBarChart.Points), context.Points);
        b.AddComponentParameter(2, nameof(DxBarChart.OnPointSelected), context.OnPointSelected);
        b.CloseComponent();
        b.OpenElement(3, "p");
        b.AddAttribute(4, "id", "level");
        b.AddContent(5, context.Level);
        b.CloseElement();
    };

    private static void Drill(RenderTreeBuilder b)
    {
        b.OpenComponent<DxDrillDown<Sale>>(10);
        b.AddComponentParameter(11, nameof(DxDrillDown<Sale>.Rows), Sales);
        b.AddComponentParameter(12, nameof(DxDrillDown<Sale>.Levels), Levels);
        b.AddComponentParameter(13, nameof(DxDrillDown<Sale>.Value), (Func<Sale, double>)(s => s.Amount));
        b.AddComponentParameter(14, nameof(DxDrillDown<Sale>.ChildContent), Chart);
        b.CloseComponent();
    }

    private IRenderedComponent<DxDrillDown<Sale>> RenderDrill(Func<IEnumerable<double>, double>? aggregate = null) =>
        Render<DxDrillDown<Sale>>(p =>
        {
            p.Add(d => d.Rows, Sales).Add(d => d.Levels, Levels).Add(d => d.Value, s => s.Amount).Add(d => d.ChildContent, Chart);
            if (aggregate is not null)
            {
                p.Add(d => d.Aggregate, aggregate);
            }
        });

    private static string[] Bars<T>(IRenderedComponent<T> cut) where T : IComponent =>
        [.. cut.FindAll("rect.dx-bar-rect").Select(r => r.GetAttribute("aria-label")!)];

    private static string[] Crumbs<T>(IRenderedComponent<T> cut) where T : IComponent =>
        [.. cut.FindAll(".dx-breadcrumb-item").Select(li => li.TextContent.Replace("/", string.Empty, StringComparison.Ordinal))];

    private static string Live<T>(IRenderedComponent<T> cut) where T : IComponent => cut.Find(".dx-drilldown-sr").TextContent;

    [Fact]
    public void Sums_the_rows_into_one_point_per_top_level_value_in_first_seen_order_and_says_nothing_yet()
    {
        IRenderedComponent<DxDrillDown<Sale>> cut = RenderDrill();

        Assert.Equal(["2024: 35", "2025: 10"], Bars(cut));
        Assert.Equal("Year", cut.Find("#level").TextContent);
        Assert.Equal(["All"], Crumbs(cut));
        Assert.Equal("page", cut.Find(".dx-breadcrumb-current").GetAttribute("aria-current"));
        IElement live = cut.Find(".dx-drilldown-sr");
        Assert.Equal("status", live.GetAttribute("role"));
        Assert.Equal("polite", live.GetAttribute("aria-live"));
        Assert.Equal(string.Empty, live.TextContent);
    }

    [Fact]
    public void Selecting_a_point_drills_into_it_and_announces_the_level_until_the_last_level()
    {
        IRenderedComponent<DxDrillDown<Sale>> cut = RenderDrill();

        cut.FindAll("rect.dx-bar-rect")[1].Click();   // 2025

        Assert.Equal(["Q1: 1", "Q2: 9"], Bars(cut));
        Assert.Equal("Quarter", cut.Find("#level").TextContent);
        Assert.Equal(["All", "2025"], Crumbs(cut));
        Assert.Equal("Showing Quarter in 2025", Live(cut));

        cut.FindAll("rect.dx-bar-rect")[1].Click();   // Q2

        Assert.Equal(["Apr: 2", "May: 7"], Bars(cut));
        Assert.Equal("Showing Month in 2025, Q2", Live(cut));
        Assert.Equal(["2025", "Q2"], cut.Instance.Path);

        cut.FindAll("rect.dx-bar-rect")[0].Click();   // Apr: the last level does not drill

        Assert.Equal(["Apr: 2", "May: 7"], Bars(cut));
        Assert.Equal(["All", "2025", "Q2"], Crumbs(cut));
    }

    [Fact]
    public void The_chart_keys_drill_it_Enter_on_the_active_point()
    {
        IRenderedComponent<DxDrillDown<Sale>> cut = RenderDrill();
        IElement svg = cut.Find("svg");
        Assert.True(svg.HasAttribute("data-dx-nav-keys"));

        svg.KeyDown(new KeyboardEventArgs { Key = "Home" });
        cut.Find("svg").KeyDown(new KeyboardEventArgs { Key = "Enter" });   // 2024

        Assert.Equal(["Q1: 30", "Q2: 5"], Bars(cut));
        Assert.Equal("Showing Quarter in 2024", Live(cut));
    }

    [Fact]
    public void Aggregate_replaces_the_sum()
    {
        IRenderedComponent<DxDrillDown<Sale>> cut = RenderDrill(values => values.Max());

        Assert.Equal(["2024: 20", "2025: 4"], Bars(cut));
    }

    [Fact]
    public void A_breadcrumb_button_climbs_back_and_takes_focus_to_the_crumb_it_became()
    {
        IRenderedComponent<DxDrillDown<Sale>> cut = RenderDrill();
        cut.FindAll("rect.dx-bar-rect")[1].Click();   // 2025
        cut.FindAll("rect.dx-bar-rect")[1].Click();   // Q2

        IReadOnlyList<IElement> buttons = cut.FindAll("button.dx-breadcrumb-button");
        Assert.Equal(["All", "2025"], buttons.Select(b => b.TextContent));
        Assert.Equal("button", buttons[0].GetAttribute("type"));

        buttons[1].Click();   // 2025

        Assert.Equal(["Q1: 1", "Q2: 9"], Bars(cut));
        Assert.Equal(["All", "2025"], Crumbs(cut));
        Assert.Equal("Showing Quarter in 2025", Live(cut));
        IElement current = cut.Find(".dx-breadcrumb-current");
        Assert.Equal("2025", current.TextContent);
        Assert.Equal("-1", current.GetAttribute("tabindex"));
        Assert.Equal(current.GetAttribute("blazor:elementReference"),
            ((ElementReference)JSInterop.VerifyFocusAsyncInvoke().Arguments[0]!).Id);

        cut.Find("button.dx-breadcrumb-button").Click();   // All

        Assert.Equal(["2024: 35", "2025: 10"], Bars(cut));
        Assert.Equal("Showing Year", Live(cut));
        Assert.Empty(cut.FindAll("button.dx-breadcrumb-button"));
    }

    [Fact]
    public void Breadcrumbs_without_OnItemSelected_keep_an_item_without_Href_as_text()
    {
        IRenderedComponent<DxBreadcrumbs> cut = Render<DxBreadcrumbs>(p => p
            .Add(b => b.Items, [new BreadcrumbItem("Home"), new BreadcrumbItem("Here")]));

        Assert.Empty(cut.FindAll("button"));
        Assert.Equal(2, cut.FindAll("span.dx-breadcrumb-current").Count);
        Assert.False(cut.Find("[aria-current=page]").HasAttribute("tabindex"));
    }

    [Fact]
    public async Task In_a_scope_the_path_filters_by_level_climbing_clears_deeper_levels_and_a_removed_chip_climbs()
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = Render<DxFilterScope>(p => p
            .Add(s => s.State, state)
            .AddChildContent(b =>
            {
                b.OpenComponent<DxFilterBar>(0);
                b.CloseComponent();
                Drill(b);
            }));

        cut.FindAll("rect.dx-bar-rect")[1].Click();   // 2025
        cut.FindAll("rect.dx-bar-rect")[1].Click();   // Q2
        Assert.Equal(["Quarter", "Year"], state.Fields);
        Assert.Equal(["Q2"], state.Values("Quarter"));
        Assert.Equal(["2025"], state.Values("Year"));
        Assert.Equal(["Quarter: Q2", "Year: 2025"], cut.FindAll(".dx-filterbar .dx-chip-label").Select(c => c.TextContent));

        cut.FindAll("button.dx-breadcrumb-button")[1].Click();   // 2025
        Assert.Equal(["Year"], state.Fields);

        cut.FindAll("rect.dx-bar-rect")[0].Click();   // Q1
        Assert.Equal(["Q1"], state.Values("Quarter"));

        // The Year chip goes: the drill climbs to the top and drops the quarter too.
        await cut.InvokeAsync(() => state.Clear("Year"));

        Assert.Empty(state.Fields);
        Assert.Equal(["2024: 35", "2025: 10"], cut.FindAll("rect.dx-bar-rect").Select(r => r.GetAttribute("aria-label")));
        Assert.Equal("Showing Year", cut.Find(".dx-drilldown-sr").TextContent);
    }

    [Fact]
    public async Task In_a_scope_a_filter_someone_else_set_on_a_level_survives_the_drill_down()
    {
        FilterState state = new();
        state.Set("Year", ["2024"]);        // a slicer's, the URL's: there before the drill-down is
        state.Set("Month", ["Jan"]);
        IRenderedComponent<DxFilterScope> cut = Render<DxFilterScope>(p => p.Add(s => s.State, state).AddChildContent(Drill));
        Assert.Equal("Month:Jan;Year:2024", state.ToQuery());
        await cut.InvokeAsync(() => state.Toggle("Year", "2025"));
        Assert.Equal("Month:Jan;Year:2024,2025", state.ToQuery());

        // Drilling replaces its level's filter; climbing removes it, and only it.
        cut.FindAll("rect.dx-bar-rect")[1].Click();   // 2025
        Assert.Equal("Month:Jan;Year:2025", state.ToQuery());
        cut.Find("button.dx-breadcrumb-button").Click();
        Assert.Equal("Month:Jan", state.ToQuery());

        // Drilling into the value a slicer already filters to writes nothing, so climbing removes nothing.
        await cut.InvokeAsync(() => state.Set("Year", ["2025"]));
        cut.FindAll("rect.dx-bar-rect")[1].Click();
        cut.Find("button.dx-breadcrumb-button").Click();
        Assert.Equal("Month:Jan;Year:2025", state.ToQuery());
    }

    [Theory]
    [InlineData(null, "Year:2024,2025")]                        // a slicer adds 2024: the quarter was the drill's, and goes
    [InlineData("Quarter:Q2;Year:2024", "Quarter:Q2;Year:2024")] // a bookmark or link: its quarter stays, though the same one
    public async Task In_a_scope_a_new_filter_on_a_drilled_level_climbs_the_drill_down_and_stays(string? query, string expected)
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = Render<DxFilterScope>(p => p.Add(s => s.State, state).AddChildContent(Drill));
        cut.FindAll("rect.dx-bar-rect")[1].Click();   // 2025
        cut.FindAll("rect.dx-bar-rect")[1].Click();   // Q2

        await cut.InvokeAsync(() =>
        {
            if (query is null)
            {
                state.Toggle("Year", "2024");
            }
            else
            {
                state.LoadQuery(query);
            }
        });

        Assert.Equal(expected, state.ToQuery());
        Assert.Equal(["All"], Crumbs(cut));
    }

    [Fact]
    public void In_a_scope_two_drill_downs_over_the_same_levels_do_not_clear_each_other()
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = Render<DxFilterScope>(p => p.Add(s => s.State, state).AddChildContent(b =>
        {
            b.OpenRegion(0);
            Drill(b);
            b.CloseRegion();
            b.OpenRegion(1);
            Drill(b);
            b.CloseRegion();
        }));
        string[] Trails() => [.. cut.FindComponents<DxDrillDown<Sale>>().Select(d => string.Join(">", Crumbs(d)))];
        void Select(int drill, int bar) => cut.FindComponents<DxDrillDown<Sale>>()[drill].FindAll("rect.dx-bar-rect")[bar].Click();

        Select(0, 1);   // 2025
        Assert.Equal("Year:2025", state.ToQuery());
        Assert.Equal(["All>2025", "All"], Trails());

        Select(1, 0);   // 2024 in the other: the first climbs, and leaves it
        Assert.Equal("Year:2024", state.ToQuery());
        Assert.Equal(["All", "All>2024"], Trails());
    }

    [Fact]
    public void No_levels_is_an_error()
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Render<DxDrillDown<Sale>>(p => p
            .Add(d => d.Rows, Sales)
            .Add(d => d.Levels, [])
            .Add(d => d.Value, s => s.Amount)));
        Assert.Contains("at least one level", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de-DE", "Alle", "Drilldown-Pfad", "Ebene Quarter in 2025 wird angezeigt")]
    [InlineData("fr-FR", "Tout", "Chemin d’exploration", "Niveau Quarter affiché pour 2025")]
    public void Strings_resolve_in_German_and_French(string culture, string all, string label, string live)
    {
        Services.AddLocalization();
        using CultureScope _ = CultureScope.For(culture);

        IRenderedComponent<DxDrillDown<Sale>> cut = RenderDrill();
        cut.FindAll("rect.dx-bar-rect")[1].Click();

        Assert.Equal(all, cut.Find("button.dx-breadcrumb-button").TextContent);
        Assert.Equal(label, cut.Find("nav.dx-breadcrumbs").GetAttribute("aria-label"));
        Assert.Equal(live, Live(cut));
    }
}
