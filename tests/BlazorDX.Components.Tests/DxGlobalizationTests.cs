using System.Globalization;
using BlazorDX.Components;
using BlazorDX.Interop;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Culture-aware formatting/parsing and RTL direction.</summary>
public sealed class DxGlobalizationTests : AsyncBunitContext
{
    private static readonly CultureInfo De = new("de-DE");

    public DxGlobalizationTests()
    {
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
    }

    [Fact]
    public void Numeric_formats_for_the_bound_culture()
    {
        IRenderedComponent<DxNumeric<decimal>> num = Render<DxNumeric<decimal>>(parameters => parameters
            .Add(n => n.Value, 1234.5m)
            .Add(n => n.Format, "N2")
            .Add(n => n.Culture, De));

        // de-DE: '.' groups, ',' is the decimal separator.
        Assert.Equal("1.234,50", num.Find(".dx-num-input").GetAttribute("value"));
    }

    [Fact]
    public void Numeric_parses_culture_specific_input()
    {
        decimal? bound = null;
        IRenderedComponent<DxNumeric<decimal>> num = Render<DxNumeric<decimal>>(parameters => parameters
            .Add(n => n.Culture, De)
            .Add(n => n.ValueChanged, v => bound = v));

        num.Find(".dx-num-input").Change("9,5");   // comma decimal
        Assert.Equal(9.5m, bound);
    }

    // .NET reads a group separator anywhere before the decimal point, so a German "12.5" was 125 and an English "1,5"
    // 15 (DX-53). A separator is taken only where the culture writes one: groups of its sizes, India's 3 then 2s.
    [Theory]
    [InlineData("de-DE", "12.5", null)]
    [InlineData("de-DE", "1.2345", null)]
    [InlineData("en-US", "1,5", null)]
    [InlineData("de-AT", "12.5", null)]           // '.' groups an Austrian price, so .NET reads it in any number
    [InlineData("de-DE", "1.234,5", 1234.5)]      // N2's own text edits back
    [InlineData("en-US", "1,234.5", 1234.5)]
    [InlineData("hi-IN", "1,00,000.5", 100000.5)]
    [InlineData("fr-FR", "1 234,5", 1234.5)]      // a typed space for the narrow no-break one
    [InlineData("en-DE", "1,5", 1.5)]             // a price's group separator that is the number's decimal point
    public void Numeric_refuses_a_group_separator_where_the_culture_writes_none(string culture, string typed, double? expected)
    {
        using CultureScope scope = CultureScope.For(culture);
        decimal? bound = null;
        IRenderedComponent<DxNumeric<decimal>> num = Render<DxNumeric<decimal>>(parameters => parameters
            .Add(n => n.Value, 7m)
            .Add(n => n.Format, "N2")
            .Add(n => n.ValueChanged, v => bound = v));

        num.Find(".dx-num-input").Change(typed);
        Assert.Equal(expected is { } value ? (decimal)value : 7m, bound);   // refused: the last value stays
    }

    [Fact]
    public void Numeric_defaults_to_invariant_friendly_current_culture()
    {
        // Without a Culture, the invariant '.' decimal round-trips under the invariant culture.
        using CultureScope scope = CultureScope.Invariant();
        decimal? bound = null;
        IRenderedComponent<DxNumeric<decimal>> num = Render<DxNumeric<decimal>>(parameters => parameters
            .Add(n => n.ValueChanged, v => bound = v));

        num.Find(".dx-num-input").Change("12.5");
        Assert.Equal(12.5m, bound);
    }

    [Fact]
    public void ThemeProvider_sets_the_text_direction()
    {
        IRenderedComponent<DxThemeProvider> theme = Render<DxThemeProvider>(parameters => parameters
            .Add(t => t.Direction, "rtl")
            .Add(t => t.ChildContent, (Microsoft.AspNetCore.Components.RenderFragment)(b => b.AddContent(0, "x"))));

        Assert.Equal("rtl", theme.Find(".dx-theme-root").GetAttribute("dir"));
    }

    [Fact]
    public void DatePicker_month_label_uses_the_bound_culture()
    {
        IRenderedComponent<DxDatePicker> picker = Render<DxDatePicker>(parameters => parameters
            .Add(p => p.Culture, De));

        picker.Find(".dx-date-trigger").Click();   // open the calendar

        DateOnly firstOfMonth = new(DateOnly.FromDateTime(DateTime.Today).Year, DateOnly.FromDateTime(DateTime.Today).Month, 1);
        string expected = firstOfMonth.ToString("MMMM yyyy", De);   // e.g. "Juni 2026"
        Assert.Equal(expected, picker.Find(".dx-date-month").TextContent);
    }
}
