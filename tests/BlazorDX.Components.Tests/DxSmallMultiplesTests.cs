using System.Globalization;
using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Small multiples: DxSmallMultiples, and the Min/Max scale DxBarChart and DxLineChart take (DX-24).</summary>
public sealed class DxSmallMultiplesTests : AsyncBunitContext
{
    private sealed record Sale(string Region, string Quarter, double Amount);

    private static readonly Sale[] Sales =
    [
        new("North", "Q1", 10),
        new("South", "Q1", 10),
        new("North", "Q2", 20),
        new("South", "Q2", 40),
        new("East", "Q1", -5),
    ];

    public DxSmallMultiplesTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    private static readonly RenderFragment<SmallMultipleContext> Echo = context => b =>
    {
        b.OpenElement(0, "p");
        b.AddAttribute(1, "class", "echo");
        b.AddContent(2, string.Create(CultureInfo.InvariantCulture,
            $"{context.Facet} [{string.Join(", ", context.Points.Select(p => $"{p.Category}={p.Y}"))}] {context.Min}..{context.Max}"));
        b.CloseElement();
    };

    private static readonly RenderFragment<SmallMultipleContext> Bars = context => b =>
    {
        b.OpenComponent<DxBarChart>(0);
        b.AddComponentParameter(1, nameof(DxBarChart.Points), context.Points);
        b.AddComponentParameter(2, nameof(DxBarChart.Min), (double?)context.Min);
        b.AddComponentParameter(3, nameof(DxBarChart.Max), (double?)context.Max);
        b.CloseComponent();
    };

    private IRenderedComponent<DxSmallMultiples<Sale>> RenderMultiples(
        RenderFragment<SmallMultipleContext> chart, IEnumerable<Sale>? rows = null, int? headingLevel = null) =>
        Render<DxSmallMultiples<Sale>>(p =>
        {
            p.Add(m => m.Rows, rows ?? Sales).Add(m => m.Facet, s => s.Region)
                .Add(m => m.Point, s => new ChartPoint(Category: s.Quarter, Y: s.Amount)).Add(m => m.ChildContent, chart);
            if (headingLevel is { } level)
            {
                p.Add(m => m.HeadingLevel, level);
            }
        });

    // The bar whose tooltip reads title, as (x, y, width, height).
    private static double[] Bar(IElement scope, string title)
    {
        IElement rect = scope.QuerySelectorAll("rect.dx-bar-rect").Single(r => r.QuerySelector("title")!.TextContent == title);
        return [.. new[] { "x", "y", "width", "height" }.Select(a => double.Parse(rect.GetAttribute(a)!, CultureInfo.InvariantCulture))];
    }

    // The Y coordinates of a line chart's polyline, in order.
    private static double[] LineYs(IElement scope) =>
        [.. scope.QuerySelector("polyline")!.GetAttribute("points")!.Split(' ')
            .Select(xy => double.Parse(xy.Split(',')[1], CultureInfo.InvariantCulture))];

    [Fact]
    public void Splits_the_rows_into_one_group_per_facet_in_first_seen_order_each_named_by_its_heading()
    {
        IRenderedComponent<DxSmallMultiples<Sale>> cut = RenderMultiples(Echo);

        IReadOnlyList<IElement> groups = cut.FindAll(".dx-small-multiples-grid > .dx-small-multiple");
        Assert.Equal(["North", "South", "East"], groups.Select(g => g.QuerySelector("h3")!.TextContent));
        Assert.All(groups, g =>
        {
            Assert.Equal("group", g.GetAttribute("role"));
            IElement heading = g.QuerySelector("h3")!;
            Assert.Equal(heading.Id, g.GetAttribute("aria-labelledby"));
        });
        Assert.Equal(3, groups.Select(g => g.GetAttribute("aria-labelledby")).Distinct().Count());
        Assert.Equal("Every chart here shares one scale.", cut.Find(".dx-small-multiples-note").TextContent);
    }

    [Fact]
    public void Each_facet_gets_its_own_points_in_row_order_and_the_scale_across_every_facet()
    {
        IRenderedComponent<DxSmallMultiples<Sale>> cut = RenderMultiples(Echo);

        Assert.Equal(
            ["North [Q1=10, Q2=20] -5..40", "South [Q1=10, Q2=40] -5..40", "East [Q1=-5] -5..40"],
            cut.FindAll("p.echo").Select(p => p.TextContent));
    }

    [Fact]
    public void Bar_charts_given_the_shared_scale_draw_one_value_at_one_height_in_every_multiple()
    {
        IRenderedComponent<DxSmallMultiples<Sale>> cut = RenderMultiples(Bars, Sales[..4]);

        IReadOnlyList<IElement> groups = cut.FindAll(".dx-small-multiple");
        double[] north = Bar(groups[0], "Q1: 10");
        double[] south = Bar(groups[1], "Q1: 10");
        Assert.Equal(north[1], south[1]);
        Assert.Equal(north[3], south[3]);
        Assert.Equal(Bar(groups[1], "Q2: 40")[3], Bar(groups[0], "Q2: 20")[3] * 2, 1);
    }

    [Fact]
    public void A_bar_charts_Min_and_Max_stand_in_for_its_own_extremes()
    {
        IReadOnlyList<ChartPoint> one = [new(Category: "A", Y: 10)];
        IReadOnlyList<ChartPoint> spread = [new(Category: "A", Y: 10), new(Category: "B", Y: -10), new(Category: "C", Y: 20)];

        foreach (bool horizontal in new[] { false, true })
        {
            IRenderedComponent<DxBarChart> scaled = Render<DxBarChart>(p => p
                .Add(c => c.Points, one).Add(c => c.Min, -10).Add(c => c.Max, 20).Add(c => c.Horizontal, horizontal));
            IRenderedComponent<DxBarChart> own = Render<DxBarChart>(p => p.Add(c => c.Points, spread).Add(c => c.Horizontal, horizontal));

            double[] a = Bar(scaled.Find("svg"), "A: 10");
            double[] b = Bar(own.Find("svg"), "A: 10");
            // The value axis: y and height when vertical, x and width when horizontal.
            Assert.Equal(horizontal ? (b[0], b[2]) : (b[1], b[3]), horizontal ? (a[0], a[2]) : (a[1], a[3]));
            Assert.Single(scaled.FindAll("line.dx-chart-zero"));
        }
    }

    [Fact]
    public void Horizontal_bar_charts_with_one_Min_and_Max_share_a_scale_whatever_their_own_values()
    {
        using CultureScope _ = CultureScope.For("en-US");
        double[] Of(double other) => Bar(Render<DxBarChart>(p => p
            .Add(c => c.Horizontal, true).Add(c => c.Width, 300).Add(c => c.Min, -1_234.5).Add(c => c.Max, 10_000)
            .Add(c => c.Points, [new ChartPoint(Category: "A", Y: other), new ChartPoint(Category: "B", Y: 5_000)])).Find("svg"), "B: 5,000");

        Assert.Equal(Of(-9), Of(-1_234.5));   // a longer value of its own takes no room from the shared scale
    }

    [Fact]
    public void A_line_charts_Min_and_Max_set_its_Y_scale()
    {
        IRenderedComponent<DxLineChart> scaled = Render<DxLineChart>(p => p
            .Add(c => c.Points, [new ChartPoint(X: 0, Y: 5), new ChartPoint(X: 1, Y: 10)]).Add(c => c.Min, 0).Add(c => c.Max, 20));
        IRenderedComponent<DxLineChart> own = Render<DxLineChart>(p => p
            .Add(c => c.Points, [new ChartPoint(X: 0, Y: 5), new ChartPoint(X: 1, Y: 10), new ChartPoint(X: 2, Y: 0), new ChartPoint(X: 3, Y: 20)]));

        Assert.Equal(LineYs(own.Find("svg"))[..2], LineYs(scaled.Find("svg")));
    }

    [Fact]
    public void HeadingLevel_sets_each_facets_heading()
    {
        IRenderedComponent<DxSmallMultiples<Sale>> cut = RenderMultiples(Echo, headingLevel: 2);

        Assert.Equal(3, cut.FindAll(".dx-small-multiple > h2.dx-small-multiple-title").Count);
        Assert.Empty(cut.FindAll("h3"));
    }

    [Fact]
    public void No_rows_draw_no_multiples_and_no_note()
    {
        IRenderedComponent<DxSmallMultiples<Sale>> cut = RenderMultiples(Echo, []);

        Assert.Empty(cut.FindAll(".dx-small-multiple"));
        Assert.Empty(cut.FindAll(".dx-small-multiples-note"));
    }

    [Theory]
    [InlineData("de-DE", "Alle Diagramme hier teilen sich eine Skala.")]
    [InlineData("fr-FR", "Tous les graphiques ici partagent la même échelle.")]
    public void The_note_resolves_in_German_and_French(string culture, string note)
    {
        Services.AddLocalization();
        using CultureScope _ = CultureScope.For(culture);

        Assert.Equal(note, RenderMultiples(Echo).Find(".dx-small-multiples-note").TextContent);
    }
}
