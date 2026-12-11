using AngleSharp.Dom;
using BlazorDX.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Linked filtering: FilterState, DxFilterScope and DxFilterBar (DX-7).</summary>
public sealed class DxFilterScopeTests : AsyncBunitContext
{
    private sealed record Order(string Id, string Region, string Product);

    private static readonly Order[] Orders =
    [
        new("1", "North", "Widget"),
        new("2", "North", "Gadget"),
        new("3", "South", "Widget"),
        new("4", "East", "Gizmo"),
    ];

    private static readonly Dictionary<string, Func<Order, string>> Keys = new()
    {
        ["Region"] = o => o.Region,
        ["Product"] = o => o.Product,
    };

    private static string Ids(IEnumerable<Order> rows) => string.Join(",", rows.Select(o => o.Id));

    // ---- FilterState ----

    [Fact]
    public void Toggle_selects_then_deselects_and_raises_Changed_each_time()
    {
        FilterState state = new();
        int changes = 0;
        state.Changed += () => changes++;

        state.Toggle("Region", "North");
        state.Toggle("Region", "South");
        Assert.Equal(["North", "South"], state.Values("Region"));

        state.Toggle("Region", "North");
        state.Toggle("Region", "South");
        Assert.Empty(state.Fields);       // the last value going stops the field filtering
        Assert.Empty(state.Values("Region"));
        Assert.Equal(4, changes);
    }

    [Fact]
    public void Set_replaces_a_field_and_raises_Changed_only_when_the_selection_differs()
    {
        FilterState state = new();
        int changes = 0;
        state.Changed += () => changes++;

        state.Set("Order", ["2", "1"]);
        state.Set("Order", ["1", "2"]);
        Assert.Equal(["1", "2"], state.Values("Order"));
        Assert.Equal(1, changes);

        state.Set("Order", []);
        state.Set("Other", []);
        Assert.Empty(state.Fields);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Clear_and_ClearAll_raise_Changed_only_when_something_was_filtering()
    {
        FilterState state = new();
        int changes = 0;
        state.Changed += () => changes++;

        state.Clear("Region");
        state.ClearAll();
        Assert.Equal(0, changes);

        state.Toggle("Region", "North");
        state.Toggle("Product", "Widget");
        state.Clear("Region");
        Assert.Equal(["Product"], state.Fields);
        state.ClearAll();
        Assert.Empty(state.Fields);
        Assert.Equal(4, changes);
    }

    [Fact]
    public void Apply_ors_one_fields_values_ands_fields_and_skips_the_excepted_field()
    {
        FilterState state = new();
        Assert.Equal("1,2,3,4", Ids(state.Apply(Orders, Keys)));

        state.Toggle("Region", "North");
        state.Toggle("Region", "South");
        Assert.Equal("1,2,3", Ids(state.Apply(Orders, Keys)));

        state.Toggle("Product", "Widget");
        Assert.Equal("1,3", Ids(state.Apply(Orders, Keys)));

        // Each visual is narrowed by the other field only.
        Assert.Equal("1,3", Ids(state.Apply(Orders, Keys, except: "Region")));
        Assert.Equal("1,2,3", Ids(state.Apply(Orders, Keys, except: "Product")));

        // A field the visual has no key for does not narrow it.
        state.Toggle("Order", "4");
        Assert.Equal("1,3", Ids(state.Apply(Orders, Keys)));
    }

    [Fact]
    public void Toggle_from_a_chart_point_takes_a_string_Tag_over_the_Category()
    {
        FilterState state = new();

        state.Toggle("Region", new ChartPointEventArgs(0, new ChartPoint(Category: "North (42%)", Tag: "North")));
        state.Toggle("Product", new ChartPointEventArgs(1, new ChartPoint(Category: "Widget", Tag: Orders[0])));
        state.Toggle("Ignored", new ChartPointEventArgs(2, new ChartPoint(Y: 3)));

        Assert.Equal(["North"], state.Values("Region"));
        Assert.Equal(["Widget"], state.Values("Product"));
        Assert.Equal(["Product", "Region"], state.Fields);
    }

    // ---- DxFilterScope + DxFilterBar ----

    private IRenderedComponent<DxFilterScope> RenderScope(FilterState state, RenderFragment? extra = null) =>
        Render<DxFilterScope>(p => p
            .Add(s => s.State, state)
            .AddChildContent(b =>
            {
                b.OpenComponent<DxFilterBar>(0);
                b.CloseComponent();
                b.OpenElement(1, "p");
                b.AddAttribute(2, "id", "rows");
                b.AddContent(3, Ids(state.Apply(Orders, Keys)));
                b.CloseElement();
                b.AddContent(4, extra);
            }));

    [Fact]
    public async Task Scope_rerenders_its_content_when_the_state_changes_from_outside_it()
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = RenderScope(state);
        Assert.Equal("1,2,3,4", cut.Find("#rows").TextContent);

        await cut.InvokeAsync(() => state.Toggle("Region", "North"));

        Assert.Equal("1,2", cut.Find("#rows").TextContent);
    }

    [Fact]
    public async Task Bar_shows_a_chip_per_field_whose_named_remove_button_clears_it_and_moves_focus_to_Clear_all()
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = RenderScope(state);
        Assert.Equal("No filters applied", cut.Find(".dx-filterbar-empty").TextContent);

        // bUnit writes an element's capture id into the markup on its first render only.
        string clearAllId = cut.Find(".dx-filterbar-clear").GetAttribute("blazor:elementReference")!;
        Assert.NotEmpty(clearAllId);

        await cut.InvokeAsync(() =>
        {
            state.Toggle("Region", "South");
            state.Toggle("Region", "North");
            state.Toggle("Product", "Widget");
        });

        IReadOnlyList<IElement> chips = cut.FindAll(".dx-filterbar-list > li.dx-chip");
        Assert.Equal(["Product: Widget", "Region: North, South"], chips.Select(c => c.QuerySelector(".dx-chip-label")!.TextContent));
        IElement remove = chips[1].QuerySelector("button.dx-chip-remove")!;
        Assert.Equal("Remove filter Region: North, South", remove.GetAttribute("aria-label"));

        await remove.ClickAsync(new());

        Assert.Equal(["Product"], state.Fields);
        Assert.Equal("1,3", cut.Find("#rows").TextContent);
        Assert.Single(cut.FindAll(".dx-filterbar-list > li"));
        Assert.Equal(clearAllId, ((ElementReference)JSInterop.VerifyFocusAsyncInvoke().Arguments[0]!).Id);
    }

    [Fact]
    public async Task Clear_all_clears_every_field_and_is_aria_disabled_while_nothing_filters()
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = RenderScope(state);
        Assert.Equal("true", cut.Find(".dx-filterbar-clear").GetAttribute("aria-disabled"));

        await cut.InvokeAsync(() => state.Set("Region", ["North", "East"]));
        Assert.False(cut.Find(".dx-filterbar-clear").HasAttribute("aria-disabled"));

        await cut.Find(".dx-filterbar-clear").ClickAsync(new());

        Assert.Empty(state.Fields);
        Assert.Equal("1,2,3,4", cut.Find("#rows").TextContent);
        Assert.Equal("true", cut.Find(".dx-filterbar-clear").GetAttribute("aria-disabled"));
    }

    [Fact]
    public async Task Polite_live_region_says_nothing_at_first_then_describes_each_change()
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = RenderScope(state);
        IElement live = cut.Find(".dx-filterbar-sr");
        Assert.Equal("status", live.GetAttribute("role"));
        Assert.Equal("polite", live.GetAttribute("aria-live"));
        Assert.Equal(string.Empty, live.TextContent);

        await cut.InvokeAsync(() => state.Toggle("Region", "North"));
        Assert.Equal("Filtered by Region: North", cut.Find(".dx-filterbar-sr").TextContent);

        await cut.InvokeAsync(() => state.Toggle("Product", "Widget"));
        Assert.Equal("Filtered by Product: Widget; Region: North", cut.Find(".dx-filterbar-sr").TextContent);

        await cut.InvokeAsync(state.ClearAll);
        Assert.Equal("No filters applied", cut.Find(".dx-filterbar-sr").TextContent);
    }

    [Fact]
    public void Bar_renders_nothing_outside_a_scope()
    {
        IRenderedComponent<DxFilterBar> cut = Render<DxFilterBar>();
        Assert.Empty(cut.Markup.Trim());
    }

    [Fact]
    public void Selecting_a_bar_cross_filters_its_siblings_and_selecting_it_again_clears_it()
    {
        FilterState state = new();
        RenderFragment chart = b =>
        {
            // The region chart is narrowed by every field but its own, so all its bars stay.
            b.OpenComponent<DxBarChart>(0);
            b.AddComponentParameter(1, nameof(DxBarChart.Points), (IReadOnlyList<ChartPoint>)
                [.. state.Apply(Orders, Keys, except: "Region").GroupBy(o => o.Region).Select(g => new ChartPoint(Category: g.Key, Y: g.Count()))]);
            b.AddComponentParameter(2, nameof(DxBarChart.OnPointSelected),
                EventCallback.Factory.Create<ChartPointEventArgs>(this, e => state.Toggle("Region", e)));
            b.CloseComponent();
        };
        IRenderedComponent<DxFilterScope> cut = RenderScope(state, chart);

        cut.FindAll("rect.dx-bar-rect")[0].Click();   // North

        Assert.Equal(["North"], state.Values("Region"));
        Assert.Equal("1,2", cut.Find("#rows").TextContent);
        Assert.Equal(3, cut.FindAll("rect.dx-bar-rect").Count);
        Assert.Equal("Region: North", cut.Find(".dx-filterbar-list .dx-chip-label").TextContent);

        cut.FindAll("rect.dx-bar-rect")[0].Click();

        Assert.Empty(state.Fields);
        Assert.Equal("1,2,3,4", cut.Find("#rows").TextContent);
    }

    // Power BI's selection (DX-20): Enter or a click selects one mark in place of the others, Ctrl+Enter or Ctrl+click adds
    // one or takes it out, and a plain select of the only selected mark clears it.
    [Fact]
    public void A_plain_select_replaces_the_charts_selection_and_Ctrl_adds_to_it()
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = RenderScope(state, b =>
        {
            b.OpenComponent<DxBarChart>(0);
            b.AddComponentParameter(1, nameof(DxBarChart.Points), (IReadOnlyList<ChartPoint>)[new(Category: "A", Y: 1), new(Category: "B", Y: 2), new(Category: "C", Y: 3)]);
            b.AddComponentParameter(2, nameof(DxBarChart.OnPointSelected),
                EventCallback.Factory.Create<ChartPointEventArgs>(this, e => state.Toggle("Region", e)));
            b.CloseComponent();
        });
        void Key(string key, bool ctrl = false) => cut.Find("svg[role=application]").KeyDown(new KeyboardEventArgs { Key = key, CtrlKey = ctrl });
        IElement Bar(int i) => cut.FindAll("rect.dx-bar-rect")[i];

        Key("ArrowRight");
        Key("Enter");   // A
        Key("ArrowRight");
        Key("Enter");
        Assert.Equal(["B"], state.Values("Region"));
        Key("ArrowRight");
        Key("Enter", ctrl: true);
        Assert.Equal(["B", "C"], state.Values("Region"));
        Key(" ", ctrl: true);
        Assert.Equal(["B"], state.Values("Region"));

        Bar(0).Click(new MouseEventArgs { CtrlKey = true });
        Assert.Equal(["A", "B"], state.Values("Region"));
        Bar(1).Click();   // one of two: it alone
        Assert.Equal(["B"], state.Values("Region"));
        Bar(1).Click();   // the only one: cleared
        Assert.Empty(state.Fields);
    }

    // The string form, for a map's id or a tree node's label: a plain select of a range's field replaces the range.
    [Fact]
    public void Toggle_with_multiSelect_toggles_and_without_it_selects_one_value()
    {
        FilterState state = new();
        state.Toggle("State", "TX", multiSelect: true);
        state.Toggle("State", "CA", multiSelect: true);
        Assert.Equal(["CA", "TX"], state.Values("State"));
        state.Toggle("State", "TX", multiSelect: false);
        Assert.Equal(["TX"], state.Values("State"));
        state.Toggle("State", "TX", multiSelect: false);
        Assert.Empty(state.Fields);

        state.SetRange("Amount", "1", "5");
        state.Toggle("Amount", "1–5", multiSelect: false);
        Assert.Equal(["1–5"], state.Values("Amount"));
        Assert.Equal("Amount:1–5", state.ToQuery());   // a value now, no longer the range
    }

    [Fact]
    public void SetMatch_filters_by_a_predicate_under_one_label_and_Toggle_Set_or_Clear_replace_it()
    {
        FilterState state = new();
        Dictionary<string, Func<Order, string>> ids = new() { ["Id"] = o => o.Id };
        int changes = 0;
        state.Changed += () => changes++;

        state.SetMatch("Id", "2–3", id => id is "2" or "3");
        state.SetMatch("Id", "2–3", _ => true);                  // same label: no change
        Assert.Equal(["2–3"], state.Values("Id"));
        Assert.Equal("2,3", Ids(state.Apply(Orders, ids)));
        Assert.Equal(1, changes);

        state.Toggle("Id", "4");
        Assert.Equal("4", Ids(state.Apply(Orders, ids)));
        state.SetMatch("Id", "1–", _ => true);
        state.Set("Id", ["1"]);
        Assert.Equal("1", Ids(state.Apply(Orders, ids)));
        state.SetMatch("Id", "1–", _ => true);
        state.Set("Id", []);
        Assert.Empty(state.Fields);
        state.SetMatch("Id", "1–", _ => true);
        state.Clear("Id");
        Assert.Equal("1,2,3,4", Ids(state.Apply(Orders, ids)));
        Assert.Equal(8, changes);
    }

    // ---- Highlight mode (DX-19) ----

    [Fact]
    public void Highlighting_raises_Changed_only_when_it_changes()
    {
        FilterState state = new();
        int changes = 0;
        state.Changed += () => changes++;

        state.Highlighting = false;
        state.Highlighting = true;
        state.Highlighting = true;

        Assert.True(state.Highlighting);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Highlight_is_a_fields_values_among_the_matching_rows_and_null_while_every_row_matches()
    {
        FilterState state = new();
        Assert.Null(state.Highlight(Orders, Keys, "Region"));

        // Highlight mode: every row, so a product selection fades the regions that never sold it.
        state.Toggle("Product", "Widget");
        Assert.Equal(["North", "South"], state.Highlight(Orders, Keys, "Region")!.Order(StringComparer.Ordinal));
        Assert.Equal(["Widget"], state.Highlight(Orders, Keys, "Product"));

        // Filter mode: Apply's rows, which the product already narrowed, so only the region's own
        // selection fades the rest of its bars.
        Assert.Null(state.Highlight(state.Apply(Orders, Keys, except: "Region"), Keys, "Region"));
        state.Toggle("Region", "South");
        Assert.Equal(["South"], state.Highlight(state.Apply(Orders, Keys, except: "Region"), Keys, "Region"));
    }

    [Fact]
    public async Task In_highlight_mode_the_live_region_says_highlighting_and_a_mode_change_is_announced()
    {
        FilterState state = new();
        IRenderedComponent<DxFilterScope> cut = RenderScope(state);
        await cut.InvokeAsync(() => state.Toggle("Region", "North"));
        Assert.Equal("Filtered by Region: North", cut.Find(".dx-filterbar-sr").TextContent);

        await cut.InvokeAsync(() => state.Highlighting = true);

        Assert.Equal("Highlighting Region: North", cut.Find(".dx-filterbar-sr").TextContent);
    }
}
