using BlazorDX.Components;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// Point selection/hover/keyboard-nav and legend-toggle across the discrete-mark charts.
/// Selection is a progressive enhancement: with no OnPointSelected/OnPointHovered wired, a chart
/// must render exactly as it did before (role="img", no tabindex) — covered per chart below.
/// </summary>
public sealed class DxChartEventsTests : AsyncBunitContext
{
    // DxScatterChart/DxBubbleChart inject IChartZoomInterop for their opt-in zoom/pan
    // gestures — the same dependency DxLineChart/DxAreaChart already take. The null
    // implementation reports no measurement, so no gesture ever starts here.
    public DxChartEventsTests()
    {
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    // ---- DxBarChart: the exemplar (click, keyboard nav, hover, non-interactive gating) ----

    private static IReadOnlyList<ChartPoint> Bars() =>
    [
        new(Category: "A", Y: 10),
        new(Category: "B", Y: 20),
        new(Category: "C", Y: 5),
    ];

    // DX-20, Power BI's model: every chart is one tab stop; with nothing to select, its bars are named images, not buttons.
    [Fact]
    public void Bar_chart_with_no_handlers_wired_is_one_tab_stop_whose_bars_are_images()
    {
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p.Add(c => c.Points, Bars()));

        var svg = chart.Find("svg");
        Assert.Equal("application", svg.GetAttribute("role"));
        Assert.Equal("0", svg.GetAttribute("tabindex"));
        Assert.All(chart.FindAll("rect.dx-bar-rect"), r => Assert.Equal("img", r.GetAttribute("role")));
        Assert.Empty(chart.FindAll("rect.dx-bar-rect[blazor\\:onclick]"));
    }

    [Fact]
    public void Bar_chart_becomes_interactive_once_OnPointSelected_is_wired()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, Bars())
            .Add(c => c.OnPointSelected, e => selected = e));

        var svg = chart.Find("svg");
        Assert.Equal("application", svg.GetAttribute("role"));
        Assert.Equal("0", svg.GetAttribute("tabindex"));

        chart.FindAll("rect.dx-bar-rect")[1].Click();   // "B"

        Assert.NotNull(selected);
        Assert.Equal(1, selected!.Value.Index);
        Assert.Equal("B", selected.Value.Point.Category);
        Assert.Equal(20, selected.Value.Point.Y);
    }

    [Fact]
    public void Bar_chart_click_returns_the_points_Tag_unchanged()
    {
        object domainRow = new { OrderId = 42 };
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, new List<ChartPoint> { new(Category: "A", Y: 10, Tag: domainRow) })
            .Add(c => c.OnPointSelected, e => selected = e));

        chart.FindAll("rect.dx-bar-rect")[0].Click();

        Assert.NotNull(selected);
        Assert.Same(domainRow, selected!.Value.Point.Tag);
    }

    [Fact]
    public void Bar_chart_keyboard_arrow_then_enter_selects_the_active_bar()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, Bars())
            .Add(c => c.OnPointSelected, e => selected = e));

        var svg = chart.Find("svg");
        svg.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });   // seeds active at 0
        svg = chart.Find("svg");
        Assert.NotNull(svg.GetAttribute("aria-activedescendant"));

        svg.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });   // -> index 1 ("B")
        svg = chart.Find("svg");
        svg.KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.NotNull(selected);
        Assert.Equal(1, selected!.Value.Index);
        Assert.Equal("B", selected.Value.Point.Category);
    }

    [Fact]
    public void Bar_chart_hover_reports_the_index_and_minus_one_on_leave()
    {
        List<int> reported = [];
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, Bars())
            .Add(c => c.OnPointHovered, e => reported.Add(e.Index)));

        var rect = chart.FindAll("rect.dx-bar-rect")[2];
        rect.MouseOver();
        rect = chart.FindAll("rect.dx-bar-rect")[2];
        rect.MouseOut();

        Assert.Equal([2, -1], reported);
    }

    // ---- DxPieChart: legend-toggle-to-hide (works without OnPointSelected/Hovered wired) ----

    [Fact]
    public void Pie_legend_click_hides_the_slice_and_raises_OnLegendToggled_then_restores_it()
    {
        ChartLegendToggledEventArgs? toggled = null;
        IRenderedComponent<DxPieChart> chart = Render<DxPieChart>(p => p
            .Add(c => c.Points, Bars())
            .Add(c => c.OnLegendToggled, e => toggled = e));

        Assert.Equal(3, chart.FindAll("path.dx-pie-slice").Count);

        var buttons = chart.FindAll(".dx-pie-legend-btn");
        buttons[1].Click();   // hide "B"

        Assert.Equal(2, chart.FindAll("path.dx-pie-slice").Count);
        Assert.Equal(new ChartLegendToggledEventArgs("B", false), toggled);
        Assert.Contains("dx-pie-legend-hidden", chart.FindAll(".dx-pie-legend-item")[1].ClassName);

        chart.FindAll(".dx-pie-legend-btn")[1].Click();   // show it again

        Assert.Equal(3, chart.FindAll("path.dx-pie-slice").Count);
        Assert.Equal(new ChartLegendToggledEventArgs("B", true), toggled);
    }

    [Fact]
    public void Pie_chart_selecting_a_slice_reports_its_category_and_value()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxPieChart> chart = Render<DxPieChart>(p => p
            .Add(c => c.Points, Bars())
            .Add(c => c.OnPointSelected, e => selected = e));

        chart.FindAll("path.dx-pie-slice")[2].Click();

        Assert.NotNull(selected);
        Assert.Equal(2, selected!.Value.Index);
        Assert.Equal("C", selected.Value.Point.Category);
    }

    // DX-20: the keys move over the slices drawn, in drawing order, so with a slice hidden the active one is still a
    // drawn slice and End reaches the last; selecting it reports its index in Points.
    [Fact]
    public void Pie_keys_move_over_the_drawn_slices_while_one_is_hidden()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxPieChart> chart = Render<DxPieChart>(p => p
            .Add(c => c.Points, Bars())
            .Add(c => c.OnPointSelected, e => selected = e));
        chart.FindAll(".dx-pie-legend-btn")[0].Click();   // hide "A"
        string Active() => chart.Find($"#{chart.Find("svg").GetAttribute("aria-activedescendant")}").GetAttribute("aria-label")!;

        chart.Find("svg").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        Assert.StartsWith("B: ", Active(), StringComparison.Ordinal);
        chart.Find("svg").KeyDown(new KeyboardEventArgs { Key = "End" });
        Assert.StartsWith("C: ", Active(), StringComparison.Ordinal);
        chart.Find("svg").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(2, selected!.Value.Index);
        Assert.Equal("C", selected.Value.Point.Category);
    }

    // DX-20: a pie with points but no slice above zero has nothing to share out: no slice (a NaN share would draw one
    // that holds keys), so no key to cancel, and the legend still lists the points.
    [Fact]
    public void An_all_zero_pie_draws_no_slice_and_keeps_its_legend()
    {
        IRenderedComponent<DxPieChart> chart = Render<DxPieChart>(p => p
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: 0), new ChartPoint(Category: "B", Y: 0)])
            .Add(c => c.OnPointSelected, _ => { }));

        Assert.Empty(chart.FindAll("path.dx-pie-slice"));
        Assert.Empty(chart.FindAll("[data-dx-nav-keys]"));
        Assert.Equal(2, chart.FindAll(".dx-pie-legend-btn").Count);
    }

    // ---- DxStackedBarChart: flat (category, series) index math + legend toggle ----

    private static IReadOnlyList<ChartPoint> StackedPoints() =>
    [
        new(Category: "Q1", Y: 10, Series: "A"),
        new(Category: "Q2", Y: 20, Series: "A"),
        new(Category: "Q1", Y: 5, Series: "B"),
        new(Category: "Q2", Y: 5, Series: "B"),
    ];

    [Fact]
    public void Stacked_bar_click_resolves_the_flat_index_to_the_right_series_and_category()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, new[] { "Q1", "Q2" })
            .Add(c => c.Points, StackedPoints())
            .Add(c => c.OnPointSelected, e => selected = e));

        // Category-major flat order: [Q1/A, Q1/B, Q2/A, Q2/B] -> index 3 is Q2/B.
        chart.FindAll("rect.dx-bar-rect")[3].Click();

        Assert.NotNull(selected);
        Assert.Equal(3, selected!.Value.Index);
        Assert.Equal("Q2", selected.Value.Point.Category);
        Assert.Equal("B", selected.Value.Point.Series);
        Assert.Equal(5, selected.Value.Point.Y);
    }

    [Fact]
    public void Stacked_bar_hiding_a_series_removes_its_bars_and_its_flat_indices()
    {
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, new[] { "Q1", "Q2" })
            .Add(c => c.Points, StackedPoints()));

        Assert.Equal(4, chart.FindAll("rect.dx-bar-rect").Count);   // 2 series x 2 categories

        chart.FindAll(".dx-pie-legend-btn")[0].Click();   // hide "A"

        Assert.Equal(2, chart.FindAll("rect.dx-bar-rect").Count);   // only "B" remains
        // The legend still lists both series (so "A" can be re-shown), just dimmed.
        Assert.Equal(2, chart.FindAll(".dx-pie-legend-item").Count);
    }

    // ---- Lighter smoke coverage: funnel, scatter, radar, candlestick share the same wiring ----

    [Fact]
    public void Funnel_chart_click_selects_the_stage()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxFunnelChart> chart = Render<DxFunnelChart>(p => p
            .Add(c => c.Points, new List<ChartPoint> { new(Category: "Visited", Y: 100), new(Category: "Bought", Y: 20) })
            .Add(c => c.OnPointSelected, e => selected = e));

        chart.FindAll("polygon.dx-funnel-stage")[1].Click();

        Assert.NotNull(selected);
        Assert.Equal("Bought", selected!.Value.Point.Category);
    }

    [Fact]
    public void Scatter_chart_click_selects_the_dot()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxScatterChart> chart = Render<DxScatterChart>(p => p
            .Add(c => c.Points, new List<ChartPoint> { new(0, 0), new(5, 10) })
            .Add(c => c.OnPointSelected, e => selected = e));

        chart.FindAll("circle.dx-scatter-dot")[1].Click();

        Assert.NotNull(selected);
        Assert.Equal(1, selected!.Value.Index);
        Assert.Equal(5, selected.Value.Point.X);
    }

    [Fact]
    public void Radar_chart_click_selects_a_vertex_and_legend_hides_a_series()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxRadarChart> chart = Render<DxRadarChart>(p => p
            .Add(c => c.Axes, new[] { "Speed", "Power", "Range" })
            .Add(c => c.Points, new List<ChartPoint>
            {
                new(Category: "Speed", Y: 3, Series: "A"), new(Category: "Power", Y: 5, Series: "A"), new(Category: "Range", Y: 2, Series: "A"),
                new(Category: "Speed", Y: 4, Series: "B"), new(Category: "Power", Y: 1, Series: "B"), new(Category: "Range", Y: 5, Series: "B"),
            })
            .Add(c => c.OnPointSelected, e => selected = e));

        Assert.Equal(6, chart.FindAll("circle.dx-radar-vertex").Count);   // 2 series x 3 axes

        chart.FindAll("circle.dx-radar-vertex")[0].Click();   // series A, axis Speed

        Assert.NotNull(selected);
        Assert.Equal("A", selected!.Value.Point.Series);
        Assert.Equal("Speed", selected.Value.Point.Category);
    }

    [Fact]
    public void Candlestick_chart_click_selects_the_candle()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxCandlestickChart> chart = Render<DxCandlestickChart>(p => p
            .Add(c => c.Points, new List<ChartPoint>
            {
                new(Category: "Mon", Y: 10, Y2: 22, Y3: 8, Y4: 20),
                new(Category: "Tue", Y: 20, Y2: 24, Y3: 9, Y4: 11),
            })
            .Add(c => c.OnPointSelected, e => selected = e));

        chart.FindAll("g.dx-candle")[1].Click();

        Assert.NotNull(selected);
        Assert.Equal("Tue", selected!.Value.Point.Category);
    }
}
