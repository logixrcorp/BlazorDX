using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>DX-6: clustered bars, one line per series, and the bar-and-line combo chart.</summary>
public sealed class DxMultiSeriesChartsTests : AsyncBunitContext
{
    public DxMultiSeriesChartsTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    // Series-major input order on purpose: the chart draws category-major.
    private static IReadOnlyList<ChartPoint> Sales() =>
    [
        new(Category: "Q1", Y: 10, Series: "North"),
        new(Category: "Q2", Y: 20, Series: "North"),
        new(Category: "Q3", Y: 30, Series: "North"),
        new(Category: "Q1", Y: 5, Series: "South"),
        new(Category: "Q3", Y: 15, Series: "South"),   // no Q2 point: that bar is simply absent
    ];

    // ---- DxBarChart ----

    [Fact]
    public void Bar_chart_clusters_two_series_per_category_with_a_legend()
    {
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p.Add(c => c.Points, Sales()));

        Assert.Equal(5, chart.FindAll("rect.dx-bar-rect").Count);
        Assert.Equal(["North", "South"], chart.FindAll(".dx-pie-legend-btn").Select(b => b.TextContent));
        Assert.All(chart.FindAll(".dx-pie-legend-btn"), b => Assert.Equal("true", b.GetAttribute("aria-pressed")));
        Assert.Equal(["Q1", "Q2", "Q3"], chart.FindAll("text.dx-bar-label").Select(t => t.TextContent));
        Assert.Equal("Grouped bar chart, 2 series across 3 categories", chart.Find("svg").GetAttribute("aria-label"));

        // Category-major, series side by side inside each band, a series keeping its colour.
        var titles = chart.FindAll("rect.dx-bar-rect title").Select(t => t.TextContent).ToList();
        Assert.Equal(["North, Q1: 10", "South, Q1: 5", "North, Q2: 20", "North, Q3: 30", "South, Q3: 15"], titles);
        var rects = chart.FindAll("rect.dx-bar-rect");
        Assert.Equal(rects[0].GetAttribute("fill"), rects[2].GetAttribute("fill"));
        Assert.NotEqual(rects[0].GetAttribute("fill"), rects[1].GetAttribute("fill"));
        Assert.True(double.Parse(rects[1].GetAttribute("x")!, System.Globalization.CultureInfo.InvariantCulture)
            > double.Parse(rects[0].GetAttribute("x")!, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Bar_chart_legend_hides_a_series_and_raises_OnLegendToggled()
    {
        ChartLegendToggledEventArgs? toggled = null;
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, Sales())
            .Add(c => c.OnLegendToggled, e => toggled = e));

        chart.FindAll(".dx-pie-legend-btn")[1].Click();   // hide South

        Assert.Equal(new ChartLegendToggledEventArgs("South", false), toggled);
        Assert.Equal(3, chart.FindAll("rect.dx-bar-rect").Count);
        Assert.Equal("false", chart.FindAll(".dx-pie-legend-btn")[1].GetAttribute("aria-pressed"));
        Assert.Contains("dx-pie-legend-hidden", chart.FindAll(".dx-pie-legend-item")[1].ClassName);
        Assert.Equal("Grouped bar chart, 1 series across 3 categories", chart.Find("svg").GetAttribute("aria-label"));

        chart.FindAll(".dx-pie-legend-btn")[1].Click();   // and back

        Assert.Equal(new ChartLegendToggledEventArgs("South", true), toggled);
        Assert.Equal(5, chart.FindAll("rect.dx-bar-rect").Count);
    }

    [Fact]
    public void Clustered_bar_selection_reports_the_Points_index_in_draw_order()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, Sales())
            .Add(c => c.OnPointSelected, e => selected = e));

        chart.FindAll("rect.dx-bar-rect")[1].Click();   // South, Q1 -- Points[3]

        Assert.Equal(3, selected!.Value.Index);
        Assert.Equal(new ChartPoint(Category: "Q1", Y: 5, Series: "South"), selected.Value.Point);

        // The keyboard walks the bars as drawn: from South/Q1 the next is North/Q2.
        chart.Find("svg").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        chart.Find("svg").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(1, selected!.Value.Index);
        Assert.Equal("Q2", selected.Value.Point.Category);
    }

    [Fact]
    public void Clustered_bar_hover_reports_the_Points_index_in_draw_order()
    {
        ChartPointEventArgs? hovered = null;
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, Sales())
            .Add(c => c.OnPointHovered, e => hovered = e));

        chart.FindAll("rect.dx-bar-rect")[1].MouseOver();   // drawn second: South, Q1 -- Points[3]

        Assert.Equal(3, hovered!.Value.Index);
        Assert.Equal(new ChartPoint(Category: "Q1", Y: 5, Series: "South"), hovered.Value.Point);

        chart.FindAll("rect.dx-bar-rect")[1].MouseOut();

        Assert.Equal(-1, hovered!.Value.Index);
    }

    [Fact]
    public void Horizontal_clustered_bars_label_each_category_once()
    {
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, Sales())
            .Add(c => c.Horizontal, true));

        Assert.Equal(5, chart.FindAll("rect.dx-bar-rect").Count);
        Assert.All(chart.FindAll("text.dx-bar-label"), t => Assert.Equal("end", t.GetAttribute("text-anchor")));
        Assert.Equal(3, chart.FindAll("text.dx-bar-label").Count);
    }

    // ---- DxLineChart ----

    private static IReadOnlyList<ChartPoint> TwoWaves(int count) =>
    [
        .. Enumerable.Range(0, count).Select(i => new ChartPoint(X: i, Y: Math.Sin(i / 20.0), Series: "Sin")),
        .. Enumerable.Range(0, count / 2).Select(i => new ChartPoint(X: i * 2, Y: 2 + Math.Cos(i / 10.0), Series: "Cos")),
    ];

    [Fact]
    public void Line_chart_draws_one_line_per_series_each_downsampled_on_its_own()
    {
        IRenderedComponent<DxLineChart> chart = Render<DxLineChart>(p => p
            .Add(c => c.Points, TwoWaves(600))
            .Add(c => c.Threshold, 40));

        var lines = chart.FindAll("polyline.dx-chart-line");
        Assert.Equal(2, lines.Count);
        Assert.All(lines, l => Assert.Equal(40, l.GetAttribute("points")!.Split(' ').Length));
        // Told apart by more than colour: the second line is dashed, and its legend swatch too.
        Assert.Null(lines[0].GetAttribute("stroke-dasharray"));
        Assert.Equal("6 3", lines[1].GetAttribute("stroke-dasharray"));
        Assert.NotEqual(lines[0].GetAttribute("style"), lines[1].GetAttribute("style"));
        Assert.Equal("6 3", chart.FindAll(".dx-series-swatch-line line")[1].GetAttribute("stroke-dasharray"));

        Assert.Equal("Line chart, 2 series, 80 downsampled points", chart.Find("svg").GetAttribute("aria-label"));
        Assert.Contains("80 of 900 points", chart.Find(".dx-chart-caption").TextContent);
    }

    [Fact]
    public void Line_chart_legend_hides_a_line_and_rescales_to_what_remains()
    {
        ChartLegendToggledEventArgs? toggled = null;
        IRenderedComponent<DxLineChart> chart = Render<DxLineChart>(p => p
            .Add(c => c.Points, TwoWaves(200))
            .Add(c => c.Threshold, 50)
            .Add(c => c.OnLegendToggled, e => toggled = e));

        string before = chart.FindAll("polyline.dx-chart-line")[0].GetAttribute("points")!;
        chart.FindAll(".dx-pie-legend-btn")[1].Click();   // hide Cos, which held the top of the Y range

        Assert.Equal(new ChartLegendToggledEventArgs("Cos", false), toggled);
        Assert.Single(chart.FindAll("polyline.dx-chart-line"));
        Assert.NotEqual(before, chart.Find("polyline.dx-chart-line").GetAttribute("points"));
        Assert.Equal("Line chart, 1 series, 50 downsampled points", chart.Find("svg").GetAttribute("aria-label"));
    }

    [Fact]
    public void Zooming_a_multi_series_line_chart_says_so_in_its_label()
    {
        IRenderedComponent<DxLineChart> chart = Render<DxLineChart>(p => p
            .Add(c => c.Points, TwoWaves(200))
            .Add(c => c.Threshold, 50)
            .Add(c => c.Zoomable, true));

        chart.Find("svg").KeyDown(new KeyboardEventArgs { Key = "+" });

        Assert.Equal("Line chart, 2 series, 100 downsampled points, zoomed in", chart.Find("svg").GetAttribute("aria-label"));
        Assert.Equal(2, chart.FindAll("polyline.dx-chart-line").Count);
    }

    // ---- DxComboChart ----

    private static IReadOnlyList<ChartPoint> Combo() =>
    [
        new(Category: "Jan", Y: 120, Series: "Revenue"),
        new(Category: "Feb", Y: 180, Series: "Revenue"),
        new(Category: "Jan", Y: 90, Series: "Cost"),
        new(Category: "Feb", Y: 100, Series: "Cost"),
        new(Category: "Jan", Y: 0.2, Series: "Margin"),
        new(Category: "Feb", Y: 0.4, Series: "Margin"),
    ];

    [Fact]
    public void Combo_chart_draws_bars_and_lines_over_one_category_axis()
    {
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, Combo())
            .Add(c => c.LineSeries, new[] { "Margin" }));

        Assert.Equal(4, chart.FindAll("rect.dx-bar-rect").Count);
        Assert.Single(chart.FindAll("polyline.dx-combo-line"));
        Assert.Equal(2, chart.FindAll("circle.dx-combo-marker").Count);
        Assert.Equal(["Jan", "Feb"], chart.FindAll(".dx-combo-categories span").Select(s => s.TextContent));
        Assert.Single(chart.FindAll(".dx-combo-axis"));   // no second axis unless asked
        // One shared axis: 180 rounds up to 200 in 50s.
        Assert.Equal(["200", "150", "100", "50", "0"], chart.FindAll(".dx-combo-axis span").Select(s => s.TextContent));

        var plot = chart.Find(".dx-combo-plot");
        Assert.Equal("application", plot.GetAttribute("role"));   // DX-20: a tab stop for its marks' tooltips
        Assert.Equal("Combo chart, 2 bar series and 1 line series across 2 categories", plot.GetAttribute("aria-label"));

        // A bar series has a square swatch, a line series a line one.
        var legend = chart.FindAll(".dx-pie-legend-btn");
        Assert.Equal(["Revenue", "Cost", "Margin"], legend.Select(b => b.TextContent));
        Assert.NotNull(legend[0].QuerySelector(".dx-pie-swatch"));
        Assert.NotNull(legend[2].QuerySelector(".dx-series-swatch-line"));
    }

    [Fact]
    public void Combo_chart_second_axis_scales_the_lines_on_their_own()
    {
        using CultureScope scope = CultureScope.Invariant();
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, Combo())
            .Add(c => c.LineSeries, new[] { "Margin" })
            .Add(c => c.SecondaryAxis, true));

        var axes = chart.FindAll(".dx-combo-axis");
        Assert.Equal(2, axes.Count);
        Assert.Contains("dx-combo-axis-end", axes[1].ClassName);
        Assert.Equal(["0.4", "0.3", "0.2", "0.1", "0"], axes[1].QuerySelectorAll("span").Select(s => s.TextContent));
        // 0.4 is the second axis's top, so Feb's marker sits on the plot's top edge.
        Assert.Equal("0", chart.FindAll("circle.dx-combo-marker")[1].GetAttribute("cy"));

        Assert.Equal("Combo chart, 2 bar series and 1 line series on a second axis, across 2 categories",
            chart.Find(".dx-combo-plot").GetAttribute("aria-label"));
        Assert.Equal("Margin (second axis)", chart.FindAll(".dx-pie-legend-btn")[2].TextContent);
    }

    [Fact]
    public void Combo_chart_legend_hides_a_series_and_drops_an_empty_second_axis()
    {
        ChartLegendToggledEventArgs? toggled = null;
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, Combo())
            .Add(c => c.LineSeries, new[] { "Margin" })
            .Add(c => c.SecondaryAxis, true)
            .Add(c => c.OnLegendToggled, e => toggled = e));

        chart.FindAll(".dx-pie-legend-btn")[2].Click();   // hide Margin

        Assert.Equal(new ChartLegendToggledEventArgs("Margin", false), toggled);
        Assert.Empty(chart.FindAll("polyline.dx-combo-line"));
        Assert.Single(chart.FindAll(".dx-combo-axis"));

        chart.FindAll(".dx-pie-legend-btn")[0].Click();   // hide Revenue

        Assert.Equal(2, chart.FindAll("rect.dx-bar-rect").Count);
        Assert.Equal("Combo chart, 1 bar series and 0 line series across 2 categories",
            chart.Find(".dx-combo-plot").GetAttribute("aria-label"));
    }

    [Fact]
    public void Combo_chart_without_a_second_axis_reaches_a_line_above_the_bars()
    {
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, new ChartPoint[]
            {
                new(Category: "Jan", Y: 10, Series: "Units"),
                new(Category: "Feb", Y: 20, Series: "Units"),
                new(Category: "Jan", Y: 30, Series: "Target"),
                new(Category: "Feb", Y: 50, Series: "Target"),
            })
            .Add(c => c.LineSeries, new[] { "Target" }));

        // One shared axis covers the line too: 50 rounds up to 60 in 20s, and no marker leaves the plot.
        Assert.Equal(["60", "40", "20", "0"], chart.FindAll(".dx-combo-axis span").Select(s => s.TextContent));
        Assert.All(chart.FindAll("circle.dx-combo-marker"),
            m => Assert.True(double.Parse(m.GetAttribute("cy")!, System.Globalization.CultureInfo.InvariantCulture) >= 0));
    }

    [Theory]
    [InlineData("en-US", "6,000")]
    [InlineData("de-DE", "6.000")]
    public void Combo_chart_axis_groups_thousands_as_its_marks_do(string culture, string top)
    {
        using CultureScope _ = CultureScope.For(culture);
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, new ChartPoint[] { new(Category: "2025", Y: 5400, Series: "Revenue") }));

        Assert.Equal(top, chart.Find(".dx-combo-axis span").TextContent);
        Assert.Equal("2025", chart.Find(".dx-combo-categories span").TextContent);   // a year is not a value
    }

    [Fact]
    public void Combo_chart_axis_keeps_small_ticks_distinct()
    {
        using CultureScope scope = CultureScope.Invariant();
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, new ChartPoint[]
            {
                new(Category: "Jan", Y: 100, Series: "Orders"),
                new(Category: "Jan", Y: 0.002, Series: "Rate"),
                new(Category: "Feb", Y: 0.004, Series: "Rate"),
            })
            .Add(c => c.LineSeries, new[] { "Rate" })
            .Add(c => c.SecondaryAxis, true));

        Assert.Equal(["0.004", "0.003", "0.002", "0.001", "0"],
            chart.FindAll(".dx-combo-axis-end span").Select(s => s.TextContent));
    }

    [Fact]
    public void Combo_chart_axis_is_signed_and_bars_grow_both_ways_from_a_zero_line()
    {
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, new ChartPoint[]
            {
                new(Category: "Jan", Y: -30, Series: "Profit"),
                new(Category: "Feb", Y: 90, Series: "Profit"),
                new(Category: "Jan", Y: -10, Series: "Margin"),
                new(Category: "Feb", Y: 20, Series: "Margin"),
            })
            .Add(c => c.LineSeries, new[] { "Margin" }));

        // [-30, 90] in 50s: two steps above zero, one below, and 0 a tick; zero is 2/3 down the plot.
        Assert.Equal(["100", "50", "0", "-50"], chart.FindAll(".dx-combo-axis span").Select(s => s.TextContent));
        var zero = chart.Find("line.dx-chart-zero");
        Assert.Equal(("160", "160"), (zero.GetAttribute("y1"), zero.GetAttribute("y2")));
        Assert.Equal(["80"], chart.FindAll("line.dx-combo-grid").Select(l => l.GetAttribute("y1")));   // no gridline under it

        var rects = chart.FindAll("rect.dx-bar-rect");
        Assert.Equal(("160", "48"), (rects[0].GetAttribute("y"), rects[0].GetAttribute("height")));   // down from zero
        Assert.Equal(("16", "144"), (rects[1].GetAttribute("y"), rects[1].GetAttribute("height")));   // up to it
        Assert.Equal(["176", "128"], chart.FindAll("circle.dx-combo-marker").Select(m => m.GetAttribute("cy")));
    }

    [Fact]
    public void Combo_chart_second_axis_shares_the_zero_line_and_gridlines()
    {
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, new ChartPoint[]
            {
                new(Category: "Jan", Y: 100, Series: "Revenue"),
                new(Category: "Feb", Y: 200, Series: "Revenue"),
                new(Category: "Jan", Y: -10, Series: "Margin"),
                new(Category: "Feb", Y: 30, Series: "Margin"),
            })
            .Add(c => c.LineSeries, new[] { "Margin" })
            .Add(c => c.SecondaryAxis, true));

        // On its own the bar axis would be 0..200 in 50s and the line axis -10..30 in 10s; both
        // take four steps above zero and one below, so each tick of either sits on one gridline.
        var axes = chart.FindAll(".dx-combo-axis");
        Assert.Equal(["200", "150", "100", "50", "0", "-50"], axes[0].QuerySelectorAll("span").Select(s => s.TextContent));
        Assert.Equal(["40", "30", "20", "10", "0", "-10"], axes[1].QuerySelectorAll("span").Select(s => s.TextContent));
        Assert.Equal("192", chart.Find("line.dx-chart-zero").GetAttribute("y1"));
        Assert.Equal("0", chart.FindAll("rect.dx-bar-rect")[1].GetAttribute("y"));
        Assert.Equal(["240", "48"], chart.FindAll("circle.dx-combo-marker").Select(m => m.GetAttribute("cy")));
    }

    [Fact]
    public void Combo_chart_second_axis_keeps_its_own_steps_without_a_negative_value()
    {
        using CultureScope scope = CultureScope.Invariant();
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, new ChartPoint[]
            {
                new(Category: "Jan", Y: 100, Series: "Orders"),
                new(Category: "Jan", Y: 0.002, Series: "Rate"),
                new(Category: "Feb", Y: 0.004, Series: "Rate"),
            })
            .Add(c => c.LineSeries, new[] { "Rate" })
            .Add(c => c.SecondaryAxis, true));

        // 0..100 in 50s and 0..0.004 in 0.001s: aligning them would stretch the bar axis to 200 and
        // halve the bar, so with nothing below zero each axis keeps its own steps (as before DX-6's
        // signed axes) and both still fill the plot.
        var axes = chart.FindAll(".dx-combo-axis");
        Assert.Equal(["100", "50", "0"], axes[0].QuerySelectorAll("span").Select(s => s.TextContent));
        Assert.Equal(["0.004", "0.003", "0.002", "0.001", "0"], axes[1].QuerySelectorAll("span").Select(s => s.TextContent));
        Assert.Equal("0", chart.Find("rect.dx-bar-rect").GetAttribute("y"));
        Assert.Equal(["120", "0"], chart.FindAll("circle.dx-combo-marker").Select(m => m.GetAttribute("cy")));
        Assert.Empty(chart.FindAll("line.dx-chart-zero"));
    }

    [Fact]
    public void Combo_chart_without_a_negative_value_has_no_zero_line()
    {
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, Combo())
            .Add(c => c.LineSeries, new[] { "Margin" }));

        Assert.Empty(chart.FindAll("line.dx-chart-zero"));
        Assert.Equal(3, chart.FindAll("line.dx-combo-grid").Count);
    }

    [Fact]
    public void Bar_chart_grows_a_negative_bar_down_from_a_zero_line_with_its_value_below()
    {
        ChartPoint[] points = [new(Category: "A", Y: 10), new(Category: "B", Y: -5)];
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p.Add(c => c.Points, points));

        // [-5, 10] over 186 px (16 more kept under the plot for a value): zero at 202 - 62 = 140.
        Assert.Equal("140", chart.Find("line.dx-chart-zero").GetAttribute("y1"));
        var rects = chart.FindAll("rect.dx-bar-rect");
        Assert.Equal(("16", "124"), (rects[0].GetAttribute("y"), rects[0].GetAttribute("height")));
        Assert.Equal(("140", "62"), (rects[1].GetAttribute("y"), rects[1].GetAttribute("height")));
        Assert.Equal(["12", "214"], chart.FindAll("text.dx-bar-value").Select(t => t.GetAttribute("y")));

        IRenderedComponent<DxBarChart> across = Render<DxBarChart>(p => p
            .Add(c => c.Points, points).Add(c => c.Horizontal, true));

        // Leftward from zero, the value before the bar, anchored at its end.
        Assert.Equal("290.7", across.Find("line.dx-chart-zero").GetAttribute("x1"));
        var bars = across.FindAll("rect.dx-bar-rect");
        Assert.Equal(("290.7", "309.3"), (bars[0].GetAttribute("x"), bars[0].GetAttribute("width")));
        Assert.Equal(("136", "154.7"), (bars[1].GetAttribute("x"), bars[1].GetAttribute("width")));
        var values = across.FindAll("text.dx-bar-value");
        Assert.Equal(("132", "end"), (values[1].GetAttribute("x"), values[1].GetAttribute("text-anchor")));
    }

    [Fact]
    public void Clustered_bars_grow_both_ways_from_a_zero_line()
    {
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p.Add(c => c.Points, new ChartPoint[]
        {
            new(Category: "Q1", Y: 10, Series: "North"),
            new(Category: "Q1", Y: -5, Series: "South"),
        }));

        var rects = chart.FindAll("rect.dx-bar-rect");
        Assert.Equal("150.7", chart.Find("line.dx-chart-zero").GetAttribute("y1"));
        Assert.Equal(("16", "134.7"), (rects[0].GetAttribute("y"), rects[0].GetAttribute("height")));
        Assert.Equal(("150.7", "67.3"), (rects[1].GetAttribute("y"), rects[1].GetAttribute("height")));
        Assert.Empty(Render<DxBarChart>(p => p.Add(c => c.Points, Sales())).FindAll("line.dx-chart-zero"));
    }

    // ---- Keyboard: a chart that takes keys still lets Tab leave it ----

    [Fact]
    public void Keyboard_operable_charts_mark_their_nav_keys_instead_of_trapping_Tab()
    {
        IRenderedComponent<DxBarChart> still = Render<DxBarChart>(p => p.Add(c => c.Points, Sales()));
        IRenderedComponent<DxBarChart> bar = Render<DxBarChart>(p => p
            .Add(c => c.Points, Sales())
            .Add(c => c.OnPointSelected, _ => { }));
        IRenderedComponent<DxLineChart> line = Render<DxLineChart>(p => p
            .Add(c => c.Points, TwoWaves(200))
            .Add(c => c.Zoomable, true));

        // A static preventDefault on keydown swallowed Tab as well, so focus could never leave the
        // chart for its legend; the svg carries data-dx-nav-keys, whose one listener in
        // BlazorDX.Components.lib.module.js cancels only the keys the chart moves with.
        Assert.True(still.Find("svg").HasAttribute("data-dx-nav-keys"));   // DX-20: every chart takes the arrow keys
        Assert.True(bar.Find("svg").HasAttribute("data-dx-nav-keys"));
        Assert.True(line.Find("svg").HasAttribute("data-dx-nav-keys"));
        Assert.DoesNotContain("onkeydown:preventDefault", bar.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("onkeydown:preventDefault", line.Markup, StringComparison.Ordinal);
    }

    // ---- Localization: each new sentence reaches its own key ----

    [Fact]
    public void Multi_series_labels_resolve_their_own_keys()
    {
        Services.AddSingleton<IStringLocalizer<DxChartResources>>(new FakeStringLocalizer<DxChartResources>());

        IRenderedComponent<DxLineChart> line = Render<DxLineChart>(p => p.Add(c => c.Points, TwoWaves(20)));
        IRenderedComponent<DxComboChart> combo = Render<DxComboChart>(p => p
            .Add(c => c.Points, Combo())
            .Add(c => c.LineSeries, new[] { "Margin" }));
        IRenderedComponent<DxComboChart> second = Render<DxComboChart>(p => p
            .Add(c => c.Points, Combo())
            .Add(c => c.LineSeries, new[] { "Margin" })
            .Add(c => c.SecondaryAxis, true));

        Assert.Contains("§§LINECHARTSERIESLABEL§§", line.Markup);
        Assert.Contains("§§COMBOCHARTLABEL§§", combo.Markup);
        Assert.Contains("§§COMBOCHARTSECONDAXISLABEL§§", second.Markup);
        Assert.Contains("§§COMBOSECONDAXISSERIES§§", second.Markup);
    }
}
