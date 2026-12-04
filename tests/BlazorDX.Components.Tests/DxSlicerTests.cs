using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>DxSlicer (DX-8): list, dropdown, date and number ranges reading and writing a DxFilterScope's field.</summary>
public sealed class DxSlicerTests : AsyncBunitContext
{
    private static readonly string[] Regions = ["North", "South", "East", "West"];

    private readonly FilterState state = new();

    public DxSlicerTests()
    {
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<DxFilterScope> Slicer(string field, IReadOnlyList<string> items, SlicerMode mode = SlicerMode.List) =>
        Render<DxFilterScope>(p => p
            .Add(s => s.State, state)
            .AddChildContent(b =>
            {
                b.OpenComponent<DxSlicer>(0);
                b.AddComponentParameter(1, nameof(DxSlicer.Field), field);
                b.AddComponentParameter(2, nameof(DxSlicer.Items), items);
                b.AddComponentParameter(3, nameof(DxSlicer.Mode), mode);
                b.CloseComponent();
            }));

    private static string Csv(IEnumerable<string> values) => string.Join(",", values);

    private static string Checked(IRenderedComponent<DxFilterScope> cut) =>
        Csv(cut.FindAll(".dx-slicer-item").Where(l => l.QuerySelector("input")!.HasAttribute("checked")).Select(l => l.TextContent));

    // ---- List ----

    [Fact]
    public void List_is_a_fieldset_of_native_checkboxes_whose_ticks_write_the_field_and_update_the_count()
    {
        IRenderedComponent<DxFilterScope> cut = Slicer("Region", Regions);
        Assert.Equal("Region", cut.Find("fieldset.dx-slicer > legend").TextContent);
        Assert.Equal(4, cut.FindAll(".dx-slicer-item input[type=checkbox]").Count);
        IElement count = cut.Find(".dx-slicer-count");
        Assert.Equal("status", count.GetAttribute("role"));
        Assert.Equal("0 of 4 selected", count.TextContent);
        Assert.Equal("true", cut.Find(".dx-slicer-clear").GetAttribute("aria-disabled"));

        cut.FindAll(".dx-slicer-item input")[1].Change(true);
        cut.FindAll(".dx-slicer-item input")[2].Change(true);

        Assert.Equal(["East", "South"], state.Values("Region"));
        Assert.Equal("South,East", Checked(cut));
        Assert.Equal("2 of 4 selected", cut.Find(".dx-slicer-count").TextContent);
        Assert.False(cut.Find(".dx-slicer-clear").HasAttribute("aria-disabled"));

        cut.FindAll(".dx-slicer-item input")[1].Change(false);
        Assert.Equal(["East"], state.Values("Region"));
    }

    [Fact]
    public void Search_narrows_the_list_and_Select_all_adds_only_what_it_shows()
    {
        IRenderedComponent<DxFilterScope> cut = Slicer("Region", Regions);
        IElement search = cut.Find("input[type=search]");
        Assert.Equal("Search Region", search.GetAttribute("aria-label"));
        Assert.Equal(string.Empty, cut.Find(".dx-slicer-empty").TextContent);

        cut.FindAll(".dx-slicer-item input")[0].Change(true);   // North
        search.Input("ST");                                      // East, West (case-insensitive)
        Assert.Equal("East,West", Csv(cut.FindAll(".dx-slicer-item").Select(l => l.TextContent)));

        cut.Find(".dx-slicer-all").Click();
        Assert.Equal(["East", "North", "West"], state.Values("Region"));

        cut.Find("input[type=search]").Input("zzz");
        Assert.Empty(cut.FindAll(".dx-slicer-item"));
        IElement empty = cut.Find(".dx-slicer-empty");
        Assert.Equal("status", empty.GetAttribute("role"));
        Assert.Equal("No matches", empty.TextContent);
    }

    [Fact]
    public async Task Clear_stops_the_field_filtering_and_a_change_made_elsewhere_shows_in_the_list()
    {
        IRenderedComponent<DxFilterScope> cut = Slicer("Region", Regions);

        // A chart click or a filter bar chip changes the state outside the slicer.
        await cut.InvokeAsync(() => state.Toggle("Region", "West"));
        Assert.Equal("West", Checked(cut));

        cut.Find(".dx-slicer-clear").Click();

        Assert.Empty(state.Fields);
        Assert.Equal(string.Empty, Checked(cut));
        Assert.Equal("true", cut.Find(".dx-slicer-clear").GetAttribute("aria-disabled"));
    }

    // A component with no parameters is not re-rendered by its parent; the scope's cascade still
    // reaches the slicer inside it.
    private sealed class Nested : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<DxSlicer>(0);
            builder.AddComponentParameter(1, nameof(DxSlicer.Field), "Region");
            builder.AddComponentParameter(2, nameof(DxSlicer.Items), Regions);
            builder.CloseComponent();
        }
    }

    [Fact]
    public async Task A_slicer_the_scope_does_not_rerender_still_follows_the_state()
    {
        IRenderedComponent<DxFilterScope> cut = Render<DxFilterScope>(p => p
            .Add(s => s.State, state)
            .AddChildContent(b =>
            {
                b.OpenComponent<Nested>(0);
                b.CloseComponent();
            }));

        await cut.InvokeAsync(() => state.Toggle("Region", "East"));

        Assert.Equal("East", Checked(cut));
        Assert.Equal("1 of 4 selected", cut.Find(".dx-slicer-count").TextContent);
    }

    [Fact]
    public void Renders_nothing_outside_a_scope()
    {
        IRenderedComponent<DxSlicer> cut = Render<DxSlicer>(p => p.Add(s => s.Field, "Region").Add(s => s.Items, Regions));
        Assert.Empty(cut.Markup.Trim());
    }

    // ---- Dropdown ----

    [Fact]
    public async Task Dropdown_is_DX9s_multiselect_bound_to_the_field()
    {
        IRenderedComponent<DxFilterScope> cut = Slicer("Region", Regions, SlicerMode.Dropdown);
        IElement combo = cut.Find("input[role=combobox]");
        Assert.Equal("Region", combo.GetAttribute("aria-label"));
        Assert.False(cut.Find(".dx-slicer-count").HasAttribute("role"));   // the multiselect's own status speaks
        Assert.Empty(cut.FindAll(".dx-slicer-clear"));                     // and it has its own Clear

        combo.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.FindAll("[role=option]").Single(o => o.TextContent == "East").Click();

        Assert.Equal(["East"], state.Values("Region"));
        Assert.Equal("1 of 4 selected", cut.Find(".dx-slicer-count").TextContent);

        await cut.InvokeAsync(() => state.Toggle("Region", "North"));
        Assert.Equal("East,North", Csv(cut.FindAll(".dx-chip-label").Select(c => c.TextContent)));
    }

    // ---- Ranges ----

    [Fact]
    public void Number_range_selects_the_values_inside_it_and_an_empty_range_matches_no_row()
    {
        string[] amounts = ["5", "10", "12.5", "40", "n/a"];
        Dictionary<string, Func<string, string>> keys = new() { ["Amount"] = a => a };
        IRenderedComponent<DxFilterScope> cut = Slicer("Amount", amounts, SlicerMode.NumberRange);
        IReadOnlyList<IElement> inputs = cut.FindAll(".dx-slicer-bound input");
        Assert.Equal(["number", "number"], inputs.Select(i => i.GetAttribute("type")));
        Assert.Equal("5", inputs[0].GetAttribute("min"));
        Assert.Equal("40", inputs[1].GetAttribute("max"));
        Assert.Equal("any", inputs[0].GetAttribute("step"));
        Assert.Equal(["From", "To"], cut.FindAll(".dx-slicer-bound").Select(l => l.TextContent));

        inputs[0].Change("10");                                   // open-ended: 10 and up
        Assert.Equal(["10", "12.5", "40"], state.Apply(amounts, keys));
        Assert.Equal(["10–"], state.Values("Amount"));

        cut.FindAll(".dx-slicer-bound input")[1].Change("20");
        Assert.Equal(["10", "12.5"], state.Apply(amounts, keys));
        Assert.Equal("2 of 5 selected", cut.Find(".dx-slicer-count").TextContent);

        // Between two values: the filter matches nothing rather than everything.
        cut.FindAll(".dx-slicer-bound input")[0].Change("13");
        Assert.Empty(state.Apply(amounts, keys));
        Assert.Equal("13", cut.FindAll(".dx-slicer-bound input")[0].GetAttribute("value"));
        Assert.Equal("0 of 5 selected", cut.Find(".dx-slicer-count").TextContent);

        cut.FindAll(".dx-slicer-bound input")[0].Change(string.Empty);
        cut.FindAll(".dx-slicer-bound input")[1].Change(string.Empty);
        Assert.Empty(state.Fields);
    }

    [Fact]
    public async Task Date_range_reads_a_selection_made_elsewhere_back_as_its_bounds_and_Clear_empties_them()
    {
        string[] dates = ["2026-01-02", "2026-01-06", "2026-01-10", "2026-01-14"];
        IRenderedComponent<DxFilterScope> cut = Slicer("Date", dates, SlicerMode.DateRange);
        IReadOnlyList<IElement> inputs = cut.FindAll(".dx-slicer-bound input");
        Assert.Equal("date", inputs[0].GetAttribute("type"));
        Assert.Equal("2026-01-02", inputs[0].GetAttribute("min"));
        Assert.Equal("2026-01-14", inputs[1].GetAttribute("max"));

        inputs[0].Change("2026-01-05");
        cut.FindAll(".dx-slicer-bound input")[1].Change("2026-01-11");
        Assert.Equal(["2026-01-06", "2026-01-10"], state.Apply(dates, new Dictionary<string, Func<string, string>> { ["Date"] = d => d }));
        Assert.Equal("2026-01-05", cut.FindAll(".dx-slicer-bound input")[0].GetAttribute("value"));   // kept as typed

        await cut.InvokeAsync(() => state.Set("Date", ["2026-01-14", "2026-01-02"]));
        Assert.Equal(["2026-01-02", "2026-01-14"], cut.FindAll(".dx-slicer-bound input").Select(i => i.GetAttribute("value")));

        cut.Find(".dx-slicer-clear").Click();
        Assert.Empty(state.Fields);
        Assert.Equal(["", ""], cut.FindAll(".dx-slicer-bound input").Select(i => i.GetAttribute("value")));
    }

    private sealed record Sale(string Region, string Amount);

    private static readonly Sale[] Sales = [new("North", "400"), new("North", "500"), new("South", "450"), new("South", "600")];

    private static readonly Dictionary<string, Func<Sale, string>> SaleKeys = new() { ["Region"] = s => s.Region, ["Amount"] = s => s.Amount };

    private string Shown(string? except = null) =>
        string.Join(";", state.Apply(Sales, SaleKeys, except).Select(s => $"{s.Region}:{s.Amount}"));

    private static string[] Bounds(IRenderedComponent<DxFilterScope> cut) =>
        [.. cut.FindAll(".dx-slicer-bound input").Select(i => i.GetAttribute("value") ?? string.Empty)];

    [Fact]
    public void A_range_filters_by_the_range_so_values_its_Items_lacked_still_match_and_the_typed_bounds_stay()
    {
        // The Amount slicer's Items are cross-filtered by Region, as DX-7's Apply(except) documents.
        IRenderedComponent<DxFilterScope> cut = Render<DxFilterScope>(p => p
            .Add(s => s.State, state)
            .AddChildContent(b =>
            {
                b.OpenComponent<DxSlicer>(0);
                b.AddComponentParameter(1, nameof(DxSlicer.Field), "Region");
                b.AddComponentParameter(2, nameof(DxSlicer.Items), new[] { "North", "South" });
                b.CloseComponent();
                b.OpenComponent<DxSlicer>(3);
                b.AddComponentParameter(4, nameof(DxSlicer.Field), "Amount");
                b.AddComponentParameter(5, nameof(DxSlicer.Items), state.Apply(Sales, SaleKeys, except: "Amount").Select(s => s.Amount).ToArray());
                b.AddComponentParameter(6, nameof(DxSlicer.Mode), SlicerMode.NumberRange);
                b.CloseComponent();
            }));

        cut.FindAll(".dx-slicer-item input")[0].Change(true);                // North
        cut.FindAll(".dx-slicer-bound input")[0].Change("420");
        cut.FindAll(".dx-slicer-bound input")[1].Change("700");
        Assert.Equal("North:500", Shown());
        Assert.Equal("North:500;South:450;South:600", Shown(except: "Region"));   // the region chart
        Assert.Equal(["420–700"], state.Values("Amount"));                         // one short chip

        cut.FindAll(".dx-slicer-item input")[1].Change(true);                // South
        Assert.Equal("North:500;South:450;South:600", Shown());
        Assert.Equal(["420", "700"], Bounds(cut));
        Assert.Equal("3 of 4 selected", cut.FindAll(".dx-slicer-count")[1].TextContent);
    }

    [Fact]
    public void New_Items_keep_the_typed_bounds_and_a_range_that_matched_nothing_matches_a_new_value_inside_it()
    {
        string[] items = ["5", "10", "40"];
        IRenderedComponent<DxFilterScope> cut = Render<DxFilterScope>(p => p
            .Add(s => s.State, state)
            .AddChildContent(b =>
            {
                b.OpenComponent<DxSlicer>(0);
                b.AddComponentParameter(1, nameof(DxSlicer.Field), "Amount");
                b.AddComponentParameter(2, nameof(DxSlicer.Items), items);
                b.AddComponentParameter(3, nameof(DxSlicer.Mode), SlicerMode.NumberRange);
                b.CloseComponent();
            }));
        Dictionary<string, Func<string, string>> keys = new() { ["Amount"] = a => a };

        cut.FindAll(".dx-slicer-bound input")[0].Change("13");
        cut.FindAll(".dx-slicer-bound input")[1].Change("15");
        Assert.Empty(state.Apply(items, keys));

        items = ["5", "10", "14", "20", "40"];                                // a data refresh
        cut.Render(_ => { });
        Assert.Equal(["13", "15"], Bounds(cut));
        Assert.Equal(["14"], state.Apply(items, keys));

        cut.FindAll(".dx-slicer-bound input")[1].Change("50");
        items = ["5", "10", "20", "40", "45"];
        cut.Render(_ => { });
        Assert.Equal(["13", "50"], Bounds(cut));
        Assert.Equal(["20", "40", "45"], state.Apply(items, keys));
    }
}
