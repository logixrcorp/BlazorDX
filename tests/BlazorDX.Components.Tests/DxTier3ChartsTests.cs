using AngleSharp.Dom;
using BlazorDX.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>The four parking-lot chart types: Network graph, Parallel coordinates, Word cloud, Chord diagram; and the keyboard marks of the word cloud and parallel coordinates.</summary>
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
        Assert.Equal(["A", "B", "C"], chart.FindAll("circle.dx-network-node").Select(n => n.GetAttribute("aria-label")));   // a name alone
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

        chart.FindAll("circle.dx-network-node[role=button]")[1].Click();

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

    // One axis draws no line, so the chart has no marks and cancels no key (ADR 0022).
    [Fact]
    public void ParallelCoordinates_with_one_axis_draws_no_line_and_cancels_no_key()
    {
        IRenderedComponent<DxParallelCoordinates> chart = Render<DxParallelCoordinates>(p => p
            .Add(c => c.Axes, (List<string>)["X"])
            .Add(c => c.Rows, (List<ParallelCoordinateRow>)[new("R1", [1]), new("R2", [2])]));

        Assert.Empty(chart.FindAll("polyline"));
        Assert.Null(chart.Find("svg").GetAttribute("data-dx-nav-keys"));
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

        chart.FindAll("polyline.dx-parallel-line[role=button]")[1].Click();

        Assert.NotNull(selected);
        Assert.Equal("R2", selected!.Value.Label);
        Assert.Equal("R2, A: 3, B: 4", chart.FindAll("polyline.dx-parallel-line")[1].GetAttribute("aria-label"));   // its label, then each axis's value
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

    // DX-20: the cloud is the one tab stop and its words buttons inside it, which the arrow keys reach largest first.
    [Fact]
    public void WordCloud_words_are_buttons_that_Enter_and_Space_select_when_wired()
    {
        List<WordCloudEntry> words = [new("chart", 60), new("data", 100)];
        WordCloudEntry? selected = null;
        IRenderedComponent<DxWordCloud> chart = Render<DxWordCloud>(p => p
            .Add(c => c.Words, words)
            .Add(c => c.OnWordSelected, w => selected = w));
        void Press(string key) => chart.Find("svg").KeyDown(new KeyboardEventArgs { Key = key });

        Assert.Equal("application", chart.Find("svg").GetAttribute("role"));
        Assert.All(chart.FindAll("text.dx-wordcloud-word"), w =>
        {
            Assert.Equal("button", w.GetAttribute("role"));
            Assert.Null(w.GetAttribute("tabindex"));
        });

        Press("ArrowRight");
        Press(" ");
        Assert.Equal(words[1], selected);   // data, the largest, though listed second

        Press("ArrowRight");
        Press("Enter");
        Assert.Equal(words[0], selected);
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
        // An arc's value is the sum of the flows to and from its node, which its length shows; the ribbons that leave it follow.
        Assert.Equal(["A: 10 (→ B: 10)", "B: 15 (→ C: 5)", "C: 5"], chart.FindAll("path.dx-chord-arc").Select(n => n.GetAttribute("aria-label")));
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

        chart.FindAll("path.dx-chord-arc[role=button]")[0].Click();

        Assert.NotNull(selected);
        Assert.Equal("A", selected!.Value.Label);
    }
}
