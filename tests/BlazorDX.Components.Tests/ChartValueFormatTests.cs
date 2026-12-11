using System.Globalization;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DX-58: a chart's <c>ValueFormat</c> and <c>Culture</c> write its axis ticks, data labels and default tooltips
/// ("76.4%", "$1.2M"); unset, values keep <c>#,0.##</c> in the current culture.
/// </summary>
public sealed class ChartValueFormatTests : AsyncBunitContext
{
    private static readonly IReadOnlyList<ChartPoint> Shares = [new(Category: "A", Y: 0.764), new(Category: "B", Y: 0.5)];

    public ChartValueFormatTests()
    {
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
    }

    [Fact]
    public void A_percent_format_writes_the_data_label_title_and_default_tooltip()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, Shares).Add(c => c.ValueFormat, "P1").Add(c => c.OnPointSelected, _ => { }));

        Assert.Equal(["76.4%", "50.0%"], chart.FindAll("text.dx-bar-value").Select(t => t.TextContent));
        Assert.Equal("A: 76.4%", chart.Find("rect > title").TextContent);

        chart.FindAll("rect.dx-bar-rect")[0].MouseOver();
        Assert.Equal("A: 76.4%", chart.Find(".dx-chart-tip").TextContent);
    }

    [Fact]
    public void Unset_the_format_stays_two_decimals_with_grouping()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: 3450.567)]));

        Assert.Equal("3,450.57", chart.Find("text.dx-bar-value").TextContent);
        Assert.Equal("A: 3,450.57", chart.Find("rect > title").TextContent);
    }

    [Fact]
    public void Culture_writes_the_values_whatever_the_current_culture_is()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxBarChart> chart = Render<DxBarChart>(p => p
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: 3450.5)]).Add(c => c.Culture, new CultureInfo("de-DE")));
        Assert.Equal("3.450,5", chart.Find("text.dx-bar-value").TextContent);

        chart.Render(p => p.Add(c => c.ValueFormat, "C2"));
        Assert.Equal(3450.5.ToString("C2", new CultureInfo("de-DE")), chart.Find("text.dx-bar-value").TextContent);
        Assert.StartsWith("3.450,50", chart.Find("text.dx-bar-value").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scaling_format_reads_millions()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxLineChart> chart = Render<DxLineChart>(p => p
            .Add(c => c.Points, [new ChartPoint(X: 0, Y: 1_200_000, Category: "Jan"), new ChartPoint(X: 1, Y: 2_450_000, Category: "Feb")])
            .Add(c => c.ValueFormat, "$#,0,,.0M"));

        Assert.Contains("Jan: $1.2M", chart.Markup);
        Assert.Contains("Feb: $2.5M", chart.Markup);
    }

    [Fact]
    public void A_combo_chart_formats_each_axis_and_its_marks_with_its_own_format()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IReadOnlyList<ChartPoint> points =
        [
            new(Category: "Jan", Y: 80, Series: "Revenue"), new(Category: "Feb", Y: 180, Series: "Revenue"),
            new(Category: "Jan", Y: 0.2, Series: "Margin"), new(Category: "Feb", Y: 0.4, Series: "Margin"),
        ];
        IRenderedComponent<DxComboChart> chart = Render<DxComboChart>(p => p
            .Add(c => c.Points, points).Add(c => c.LineSeries, new[] { "Margin" }).Add(c => c.SecondaryAxis, true)
            .Add(c => c.ValueFormat, "C0").Add(c => c.SecondaryValueFormat, "P0"));

        var axes = chart.FindAll(".dx-combo-axis");
        Assert.Equal(["$200", "$150", "$100", "$50", "$0"], axes[0].QuerySelectorAll("span").Select(s => s.TextContent));
        Assert.Equal(["40%", "30%", "20%", "10%", "0%"], axes[1].QuerySelectorAll("span").Select(s => s.TextContent));
        Assert.Contains("Revenue, Feb: $180", chart.Markup);
        Assert.Contains("Margin, Feb: 40%", chart.Markup);

        // Without the second axis the lines read against the first, so they take its format.
        chart.Render(p => p.Add(c => c.SecondaryAxis, false));
        Assert.Contains("Margin, Feb: $0", chart.Markup);
    }

    [Fact]
    public void A_scatter_formats_its_Y_and_keeps_X_plain()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxScatterChart> chart = Render<DxScatterChart>(p => p
            .Add(c => c.Points, [new ChartPoint(X: 1500, Y: 0.25)]).Add(c => c.ValueFormat, "P0"));

        Assert.Contains("(1,500, 25%)", chart.Markup);
    }

    [Fact]
    public void DxGraph_passes_the_format_and_culture_to_its_chart()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxGraph> graph = Render<DxGraph>(p => p
            .Add(c => c.Kind, GraphKind.Bar).Add(c => c.Points, Shares)
            .Add(c => c.ValueFormat, "P1").Add(c => c.Culture, new CultureInfo("fr-FR")));

        // fr-FR writes "76,4" and a no-break space before the sign; which space depends on the ICU version.
        Assert.Equal(0.764.ToString("P1", new CultureInfo("fr-FR")), graph.Find("text.dx-bar-value").TextContent);
        Assert.StartsWith("76,4", graph.Find("text.dx-bar-value").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tile_map_formats_its_tiles_and_legend()
    {
        using CultureScope _ = CultureScope.For("en-US");
        Services.AddLocalization();
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>(p => p
            .Add(c => c.Values, new Dictionary<string, double> { ["TX"] = 1_200_000, ["CA"] = 2_400_000 })
            .Add(c => c.ValueFormat, "$#,0,,.0M"));

        Assert.Contains("Texas TX: $1.2M", map.Markup);
        Assert.Contains("$2.4M", map.Find(".dx-map-legend").TextContent);
    }
}
