using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Interaction;
using BlazorDX.Primitives.Overlays;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// An aria-label or aria-labelledby goes only on an element whose role may be named. A role-less
/// SVG shape, div or span may not (axe aria-prohibited-attr): WebKit fails the page where Chromium
/// only reports "incomplete", so PR #33's CI went red on the /maps tiles and the /dashboard pie
/// slices alone. Every chart, map, gauge and tile component renders here in the state that names
/// its marks, with the other parts that carried a name without a role (the chat's typing dots, the
/// scheduler's active slot, the split button's caret).
/// </summary>
public sealed class AriaNamingTests : AsyncBunitContext
{
    // axe 4.14's standards: the HTML elements whose implicit role may not be named (an SVG shape
    // has no entry at all, so it may not either) ...
    private static readonly HashSet<string> UnnamedElements =
    [
        "abbr", "b", "bdi", "bdo", "body", "caption", "cite", "code", "data", "dd", "del", "div", "em",
        "figcaption", "i", "ins", "kbd", "label", "legend", "mark", "p", "pre", "q", "rp", "rt", "s",
        "samp", "small", "span", "strong", "sub", "sup", "time", "u", "var",
    ];

    // ... and the roles that prohibit a name.
    private static readonly HashSet<string> UnnamedRoles =
    [
        "caption", "code", "deletion", "emphasis", "generic", "insertion", "mark", "none", "paragraph",
        "presentation", "strong", "subscript", "superscript", "suggestion",
    ];

    private static readonly IReadOnlyList<ChartPoint> Categories =
        [new(X: 0, Y: 10, Category: "A"), new(X: 1, Y: 20, Category: "B"), new(X: 2, Y: 5, Category: "C")];

    private static readonly IReadOnlyList<ChartPoint> TwoSeries =
    [
        new(X: 0, Y: 10, Category: "A", Series: "North"), new(X: 1, Y: 20, Category: "B", Series: "North"),
        new(X: 0, Y: 5, Category: "A", Series: "South"), new(X: 1, Y: 8, Category: "B", Series: "South"),
    ];

    private static readonly ChartTreeNode Tree = new("All", Children:
        [new("East", Children: [new("Boston", 3), new("Miami", 2)]), new("West", 4)]);

    private const string Square = """
        { "type": "FeatureCollection", "features": [
          { "type": "Feature", "id": "sq", "properties": { "name": "Square" },
            "geometry": { "type": "Polygon", "coordinates": [[[-100, 45], [-90, 45], [-90, 40], [-100, 40], [-100, 45]]] } } ] }
        """;

    public AriaNamingTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
        Services.AddScoped<ISchedulerInterop, NullSchedulerInterop>();
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
    }

    [Fact]
    public void Every_named_element_has_a_role_that_allows_a_name()
    {
        Check(Render<DxBarChart>(p => p.Add(c => c.Points, Categories).Add(c => c.OnPointSelected, _ => { })), "rect.dx-bar-rect");
        Check(Render<DxPieChart>(p => p.Add(c => c.Points, Categories).Add(c => c.OnPointSelected, _ => { })), "path.dx-pie-slice");
        Check(Render<DxScatterChart>(p => p.Add(c => c.Points, Categories).Add(c => c.OnPointSelected, _ => { })), "circle.dx-scatter-dot");
        Check(Render<DxBubbleChart>(p => p
            .Add(c => c.Points, [new ChartPoint(0, 0, Y2: 4), new ChartPoint(1, 2, Y2: 9)]).Add(c => c.OnPointSelected, _ => { })), "circle.dx-bubble-dot");
        Check(Render<DxFunnelChart>(p => p.Add(c => c.Points, Categories).Add(c => c.OnPointSelected, _ => { })), "polygon.dx-funnel-stage");
        Check(Render<DxWaterfallChart>(p => p.Add(c => c.Points, Categories).Add(c => c.OnPointSelected, _ => { })), "rect.dx-waterfall-rect");
        Check(Render<DxCandlestickChart>(p => p
            .Add(c => c.Points, [new ChartPoint(Category: "Mon", Y: 10, Y2: 22, Y3: 8, Y4: 20)]).Add(c => c.OnPointSelected, _ => { })), "g[id]");
        Check(Render<DxHeatmap>(p => p.Add(c => c.Points, TwoSeries).Add(c => c.OnPointSelected, _ => { })), "rect.dx-heatmap-cell");
        Check(Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, ["A", "B"]).Add(c => c.Points, TwoSeries).Add(c => c.OnPointSelected, _ => { })), "rect.dx-bar-rect");
        Check(Render<DxRadarChart>(p => p
            .Add(c => c.Axes, ["A", "B", "C"]).Add(c => c.Points, TwoSeries).Add(c => c.OnPointSelected, _ => { })), "circle.dx-radar-vertex");
        Check(Render<DxBulletChart>(p => p
            .Add(c => c.Points, [new BulletPoint("Revenue", Value: 80, Target: 90)]).Add(c => c.OnPointSelected, _ => { })), "g[id]");
        Check(Render<DxChordDiagram>(p => p
            .Add(c => c.Nodes, [new ChordNode("A"), new ChordNode("B")]).Add(c => c.Links, [new ChordLink(0, 1, 5)])
            .Add(c => c.OnNodeSelected, _ => { })), "path.dx-chord-arc");
        Check(Render<DxSankeyChart>(p => p
            .Add(c => c.Nodes, [new SankeyNode("a", "A"), new SankeyNode("b", "B")]).Add(c => c.Links, [new SankeyLink("a", "b", 5)])
            .Add(c => c.OnNodeSelected, _ => { })), "rect.dx-sankey-node");
        Check(Render<DxParallelCoordinates>(p => p
            .Add(c => c.Axes, ["X", "Y"]).Add(c => c.Rows, [new ParallelCoordinateRow("R1", [1, 2]), new ParallelCoordinateRow("R2", [2, 1])])
            .Add(c => c.OnRowSelected, _ => { })), "polyline.dx-parallel-line");
        Check(Render<DxSunburst>(p => p.Add(c => c.Root, Tree).Add(c => c.OnNodeSelected, _ => { })), "path.dx-sunburst-arc");
        Check(Render<DxTreemap>(p => p.Add(c => c.Root, Tree).Add(c => c.OnNodeSelected, _ => { })), "rect[role=button]");
        Check(Render<DxNetworkGraph>(p => p
            .Add(c => c.Nodes, [new GraphNode("a", "A"), new GraphNode("b", "B")]).Add(c => c.Edges, [new GraphEdge("a", "b")])
            .Add(c => c.OnNodeSelected, _ => { })), "circle.dx-network-node");
        Check(Render<DxLineChart>(p => p.Add(c => c.Points, TwoSeries).Add(c => c.Zoomable, true)), "svg[role]");
        Check(Render<DxAreaChart>(p => p.Add(c => c.Points, Categories).Add(c => c.Zoomable, true)), "svg[role]");
        Check(Render<DxComboChart>(p => p.Add(c => c.Points, TwoSeries).Add(c => c.LineSeries, ["South"]).Add(c => c.SecondaryAxis, true)), "[role=img]");
        Check(Render<DxWordCloud>(p => p.Add(c => c.Words, [new WordCloudEntry("alpha", 3)]).Add(c => c.OnWordSelected, _ => { })), "svg[role]");
        Check(Render<DxBoxPlot>(p => p.Add(c => c.Groups, [new BoxPlotGroup("G", [1, 2, 3, 4, 9])])), "svg[role]");
        Check(Render<DxHistogram>(p => p.Add(c => c.Values, [1, 2, 2, 3, 5])), "svg[role]");
        Check(Render<DxSparkline>(p => p.Add(c => c.Points, Categories)), "svg[role]");
        Check(Render<DxLinearGauge>(p => p.Add(c => c.Value, 40).Add(c => c.AriaLabel, "Disk").Add(c => c.Zones, [new GaugeZone(50, "#16a34a")])), "svg[role]");
        Check(Render<DxRadialGauge>(p => p.Add(c => c.Value, 40).Add(c => c.Label, "Load")), "svg[role]");
        Check(Render<DxMap>(p => p
            .Add(c => c.GeoJson, Square).Add(c => c.Values, new Dictionary<string, double> { ["sq"] = 3 })
            .Add(c => c.Points, [new MapPoint("Depot", 42, -95, 2)])), "path.dx-map-region, circle.dx-map-point");
        Check(Render<DxMap>(p => p.Add(c => c.GeoJson, Square).Add(c => c.Zoomable, true)), ".dx-map-zoom, .dx-map-zoom-symbol");
        Check(Render<DxTileMap>(p => p.Add(c => c.Values, new Dictionary<string, double> { ["AK"] = 630 })), "g.dx-map-tile");
        Check(Render<DxTileLayout>(p => p.Add(c => c.Tiles, [new TileItem("Sales", b => b.AddContent(0, "body"))])), ".dx-tile-header");
        Check(Render<DxChat>(p => p.Add(c => c.Busy, true)), ".dx-chat-typing");
        Check(Render<DxSplitButton>(p => p.Add(c => c.Text, "Save").Add(c => c.Items, [new MenuItem("Save as draft")])), ".dx-split-toggle");

        IRenderedComponent<DxScheduler> scheduler = Render<DxScheduler>(p => p.Add(c => c.WeekStart, new DateOnly(2026, 6, 15)));
        scheduler.Find(".dx-sched-body").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        Check(scheduler, ".dx-sched-cell-active");
    }

    // Every element matching mark carries a name (so the state that names the marks was reached),
    // and every named element in the component has a role that allows one.
    private static void Check<T>(IRenderedComponent<T> cut, string mark)
        where T : IComponent
    {
        IReadOnlyList<IElement> marks = cut.FindAll(mark);
        Assert.NotEmpty(marks);
        Assert.All(marks, e => Assert.True(Named(e), $"{typeof(T).Name}: {mark} has no name"));

        string[] refused = [.. cut.FindAll("[aria-label], [aria-labelledby]")
            .Where(e => Named(e) && !MayBeNamed(e))
            .Select(e => $"{typeof(T).Name}: <{e.LocalName} class=\"{e.GetAttribute("class")}\" role=\"{e.GetAttribute("role")}\">")];
        Assert.Empty(refused);
    }

    private static bool Named(IElement e) =>
        !string.IsNullOrWhiteSpace(e.GetAttribute("aria-label")) || !string.IsNullOrWhiteSpace(e.GetAttribute("aria-labelledby"));

    private static bool MayBeNamed(IElement e)
    {
        string role = (e.GetAttribute("role") ?? string.Empty).Trim().Split(' ')[0].ToLowerInvariant();
        if (role.Length > 0)
        {
            return !UnnamedRoles.Contains(role);
        }

        if (e.NamespaceUri == NamespaceNames.SvgUri)
        {
            return e.LocalName == "svg";
        }

        return !UnnamedElements.Contains(e.LocalName) && (e.LocalName is not ("a" or "area") || e.HasAttribute("href"));
    }
}
