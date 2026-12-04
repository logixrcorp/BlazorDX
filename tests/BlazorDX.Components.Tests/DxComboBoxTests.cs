using BlazorDX.Components;
using BlazorDX.Interop;
using BlazorDX.Primitives.Overlays;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Render + typeahead filtering for the combo box (no-op browser bridges).</summary>
public sealed class DxComboBoxTests : AsyncBunitContext
{
    private static readonly IReadOnlyList<ListOption<string>> Options =
    [
        new ListOption<string>("ATX", "Austin"),
        new ListOption<string>("BER", "Berlin"),
        new ListOption<string>("BRN", "Brno"),
        new ListOption<string>("DEN", "Denver"),
    ];

    public DxComboBoxTests()
    {
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
    }

    [Fact]
    public void Renders_a_combobox_input()
    {
        IRenderedComponent<DxComboBox<string>> combo = Render<DxComboBox<string>>(parameters => parameters
            .Add(c => c.Items, Options)
            .Add(c => c.Placeholder, "Type a city..."));

        var input = combo.Find("input[role=combobox]");
        Assert.Equal("Type a city...", input.GetAttribute("placeholder"));
    }

    [Fact]
    public void Typing_filters_options_case_insensitively()
    {
        IRenderedComponent<DxComboBox<string>> combo = Render<DxComboBox<string>>(parameters => parameters
            .Add(c => c.Items, Options));

        combo.Find("input[role=combobox]").Input("b");

        var options = combo.FindAll("[role=option]");
        Assert.Equal(2, options.Count);                    // Berlin, Brno (both contain "b")
        Assert.Contains("Berlin", combo.Markup);
        Assert.Contains("Brno", combo.Markup);
        Assert.DoesNotContain("Austin", combo.Markup);
    }

    [Fact]
    public void Selecting_a_filtered_option_raises_ValueChanged()
    {
        string? bound = null;
        IRenderedComponent<DxComboBox<string>> combo = Render<DxComboBox<string>>(parameters => parameters
            .Add(c => c.Items, Options)
            .Add(c => c.ValueChanged, value => bound = value));

        combo.Find("input[role=combobox]").Input("den");
        combo.FindAll("[role=option]")[0].Click();   // select on the up-event (WCAG 2.5.2)

        Assert.Equal("DEN", bound);
    }

    [Fact]
    public void Tab_closes_the_list_which_is_never_a_Tab_stop()
    {
        IRenderedComponent<DxComboBox<string>> combo = Render<DxComboBox<string>>(parameters => parameters
            .Add(c => c.Items, Options));
        combo.Find("input[role=combobox]").Focus();

        // Chromium tabs to a scroller that has no focusable child; focus belongs in the input.
        Assert.Equal("-1", combo.Find("[role=listbox]").GetAttribute("tabindex"));
        combo.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        Assert.Equal("false", combo.Find("input[role=combobox]").GetAttribute("aria-expanded"));
    }

    [Fact]
    public async Task Reopened_while_its_list_is_leaving_the_list_stays()
    {
        // PresenceBoundary released a leaving list on its timer even when it was shown again, so the input said
        // aria-expanded="true", with aria-controls naming a list no longer in the document.
        IRenderedComponent<DxComboBox<string>> combo = Render<DxComboBox<string>>(parameters => parameters
            .Add(c => c.Items, Options)
            .Add(c => c.ExitDurationMs, 30));
        combo.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        combo.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        combo.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        await Task.Delay(300);

        string controls = combo.Find("input[role=combobox]").GetAttribute("aria-controls")!;
        Assert.Single(combo.FindAll($"#{controls}"));
    }

    [Fact]
    public void Shows_no_matches_message_when_filter_excludes_all()
    {
        IRenderedComponent<DxComboBox<string>> combo = Render<DxComboBox<string>>(parameters => parameters
            .Add(c => c.Items, Options));

        combo.Find("input[role=combobox]").Input("zzz");

        Assert.Contains("No matches", combo.Markup);
        Assert.Empty(combo.FindAll("[role=option]"));
    }
}
