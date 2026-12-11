using System.Globalization;
using BlazorDX.Components;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// The four July "Graphs" Tier-1 chart types: Waterfall, Bubble, Heatmap, Bullet. Each follows the
/// same progressive-enhancement selection contract as the original 10 (see DxChartEventsTests) —
/// these tests focus on what's actually new: each chart's own data semantics.
/// </summary>
public sealed class DxTier1ChartsTests : AsyncBunitContext
{
    // DxBubbleChart injects IChartZoomInterop for its opt-in zoom/pan gestures — the same
    // dependency DxLineChart/DxAreaChart already take. The null implementation reports no
    // measurement, so no gesture ever starts here.
    public DxTier1ChartsTests()
    {
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    // ---- Waterfall: running-total math + an absolute "total" bar resets it ----

    // DX-20, Power BI's model: every chart is one tab stop; with nothing to select, its bars are named images, not buttons.
    [Fact]
    public void Waterfall_with_no_handlers_wired_is_one_tab_stop_whose_bars_are_images()
    {
        IRenderedComponent<DxWaterfallChart> chart = Render<DxWaterfallChart>(p => p
            .Add(c => c.Points, new List<ChartPoint> { new(Category: "Start", Y2: 100), new(Category: "Add", Y: 20) }));

        Assert.Equal("application", chart.Find("svg").GetAttribute("role"));
        Assert.Equal("0", chart.Find("svg").GetAttribute("tabindex"));
        Assert.All(chart.FindAll("rect.dx-waterfall-rect"), r => Assert.Equal("img", r.GetAttribute("role")));
        Assert.Equal(["Start: total 100", "Add: +20 (running total 120)"], chart.FindAll("rect.dx-waterfall-rect").Select(r => r.GetAttribute("aria-label")));
        Assert.Empty(chart.FindAll("rect.dx-waterfall-rect[blazor\\:onclick]"));
    }

    [Fact]
    public void Waterfall_accumulates_deltas_and_a_total_bar_resets_the_running_total()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxWaterfallChart> chart = Render<DxWaterfallChart>(p => p
            .Add(c => c.Points, new List<ChartPoint>
            {
                new(Category: "Start", Y2: 100),     // total bar: 0 -> 100
                new(Category: "Gain", Y: 30),          // delta: 100 -> 130
                new(Category: "Loss", Y: -50),         // delta: 130 -> 80
                new(Category: "Reset", Y2: 200),       // total bar: 0 -> 200 (running total := 200)
            })
            .Add(c => c.OnPointSelected, e => selected = e));

        Assert.Equal(4, chart.FindAll("rect.dx-waterfall-rect").Count);
        Assert.Equal(3, chart.FindAll("line.dx-waterfall-connector").Count);   // one between each adjacent pair

        chart.FindAll("rect.dx-waterfall-rect")[3].Click();
        Assert.NotNull(selected);
        Assert.Equal("Reset", selected!.Value.Point.Category);
        Assert.Equal(200, selected.Value.Point.Y2);
    }

    [Fact]
    public void Waterfall_ShowValues_prints_each_change_above_its_bar()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxWaterfallChart> chart = Render<DxWaterfallChart>(p => p
            .Add(c => c.Points, new List<ChartPoint>
            {
                new(Category: "Start", Y2: 4000), new(Category: "Gain", Y: 1250.5), new(Category: "Loss", Y: -6000), new(Category: "End", Y2: -749.5),
            })
            .Add(c => c.ShowValues, true));

        var values = chart.FindAll("text.dx-bar-value");
        Assert.Equal(["4,000", "+1,250.5", "-6,000", "-749.5"], values.Select(v => v.TextContent));
        // A falling bar's too: 4 above its top edge, the highest at 16, so no label meets a bar, a connector or the chart's edge.
        double[] tops = [.. chart.FindAll("rect.dx-waterfall-rect").Select(r => double.Parse(r.GetAttribute("y")!, CultureInfo.InvariantCulture))];
        Assert.Equal(16, tops.Min());
        Assert.Equal(tops.Select(y => y - 4), values.Select(v => double.Parse(v.GetAttribute("y")!, CultureInfo.InvariantCulture)));

        chart.Render(p => p.Add(c => c.ShowValues, false));
        Assert.Empty(chart.FindAll("text.dx-bar-value"));
    }

    // ---- Bubble: Y2 sizes the dot, scaled into [MinRadius, MaxRadius] ----

    [Fact]
    public void Bubble_scales_radius_from_Y2_and_defaults_to_MinRadius_when_unset()
    {
        IRenderedComponent<DxBubbleChart> chart = Render<DxBubbleChart>(p => p
            .Add(c => c.Points, new List<ChartPoint> { new(0, 0, Y2: 0), new(1, 1, Y2: 100), new(2, 2) })
            .Add(c => c.MinRadius, 5)
            .Add(c => c.MaxRadius, 30));

        var circles = chart.FindAll("circle.dx-bubble-dot");
        Assert.Equal(3, circles.Count);
        double R(int i) => double.Parse(circles[i].GetAttribute("r")!, CultureInfo.InvariantCulture);

        Assert.Equal(5, R(0), 3);      // Y2 = 0 -> min of the observed size range
        Assert.Equal(30, R(1), 3);     // Y2 = 100 -> max of the observed size range
        Assert.Equal(5, R(2), 3);      // no Y2 -> falls back to MinRadius
    }

    // DX-20: a bubble's label (its name, title and default tooltip) gives every field the bubble uses, its size (Y2) last.
    // Its X and Y place it, so they show with a category too (Power BI: "the field name and value for each field used in
    // the visual"), with FieldNames or without: the names are all they change.
    [Fact]
    public void Bubble_FieldNames_name_its_category_X_Y_and_size()
    {
        using CultureScope _ = CultureScope.Invariant();
        Dictionary<ChartField, string> names = new() { [ChartField.Category] = "Store", [ChartField.X] = "Price", [ChartField.Y] = "Sales", [ChartField.Y2] = "Units" };
        IRenderedComponent<DxBubbleChart> chart = Render<DxBubbleChart>(p => p
            .Add(c => c.Points, new List<ChartPoint> { new(4.5, 820, Y2: 30), new(1, 2, Category: "Omaha", Y2: 7), new(3, 9) }));
        IRenderedComponent<DxBubbleChart> named = Render<DxBubbleChart>(p => p
            .Add(c => c.Points, chart.Instance.Points).Add(c => c.FieldNames, names));

        Assert.Equal(["(4.5, 820): size 30", "Omaha (1, 2): size 7", "(3, 9)"], chart.FindAll("circle.dx-bubble-dot").Select(c => c.GetAttribute("aria-label")));
        Assert.Equal(["Price: 4.5, Sales: 820, Units: 30", "Store: Omaha, Price: 1, Sales: 2, Units: 7", "Price: 3, Sales: 9"],
            named.FindAll("circle.dx-bubble-dot").Select(c => c.GetAttribute("aria-label")));
    }

    [Fact]
    public void Bubble_click_selects_the_point()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxBubbleChart> chart = Render<DxBubbleChart>(p => p
            .Add(c => c.Points, new List<ChartPoint> { new(0, 0), new(5, 10, Y2: 40) })
            .Add(c => c.OnPointSelected, e => selected = e));

        chart.FindAll("circle.dx-bubble-dot")[1].Click();

        Assert.NotNull(selected);
        Assert.Equal(1, selected!.Value.Index);
        Assert.Equal(40, selected.Value.Point.Y2);
    }

    // ---- Heatmap: Series = row, Category = column, Y = value ----

    [Fact]
    public void Heatmap_renders_one_cell_per_point_and_labels_distinct_rows_and_columns()
    {
        IRenderedComponent<DxHeatmap> chart = Render<DxHeatmap>(p => p
            .Add(c => c.Points, new List<ChartPoint>
            {
                new(Category: "Mon", Series: "Team A", Y: 3),
                new(Category: "Tue", Series: "Team A", Y: 7),
                new(Category: "Mon", Series: "Team B", Y: 1),
            }));

        Assert.Equal(3, chart.FindAll("rect.dx-heatmap-cell").Count);
        Assert.Equal(2, chart.FindAll("text.dx-heatmap-label").Count(t => t.GetAttribute("text-anchor") == "start"));   // 2 rows
    }

    // Without FieldNames a cell's name, title and default tooltip read as they did before DX-20: "row / column: value".
    [Fact]
    public void Heatmap_cell_reads_row_slash_column_without_FieldNames()
    {
        IRenderedComponent<DxHeatmap> chart = Render<DxHeatmap>(p => p
            .Add(c => c.Points, new List<ChartPoint> { new(Category: "Mon", Series: "Team A", Y: 3), new(Category: "Tue", Series: "Team A", Y: 7) }));

        Assert.Equal("Team A / Mon: 3", chart.Find("rect.dx-heatmap-cell").GetAttribute("aria-label"));
        Assert.Equal("Team A / Mon: 3", chart.Find("rect.dx-heatmap-cell title").TextContent);
        chart.Find("svg").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        Assert.Equal("Team A / Mon: 3", chart.Find(".dx-chart-tip[role=tooltip]").TextContent);
    }

    [Fact]
    public void Heatmap_click_selects_the_cell_by_Points_index()
    {
        ChartPointEventArgs? selected = null;
        IRenderedComponent<DxHeatmap> chart = Render<DxHeatmap>(p => p
            .Add(c => c.Points, new List<ChartPoint>
            {
                new(Category: "Mon", Series: "A", Y: 3),
                new(Category: "Tue", Series: "A", Y: 7),
            })
            .Add(c => c.OnPointSelected, e => selected = e));

        chart.FindAll("rect.dx-heatmap-cell")[1].Click();

        Assert.NotNull(selected);
        Assert.Equal(1, selected!.Value.Index);
        Assert.Equal("Tue", selected.Value.Point.Category);
    }

    // ---- Bullet: measure bar width tracks Value/Max, target tick tracks Target/Max ----

    [Fact]
    public void Bullet_renders_one_row_per_point_with_a_bar_and_a_target_tick()
    {
        IRenderedComponent<DxBulletChart> chart = Render<DxBulletChart>(p => p
            .Add(c => c.Points, new List<BulletPoint>
            {
                new("Revenue", Value: 80, Target: 90, Max: 100),
                new("Signups", Value: 40, Target: 60, Max: 100, Ranges: [30, 70]),
            }));

        Assert.Equal(2, chart.FindAll("rect.dx-bullet-bar").Count);
        Assert.Equal(2, chart.FindAll("line.dx-bullet-target").Count);
        // Row 0 has no Ranges -> one plain track; row 1 has 2 thresholds -> 3 range bands.
        Assert.Single(chart.FindAll("rect.dx-bullet-track"));
        Assert.Equal(3, chart.FindAll("rect.dx-bullet-range-1, rect.dx-bullet-range-2").Count);
    }

    private static List<BulletPoint> BulletRows() =>
    [
        new("Revenue", Value: 80, Target: 90, Max: 100),
        new("Signups", Value: 40, Target: 60, Max: 100),
    ];

    [Fact]
    public void Bullet_row_click_selects_it()
    {
        BulletPointEventArgs? selected = null;
        IRenderedComponent<DxBulletChart> chart = Render<DxBulletChart>(p => p
            .Add(c => c.Points, BulletRows())
            .Add(c => c.OnPointSelected, e => selected = e));

        Assert.Equal("application", chart.Find("svg").GetAttribute("role"));

        chart.FindAll("g.dx-bullet-row")[1].Click();
        Assert.NotNull(selected);
        Assert.Equal("Signups", selected!.Value.Point.Label);
    }

    [Fact]
    public void Bullet_keyboard_arrow_seeds_the_first_row_then_enter_selects_it()
    {
        BulletPointEventArgs? selected = null;
        IRenderedComponent<DxBulletChart> chart = Render<DxBulletChart>(p => p
            .Add(c => c.Points, BulletRows())
            .Add(c => c.OnPointSelected, e => selected = e));

        var svg = chart.Find("svg");
        svg.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // seeds active at 0
        svg = chart.Find("svg");
        svg.KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.NotNull(selected);
        Assert.Equal("Revenue", selected!.Value.Point.Label);
    }
}
