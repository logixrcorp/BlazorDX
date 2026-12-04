using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Interop;
using Bunit;
using Bunit.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DX-19: every discrete-mark chart takes a <c>Highlight</c> (fade the marks it leaves out, outline
/// the ones it holds) and a <c>Selected</c> (aria-pressed on the marks, a polite status), keyed
/// "A" in every case below; with neither, nothing in its markup changes.
/// </summary>
public sealed class ChartHighlightTests : AsyncBunitContext
{
    private static readonly object Receiver = new();

    private static readonly IReadOnlyList<ChartPoint> Abc =
        [new(X: 0, Y: 10, Category: "A"), new(X: 1, Y: 20, Category: "B"), new(X: 2, Y: 5, Category: "C")];

    private static readonly IReadOnlyList<ChartPoint> TwoSeries =
    [
        new(X: 0, Y: 10, Category: "A", Series: "North"), new(X: 1, Y: 20, Category: "B", Series: "North"),
        new(X: 0, Y: 5, Category: "A", Series: "South"), new(X: 1, Y: 8, Category: "B", Series: "South"),
    ];

    private static readonly ChartTreeNode Tree = new("All", Children:
        [new("A", Children: [new("A1", 3), new("A2", 2)]), new("B", 4)]);

    // A chart, the parameters that draw its marks with a selection callback, and how many marks
    // {"A"} outlines and fades as a highlight, and presses as a selection.
    private static readonly Dictionary<string, (Type Type, Dictionary<string, object> Parameters, int Outlined, int Faded, int Pressed)> Cases = new()
    {
        ["bar"] = (typeof(DxBarChart), new() { ["Points"] = Abc, ["OnPointSelected"] = On<ChartPointEventArgs>() }, 1, 2, 1),
        ["grouped bar"] = (typeof(DxBarChart), new() { ["Points"] = TwoSeries, ["OnPointSelected"] = On<ChartPointEventArgs>() }, 2, 2, 2),
        ["stacked bar"] = (typeof(DxStackedBarChart), new()
        {
            ["Categories"] = (IReadOnlyList<string>)["A", "B"], ["Points"] = TwoSeries, ["OnPointSelected"] = On<ChartPointEventArgs>(),
        }, 2, 2, 2),
        ["pie"] = (typeof(DxPieChart), new() { ["Points"] = Abc, ["OnPointSelected"] = On<ChartPointEventArgs>() }, 1, 2, 1),
        ["scatter"] = (typeof(DxScatterChart), new() { ["Points"] = Abc, ["OnPointSelected"] = On<ChartPointEventArgs>() }, 1, 2, 1),
        ["bubble"] = (typeof(DxBubbleChart), new() { ["Points"] = Abc, ["OnPointSelected"] = On<ChartPointEventArgs>() }, 1, 2, 1),
        ["funnel"] = (typeof(DxFunnelChart), new() { ["Points"] = Abc, ["OnPointSelected"] = On<ChartPointEventArgs>() }, 1, 2, 1),
        ["waterfall"] = (typeof(DxWaterfallChart), new() { ["Points"] = Abc, ["OnPointSelected"] = On<ChartPointEventArgs>() }, 1, 2, 1),
        ["candlestick"] = (typeof(DxCandlestickChart), new()
        {
            ["Points"] = (IReadOnlyList<ChartPoint>)[.. Abc.Select(p => p with { Y2 = p.Y + 4, Y3 = p.Y - 4, Y4 = p.Y + 1 })],
            ["OnPointSelected"] = On<ChartPointEventArgs>(),
        }, 1, 2, 1),
        ["heatmap"] = (typeof(DxHeatmap), new() { ["Points"] = TwoSeries, ["OnPointSelected"] = On<ChartPointEventArgs>() }, 2, 2, 2),
        // A radar series matches by its name: its group and its three vertices.
        ["radar"] = (typeof(DxRadarChart), new()
        {
            ["Axes"] = (IReadOnlyList<string>)["X", "Y", "Z"],
            ["Points"] = (IReadOnlyList<ChartPoint>)[.. TwoSeries.Select(p => p with { Category = p.Category == "A" ? "X" : "Y", Series = p.Series == "North" ? "A" : "B" })],
            ["OnPointSelected"] = On<ChartPointEventArgs>(),
        }, 4, 4, 3),
        ["bullet"] = (typeof(DxBulletChart), new()
        {
            ["Points"] = (IReadOnlyList<BulletPoint>)[new("A", 80, 90), new("B", 40, 50)], ["OnPointSelected"] = On<BulletPointEventArgs>(),
        }, 1, 1, 1),
        // A tree mark matches by its own label or an ancestor's: A's two leaves (and A's ring segment).
        ["treemap"] = (typeof(DxTreemap), new() { ["Root"] = Tree, ["OnNodeSelected"] = On<ChartTreeNodeEventArgs>() }, 2, 1, 2),
        ["sunburst"] = (typeof(DxSunburst), new() { ["Root"] = Tree, ["OnNodeSelected"] = On<ChartTreeNodeEventArgs>() }, 3, 1, 3),
        // A flow fades when it reaches neither highlighted end: B -> C does, A -> B does not.
        ["sankey"] = (typeof(DxSankeyChart), new()
        {
            ["Nodes"] = (IReadOnlyList<SankeyNode>)[new("A", "Alpha"), new("B", "Beta"), new("C", "Gamma")],
            ["Links"] = (IReadOnlyList<SankeyLink>)[new("A", "B", 5), new("B", "C", 3)],
            ["OnNodeSelected"] = On<SankeyNode>(),
        }, 1, 3, 1),
        // An edge fades as a Sankey flow does.
        ["network"] = (typeof(DxNetworkGraph), new()
        {
            ["Nodes"] = (IReadOnlyList<GraphNode>)[new("A", "Alpha"), new("B", "Beta"), new("C", "Gamma")],
            ["Edges"] = (IReadOnlyList<GraphEdge>)[new("A", "B"), new("B", "C")],
            ["OnNodeSelected"] = On<GraphNode>(),
        }, 1, 3, 1),
        ["chord"] = (typeof(DxChordDiagram), new()
        {
            ["Nodes"] = (IReadOnlyList<ChordNode>)[new("A"), new("B"), new("C")],
            ["Links"] = (IReadOnlyList<ChordLink>)[new(0, 1, 5), new(1, 2, 3)],
            ["OnNodeSelected"] = On<ChordNode>(),
        }, 1, 3, 1),
        ["parallel coordinates"] = (typeof(DxParallelCoordinates), new()
        {
            ["Axes"] = (IReadOnlyList<string>)["X", "Y"],
            ["Rows"] = (IReadOnlyList<ParallelCoordinateRow>)[new("A", [1, 2]), new("B", [2, 1])],
            ["OnRowSelected"] = On<ParallelCoordinateRow>(),
        }, 1, 1, 1),
        ["word cloud"] = (typeof(DxWordCloud), new()
        {
            ["Words"] = (IReadOnlyList<WordCloudEntry>)[new("A", 3), new("B", 2)], ["OnWordSelected"] = On<WordCloudEntry>(),
        }, 1, 1, 1),
        // One image, no selection: its North bar and South marker in category A.
        ["combo"] = (typeof(DxComboChart), new() { ["Points"] = TwoSeries, ["LineSeries"] = (IReadOnlyList<string>)["South"] }, 2, 2, 0),
    };

    public ChartHighlightTests() => Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();   // scatter, bubble

    public static TheoryData<string> Charts => [.. Cases.Keys];

    public static TheoryData<string> Selectable => [.. Cases.Keys.Where(k => Cases[k].Pressed > 0)];

    private static EventCallback<T> On<T>() => EventCallback.Factory.Create<T>(Receiver, (T _) => { });

    private IRenderedComponent<ContainerFragment> RenderChart(string chart, IReadOnlySet<string>? highlight = null, IReadOnlySet<string>? selected = null) =>
        Render(b =>
        {
            b.OpenComponent(0, Cases[chart].Type);
            foreach ((string name, object value) in Cases[chart].Parameters)
            {
                b.AddComponentParameter(1, name, value);
            }

            if (highlight is not null)
            {
                b.AddComponentParameter(2, "Highlight", highlight);
            }

            if (selected is not null)
            {
                b.AddComponentParameter(3, "Selected", selected);
            }

            b.CloseComponent();
        });

    // A mark's aria-pressed, not a legend button's.
    private static IReadOnlyList<IElement> PressedMarks(IRenderedComponent<ContainerFragment> cut) =>
        [.. cut.FindAll("[aria-pressed]").Where(e => e.LocalName != "button")];

    [Theory]
    [MemberData(nameof(Charts))]
    public void With_neither_set_the_marks_carry_no_highlight_or_selection_state(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = RenderChart(chart);

        Assert.Empty(cut.FindAll(".dx-chart-hl, .dx-chart-dim, [role=status]"));
        Assert.Empty(PressedMarks(cut));
    }

    [Theory]
    [MemberData(nameof(Charts))]
    public void A_highlight_outlines_the_marks_it_holds_fades_the_rest_and_names_them_in_a_polite_status(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = RenderChart(chart, highlight: new HashSet<string> { "A" });

        Assert.Equal(Cases[chart].Outlined, cut.FindAll(".dx-chart-hl").Count);
        Assert.Equal(Cases[chart].Faded, cut.FindAll(".dx-chart-dim").Count);
        Assert.Empty(PressedMarks(cut));   // a highlight is not a selection

        // The fade and the outline are visual; a screen reader hears which marks are highlighted.
        IElement status = cut.Find("[role=status]");
        Assert.Equal("polite", status.GetAttribute("aria-live"));
        Assert.Equal(chart is "sankey" or "network" ? "Highlighted: Alpha" : "Highlighted: A", status.TextContent);
    }

    [Fact]
    public void The_status_names_a_highlighted_mark_once_and_says_when_a_highlight_holds_nothing()
    {
        string Status(IReadOnlySet<string>? highlight, IReadOnlySet<string>? selected) =>
            RenderChart("pie", highlight, selected).Find("[role=status]").TextContent;

        Assert.Equal("Nothing selected. Highlighted: A, B", Status(new HashSet<string> { "A", "B" }, new HashSet<string>()));
        Assert.Equal("Selected: A. Highlighted: B", Status(new HashSet<string> { "A", "B" }, new HashSet<string> { "A" }));
        Assert.Equal("Selected: A", Status(new HashSet<string> { "A" }, new HashSet<string> { "A" }));   // filter mode: the selection is the highlight
        Assert.Equal("Nothing highlighted", Status(new HashSet<string>(), null));   // every mark faded
    }

    [Theory]
    [MemberData(nameof(Selectable))]
    public void A_selection_presses_its_marks_outlines_them_and_names_them_in_a_polite_status(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = RenderChart(chart, selected: new HashSet<string> { "A" });

        IReadOnlyList<IElement> marks = PressedMarks(cut);
        Assert.NotEmpty(marks);
        Assert.All(marks, m => Assert.Equal("button", m.GetAttribute("role")));   // aria-pressed only where its role allows it
        Assert.Equal(Cases[chart].Pressed, marks.Count(m => m.GetAttribute("aria-pressed") == "true"));
        Assert.All(marks.Where(m => m.GetAttribute("aria-pressed") == "true"), m => Assert.Contains("dx-chart-hl", m.ClassName));
        Assert.Empty(cut.FindAll(".dx-chart-dim"));   // a selection outlines; only a highlight fades

        IElement status = cut.Find("[role=status]");
        Assert.Equal("polite", status.GetAttribute("aria-live"));
        Assert.Contains("dx-chart-sr", status.ClassName);
        Assert.Equal(chart is "sankey" or "network" ? "Selected: Alpha" : "Selected: A", status.TextContent);   // a node by its Label, not its Id

        cut = RenderChart(chart, selected: new HashSet<string>());
        Assert.DoesNotContain(PressedMarks(cut), m => m.GetAttribute("aria-pressed") == "true");
        Assert.Equal("Nothing selected", cut.Find("[role=status]").TextContent);
    }

    // DxGraph hands both to the kind it renders, so a DxGraph user can show a selection and cross-highlight.
    [Theory]
    [InlineData(GraphKind.Bar)]
    [InlineData(GraphKind.Pie)]
    [InlineData(GraphKind.Scatter)]
    [InlineData(GraphKind.Funnel)]
    public void DxGraph_passes_Highlight_and_Selected_to_its_kind(GraphKind kind)
    {
        IRenderedComponent<DxGraph> cut = Render<DxGraph>(p => p
            .Add(c => c.Kind, kind).Add(c => c.Points, Abc).Add(c => c.OnPointSelected, On<ChartPointEventArgs>())
            .Add(c => c.Highlight, new HashSet<string> { "B" }).Add(c => c.Selected, new HashSet<string> { "A" }));

        Assert.Equal(["true", "false", "false"], cut.FindAll("[aria-pressed]").Where(m => m.LocalName != "button").Select(m => m.GetAttribute("aria-pressed")));
        Assert.Equal(2, cut.FindAll(".dx-chart-hl").Count);
        Assert.Single(cut.FindAll(".dx-chart-dim"));
        Assert.Equal("Selected: A. Highlighted: B", cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public void A_selection_is_outlined_even_where_a_highlight_from_elsewhere_leaves_it_out()
    {
        IRenderedComponent<ContainerFragment> cut = RenderChart("bar", highlight: new HashSet<string> { "B" }, selected: new HashSet<string> { "A" });

        IReadOnlyList<IElement> bars = cut.FindAll("rect.dx-bar-rect");
        Assert.Equal(["true", "false", "false"], bars.Select(b => b.GetAttribute("aria-pressed")));
        Assert.Equal(["hl", "hl", "dim"], bars.Select(b => b.ClassList.Contains("dx-chart-hl") ? "hl" : b.ClassList.Contains("dx-chart-dim") ? "dim" : "none"));
    }

    [Fact]
    public void A_string_Tag_keys_a_mark_before_its_Category_as_FilterState_Toggle_does()
    {
        IRenderedComponent<DxBarChart> cut = Render<DxBarChart>(p => p
            .Add(c => c.Points, [new ChartPoint(Category: "North (42%)", Y: 4, Tag: "North"), new ChartPoint(Category: "South", Y: 3)])
            .Add(c => c.Highlight, new HashSet<string> { "North" }));

        Assert.Equal(["dx-chart-hl", "dx-chart-dim"], cut.FindAll("rect.dx-bar-rect").Select(b => b.ClassList.Last()));
    }

    [Fact]
    public void A_selection_keyed_by_a_Tag_is_announced_by_the_name_its_mark_shows()
    {
        IRenderedComponent<DxBarChart> bar = Render<DxBarChart>(p => p
            .Add(c => c.Points, [new ChartPoint(Category: "North (42%)", Y: 4, Tag: "r-01"), new ChartPoint(Category: "South", Y: 3)])
            .Add(c => c.OnPointSelected, On<ChartPointEventArgs>())
            .Add(c => c.Selected, new HashSet<string> { "r-01" }));
        IRenderedComponent<DxBulletChart> bullet = Render<DxBulletChart>(p => p
            .Add(c => c.Points, [new BulletPoint("Revenue", 80, 90, Tag: "kpi-7")])
            .Add(c => c.OnPointSelected, On<BulletPointEventArgs>())
            .Add(c => c.Selected, new HashSet<string> { "kpi-7" }));

        Assert.Equal("Selected: North (42%)", bar.Find("[role=status]").TextContent);
        Assert.Equal("Selected: Revenue", bullet.Find("[role=status]").TextContent);

        bar.Render(p => p.Add(c => c.Selected, new HashSet<string> { "gone" }));
        Assert.Equal("Selected: gone", bar.Find("[role=status]").TextContent);   // a key no mark carries is its own name
    }

    [Fact]
    public void A_radar_highlighted_by_an_axis_fades_no_series_only_the_vertices_off_it_and_marks_its_label()
    {
        IRenderedComponent<ContainerFragment> cut = RenderChart("radar", highlight: new HashSet<string> { "X" });

        Assert.Empty(cut.FindAll("g.dx-chart-dim, g.dx-chart-hl"));
        Assert.Equal(["hl", "dim", "dim", "hl", "dim", "dim"],
            cut.FindAll("circle.dx-radar-vertex").Select(v => v.ClassList.Contains("dx-chart-hl") ? "hl" : v.ClassList.Contains("dx-chart-dim") ? "dim" : "none"));
        Assert.Equal(["X"], cut.FindAll("text.dx-chart-hl").Select(t => t.TextContent));

        // Selected by axis, highlighted elsewhere by series B: A's X vertex is outlined inside A's faded
        // group, and dx-chart.css keeps it at full opacity (DashboardE2ETests).
        cut = RenderChart("radar", highlight: new HashSet<string> { "B" }, selected: new HashSet<string> { "X" });
        Assert.Equal(["dx-chart-drawin dx-chart-dim", "dx-chart-drawin dx-chart-hl"], cut.FindAll("svg > g").Select(g => g.ClassName));
        Assert.Contains("dx-chart-hl", cut.Find("g.dx-chart-dim > circle.dx-radar-vertex").ClassName);
    }
}
