using System.Globalization;
using BlazorDX.Components;
using BlazorDX.Interop;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Scatter and stacked/grouped bar charts.</summary>
public sealed class DxChartsExtraTests : AsyncBunitContext
{
    // DxScatterChart injects IChartZoomInterop for its opt-in zoom/pan gestures — the same
    // dependency DxLineChart/DxAreaChart already take. The real app registers it via the
    // library's own interop registration; the null implementation reports no measurement,
    // so no gesture ever starts (and none of these tests exercise one).
    public DxChartsExtraTests()
    {
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    [Fact]
    public void Scatter_renders_a_dot_per_point()
    {
        IReadOnlyList<ChartPoint> points = [new(0, 0), new(5, 10), new(10, 2)];
        IRenderedComponent<DxScatterChart> chart = Render<DxScatterChart>(parameters => parameters
            .Add(c => c.Points, points));

        Assert.Equal(3, chart.FindAll("circle.dx-scatter-dot").Count);
    }

    [Fact]
    public void Scatter_places_min_x_left_and_max_x_right()
    {
        IReadOnlyList<ChartPoint> points = [new(0, 5), new(100, 5)];
        IRenderedComponent<DxScatterChart> chart = Render<DxScatterChart>(parameters => parameters
            .Add(c => c.Points, points)
            .Add(c => c.Width, 200));

        var dots = chart.FindAll("circle");
        double cx0 = double.Parse(dots[0].GetAttribute("cx")!, CultureInfo.InvariantCulture);
        double cx1 = double.Parse(dots[1].GetAttribute("cx")!, CultureInfo.InvariantCulture);
        Assert.True(cx1 > cx0);   // x=100 is to the right of x=0
    }

    // DX-20: a dot's label gives its category too, the key it is selected and highlighted by (Power BI: "the field name
    // and value for each field used in the visual"), with FieldNames or without: the names are all they change. A dot
    // without one shows its X and Y alone.
    [Fact]
    public void Scatter_FieldNames_name_its_category_X_and_Y()
    {
        using CultureScope _ = CultureScope.Invariant();
        Dictionary<ChartField, string> names = new() { [ChartField.Category] = "Product", [ChartField.X] = "Price", [ChartField.Y] = "Units" };
        IRenderedComponent<DxScatterChart> chart = Render<DxScatterChart>(p => p
            .Add(c => c.Points, [new(4.5, 820, Category: "Widget"), new(3, 9)]).Add(c => c.FieldNames, names));
        IRenderedComponent<DxScatterChart> plain = Render<DxScatterChart>(p => p.Add(c => c.Points, chart.Instance.Points));

        Assert.Equal(["Product: Widget, Price: 4.5, Units: 820", "Price: 3, Units: 9"], chart.FindAll("circle.dx-scatter-dot title").Select(t => t.TextContent));
        Assert.Equal(["Widget (4.5, 820)", "(3, 9)"], plain.FindAll("circle.dx-scatter-dot title").Select(t => t.TextContent));
    }

    private static IReadOnlyList<ChartPoint> Points() =>
    [
        new(Category: "Q1", Y: 10, Series: "A"),
        new(Category: "Q2", Y: 20, Series: "A"),
        new(Category: "Q1", Y: 5, Series: "B"),
        new(Category: "Q2", Y: 5, Series: "B"),
    ];

    [Fact]
    public void Stacked_bar_renders_a_rect_per_series_per_category_with_legend()
    {
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(parameters => parameters
            .Add(c => c.Categories, new[] { "Q1", "Q2" })
            .Add(c => c.Points, Points()));

        Assert.Equal(4, chart.FindAll("rect.dx-bar-rect").Count);   // 2 series x 2 categories
        Assert.Equal(2, chart.FindAll(".dx-pie-legend-item").Count);
        Assert.Contains("Stacked bar chart", chart.Markup);
    }

    [Fact]
    public void Tallest_stack_uses_the_full_height()
    {
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(parameters => parameters
            .Add(c => c.Categories, new[] { "Q1", "Q2" })
            .Add(c => c.Points, Points())
            .Add(c => c.Height, 200));

        // Q2 total (20+5=25) is the max stack -> its segments fill more than Q1's (10+5=15).
        var rects = chart.FindAll("rect.dx-bar-rect");
        double q1Total = Height(rects[0]) + Height(rects[1]);
        double q2Total = Height(rects[2]) + Height(rects[3]);
        Assert.True(q2Total > q1Total);
    }

    [Fact]
    public void Grouped_mode_reports_grouped_in_its_label()
    {
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(parameters => parameters
            .Add(c => c.Categories, new[] { "Q1" })
            .Add(c => c.Points, Points())
            .Add(c => c.Stacked, false));

        Assert.Contains("Grouped bar chart", chart.Markup);
        Assert.Equal(2, chart.FindAll("rect.dx-bar-rect").Count);   // 2 side-by-side bars in one category
    }

    private static double Height(AngleSharp.Dom.IElement rect) =>
        double.Parse(rect.GetAttribute("height")!, CultureInfo.InvariantCulture);
}
