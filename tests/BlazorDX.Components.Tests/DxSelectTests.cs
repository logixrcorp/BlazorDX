using BlazorDX.Components;
using BlazorDX.Interop;
using BlazorDX.Primitives.Overlays;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Render + interaction for the styled single-select (no-op browser bridges).</summary>
public sealed class DxSelectTests : AsyncBunitContext
{
    private static readonly IReadOnlyList<ListOption<string>> Options =
    [
        new ListOption<string>("ATX", "Austin"),
        new ListOption<string>("CAI", "Cairo", Disabled: true),
        new ListOption<string>("DEN", "Denver"),
    ];

    public DxSelectTests()
    {
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
    }

    [Fact]
    public void Shows_placeholder_until_a_value_is_set()
    {
        IRenderedComponent<DxSelect<string>> select = Render<DxSelect<string>>(parameters => parameters
            .Add(s => s.Items, Options)
            .Add(s => s.Placeholder, "Choose..."));

        string trigger = select.Find(".dx-select-trigger").OuterHtml;
        Assert.Contains("Choose...", trigger);
        Assert.Contains("dx-select-placeholder", trigger);
    }

    [Fact]
    public void Displays_the_selected_option_text()
    {
        IRenderedComponent<DxSelect<string>> select = Render<DxSelect<string>>(parameters => parameters
            .Add(s => s.Items, Options)
            .Add(s => s.Value, "DEN"));

        Assert.Contains("Denver", select.Find(".dx-select-trigger").OuterHtml);
    }

    [Fact]
    public void Clicking_an_option_raises_ValueChanged()
    {
        string? bound = null;
        IRenderedComponent<DxSelect<string>> select = Render<DxSelect<string>>(parameters => parameters
            .Add(s => s.Items, Options)
            .Add(s => s.ValueChanged, value => bound = value));

        select.Find(".dx-select-trigger").Click();        // open
        var options = select.FindAll("[role=option]");
        options[2].Click();                                // choose "Denver"

        Assert.Equal("DEN", bound);
    }

    [Fact]
    public void Tab_on_an_open_select_chooses_the_focused_option_and_closes_it()
    {
        // The select-only combobox pattern: Tab chooses, then focus moves on (DX-17; Tab only closed it).
        string? bound = null;
        IRenderedComponent<DxSelect<string>> select = Render<DxSelect<string>>(parameters => parameters
            .Add(s => s.Items, Options)
            .Add(s => s.ValueChanged, value => bound = value));

        select.Find(".dx-select-trigger").Click();                                  // open on Austin
        select.Find(".dx-select-panel").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // Denver (Cairo is disabled)
        select.Find(".dx-select-panel").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        Assert.Equal("DEN", bound);
        Assert.Equal("false", select.Find(".dx-select-trigger").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Selected_option_is_marked_aria_selected_when_open()
    {
        IRenderedComponent<DxSelect<string>> select = Render<DxSelect<string>>(parameters => parameters
            .Add(s => s.Items, Options)
            .Add(s => s.Value, "ATX"));

        select.Find(".dx-select-trigger").Click();         // open the listbox
        var options = select.FindAll("[role=option]");
        Assert.Equal("true", options[0].GetAttribute("aria-selected"));
        Assert.Equal("false", options[2].GetAttribute("aria-selected"));
    }

    [Theory]
    [InlineData("click")]
    [InlineData("ArrowDown")]
    public async Task Opening_with_a_disabled_bound_value_returns_and_starts_on_the_first_enabled_option(string how)
    {
        // CO-01: the walk to the bound option never reached a disabled one and spun forever. The handler runs on a
        // pool thread with a 5 s limit, in its own context that is only disposed once it returned, so a regression
        // fails the test instead of hanging the run.
        BunitContext context = new();
        context.Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        context.Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
        IRenderedComponent<DxSelect<string>> select = context.Render<DxSelect<string>>(parameters => parameters
            .Add(s => s.Items, Options)
            .Add(s => s.Value, "CAI"));
        var trigger = select.Find(".dx-select-trigger");

        await Task.Run(() =>
        {
            if (how == "click")
            {
                trigger.Click();
            }
            else
            {
                trigger.KeyDown(new KeyboardEventArgs { Key = how });
            }
        }).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("true", select.Find(".dx-select-trigger").GetAttribute("aria-expanded"));
        Assert.Equal("0", select.FindAll("[role=option]")[0].GetAttribute("tabindex"));
        await context.DisposeAsync();
    }
}
