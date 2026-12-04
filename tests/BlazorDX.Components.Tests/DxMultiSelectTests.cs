using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Interop;
using BlazorDX.Primitives.Overlays;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Chips, filtering, keyboard and Select all / Clear for the multi-select (no-op browser bridges).</summary>
public sealed class DxMultiSelectTests : AsyncBunitContext
{
    private static readonly IReadOnlyList<ListOption<string>> Options =
    [
        new ListOption<string>("ATX", "Austin"),
        new ListOption<string>("BER", "Berlin"),
        new ListOption<string>("BRN", "Brno"),
        new ListOption<string>("CAI", "Cairo", Disabled: true),
        new ListOption<string>("DEN", "Denver"),
    ];

    private IReadOnlyCollection<string> bound = [];

    public DxMultiSelectTests()
    {
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Shows_chosen_values_as_chips_and_the_rest_as_plus_n()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create(["DEN", "ATX", "BER"], maxChips: 2);

        IReadOnlyList<IElement> chips = select.FindAll(".dx-chip-label");
        Assert.Equal("Denver,Austin", Csv(chips.Select(c => c.TextContent)));   // chosen order, not option order
        Assert.Equal("+1", select.Find(".dx-ms-more").TextContent);
        Assert.Equal("Remove Denver", select.FindAll(".dx-chip-remove")[0].GetAttribute("aria-label"));
        Assert.Equal("3 selected", select.Find("[role=status]").TextContent);
    }

    [Fact]
    public void Closed_combobox_points_at_nothing_and_open_one_at_a_multiselectable_listbox()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create([]);
        IElement input = Input(select);
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        input = Input(select);
        IElement listbox = select.Find("[role=listbox]");
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal(listbox.Id, input.GetAttribute("aria-controls"));
        Assert.Equal("true", listbox.GetAttribute("aria-multiselectable"));
        IReadOnlyList<IElement> options = select.FindAll("[role=option]");
        Assert.Equal("Select all", options[0].TextContent);
        Assert.Equal(options[0].Id, input.GetAttribute("aria-activedescendant"));
        Assert.Equal("true", options[4].GetAttribute("aria-disabled"));          // Cairo
    }

    [Fact]
    public void Typing_filters_and_makes_the_first_match_active()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create([]);

        Input(select).Input("br");

        IReadOnlyList<IElement> options = select.FindAll("[role=option]");
        Assert.Equal("Select all,Brno", Csv(options.Select(o => o.TextContent)));
        Assert.Equal(options[1].Id, Input(select).GetAttribute("aria-activedescendant"));

        Input(select).Input("zzz");
        IElement empty = select.Find("[role=option]");
        Assert.Equal("No matches", empty.TextContent);
        Assert.Equal("true", empty.GetAttribute("aria-disabled"));
    }

    [Fact]
    public void Space_toggles_with_an_empty_filter_and_its_input_event_is_dropped()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create([]);
        Input(select).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // open: Select all active
        Input(select).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // Austin

        Input(select).KeyDown(new KeyboardEventArgs { Key = " " });
        Input(select).Input(" ");                                              // the browser's echo of that Space

        Assert.Equal("ATX", Csv(bound));
        Assert.Equal(string.Empty, Input(select).GetAttribute("value"));
        Assert.Equal("true", select.FindAll("[role=option]")[1].GetAttribute("aria-selected"));
    }

    [Fact]
    public void Space_types_while_filtering_until_an_arrow_key_moves()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create([]);
        Input(select).Input("b");

        Input(select).KeyDown(new KeyboardEventArgs { Key = " " });
        Assert.Empty(bound);                                                   // a space in the filter

        Input(select).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // Berlin -> Brno
        Input(select).KeyDown(new KeyboardEventArgs { Key = " " });
        Assert.Equal("BRN", Csv(bound));
    }

    [Fact]
    public void Enter_and_click_toggle_but_a_disabled_option_does_not()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create(["ATX"]);
        Input(select).Input("den");
        Input(select).KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Equal("ATX,DEN", Csv(bound));

        Input(select).Input("a");
        select.FindAll("[role=option]").Single(o => o.TextContent == "Austin").Click();
        Assert.Equal("DEN", Csv(bound));

        IElement cairo = select.FindAll("[role=option]").Single(o => o.TextContent == "Cairo");
        Assert.Throws<MissingEventHandlerException>(() => cairo.Click());
    }

    [Fact]
    public void Backspace_in_an_empty_filter_removes_the_last_chip_and_says_so()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create(["ATX", "DEN"]);

        Input(select).KeyDown(new KeyboardEventArgs { Key = "Backspace" });

        Assert.Equal("ATX", Csv(bound));
        Assert.Equal("Denver removed, 1 selected", select.Find("[role=status]").TextContent);

        Input(select).Input("a");
        Input(select).KeyDown(new KeyboardEventArgs { Key = "Backspace" });    // edits the filter instead
        Assert.Equal("ATX", Csv(bound));
    }

    [Fact]
    public void A_chips_remove_button_removes_that_value()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create(["ATX", "BER", "DEN"]);

        select.FindAll(".dx-chip-remove")[1].Click();

        Assert.Equal("ATX,DEN", Csv(bound));
        Assert.Equal("Austin,Denver", Csv(select.FindAll(".dx-chip-label").Select(c => c.TextContent)));
    }

    [Fact]
    public void Select_all_toggles_the_visible_enabled_options_and_clear_empties()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create(["DEN"]);
        Input(select).Input("b");
        select.FindAll("[role=option]")[0].Click();                            // Select all (filtered)
        Assert.Equal("DEN,BER,BRN", Csv(bound));
        Assert.Equal("true", select.FindAll("[role=option]")[0].GetAttribute("aria-selected"));

        select.FindAll("[role=option]")[0].Click();                            // all shown chosen: deselect them
        Assert.Equal("DEN", Csv(bound));

        Input(select).KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Input(select).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        select.FindAll("[role=option]")[0].Click();                            // unfiltered: never Cairo
        Assert.Equal("DEN,ATX,BER,BRN", Csv(bound));

        select.Find(".dx-ms-clear").Click();
        Assert.Empty(bound);
        Assert.Empty(select.FindAll(".dx-ms-clear"));
    }

    [Fact]
    public void Escape_closes_and_clears_the_filter()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create([]);
        Input(select).Input("den");

        Input(select).KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal("false", Input(select).GetAttribute("aria-expanded"));
        Assert.Equal(string.Empty, Input(select).GetAttribute("value"));
        select.WaitForAssertion(() => Assert.Empty(select.FindAll("[role=listbox]")));   // after the exit motion
    }

    [Fact]
    public void Tab_closes_the_list_which_is_never_a_Tab_stop()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create([]);
        Input(select).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        // Chromium tabs to a scroller that has no focusable child: the closing panel, then the body.
        Assert.Equal("-1", select.Find("[role=listbox]").GetAttribute("tabindex"));

        Input(select).KeyDown(new KeyboardEventArgs { Key = "Tab" });

        Assert.Equal("false", Input(select).GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Removing_a_chip_or_clearing_returns_focus_to_the_input()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create(["ATX", "BER"]);
        string? input = Input(select).GetAttribute("blazor:elementReference");

        select.FindAll(".dx-chip-remove")[0].Click();                          // the focused button goes away
        select.Find(".dx-ms-clear").Click();                                   // and so does Clear

        IReadOnlyList<JSRuntimeInvocation> focused = JSInterop.VerifyFocusAsyncInvoke(2);
        Assert.All(focused, call => Assert.Equal(input, ((ElementReference)call.Arguments[0]!).Id));
    }

    [Fact]
    public void New_items_while_open_and_filtered_keep_the_active_option_shown()
    {
        IRenderedComponent<DxMultiSelect<string>> select = Create([]);
        Input(select).Input("b");
        Input(select).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // Berlin -> Brno, option 3
        IReadOnlyList<ListOption<string>> swapped =
        [
            new ListOption<string>("OSL", "Oslo"),
            new ListOption<string>("BOS", "Boston"),
            new ListOption<string>("LIM", "Lima"),                             // option 3 now, hidden by "b"
            new ListOption<string>("BRU", "Brussels"),
        ];

        select.Render(parameters => parameters.Add(m => m.Items, swapped));

        string active = Input(select).GetAttribute("aria-activedescendant")!;
        Assert.Equal("Boston", select.Find("#" + active).TextContent);         // the first match, as when typing
        Input(select).KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Equal("BOS", Csv(bound));

        select.Render(parameters => parameters.Add(m => m.Items, []));         // nothing left to point at
        Assert.False(Input(select).HasAttribute("aria-activedescendant"));
    }

    private static string Csv(IEnumerable<string> values) => string.Join(",", values);

    private static IElement Input(IRenderedComponent<DxMultiSelect<string>> select) => select.Find("input[role=combobox]");

    private IRenderedComponent<DxMultiSelect<string>> Create(IReadOnlyCollection<string> values, int maxChips = 3)
    {
        bound = values;
        return Render<DxMultiSelect<string>>(parameters => parameters
            .Add(m => m.Items, Options)
            .Add(m => m.Values, values)
            .Add(m => m.MaxVisibleChips, maxChips)
            .Add(m => m.ValuesChanged, values => bound = values));
    }
}
