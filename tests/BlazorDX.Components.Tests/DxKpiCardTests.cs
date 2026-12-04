using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// <see cref="DxKpiCard"/>: culture formatting, the change's direction (icon and words) and its
/// good/bad tone, the target progress, the sparkline, the drill button and the live region.
/// </summary>
public sealed class DxKpiCardTests : AsyncBunitContext
{
    private IRenderedComponent<DxKpiCard> Kpi(Action<ComponentParameterCollectionBuilder<DxKpiCard>> extra) =>
        Render<DxKpiCard>(p =>
        {
            p.Add(c => c.Label, "Revenue");
            extra(p);
        });

    [Fact]
    public void Value_is_formatted_with_the_format_and_the_current_culture()
    {
        using CultureScope _ = CultureScope.For("de-DE");

        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.Value, 1234567.5).Add(c => c.Format, "N1"));

        Assert.Equal("1.234.567,5", kpi.Find(".dx-kpi-value").TextContent);
        Assert.Equal("Revenue", kpi.Find(".dx-kpi-label").TextContent);
        Assert.Contains("dx-card", kpi.Find(".dx-kpi").ClassName);
    }

    [Theory]
    [InlineData(112.4, true, "▲", "Up 12.4% vs last month", "dx-kpi-good", "favorable")]
    [InlineData(112.4, false, "▲", "Up 12.4% vs last month", "dx-kpi-bad", "unfavorable")]
    [InlineData(80, true, "▼", "Down 20.0% vs last month", "dx-kpi-bad", "unfavorable")]
    [InlineData(80, false, "▼", "Down 20.0% vs last month", "dx-kpi-good", "favorable")]
    public void Change_has_icon_words_and_a_tone_set_by_HigherIsBetter(
        double value, bool higherIsBetter, string glyph, string words, string tone, string judgement)
    {
        using CultureScope _ = CultureScope.For("en-US");

        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p
            .Add(c => c.Value, value)
            .Add(c => c.Previous, 100)
            .Add(c => c.ComparisonLabel, "vs last month")
            .Add(c => c.HigherIsBetter, higherIsBetter));

        IElement change = kpi.Find(".dx-kpi-change");
        Assert.Contains(tone, change.ClassName);
        IElement icon = change.QuerySelector(".dx-kpi-icon")!;
        Assert.Equal(glyph, icon.TextContent);
        Assert.Equal("true", icon.GetAttribute("aria-hidden"));
        // The judgement is visible text, so good and bad differ by more than colour (WCAG 1.4.1).
        Assert.Contains($"{words}, {judgement}", change.TextContent);
        Assert.Equal(", " + judgement, change.QuerySelector(".dx-kpi-judgement")!.TextContent);
    }

    [Theory]
    [InlineData(double.NaN, 100)]
    [InlineData(5, double.NaN)]
    [InlineData(double.PositiveInfinity, double.PositiveInfinity)]
    public void A_non_finite_change_is_not_shown_and_does_not_throw(double value, double previous)
    {
        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.Value, value).Add(c => c.Previous, previous));

        Assert.Single(kpi.FindAll(".dx-kpi-value"));
        Assert.Empty(kpi.FindAll(".dx-kpi-change"));
    }

    [Fact]
    public void No_change_is_neutral_with_no_judgement()
    {
        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.Value, 50).Add(c => c.Previous, 50));

        IElement change = kpi.Find(".dx-kpi-change");
        Assert.Contains("dx-kpi-neutral", change.ClassName);
        Assert.Equal("=No change", change.TextContent);
        Assert.Null(change.QuerySelector(".dx-kpi-judgement"));
    }

    [Fact]
    public void Change_from_zero_is_the_absolute_change_in_the_value_format()
    {
        using CultureScope _ = CultureScope.For("en-US");

        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.Value, 1200).Add(c => c.Previous, 0));

        Assert.Contains("Up 1,200", kpi.Find(".dx-kpi-change").TextContent);
    }

    [Fact]
    public void Optional_parts_render_only_when_set()
    {
        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.Value, 1).Add(c => c.Target, 0));

        Assert.Empty(kpi.FindAll(".dx-kpi-change"));
        Assert.Empty(kpi.FindAll(".dx-kpi-target"));
        Assert.Empty(kpi.FindAll("svg.dx-sparkline"));
        Assert.Empty(kpi.FindAll("button"));
    }

    [Fact]
    public void Target_shows_percent_text_and_a_named_progressbar_clamped_at_full()
    {
        using CultureScope _ = CultureScope.For("en-US");

        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.Value, 1800).Add(c => c.Target, 1500));

        Assert.Equal("120% of 1,500 target", kpi.Find(".dx-kpi-target-text").TextContent);
        IElement bar = kpi.Find("[role=progressbar]");
        Assert.Equal("100", bar.GetAttribute("aria-valuenow"));
        Assert.Equal("Revenue: progress to target", bar.GetAttribute("aria-label"));
    }

    [Fact]
    public void Trend_renders_a_sparkline()
    {
        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p
            .Add(c => c.Trend, [new ChartPoint(Y: 1), new ChartPoint(Y: 3), new ChartPoint(Y: 2)]));

        Assert.Single(kpi.FindAll("svg.dx-sparkline.dx-kpi-trend polyline"));
    }

    [Fact]
    public void OnClick_makes_the_label_a_real_button_that_drills()
    {
        int clicks = 0;
        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.OnClick, EventCallback.Factory.Create(this, () => clicks++)));

        IElement button = kpi.Find(".dx-kpi-label > button.dx-kpi-drill");
        Assert.Equal("button", button.GetAttribute("type"));
        Assert.Equal("Revenue", button.TextContent);
        button.Click();
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void Label_value_and_change_are_one_polite_atomic_live_region()
    {
        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.Value, 2).Add(c => c.Previous, 1));

        IElement region = kpi.Find("[aria-live]");
        Assert.Equal("polite", region.GetAttribute("aria-live"));
        Assert.Equal("true", region.GetAttribute("aria-atomic"));
        Assert.NotNull(region.QuerySelector(".dx-kpi-label"));
        Assert.NotNull(region.QuerySelector(".dx-kpi-value"));
        Assert.NotNull(region.QuerySelector(".dx-kpi-change"));
    }

    [Fact]
    public void Strings_resolve_in_French()
    {
        Services.AddLocalization();
        using CultureScope _ = CultureScope.For("fr-FR");

        IRenderedComponent<DxKpiCard> kpi = Kpi(p => p.Add(c => c.Value, 90).Add(c => c.Previous, 100).Add(c => c.Target, 100));

        IElement change = kpi.Find(".dx-kpi-change");
        Assert.Contains("En baisse de 10,0", change.TextContent);
        Assert.Contains("défavorable", change.TextContent);
        Assert.Equal("Revenue : progression vers l’objectif", kpi.Find("[role=progressbar]").GetAttribute("aria-label"));
    }
}
