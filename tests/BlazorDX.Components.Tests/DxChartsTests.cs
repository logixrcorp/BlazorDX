using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Bar, area, pie, and histogram chart rendering (managed compute backend).</summary>
public sealed class DxChartsTests : AsyncBunitContext
{
    public DxChartsTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    private static IReadOnlyList<ChartPoint> Bars() =>
    [
        new(Category: "A", Y: 10),
        new(Category: "B", Y: 20),
        new(Category: "C", Y: 5),
    ];

    [Fact]
    public void BarChart_renders_a_rect_per_bar_with_labels()
    {
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(parameters => parameters
            .Add(c => c.Points, Bars()));

        Assert.Equal(3, chart.FindAll("rect.dx-bar-rect").Count);
        Assert.Equal(3, chart.FindAll("text.dx-bar-label").Count);
        Assert.Contains("Bar chart with 3 categories", chart.Markup);
    }

    [Fact]
    public void A_horizontal_bar_chart_keeps_room_for_its_longest_value()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(parameters => parameters
            .Add(c => c.Horizontal, true).Add(c => c.Width, 256)
            .Add(c => c.Points, [new ChartPoint(Category: "Stores", Y: 24_931), new ChartPoint(Category: "Online", Y: 15_002)]));

        var value = chart.Find("text.dx-bar-value");   // the longest bar's, "24,931"
        double x = double.Parse(value.GetAttribute("x")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(x + (value.TextContent.Length * 8.4), 0, 256.5);   // a wide sans is about 8 px a digit; 40 px held "24,93"
    }

    [Fact]
    public void A_horizontal_bar_chart_with_a_long_negative_value_keeps_its_bars()
    {
        using CultureScope _ = CultureScope.For("en-US");
        double Longest(double y) => double.Parse(Render<DxBarChart>(parameters => parameters
            .Add(c => c.Horizontal, true).Add(c => c.Width, 256)
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: y), new ChartPoint(Category: "B", Y: 15)]))
            .FindAll("rect.dx-bar-rect")[0].GetAttribute("width")!, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(256 - 96 - 40 - ((7 * 8.4) + 4), Longest(-24_931), 1);   // room for "-24,931" before it, 40 after
        Assert.Equal((256 - 96) / 5.0, Longest(-2_493_100), 1);               // the bars keep a fifth of the width
    }

    [Theory]
    [InlineData(-2_493_100_000, -15)]   // a negative value too long to fit: its room gives way, zero stays inside
    [InlineData(-42, 17)]               // a chart too narrow for both rooms
    [InlineData(-42, 12_345)]           // the positive room the longer: the room before zero keeps at most what is left
    public void A_horizontal_bar_chart_keeps_its_zero_line_inside(double a, double b)
    {
        foreach (int width in new[] { 120, 256 })
        {
            IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(parameters => parameters
                .Add(c => c.Horizontal, true).Add(c => c.Width, width)
                .Add(c => c.Points, [new ChartPoint(Category: "A", Y: a), new ChartPoint(Category: "B", Y: b)]));

            double x = double.Parse(chart.Find("line.dx-chart-zero").GetAttribute("x1")!, System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(x, 96, width);
        }
    }

    [Fact]
    public void A_value_the_svg_would_cut_moves_in_over_its_bar()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxBarChart> Chart(int width, double a, double b) => Render<DxBarChart>(parameters => parameters
            .Add(c => c.Horizontal, true).Add(c => c.Width, width)
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: a), new ChartPoint(Category: "B", Y: b)]));
        (string?, string?) Value(int width, double a, double b)
        {
            var text = Chart(width, a, b).FindAll("text.dx-bar-value")[0];
            return (text.GetAttribute("x"), text.GetAttribute("text-anchor"));
        }

        Assert.Equal(("116", "start"), Value(200, 24_931_000, -5));   // in by its overflow, 200 - 10 x 8.4; cut, it read "24,93"
        Assert.Equal(("164", "start"), Value(200, 42, -5));           // fits: 4 px past its bar
        Assert.Equal(("341.2", "start"), Value(400, 123_456, -1));   // fits to the last digit: rounding does not move it
        Assert.Equal(("198", "end"), Value(200, -1_234_567_890_123_456_789, 5));   // cut, it lost its minus sign; past the svg by the estimate, not by its ink
        Assert.Equal(("198", "end"), Value(200, 1_234_567_890, -42));   // longer than the plot: in by the estimate it touched its category ("A1,234,567,890")
        Assert.Equal(("198", "end"), Value(200, 1_234_567_890, 5));     // the same with no negative value (no zero line)
        Assert.Equal(("151.2", "end"), Value(200, -1_234_567_890_123, 5));   // a negative value in by its overflow, 18 x 8.4
        Assert.Equal(("96.6", "start"), Value(189, 123_456_789, 5));   // its moved start is inside the plot: it keeps it
        Assert.Equal(("186", "end"), Value(188, 123_456_789, 5));      // its moved start is 0.4 px before the plot

        IRenderedComponent<DxBarChart> min0 = Render<DxBarChart>(parameters => parameters
            .Add(c => c.Horizontal, true).Add(c => c.Width, 400).Add(c => c.Min, 0)
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: -42), new ChartPoint(Category: "B", Y: 100)]));
        var minus = min0.FindAll("text.dx-bar-value")[0];
        Assert.Equal(("25.2", "end"), (minus.GetAttribute("x"), minus.GetAttribute("text-anchor")));   // a negative value under Min 0 keeps its side, in by its overflow

        // The zero line comes before the values, so a value moved across it keeps its halo over the line.
        Assert.Equal("line", Chart(200, 24_931_000, -5).Find("svg").QuerySelectorAll("line.dx-chart-zero, text.dx-bar-value")[0].LocalName);
    }

    [Fact]
    public void An_all_negative_horizontal_bar_chart_keeps_no_room_after_zero()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(parameters => parameters
            .Add(c => c.Horizontal, true).Add(c => c.Width, 256)
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: -42), new ChartPoint(Category: "B", Y: -15)]));

        double width = double.Parse(chart.FindAll("rect.dx-bar-rect")[0].GetAttribute("width")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(256 - 96 - 40 - 4, width, 1);   // 40 before the longest bar for "-42", 4 after zero
    }

    [Fact]
    public void A_long_positive_value_does_not_push_a_short_negative_one_onto_its_category_label()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(parameters => parameters
            .Add(c => c.Horizontal, true).Add(c => c.Width, 256)
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: -42), new ChartPoint(Category: "B", Y: 1_234_567_890)]));

        var value = chart.FindAll("text.dx-bar-value")[0];   // "-42", anchored at its end
        double x = double.Parse(value.GetAttribute("x")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(x - (value.TextContent.Length * 8.4) >= 96 - 6, $"{x}");   // clear of "A", which ends at 90
    }

    [Fact]
    public void A_horizontal_bar_chart_with_both_signs_fits_both_values_when_there_is_room()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(parameters => parameters
            .Add(c => c.Horizontal, true).Add(c => c.Width, 256)
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: -24_931), new ChartPoint(Category: "B", Y: 5), new ChartPoint(Category: "C", Y: 12_000)]));

        var value = chart.FindAll("text.dx-bar-value")[2];   // "12,000"
        double x = double.Parse(value.GetAttribute("x")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(x + (value.TextContent.Length * 8.4), 0, 256.5);
    }

    [Fact]
    public void BarChart_tallest_bar_has_greatest_height()
    {
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(parameters => parameters
            .Add(c => c.Points, Bars()));

        var rects = chart.FindAll("rect.dx-bar-rect");
        double hB = double.Parse(rects[1].GetAttribute("height")!, System.Globalization.CultureInfo.InvariantCulture);
        double hC = double.Parse(rects[2].GetAttribute("height")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(hB > hC);   // B=20 taller than C=5
    }

    [Fact]
    public void AreaChart_renders_fill_polygon_and_line()
    {
        IReadOnlyList<ChartPoint> values = Enumerable.Range(0, 500)
            .Select(i => new ChartPoint(Y: Math.Sin(i / 30.0) + 2)).ToList();
        IRenderedComponent<DxAreaChart> chart = Render<DxAreaChart>(parameters => parameters
            .Add(c => c.Points, values)
            .Add(c => c.Threshold, 60));

        Assert.NotNull(chart.Find("polygon.dx-area-fill").GetAttribute("points"));
        Assert.NotEmpty(chart.Find("polyline").GetAttribute("points")!);
        Assert.Contains("Managed C#", chart.Find(".dx-chart-caption").TextContent);
    }

    [Fact]
    public void PieChart_renders_a_slice_and_legend_entry_per_category()
    {
        IRenderedComponent<DxPieChart> chart = Render<DxPieChart>(parameters => parameters
            .Add(c => c.Points, Bars()));

        Assert.Equal(3, chart.FindAll("path.dx-pie-slice").Count);
        Assert.Equal(3, chart.FindAll(".dx-pie-legend-item").Count);
        Assert.Empty(chart.FindAll("circle.dx-pie-hole"));   // not a donut
    }

    [Fact]
    public void PieChart_donut_adds_a_center_hole()
    {
        IRenderedComponent<DxPieChart> chart = Render<DxPieChart>(parameters => parameters
            .Add(c => c.Points, Bars())
            .Add(c => c.Donut, true));

        Assert.Single(chart.FindAll("circle.dx-pie-hole"));
    }

    [Fact]
    public void Histogram_renders_one_bar_per_bin_and_names_backend()
    {
        double[] values = Enumerable.Range(0, 1000).Select(i => (double)(i % 100)).ToArray();
        IRenderedComponent<DxHistogram> chart = Render<DxHistogram>(parameters => parameters
            .Add(c => c.Values, values)
            .Add(c => c.Bins, 10));

        Assert.Equal(10, chart.FindAll("rect.dx-bar-rect").Count);
        string caption = chart.Find(".dx-chart-caption").TextContent;
        Assert.Contains("10 bins", caption);
        Assert.Contains("Managed C#", caption);
    }
}
