using AngleSharp.Dom;
using BlazorDX.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>The four parking-lot chart types: Network graph, Parallel coordinates, Word cloud, Chord diagram; and the keyboard marks they share with the Sankey, sunburst and treemap.</summary>
public sealed class DxTier3ChartsTests : AsyncBunitContext
{
    // ---- DxNetworkGraph ----

    [Fact]
    public void NetworkGraph_renders_one_node_and_one_edge_per_input()
    {
        List<GraphNode> nodes = [new("a", "A"), new("b", "B"), new("c", "C")];
        List<GraphEdge> edges = [new("a", "b"), new("b", "c")];
        IRenderedComponent<DxNetworkGraph> chart = Render<DxNetworkGraph>(p => p
            .Add(c => c.Nodes, nodes)
            .Add(c => c.Edges, edges)
            .Add(c => c.Iterations, 50));

        Assert.Equal(3, chart.FindAll("circle.dx-network-node").Count);
        Assert.Equal(2, chart.FindAll("line.dx-network-edge").Count);
    }

    [Fact]
    public void NetworkGraph_click_reports_the_node_when_wired()
    {
        List<GraphNode> nodes = [new("a", "A"), new("b", "B")];
        GraphNode? selected = null;
        IRenderedComponent<DxNetworkGraph> chart = Render<DxNetworkGraph>(p => p
            .Add(c => c.Nodes, nodes)
            .Add(c => c.Edges, (List<GraphEdge>)[])
            .Add(c => c.Iterations, 20)
            .Add(c => c.OnNodeSelected, e => selected = e));

        chart.FindAll("circle.dx-network-node[tabindex]")[1].Click();

        Assert.NotNull(selected);
        Assert.Equal("B", selected!.Value.Label);
    }

    // ---- DxParallelCoordinates ----

    [Fact]
    public void ParallelCoordinates_renders_one_axis_and_one_polyline_per_row()
    {
        List<string> axes = ["Speed", "Power", "Range"];
        List<ParallelCoordinateRow> rows =
        [
            new("Model A", [80, 55, 70]),
            new("Model B", [60, 85, 50]),
        ];
        IRenderedComponent<DxParallelCoordinates> chart = Render<DxParallelCoordinates>(p => p
            .Add(c => c.Axes, axes)
            .Add(c => c.Rows, rows));

        Assert.Equal(3, chart.FindAll("line.dx-parallel-axis").Count);
        Assert.Equal(2, chart.FindAll("polyline.dx-parallel-line").Count);
    }

    [Fact]
    public void ParallelCoordinates_row_click_reports_it_when_wired()
    {
        List<string> axes = ["A", "B"];
        List<ParallelCoordinateRow> rows = [new("R1", [1, 2]), new("R2", [3, 4])];
        ParallelCoordinateRow? selected = null;
        IRenderedComponent<DxParallelCoordinates> chart = Render<DxParallelCoordinates>(p => p
            .Add(c => c.Axes, axes)
            .Add(c => c.Rows, rows)
            .Add(c => c.OnRowSelected, e => selected = e));

        chart.FindAll("polyline.dx-parallel-line[tabindex]")[1].Click();

        Assert.NotNull(selected);
        Assert.Equal("R2", selected!.Value.Label);
    }

    // ---- DxWordCloud ----

    [Fact]
    public void WordCloud_renders_a_text_element_per_placed_word()
    {
        List<WordCloudEntry> words = [new("data", 100), new("chart", 60), new("svg", 30)];
        IRenderedComponent<DxWordCloud> chart = Render<DxWordCloud>(p => p.Add(c => c.Words, words));

        Assert.Equal(3, chart.FindAll("text.dx-wordcloud-word").Count);
    }

    [Fact]
    public void WordCloud_bigger_weight_gets_a_bigger_font_size()
    {
        List<WordCloudEntry> words = [new("big", 100), new("small", 1)];
        IRenderedComponent<DxWordCloud> chart = Render<DxWordCloud>(p => p
            .Add(c => c.Words, words)
            .Add(c => c.MinFontSize, 10)
            .Add(c => c.MaxFontSize, 60));

        var texts = chart.FindAll("text.dx-wordcloud-word");
        double FontSizeOf(string content) =>
            double.Parse(
                texts.Single(t => t.TextContent.StartsWith(content, StringComparison.Ordinal)).GetAttribute("font-size")!,
                System.Globalization.CultureInfo.InvariantCulture);

        Assert.True(FontSizeOf("big") > FontSizeOf("small"));
    }

    [Fact]
    public void WordCloud_words_are_buttons_that_Enter_and_Space_select_when_wired()
    {
        List<WordCloudEntry> words = [new("data", 100), new("chart", 60)];
        WordCloudEntry? selected = null;
        IRenderedComponent<DxWordCloud> chart = Render<DxWordCloud>(p => p
            .Add(c => c.Words, words)
            .Add(c => c.OnWordSelected, w => selected = w));

        // Focusable buttons may not sit in an img (nested-interactive), so the svg is an application.
        Assert.Equal("application", chart.Find("svg").GetAttribute("role"));
        IElement chartWord = chart.FindAll("text.dx-wordcloud-word").Single(t => t.TextContent.StartsWith("chart", StringComparison.Ordinal));
        Assert.Equal("button", chartWord.GetAttribute("role"));
        Assert.Equal("0", chartWord.GetAttribute("tabindex"));

        chartWord.KeyDown(new KeyboardEventArgs { Key = " " });
        Assert.Equal("chart", selected!.Value.Text);

        selected = null;
        chart.FindAll("text.dx-wordcloud-word").Single(t => t.TextContent.StartsWith("data", StringComparison.Ordinal))
            .KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Equal("data", selected!.Value.Text);
    }

    [Fact]
    public void WordCloud_without_a_handler_stays_one_img_with_no_focusable_words()
    {
        IRenderedComponent<DxWordCloud> chart = Render<DxWordCloud>(p => p.Add(c => c.Words, [new WordCloudEntry("data", 100)]));

        Assert.Equal("img", chart.Find("svg").GetAttribute("role"));
        Assert.Empty(chart.FindAll("[tabindex], [role=button]"));
    }

    // Every focusable chart mark is a role="button" that Enter and Space select. Space would also
    // scroll the page: data-dx-nav-keys has the library's JS initializer cancel it (DX-16).
    [Fact]
    public void Every_focusable_mark_carries_the_nav_keys_marker()
    {
        ChartTreeNode tree = new("All", Children: [new("East", Children: [new("Boston", 3)]), new("West", 4)]);
        AssertMarks(Render<DxWordCloud>(p => p.Add(c => c.Words, [new WordCloudEntry("data", 100)]).Add(c => c.OnWordSelected, _ => { })));
        AssertMarks(Render<DxChordDiagram>(p => p
            .Add(c => c.Nodes, [new ChordNode("A"), new ChordNode("B")]).Add(c => c.Links, [new ChordLink(0, 1, 5)]).Add(c => c.OnNodeSelected, _ => { })));
        AssertMarks(Render<DxSankeyChart>(p => p
            .Add(c => c.Nodes, [new SankeyNode("a", "A"), new SankeyNode("b", "B")]).Add(c => c.Links, [new SankeyLink("a", "b", 5)])
            .Add(c => c.OnNodeSelected, _ => { })));
        AssertMarks(Render<DxParallelCoordinates>(p => p
            .Add(c => c.Axes, ["X", "Y"]).Add(c => c.Rows, [new ParallelCoordinateRow("R1", [1, 2])]).Add(c => c.OnRowSelected, _ => { })));
        AssertMarks(Render<DxSunburst>(p => p.Add(c => c.Root, tree).Add(c => c.OnNodeSelected, _ => { })));
        AssertMarks(Render<DxTreemap>(p => p.Add(c => c.Root, tree).Add(c => c.OnNodeSelected, _ => { })));
        AssertMarks(Render<DxNetworkGraph>(p => p
            .Add(c => c.Nodes, [new GraphNode("a", "A")]).Add(c => c.Edges, (List<GraphEdge>)[]).Add(c => c.Iterations, 5).Add(c => c.OnNodeSelected, _ => { })));
    }

    private static void AssertMarks<T>(IRenderedComponent<T> chart)
        where T : IComponent
    {
        IReadOnlyList<IElement> marks = chart.FindAll("[tabindex]");
        Assert.NotEmpty(marks);
        Assert.All(marks, m =>
        {
            Assert.Equal("button", m.GetAttribute("role"));
            Assert.True(m.HasAttribute("data-dx-nav-keys"), $"{typeof(T).Name}: <{m.LocalName}> has no data-dx-nav-keys");
        });
        Assert.Equal("application", chart.Find("svg").GetAttribute("role"));
    }

    // ---- DxChordDiagram ----

    [Fact]
    public void ChordDiagram_renders_one_arc_per_node_and_one_ribbon_per_link()
    {
        List<ChordNode> nodes = [new("A"), new("B"), new("C")];
        List<ChordLink> links = [new(0, 1, 10), new(1, 2, 5)];
        IRenderedComponent<DxChordDiagram> chart = Render<DxChordDiagram>(p => p
            .Add(c => c.Nodes, nodes)
            .Add(c => c.Links, links));

        Assert.Equal(3, chart.FindAll("path.dx-chord-arc").Count);
        Assert.Equal(2, chart.FindAll("path.dx-chord-ribbon").Count);
    }

    [Fact]
    public void ChordDiagram_node_click_reports_it_when_wired()
    {
        List<ChordNode> nodes = [new("A"), new("B")];
        List<ChordLink> links = [new(0, 1, 10)];
        ChordNode? selected = null;
        IRenderedComponent<DxChordDiagram> chart = Render<DxChordDiagram>(p => p
            .Add(c => c.Nodes, nodes)
            .Add(c => c.Links, links)
            .Add(c => c.OnNodeSelected, e => selected = e));

        chart.FindAll("path.dx-chord-arc[tabindex]")[0].Click();

        Assert.NotNull(selected);
        Assert.Equal("A", selected!.Value.Label);
    }
}
