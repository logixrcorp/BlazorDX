using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Render + downsampling for the line chart (managed compute backend), and the chart caches.</summary>
public sealed class DxLineChartTests : AsyncBunitContext
{
    public DxLineChartTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    [Fact]
    public void Renders_an_svg_polyline_with_about_threshold_points()
    {
        IReadOnlyList<ChartPoint> data = Enumerable.Range(0, 1000)
            .Select(i => new ChartPoint(X: i, Y: Math.Sin(i / 40.0))).ToList();

        IRenderedComponent<DxLineChart> chart = Render<DxLineChart>(parameters => parameters
            .Add(c => c.Points, data)
            .Add(c => c.Threshold, 100));

        var polyline = chart.Find("polyline");
        string[] coordinates = polyline.GetAttribute("points")!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(100, coordinates.Length); // downsampled to the threshold
    }

    [Fact]
    public void Caption_reports_downsampled_and_total_counts()
    {
        IReadOnlyList<ChartPoint> data = Enumerable.Range(0, 500)
            .Select(i => new ChartPoint(X: i, Y: i)).ToList();

        IRenderedComponent<DxLineChart> chart = Render<DxLineChart>(parameters => parameters
            .Add(c => c.Points, data)
            .Add(c => c.Threshold, 80));

        string caption = chart.Find(".dx-chart-caption").TextContent;
        Assert.Contains("80 of 500 points", caption);
        Assert.Contains("Managed C#", caption);
    }

    // CH-01: the caches were keyed on the Points reference, so a list the page changed in place was drawn stale, and
    // a shrunk one threw during render (the old downsample indexed the live list). Threshold was not in the key either.
    [Theory]
    [InlineData(typeof(DxLineChart))]
    [InlineData(typeof(DxAreaChart))]
    public async Task A_Points_list_changed_in_place_or_a_new_Threshold_redraws_without_throwing(Type chart)
    {
        IRenderedComponent<Host> host = Render<Host>(p => p.Add(h => h.Chart, chart));
        Assert.Equal(50, host.FindAll("line.dx-chart-hit").Count);

        await host.InvokeAsync(() => host.Instance.Refill(10, y: 7));    // shrink in place
        if (Renderer.UnhandledException.IsCompleted)
        {
            throw await Renderer.UnhandledException;                    // the render threw
        }

        Assert.Equal(10, host.FindAll("line.dx-chart-hit").Count);
        Assert.Contains("10 of 10 points", host.Find(".dx-chart-caption").TextContent);

        await host.InvokeAsync(() => host.Instance.Refill(80, y: 7));    // grow in place
        Assert.Equal(80, host.FindAll("line.dx-chart-hit").Count);

        await host.InvokeAsync(() => host.Instance.Refill(80, y: 9));    // same count, new values
        Assert.All(host.FindAll("line.dx-chart-hit title"), title => Assert.EndsWith("9", title.TextContent));

        await host.InvokeAsync(() => host.Instance.SetThreshold(20));
        Assert.Equal(20, host.FindAll("line.dx-chart-hit").Count);
    }

    // CH-01: DxHistogram, DxBoxPlot and DxNetworkGraph kept their drawing while the data was the same object, so a new
    // Bins or Violin did nothing, and a resized graph left its nodes where the old size put them, off the new frame.
    [Fact]
    public void A_new_Bins_Violin_or_graph_size_redraws_with_the_same_data()
    {
        double[] values = [.. Enumerable.Range(0, 200).Select(i => (double)(i % 37))];
        IRenderedComponent<DxHistogram> histogram = Render<DxHistogram>(p => p.Add(c => c.Values, values).Add(c => c.Bins, 12));
        histogram.Render(p => p.Add(c => c.Bins, 4));
        Assert.Equal(4, histogram.FindAll("rect.dx-bar-rect").Count);

        BoxPlotGroup[] groups = [new("A", [1, 2, 3, 4, 5, 6, 7, 8, 9]), new("B", [2, 3, 3, 4, 8, 9])];
        IRenderedComponent<DxBoxPlot> box = Render<DxBoxPlot>(p => p.Add(c => c.Groups, groups));
        box.Render(p => p.Add(c => c.Violin, true));
        Assert.Equal(2, box.FindAll(".dx-boxplot-violin").Count);

        GraphNode[] nodes = [new("a", "A"), new("b", "B"), new("c", "C"), new("d", "D")];
        GraphEdge[] edges = [new("a", "b"), new("b", "c"), new("c", "d")];
        IRenderedComponent<DxNetworkGraph> graph = Render<DxNetworkGraph>(p => p.Add(c => c.Nodes, nodes).Add(c => c.Edges, edges));
        static string Positions(IRenderedComponent<DxNetworkGraph> g) =>
            string.Join(" ", g.FindAll("circle.dx-network-node").Select(n => $"{n.GetAttribute("cx")},{n.GetAttribute("cy")}"));
        foreach ((int width, int height, int iterations) in new[] { (200, 400, 300), (200, 120, 300), (200, 120, 5) })
        {
            graph.Render(p => p.Add(c => c.Width, width).Add(c => c.Height, height).Add(c => c.Iterations, iterations));
            IRenderedComponent<DxNetworkGraph> fresh = Render<DxNetworkGraph>(p => p.Add(c => c.Nodes, nodes).Add(c => c.Edges, edges)
                .Add(c => c.Width, width).Add(c => c.Height, height).Add(c => c.Iterations, iterations));
            Assert.Equal(Positions(fresh), Positions(graph));
        }
    }

    // A page that keeps one List<ChartPoint>, changes it in place and re-renders, as an event handler would.
    public sealed class Host : ComponentBase
    {
        private readonly List<ChartPoint> data = [.. Enumerable.Range(0, 50).Select(i => new ChartPoint(X: i, Y: i % 7))];
        private int threshold = 300;

        [Parameter] public Type Chart { get; set; } = typeof(DxLineChart);

        public void Refill(int count, double y)
        {
            data.Clear();
            data.AddRange(Enumerable.Range(0, count).Select(i => new ChartPoint(X: i, Y: y)));
            StateHasChanged();
        }

        public void SetThreshold(int value)
        {
            threshold = value;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent(0, Chart);
            builder.AddComponentParameter(1, nameof(DxLineChart.Points), (IReadOnlyList<ChartPoint>)data);
            builder.AddComponentParameter(2, nameof(DxLineChart.Threshold), threshold);
            builder.CloseComponent();
        }
    }
}
