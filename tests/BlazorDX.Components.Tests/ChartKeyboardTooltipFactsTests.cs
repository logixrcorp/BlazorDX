using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Geo;
using Bunit;
using Bunit.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DX-20, the owner's "Mirror what PowerBI does" (2026-12-05), as facts over every chart that takes a TooltipTemplate and the maps
/// (docs/adr/0022-chart-keyboard-tooltips.md). A chart is one tab stop whatever it has wired, its legend's buttons
/// aside; the arrow keys, Home and End make a mark active and show its tooltip; Ctrl+H shows or hides it; Escape
/// closes it and leaves the marks; a mark is a button only where selecting it does something, and Ctrl+Enter, Ctrl+Space and Ctrl+click
/// multi-select there; FieldNames name each field a mark's label shows; ShowTooltips false shows nothing but
/// keeps the tab stop; a mark keeps its SVG title while no rich tooltip stands in for it; and a chart in another
/// chart's tooltip, or on a page that is not interactive yet, is an image.
/// </summary>
public sealed class ChartKeyboardTooltipFactsTests : AsyncBunitContext
{
    private const string TabStops = "[tabindex]:not([tabindex^='-']), button:not([tabindex^='-']), summary, a[href], input, select, textarea";

    // A series legend sits beside the chart, not in it: its buttons hide or show a series, so each is a tab stop of its own.
    // So do a map's zoom bar and its data table's summary.
    private const string Legend = ":is(.dx-pie-legend, .dx-map-zoom, .dx-map-data)";

    // A mark is a named element inside the chart's focus target.
    private const string Marks = "[role=application] [aria-label]";

    // A chart's svg, or a map's: the pie's has a class of its own.
    private const string Svg = ":is(.dx-chart-svg, .dx-pie-svg, .dx-map-svg)";

    // A chart's focus target: its svg, or the combo chart's plot, which holds its axes beside its svg.
    private const string Chart = ":is(.dx-chart-svg, .dx-pie-svg, .dx-map-svg):not(.dx-combo-svg), .dx-combo-plot";

    // Every title but the three that are not a mark's: a Sankey flow, a chord ribbon and the sunburst's hub keep theirs beside a template.
    private const string MarkTitles = "title:not(.dx-sankey-link > title, .dx-chord-ribbon > title, .dx-sunburst-hub > title)";

    private static readonly IReadOnlyList<ChartPoint> Abc =
        [new(X: 0, Y: 10, Category: "A"), new(X: 1, Y: 20, Category: "B"), new(X: 2, Y: 5, Category: "C")];

    // Two series draw a legend (ChartSeries.RenderLegend).
    private static readonly IReadOnlyList<ChartPoint> TwoSeries =
    [
        new(X: 0, Y: 10, Category: "A", Series: "S1"), new(X: 0, Y: 20, Category: "A", Series: "S2"),
        new(X: 1, Y: 5, Category: "B", Series: "S1"), new(X: 1, Y: 15, Category: "B", Series: "S2"),
    ];

    // A line chart's points with no category: each is named by its X.
    private static readonly IReadOnlyList<ChartPoint> Xy = [.. Abc.Select(p => p with { Category = null })];

    // Candles: Y the open, Y2 the high, Y3 the low, Y4 the close.
    private static readonly IReadOnlyList<ChartPoint> Candles = [.. Abc.Select(p => p with { Y2 = p.Y + 2, Y3 = p.Y - 1, Y4 = p.Y + 1 })];

    private static readonly ChartTreeNode Tree = new("All", Children:
        [new("East", Children: [new("Boston", 3), new("Miami", 2)]), new("West", 4)]);

    private static readonly IReadOnlyList<BoxPlotGroup> Groups = [new("East", [1, 2, 3, 4, 5]), new("West", [2, 4])];

    private static readonly IReadOnlyList<SankeyNode> Stages = [new("a", "A"), new("b", "B"), new("c", "C")];

    private static readonly IReadOnlyList<SankeyLink> Flows = [new("a", "b", 10), new("a", "c", 5)];

    // Two regions, North above South.
    private static readonly IReadOnlyList<GeoFeature> Regions = [Square("N", "North", 45), Square("S", "South", 35)];

    // Every chart that takes a TooltipTemplate, and the maps: the chart, its selection callback's parameter (null for
    // none), and its data. A new chart adds a line here; a chart that draws a series legend only for two series or more
    // also takes a two-series case, so the legend rule is checked on it.
    private static readonly Dictionary<string, Case> Cases = new()
    {
        ["bar"] = new(typeof(DxBarChart), "OnPointSelected", ("Points", Abc)),
        ["bar, two series"] = new(typeof(DxBarChart), "OnPointSelected", ("Points", TwoSeries)),
        ["line"] = new(typeof(DxLineChart), null, ("Points", Abc)),
        ["line, zoomable"] = new(typeof(DxLineChart), null, ("Points", Abc), ("Zoomable", true)),
        ["line, by X"] = new(typeof(DxLineChart), null, ("Points", Xy)),
        ["line, two series"] = new(typeof(DxLineChart), null, ("Points", TwoSeries)),
        ["treemap"] = new(typeof(DxTreemap), "OnNodeSelected", ("Root", Tree)),
        ["pie"] = new(typeof(DxPieChart), "OnPointSelected", ("Points", Abc)),
        ["stacked bar"] = new(typeof(DxStackedBarChart), "OnPointSelected", ("Categories", (IReadOnlyList<string>)["A", "B"]), ("Points", TwoSeries)),
        ["funnel"] = new(typeof(DxFunnelChart), "OnPointSelected", ("Points", Abc)),
        ["waterfall"] = new(typeof(DxWaterfallChart), "OnPointSelected", ("Points", Abc)),
        ["candlestick"] = new(typeof(DxCandlestickChart), "OnPointSelected", ("Points", Candles)),
        ["scatter"] = new(typeof(DxScatterChart), "OnPointSelected", ("Points", Xy)),
        ["scatter, zoomable"] = new(typeof(DxScatterChart), "OnPointSelected", ("Points", Xy), ("Zoomable", true)),
        ["bubble"] = new(typeof(DxBubbleChart), "OnPointSelected", ("Points", Xy)),
        ["bubble, zoomable"] = new(typeof(DxBubbleChart), "OnPointSelected", ("Points", Xy), ("Zoomable", true)),
        ["heatmap"] = new(typeof(DxHeatmap), "OnPointSelected", ("Points", TwoSeries)),
        ["radar"] = new(typeof(DxRadarChart), "OnPointSelected", ("Axes", (IReadOnlyList<string>)["A", "B", "C"]), ("Points", TwoSeries)),
        ["bullet"] = new(typeof(DxBulletChart), "OnPointSelected", ("Points", (IReadOnlyList<BulletPoint>)[new("A", 10, 50), new("B", 20, 60)])),
        ["area"] = new(typeof(DxAreaChart), null, ("Points", Abc)),
        ["area, zoomable"] = new(typeof(DxAreaChart), null, ("Points", Abc), ("Zoomable", true)),
        ["area, two series"] = new(typeof(DxAreaChart), null, ("Points", TwoSeries)),
        ["combo"] = new(typeof(DxComboChart), null, ("Points", TwoSeries), ("LineSeries", (IReadOnlyList<string>)["S2"])),
        ["box plot"] = new(typeof(DxBoxPlot), null, ("Groups", Groups)),
        ["histogram"] = new(typeof(DxHistogram), null, ("Values", (IReadOnlyList<double>)[1, 2, 2, 3, 5]), ("Bins", 2)),
        ["sunburst"] = new(typeof(DxSunburst), "OnNodeSelected", ("Root", Tree)),
        ["sankey"] = new(typeof(DxSankeyChart), "OnNodeSelected", ("Nodes", Stages), ("Links", Flows)),
        ["chord"] = new(typeof(DxChordDiagram), "OnNodeSelected",
            ("Nodes", (IReadOnlyList<ChordNode>)[new("A"), new("B"), new("C")]), ("Links", (IReadOnlyList<ChordLink>)[new(0, 1, 10), new(1, 2, 5)])),
        ["network"] = new(typeof(DxNetworkGraph), "OnNodeSelected",
            ("Nodes", (IReadOnlyList<GraphNode>)[new("a", "A"), new("b", "B")]), ("Edges", (IReadOnlyList<GraphEdge>)[new("a", "b")])),
        ["parallel coordinates"] = new(typeof(DxParallelCoordinates), "OnRowSelected",
            ("Axes", (IReadOnlyList<string>)["X", "Y"]), ("Rows", (IReadOnlyList<ParallelCoordinateRow>)[new("R1", [1, 2]), new("R2", [2, 1])])),
        ["word cloud"] = new(typeof(DxWordCloud), "OnWordSelected", ("Words", (IReadOnlyList<WordCloudEntry>)[new("Alpha", 3), new("Beta", 2)])),
        ["map"] = new(typeof(DxMap), "OnSelected", ("Features", Regions)),
        ["map, zoomable"] = new(typeof(DxMap), "OnSelected", ("Features", Regions), ("Zoomable", true)),
        ["tile map"] = new(typeof(DxTileMap), "OnSelected"),
    };

    // A label one of each chart's marks shows under FieldNames' names (Region, Day, Product, Sales, a candle's High, Low
    // and Close, and a bullet row's Target and Max), every field named.
    private static readonly Dictionary<string, string> Named = new()
    {
        ["bar"] = "Region: A, Sales: 10",
        ["bar, two series"] = "Product: S1, Region: A, Sales: 10",
        ["line"] = "Region: A, Sales: 10",
        ["line, zoomable"] = "Region: A, Sales: 10",
        ["line, by X"] = "Day: 0, Sales: 10",
        ["line, two series"] = "Product: S1, Region: A, Sales: 10",
        ["treemap"] = "Region: East / Boston, Sales: 3",
        ["pie"] = "Region: A, Sales: 10 (28.6%)",   // the value, its share after it
        ["stacked bar"] = "Product: S1, Region: A, Sales: 10",
        ["funnel"] = "Region: A, Sales: 10",
        ["waterfall"] = "Region: A, Sales: +10 (running total 10)",
        ["candlestick"] = "Region: A, Sales: 10, High: 12, Low: 9, Close: 11",
        ["scatter"] = "Day: 0, Sales: 10",
        ["scatter, zoomable"] = "Day: 0, Sales: 10",
        ["bubble"] = "Day: 0, Sales: 10",
        ["bubble, zoomable"] = "Day: 0, Sales: 10",
        ["heatmap"] = "Product: S1, Region: A, Sales: 10",
        ["radar"] = "Product: S1, Region: A, Sales: 10",
        ["bullet"] = "Region: A, Target: 50, Max: 100, Sales: 10",
        ["area"] = "Region: A, Sales: 10",
        ["area, zoomable"] = "Region: A, Sales: 10",
        ["area, two series"] = "Product: S1, Region: A, Sales: 10",
        ["combo"] = "Product: S2, Region: A, Sales: 20",
        ["box plot"] = "Region: East, Sales: median 3, Q1 2, Q3 4, range 1–5",
        ["histogram"] = "Region: 1–3, Sales: 3",
        ["sunburst"] = "Region: East / Boston, Sales: 3",
        ["sankey"] = "Region: A, Sales: 15 (→ B: 10, → C: 5)",   // the larger of its inflow and outflow, then the flows that leave it
        ["chord"] = "Region: A, Sales: 10 (→ B: 10)",   // the sum of its flows, then the ones that leave it
        ["network"] = "Region: A",   // a network node's size shows no value: its name alone
        ["parallel coordinates"] = "Region: R1, X: 1, Y: 2",   // each value named by its axis
        ["word cloud"] = "Region: Alpha, Sales: 3",
        ["map"] = "Region: North, Sales: No data",
        ["map, zoomable"] = "Region: North, Sales: No data",
        ["tile map"] = "AK, Region: Alaska, Sales: No data",   // the text the tile shows first (WCAG 2.5.3)
    };

    public ChartKeyboardTooltipFactsTests()
    {
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
    }

    public static TheoryData<string> Charts => [.. Cases.Keys];

    // Each chart as drawn with nothing wired, and with its selection callback where it has one.
    public static TheoryData<string, bool> Wirings => WiringsWhere(_ => true);

    // The charts whose selection callback passes the app's own record, not an *EventArgs.
    public static TheoryData<string> RecordCharts => [.. Cases.Where(c => OwnRecord(c.Value)).Select(c => c.Key)];

    // The charts with an OnPointHovered.
    public static TheoryData<string> Hovering => [.. Cases.Where(c => c.Value.Type.GetProperty("OnPointHovered") is not null).Select(c => c.Key)];

    // The charts that zoom.
    public static TheoryData<string> Zoomables => [.. Cases.Where(c => c.Value.Data.Contains(("Zoomable", true))).Select(c => c.Key)];

    // The charts whose data can be emptied: the tile map draws its 51 states whatever it is given.
    public static TheoryData<string, bool> EmptiableWirings => WiringsWhere(c => c.Data.Length > 0);

    [Theory]
    [MemberData(nameof(Wirings))]
    public void A_chart_is_one_tab_stop_whatever_is_wired(string chart, bool selecting)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart, selecting);

        IElement stop = Assert.Single(Stops(cut));
        Assert.Equal("application", stop.GetAttribute("role"));
        Assert.Equal(cut.FindAll($"{Legend} :is(button, summary)").Count, cut.FindAll(TabStops).Count - 1);   // and each legend button
        // The keys the module cancels: the arrows, Home and End; Ctrl+H; Enter and Space only where they select, and
        // only once a mark is active for them to select, so Space on a chart just tabbed to scrolls the page.
        Assert.Equal("chart tip", stop.GetAttribute("data-dx-nav-keys"));
        Assert.Single(cut.FindAll("[data-dx-nav-keys]"));
        Assert.True(cut.FindAll(Marks).Count >= 2);
        Press(cut, "ArrowRight");
        Assert.Equal(selecting ? "chart select tip" : "chart tip", Target(cut).GetAttribute("data-dx-nav-keys"));
    }

    [Theory]
    [MemberData(nameof(Charts))]
    public void An_arrow_key_or_the_pointer_shows_a_marks_tooltip_and_Escape_closes_it(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart);
        Assert.Empty(cut.FindAll(".dx-chart-tip"));

        Press(cut, "ArrowRight");
        IElement active = Active(cut);
        Assert.Equal(cut.FindAll(Marks)[0].Id, active.Id);
        Assert.Matches(@"\b(dx-chart-mark-active|dx-map-active)\b", active.GetAttribute("class"));   // a map keeps its own ring
        Assert.Equal(active.GetAttribute("aria-label"), Tip(cut));

        Press(cut, "End");
        Assert.Equal(cut.FindAll(Marks)[^1].Id, Active(cut).Id);
        Assert.Equal(Active(cut).GetAttribute("aria-label"), Tip(cut));

        Press(cut, "Escape");
        Assert.Empty(cut.FindAll(".dx-chart-tip"));

        cut.FindAll(Marks)[1].MouseOver();
        Assert.Equal(cut.FindAll(Marks)[1].GetAttribute("aria-label"), Tip(cut));
    }

    // Power BI's Esc leaves the visual: the tooltip closes and no mark stays active, so the active descendant, the
    // active ring and Enter and Space go with it, as on a chart just tabbed to. Focus stays on the chart, and the next
    // arrow key or Ctrl+H comes back in at the first mark.
    [Theory]
    [MemberData(nameof(Wirings))]
    public void Escape_leaves_the_marks_and_gives_Enter_and_Space_back_to_the_page(string chart, bool selecting)
    {
        List<object?> selected = [];
        IRenderedComponent<ContainerFragment> cut = Draw(chart, selecting, selected.Add);

        Press(cut, "ArrowRight");
        Press(cut, "ArrowRight");
        Press(cut, "Escape");

        Assert.Null(Target(cut).GetAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll(".dx-chart-mark-active, .dx-map-active, .dx-chart-tip"));
        Assert.Equal("chart tip", Target(cut).GetAttribute("data-dx-nav-keys"));
        Press(cut, "Enter");
        Press(cut, " ");
        Assert.Empty(selected);

        Press(cut, "ArrowRight");
        Assert.Equal(cut.FindAll(Marks)[0].Id, Active(cut).Id);
        Press(cut, "Escape");
        Press(cut, "h", ctrl: true);
        Assert.Equal(cut.FindAll(Marks)[0].Id, Active(cut).Id);
        Assert.Equal(Active(cut).GetAttribute("aria-label"), Tip(cut));
    }

    [Theory]
    [MemberData(nameof(Charts))]
    public void Ctrl_H_shows_and_hides_the_active_marks_tooltip(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart);

        Press(cut, "h", ctrl: true);   // no mark is active yet: the first becomes it, as an arrow key does
        Assert.Equal(cut.FindAll(Marks)[0].Id, Active(cut).Id);
        Assert.Equal(Active(cut).GetAttribute("aria-label"), Tip(cut));

        Press(cut, "h", ctrl: true);
        Assert.Empty(cut.FindAll(".dx-chart-tip"));
        Assert.Equal(cut.FindAll(Marks)[0].Id, Active(cut).Id);

        Press(cut, "ArrowRight");   // the next mark, or on a tile map the nearest tile to the east
        Assert.NotEqual(cut.FindAll(Marks)[0].Id, Active(cut).Id);
        string next = Active(cut).GetAttribute("aria-label")!;
        Assert.Equal(next, Tip(cut));
        Press(cut, "H", ctrl: true);   // Caps Lock on
        Assert.Empty(cut.FindAll(".dx-chart-tip"));
        Press(cut, "h", ctrl: true);
        Assert.Equal(next, Tip(cut));

        Target(cut).KeyDown(new KeyboardEventArgs { Key = "H", CtrlKey = true, ShiftKey = true });   // the browser's, not ours
        Assert.Single(cut.FindAll(".dx-chart-tip"));
    }

    [Theory]
    [MemberData(nameof(Wirings))]
    public void A_mark_is_a_button_only_where_selecting_it_does_something(string chart, bool selecting)
    {
        // Each selection's MultiSelect; an app's own record has none: its chart's OnSelected says it (see the facts below).
        List<bool> selected = [];
        bool hasSelected = Cases[chart].Type.GetProperty("Selected") is not null;
        bool reports = !OwnRecord(Cases[chart]);
        IRenderedComponent<ContainerFragment> cut = Draw(
            chart, selecting, e => selected.Add(reports && (bool)e!.GetType().GetProperty("MultiSelect")!.GetValue(e)!), Selection(chart));

        Assert.All(cut.FindAll(Marks), m =>
        {
            Assert.Equal(selecting ? "button" : "img", m.GetAttribute("role"));
            Assert.Equal(selecting && hasSelected ? "false" : null, m.GetAttribute("aria-pressed"));
        });
        Assert.Empty(cut.FindAll(selecting ? "[role=img][aria-pressed]" : "[role=button]"));

        Press(cut, "Enter");   // no mark is active yet: there is nothing to select
        Press(cut, " ", ctrl: true);
        Assert.Empty(selected);
        Assert.Null(Target(cut).GetAttribute("aria-activedescendant"));

        Press(cut, "ArrowRight");
        Press(cut, "Enter");
        Press(cut, " ");
        Press(cut, "Enter", ctrl: true);   // Power BI's multi-select: the callback hears that Ctrl was held
        Press(cut, " ", ctrl: true);
        Assert.Equal(selecting ? new[] { false, false, reports, reports } : [], selected);
        if (selecting)
        {
            cut.FindAll(Marks)[0].Click(new MouseEventArgs { CtrlKey = true });
            cut.FindAll(Marks)[0].Click(new MouseEventArgs { MetaKey = true });   // Cmd+click on a Mac, where Ctrl+click is a right click
            cut.FindAll(Marks)[1].Click();
            Assert.Equal(new[] { false, false, reports, reports, reports, reports, false }, selected);
            Assert.Equal(cut.FindAll(Marks)[1].Id, Active(cut).Id);   // a click makes the mark the active one
        }
    }

    // A chart whose callback passes the app's own record (a node, row or word) passes it as the app listed it: an app's
    // data carries no UI state, so the record has no MultiSelect, and its equality, ToString and JSON are its own.
    [Theory]
    [MemberData(nameof(RecordCharts))]
    public void A_chart_that_passes_the_apps_own_record_passes_it_as_listed(string chart)
    {
        List<object?> passed = [];
        IRenderedComponent<ContainerFragment> cut = Draw(chart, selecting: true, passed.Add);

        cut.FindAll(Marks)[1].Click(new MouseEventArgs { CtrlKey = true });
        Press(cut, " ", ctrl: true);

        Assert.Equal(2, passed.Count);
        Type record = passed[0]!.GetType();
        Assert.Null(record.GetProperty("MultiSelect"));
        object[] listed = [.. Cases[chart].Data.Select(d => d.Value).OfType<System.Collections.IEnumerable>().SelectMany(l => l.Cast<object>()).Where(o => o.GetType() == record)];
        Assert.All(passed, p => Assert.Contains(p, listed));
    }

    // Power BI's multi-select on those charts: OnSelected, raised after the record callback, gives the same record and
    // whether Ctrl (Cmd on a click) was held, so a plain selection can replace and a Ctrl one add or take out. Wired
    // alone it makes the marks buttons too.
    [Theory]
    [MemberData(nameof(RecordCharts))]
    public void OnSelected_gives_the_apps_own_record_and_whether_Ctrl_was_held(string chart)
    {
        List<object?> passed = [];
        List<(object? Item, bool Multi)> chosen = [];
        Action<object?> raised = e => chosen.Add((e!.GetType().GetProperty("Item")!.GetValue(e), (bool)e.GetType().GetProperty("MultiSelect")!.GetValue(e)!));
        object onSelected = Activator.CreateInstance(Cases[chart].Type.GetProperty("OnSelected")!.PropertyType, null, raised)!;
        IRenderedComponent<ContainerFragment> cut = Draw(chart, selecting: true, passed.Add, more: [("OnSelected", onSelected)]);

        Press(cut, "ArrowRight");
        Press(cut, "Enter");
        Press(cut, " ", ctrl: true);
        Press(cut, "Enter", ctrl: true);
        cut.FindAll(Marks)[1].Click(new MouseEventArgs { MetaKey = true });
        cut.FindAll(Marks)[1].Click();

        Assert.Equal([false, true, true, true, false], chosen.Select(c => c.Multi));
        Assert.Equal(passed, chosen.Select(c => c.Item));

        IRenderedComponent<ContainerFragment> alone = Draw(chart, more: [("OnSelected", onSelected)]);
        Assert.All(alone.FindAll(Marks), m => Assert.Equal("button", m.GetAttribute("role")));
        Press(alone, "ArrowRight");
        Press(alone, " ", ctrl: true);
        Assert.True(chosen[^1].Multi);
    }

    [Theory]
    [MemberData(nameof(Charts))]
    public void With_ShowTooltips_false_nothing_shows_but_the_chart_stays_a_tab_stop_over_named_marks(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart, more: [("ShowTooltips", false)]);

        Assert.Empty(cut.FindAll("title"));
        IElement stop = Assert.Single(Stops(cut));
        Assert.Equal("chart", stop.GetAttribute("data-dx-nav-keys"));   // Ctrl+H stays the browser's

        Press(cut, "h", ctrl: true);   // before any arrow key: it makes no mark active either
        Assert.Null(Target(cut).GetAttribute("aria-activedescendant"));
        Press(cut, "ArrowRight");
        Press(cut, "h", ctrl: true);
        cut.FindAll(Marks)[1].MouseOver();
        Assert.Empty(cut.FindAll(".dx-chart-tip"));
        Assert.Equal(cut.FindAll(Marks)[0].Id, Active(cut).Id);
        Assert.All(cut.FindAll(Marks), m => Assert.False(string.IsNullOrEmpty(m.GetAttribute("aria-label"))));
        Assert.Empty(cut.FindAll("title"));
    }

    // Before hydration (or under static rendering) the browser's own tooltip is the only one, so every mark keeps
    // its title until a rich tooltip shows for it.
    [Theory]
    [MemberData(nameof(Charts))]
    public void A_mark_keeps_its_title_while_no_rich_tooltip_stands_in_for_it(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart);
        Assert.All(cut.FindAll(Marks), m => Assert.Equal(m.GetAttribute("aria-label"), m.QuerySelector("title")?.TextContent));

        cut.FindAll(Marks)[0].MouseOver();

        Assert.Null(cut.FindAll(Marks)[0].QuerySelector("title"));   // no second, native tooltip under the rich one
        Assert.All(cut.FindAll(Marks).Skip(1), m => Assert.NotNull(m.QuerySelector("title")));
        Press(cut, "Escape");
        Assert.NotNull(cut.FindAll(Marks)[0].QuerySelector("title"));
    }

    // On a statically rendered page, and before hydration, no key would do anything: the chart is an image whose marks
    // keep their titles, not a tab stop that takes the page's scroll keys and Ctrl+H and gives nothing back. With
    // ShowTooltips false it draws the same, without the titles.
    [Theory]
    [MemberData(nameof(Wirings))]
    public void Until_the_page_is_interactive_a_chart_is_an_image_with_titled_marks(string chart, bool selecting)
    {
        Rendering = new RendererInfo("Static", false);
        IRenderedComponent<ContainerFragment> cut = Render(b => Twins(b, chart, selecting));

        AssertImages(cut, string.Empty);
        Assert.Empty(Stops(cut));
    }

    // Power BI's report-page tooltip is not interactive and holds no tab stop: a chart drawn in one is an image,
    // even with its own callback wired, and its marks keep their titles unless ShowTooltips is false.
    [Theory]
    [MemberData(nameof(Charts))]
    public void In_another_charts_tooltip_a_chart_is_an_image(string chart)
    {
        RenderFragment<ChartPoint> inner = _ => b => Twins(b, chart, selecting: Cases[chart].Select is not null);
        IRenderedComponent<DxBarChart> host = Render<DxBarChart>(p => p.Add(c => c.Points, Abc).Add(c => c.TooltipTemplate, inner));

        host.Find("svg[role=application]").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        AssertImages(host, ".dx-chart-tip ");
        Assert.Empty(host.FindAll($".dx-chart-tip :is({TabStops})"));
        // The chart itself too: a zoomable one would take the wheel (and the page's scroll) and drags over the panel.
        Assert.DoesNotContain(host.FindAll(".dx-chart-tip :is(svg, svg *, .dx-combo-plot)"), e => e.Attributes.Any(a => a.Name.StartsWith("blazor:on", StringComparison.Ordinal)));
        Assert.Empty(host.FindAll(".dx-chart-tip :is(.dx-chart-zoomable, .dx-map-zoom)"));   // nor does a map zoom there
    }

    // A chart's docs that call it one tab stop also say when it is not one: until the page is interactive, and inside
    // another chart's tooltip, as the two facts above find for every chart here.
    [Fact]
    public void Docs_that_name_the_tab_stop_say_the_chart_is_an_image_until_the_page_is_interactive_and_in_a_tooltip()
    {
        XDocument docs = XDocument.Load(Path.ChangeExtension(typeof(DxBarChart).Assembly.Location, ".xml"));
        foreach (Type type in Cases.Values.Select(c => c.Type).Distinct())
        {
            XElement member = docs.Descendants("member").Single(m => (string?)m.Attribute("name") == $"T:{type.FullName}");
            string text = Regex.Replace(member.Value, @"\s+", " ");
            Assert.True(
                !text.Contains("one tab stop", StringComparison.OrdinalIgnoreCase)
                || (text.Contains("Until the page is interactive", StringComparison.Ordinal) && text.Contains("inside another chart's tooltip", StringComparison.Ordinal)),
                type.Name);
        }
    }

    // Power BI's default tooltip names each field it shows. With FieldNames a mark's label (its name, title and default
    // tooltip) gives each value after its field's name; a field the map leaves out shows its value alone, but a candle's price
    // keeps its word ("high 12").
    [Theory]
    [MemberData(nameof(Charts))]
    public void FieldNames_name_each_field_a_marks_label_shows(string chart)
    {
        using CultureScope scope = CultureScope.Invariant();
        bool candle = Cases[chart].Type == typeof(DxCandlestickChart);
        Dictionary<ChartField, string> names = new()
        {
            [ChartField.Category] = "Region", [ChartField.X] = "Day", [ChartField.Series] = "Product", [ChartField.Y] = "Sales",
            // A candle's other prices, or a bullet row's target and maximum.
            [ChartField.Y2] = candle ? "High" : "Target", [ChartField.Y3] = candle ? "Low" : "Max", [ChartField.Y4] = "Close",
        };
        IRenderedComponent<ContainerFragment> cut = Draw(chart, more: [("FieldNames", (IReadOnlyDictionary<ChartField, string>)names)]);
        bool measured = Cases[chart].Type != typeof(DxNetworkGraph);   // a network node's name alone has no measure
        // The names a chart's own data gives its values, whatever FieldNames holds: the parallel chart's axes.
        string[] own = [.. Cases[chart].Data.Where(d => d.Name == "Axes").SelectMany(d => (IReadOnlyList<string>)d.Value)];

        Assert.Contains(Named[chart], cut.FindAll(Marks).Select(m => m.GetAttribute("aria-label")));
        Assert.All(cut.FindAll(Marks), m =>
        {
            string[] parts = Fields(m);
            Assert.All(parts, part => Assert.Contains(NameOf(part), names.Values.Concat(own)));
            // The measure last: a candle's close, its prices in order; a parallel line's last axis.
            Assert.Equal(measured, own.Append(candle ? "Close" : "Sales").Contains(NameOf(parts[^1])));
            Assert.Equal(m.GetAttribute("aria-label"), m.QuerySelector("title")?.TextContent);
        });
        Press(cut, "ArrowRight");
        Assert.Equal(Active(cut).GetAttribute("aria-label"), Tip(cut));

        IRenderedComponent<ContainerFragment> some = Draw(chart, more: [("FieldNames", (IReadOnlyDictionary<ChartField, string>)new Dictionary<ChartField, string> { [ChartField.Y] = "Sales" })]);
        Assert.All(some.FindAll(Marks), m =>
        {
            string[] parts = Fields(m);
            Assert.Equal(measured, own.Append("Sales").Contains(NameOf(parts[^1])));
            Assert.All(measured ? parts[..^1] : parts, part => Assert.True(!part.Contains(": ", StringComparison.Ordinal) || own.Contains(NameOf(part)), part));
        });
        // A candle's price the map leaves out keeps its word: "12" alone would not say which price it is.
        if (candle)
        {
            Assert.Equal("A, Sales: 10, high 12, low 9, close 11", some.Find(Marks).GetAttribute("aria-label"));
        }

        static string NameOf(string part) => part.Split(": ")[0];
    }

    // A Sankey flow or a chord ribbon is not a mark, so the node it leaves lists it: the arrow keys reach every flow's
    // value, and so does the tooltip they open.
    [Theory]
    [InlineData("sankey", "A: 15 (→ B: 10, → C: 5)")]
    [InlineData("chord", "A: 10 (→ B: 10)")]
    public void The_arrow_keys_reach_every_flow_at_the_node_it_leaves(string chart, string first)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart);
        Press(cut, "ArrowRight");

        Assert.Equal(first, Active(cut).GetAttribute("aria-label"));
        Assert.Equal(first, Tip(cut));
        Assert.Equal(
            cut.FindAll(".dx-sankey-link, .dx-chord-ribbon").Count,
            cut.FindAll(Marks).Sum(m => m.GetAttribute("aria-label")!.Split("→ ").Length - 1));
    }

    // An app's own bUnit test sets no RendererInfo, and bUnit throws when a component reads it: the chart takes that for
    // the interactive page a bUnit page is, and renders as it did before it read RendererInfo.
    [Theory]
    [MemberData(nameof(Charts))]
    public async Task A_chart_renders_in_an_apps_own_bUnit_test_that_sets_no_renderer_info(string chart)
    {
        await using BunitContext app = new();
        app.Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
        app.Services.AddScoped<IGridCompute, ManagedGridCompute>();

        IRenderedComponent<ContainerFragment> cut = app.Render(b => Open(b, chart, selecting: false, _ => { }, []));

        cut.WaitForAssertion(() => Assert.True(cut.FindAll(Marks).Count >= 2));
        Assert.Equal("0", cut.Find("[role=application]").GetAttribute("tabindex"));
    }

    // A renderer that is not bUnit's and sets no RendererInfo leaves the base class's null, which RenderHandle turns
    // into an InvalidOperationException: the chart takes that for an interactive page too.
    [Theory]
    [MemberData(nameof(Charts))]
    public async Task A_chart_renders_under_a_renderer_that_leaves_RendererInfo_unset(string chart)
    {
        ServiceCollection services = new();
        services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
        services.AddScoped<IGridCompute, ManagedGridCompute>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using PlainRenderer renderer = new(provider);

        await renderer.RenderAsync(b => Open(b, chart, selecting: false, _ => { }, []));

        Assert.Empty(renderer.Errors);
        Assert.Contains("application", renderer.Roles);
    }

    // The template stands in for the mark's label and the browser's title, over the active or hovered mark's own data,
    // and the mark is described by it.
    [Theory]
    [MemberData(nameof(Charts))]
    public void A_TooltipTemplate_shows_over_the_marks_own_data(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart, more: [("TooltipTemplate", TemplateOf(chart))]);
        Assert.Empty(cut.FindAll(MarkTitles));

        Press(cut, "ArrowRight");
        TemplateShows(cut, Active(cut));
        Assert.Equal(cut.Find(".dx-chart-tip").Id, Active(cut).GetAttribute("aria-describedby"));

        Press(cut, "End");
        TemplateShows(cut, Active(cut));

        Press(cut, "Escape");
        cut.FindAll(Marks)[1].MouseOver();
        TemplateShows(cut, cut.FindAll(Marks)[1]);
        Assert.Empty(cut.FindAll(MarkTitles));
    }

    // OnPointHovered, where a chart has it: the pointer on a mark raises it with that mark's point and the point's index in
    // Points (a radar vertex's, as on main, is its place in drawing order, series by series), and the pointer leaving the
    // mark raises it with -1.
    [Theory]
    [MemberData(nameof(Hovering))]
    public void OnPointHovered_names_the_marks_point_and_minus_one_when_the_pointer_leaves(string chart)
    {
        List<(int Index, object? Point)> hovered = [];
        Case c = Cases[chart];
        Action<object?> raised = e => hovered.Add(((int)e!.GetType().GetProperty("Index")!.GetValue(e)!, e.GetType().GetProperty("Point")!.GetValue(e)));
        object callback = Activator.CreateInstance(c.Type.GetProperty("OnPointHovered")!.PropertyType, null, raised)!;
        IRenderedComponent<ContainerFragment> cut = Draw(chart, more: [("OnPointHovered", callback)]);
        System.Collections.IList points = (System.Collections.IList)c.Data.Single(d => d.Name == "Points").Value;

        Assert.All(cut.FindAll(Marks), (_, i) =>
        {
            IElement mark = cut.FindAll(Marks)[i];
            mark.MouseOver();
            (int index, object? point) = hovered[^1];
            if (c.Type == typeof(DxRadarChart))
            {
                Assert.Equal(i, index);
            }
            else
            {
                Assert.Equal(points[index], point);
            }

            Assert.All(Short(point).Split(", "), part => Assert.Contains(part, mark.GetAttribute("aria-label"), StringComparison.Ordinal));

            cut.FindAll(Marks)[i].MouseOut();
            Assert.Equal(-1, hovered[^1].Index);
        });
    }

    // A zoom leaves marks outside the view, and the arrow keys, Home and End still reach them: the chart pans so the mark
    // they make active is in view, with its ring and tooltip beside it, as a map does. So does Ctrl+H on the active mark
    // once a pan has left it outside, where its open tooltip hides: it shows the tooltip, rather than close one nobody sees.
    [Theory]
    [MemberData(nameof(Zoomables))]
    public void A_key_that_makes_a_mark_outside_a_zoomed_view_active_pans_to_it(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart);
        for (int i = 0; i < 4; i++)
        {
            Press(cut, "+");   // about the middle, so the first and last marks leave the view
        }

        Assert.False(InView(cut, cut.FindAll(Marks)[0]));
        Assert.False(InView(cut, cut.FindAll(Marks)[^1]));

        Press(cut, "ArrowRight");
        Assert.True(InView(cut, Active(cut)));
        Press(cut, "End");
        Assert.True(InView(cut, Active(cut)));

        for (string? before = null; before != Target(cut).GetAttribute("viewBox");)
        {
            before = Target(cut).GetAttribute("viewBox");
            Target(cut).KeyDown(new KeyboardEventArgs { Key = "ArrowLeft", ShiftKey = true });   // pan to the start
        }

        Assert.False(InView(cut, Active(cut)));
        Press(cut, "h", ctrl: true);
        Assert.True(InView(cut, Active(cut)));
        Assert.Equal(Active(cut).GetAttribute("aria-label"), Tip(cut));
    }

    // Only a key that moves the active mark pans back to it. A browser sends a bare Shift or Control keydown before every
    // Shift+arrow pan and Ctrl+arrow zoom, so panning back on those undid each keyboard pan; Tab moves no mark either.
    [Theory]
    [MemberData(nameof(Zoomables))]
    public void A_key_that_moves_no_mark_leaves_a_panned_view_where_it_is(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart);
        for (int i = 0; i < 4; i++)
        {
            Press(cut, "+");
        }

        Press(cut, "ArrowRight");
        string? revealed = Target(cut).GetAttribute("viewBox");
        for (int i = 0; i < 3; i++)
        {
            Target(cut).KeyDown(new KeyboardEventArgs { Key = "ArrowRight", ShiftKey = true });   // far enough to leave a bubble's active dot outside
        }

        string? panned = Target(cut).GetAttribute("viewBox");
        Assert.NotEqual(revealed, panned);

        Target(cut).KeyDown(new KeyboardEventArgs { Key = "Shift", ShiftKey = true });
        Target(cut).KeyDown(new KeyboardEventArgs { Key = "Control", CtrlKey = true });
        Target(cut).KeyDown(new KeyboardEventArgs { Key = "Tab" });

        Assert.Equal(panned, Target(cut).GetAttribute("viewBox"));
    }

    // Whether a mark's own point (a line's start, a circle's centre, a path's first corner) lies inside the svg's viewBox.
    private static bool InView(IRenderedComponent<ContainerFragment> cut, IElement mark)
    {
        double[] box = [.. Target(cut).GetAttribute("viewBox")!.Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture))];
        double[] at = [.. new[] { "x1", "y1", "cx", "cy", "d" }.Select(mark.GetAttribute).OfType<string>()
            .SelectMany(v => Regex.Matches(v, @"-?\d+(\.\d+)?").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture))).Take(2)];
        return at[0] >= box[0] && at[0] <= box[0] + box[2] && at[1] >= box[1] && at[1] <= box[1] + box[3];
    }

    // A chart with no marks (no data, or every series hidden) uses none of the keys, so it cancels none: the arrows,
    // Home, End, Enter, Space and Ctrl+H stay the page's and the browser's. A zoom's own keys are the exception.
    [Theory]
    [MemberData(nameof(EmptiableWirings))]
    public void A_chart_with_no_marks_cancels_no_key_but_its_zooms(string chart, bool selecting)
    {
        Case c = Cases[chart];
        (string Name, object Value)[] none = [.. c.Data.Select(d => (d.Name, Empty(c.Type.GetProperty(d.Name)!.PropertyType, d.Value)))];
        IRenderedComponent<ContainerFragment> cut = Render(b => Open(b, chart, selecting, _ => { }, none));

        IElement stop = Assert.Single(Stops(cut));
        Assert.Empty(cut.FindAll(Marks));
        Assert.Equal(c.Data.Contains(("Zoomable", true)) ? "chart" : null, stop.GetAttribute("data-dx-nav-keys"));
    }

    // Blazor diffs an element's attributes by a merge join that takes their numbers to rise in the order they are
    // written. One written after a higher number leaves the page when an attribute between them goes: Escape's active
    // descendant took the svg's aria-label with it, and on a zoomable map the wheel's preventDefault, so the wheel
    // scrolled the page as well. bUnit draws its markup from the render tree, not from the diff, so only this shows it.
    [Theory]
    [MemberData(nameof(Wirings))]
    public void Each_elements_attributes_are_numbered_in_the_order_they_are_written(string chart, bool selecting)
    {
        IRenderedComponent<ContainerFragment> cut = Draw(chart, selecting);
        AttributesRise(cut.ComponentId);

        Press(cut, "ArrowRight");   // the active descendant, focus and blur
        AttributesRise(cut.ComponentId);

        cut = Draw(chart, selecting, more: [("TooltipTemplate", TemplateOf(chart))]);
        Press(cut, "ArrowRight");   // a template's aria-describedby on the active mark, beside its click
        AttributesRise(cut.ComponentId);
    }

#pragma warning disable BL0006 // the render tree itself, which the diff reads
    // Every element's attributes in a component and the components it renders. Equal numbers are fine: the diff takes
    // those by name (AddMultipleAttributes writes several under one).
    private void AttributesRise(int componentId)
    {
        ArrayRange<RenderTreeFrame> frames = (ArrayRange<RenderTreeFrame>)typeof(Renderer)
            .GetMethod("GetCurrentRenderTreeFrames", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Renderer, [componentId])!;
        (string? element, int last) = (null, 0);
        foreach (RenderTreeFrame f in frames.Array.Take(frames.Count))
        {
            if (f.FrameType == RenderTreeFrameType.Attribute && element is not null)
            {
                Assert.True(f.Sequence >= last, $"<{element}>'s {f.AttributeName} ({f.Sequence}) is written after {last}");
                last = f.Sequence;
                continue;
            }

            (element, last) = (f.FrameType == RenderTreeFrameType.Element ? f.ElementName : null, int.MinValue);
            if (f.FrameType == RenderTreeFrameType.Component)
            {
                AttributesRise(f.ComponentId);
            }
        }
    }
#pragma warning restore BL0006

    private IRenderedComponent<ContainerFragment> Draw(
        string chart, bool selecting = false, Action<object?>? selected = null, (string Name, object Value)[]? more = null)
    {
        IRenderedComponent<ContainerFragment> cut = Render(b => Open(b, chart, selecting, selected ?? (_ => { }), more ?? []));
        cut.WaitForAssertion(() => Assert.True(cut.FindAll(Marks).Count >= 2));   // a line chart draws after its downsample
        return cut;
    }

    private static void Open(RenderTreeBuilder b, string chart, bool selecting, Action<object?> selected, (string Name, object Value)[] more)
    {
        Case c = Cases[chart];
        b.OpenComponent(0, c.Type);
        foreach ((string name, object value) in c.Data.Concat(more))
        {
            b.AddComponentParameter(1, name, value);
        }

        if (selecting)
        {
            // An EventCallback<TArgs> of the chart's own argument type, raising selected with the arguments.
            b.AddComponentParameter(2, c.Select!, Activator.CreateInstance(c.Type.GetProperty(c.Select!)!.PropertyType, null, selected)!);
        }

        b.CloseComponent();
    }

    // The chart twice: ".dx-on" as it is, ".dx-off" with ShowTooltips false; with its Selected set where it has one.
    private static void Twins(RenderTreeBuilder b, string chart, bool selecting)
    {
        foreach ((string css, bool show) in new[] { ("dx-on", true), ("dx-off", false) })
        {
            b.OpenElement(3, "div");
            b.AddAttribute(4, "class", css);
            Open(b, chart, selecting, _ => { }, [.. Selection(chart), ("ShowTooltips", show)]);
            b.CloseElement();
        }
    }

    // Both twins under scope are images and nothing more (a legend beside one keeps its buttons); the ".dx-on" one
    // titles its marks, the ".dx-off" one draws the same without them.
    private static void AssertImages<T>(IRenderedComponent<T> cut, string scope)
        where T : IComponent
    {
        string twins = $"{scope}:is(.dx-on, .dx-off)";
        cut.WaitForAssertion(() => Assert.True(cut.FindAll($"{scope}.dx-on {Svg} title").Count >= 2));
        string charts = string.Join(", ", Chart.Split(", ").Select(c => $"{twins} {c}"));
        Assert.Equal(2, cut.FindAll(charts).Count);
        Assert.All(cut.FindAll(charts), svg =>
        {
            Assert.Equal("img", svg.GetAttribute("role"));
            Assert.Null(svg.GetAttribute("blazor:onkeydown"));
        });
        Assert.Empty(cut.FindAll(
            $"{twins} :is([role=application], [aria-activedescendant], [data-dx-nav-keys]), {twins} {Svg} :is([role=button], [aria-pressed])"));
        Assert.Empty(cut.FindAll($"{scope}.dx-off {Svg} title"));
        Assert.Equal(
            cut.FindAll($"{scope}.dx-on {Svg} *").Count - cut.FindAll($"{scope}.dx-on {Svg} title").Count,
            cut.FindAll($"{scope}.dx-off {Svg} *").Count);
    }

    // The chart's Selected, where it has one: its marks would carry aria-pressed wherever they are buttons.
    private static (string Name, object Value)[] Selection(string chart) =>
        Cases[chart].Type.GetProperty("Selected") is null ? [] : [("Selected", (IReadOnlySet<string>)new HashSet<string>())];

    // Template<T>() over the chart's own mark type.
    private static object TemplateOf(string chart) =>
        typeof(ChartKeyboardTooltipFactsTests).GetMethod(nameof(Template), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(Cases[chart].Type.GetProperty("TooltipTemplate")!.PropertyType.GetGenericArguments()[0]).Invoke(null, null)!;

    // The template names its mark by data the mark's own label holds, so a tooltip over another mark's data shows.
    // A chart with a mark type of its own adds a line here. Each part is checked on its own: a heatmap cell reads
    // "S1 / A: 10", where a bar reads "S1, A: 10".
    private static RenderFragment<T> Template<T>() => v => b => b.AddContent(0, "template: " + Short(v));

    // A mark's data, by what its label holds.
    private static string Short(object? v) => v switch
    {
        ChartPoint p => p.Series is null ? p.Category ?? $"{p.X}" : $"{p.Series}, {p.Category}",
        ChartTreeNodeEventArgs n => n.Node.Label,
        BulletPoint r => r.Label,
        BoxPlotGroup g => g.Label,
        SankeyNode n => n.Label,
        ChordNode n => n.Label,
        GraphNode n => n.Label,
        ParallelCoordinateRow r => r.Label,
        WordCloudEntry w => w.Text,
        MapSelectionEventArgs m => m.Name,
        _ => throw new NotSupportedException($"no template label for {v?.GetType()}"),
    };

    private static void TemplateShows(IRenderedComponent<ContainerFragment> cut, IElement mark)
    {
        string tip = Tip(cut);
        Assert.StartsWith("template: ", tip, StringComparison.Ordinal);
        string name = tip["template: ".Length..];
        Assert.NotEmpty(name);
        Assert.All(name.Split(", "), part => Assert.Contains(part, mark.GetAttribute("aria-label"), StringComparison.Ordinal));
    }

    // A mark's label's fields, split at ", ", after the text the mark shows where its name starts with it (a tile's
    // "AK", WCAG 2.5.3). From the measure on, a part with no name of its own is one more value of the field before
    // it: a box's "Sales: median 3, Q1 2, Q3 4, range 1–5" names one field, and so does a candle's
    // "Sales: 10, high 12, low 9, close 11" with only Y named, where with every price named each is a field. A Sankey
    // node's or chord arc's flows ("(→ B: 10)") keep their own wording and are left out.
    private static string[] Fields(IElement mark)
    {
        string shown = string.Concat(mark.ChildNodes.Where(n => n is not IElement { LocalName: "title" }).Select(n => n.TextContent));
        string label = mark.GetAttribute("aria-label")!;
        List<string> fields = [];
        bool measure = false;
        foreach (string part in label[..(label.IndexOf(" (→ ", StringComparison.Ordinal) is int flows and >= 0 ? flows : label.Length)].Split(", ").SkipWhile(part => part == shown))
        {
            if (measure && !part.Contains(": ", StringComparison.Ordinal))
            {
                fields[^1] += ", " + part;
                continue;
            }

            measure |= part.StartsWith("Sales: ", StringComparison.Ordinal);
            fields.Add(part);
        }

        return [.. fields];
    }

    // The same parameter with nothing in it: an empty list, or a tree with no children.
    private static object Empty(Type type, object value) => value switch
    {
        ChartTreeNode => new ChartTreeNode("All"),
        System.Collections.IEnumerable and not string => Array.CreateInstance(type.GetGenericArguments()[0], 0),
        _ => value,
    };

    private static TheoryData<string, bool> WiringsWhere(Func<Case, bool> keep)
    {
        TheoryData<string, bool> data = [];
        foreach ((string chart, Case c) in Cases.Where(c => keep(c.Value)))
        {
            data.Add(chart, false);
            if (c.Select is not null)
            {
                data.Add(chart, true);
            }
        }

        return data;
    }

    private static GeoFeature Square(string id, string name, double south) =>
        new(id, name, [[new(-100, south), new(-98, south), new(-98, south + 2), new(-100, south + 2), new(-100, south)]]);

    // The tab stops that are not a legend's.
    private static IEnumerable<IElement> Stops(IRenderedComponent<ContainerFragment> cut) =>
        cut.FindAll(TabStops).Where(e => e.Closest(Legend) is null);

    private static IElement Target(IRenderedComponent<ContainerFragment> cut) => cut.Find("[role=application][tabindex='0']");

    private static void Press(IRenderedComponent<ContainerFragment> cut, string key, bool ctrl = false) =>
        Target(cut).KeyDown(new KeyboardEventArgs { Key = key, CtrlKey = ctrl });

    private static IElement Active(IRenderedComponent<ContainerFragment> cut) =>
        cut.Find($"#{Target(cut).GetAttribute("aria-activedescendant")}");

    private static string Tip(IRenderedComponent<ContainerFragment> cut) => cut.Find(".dx-chart-tip[role=tooltip]").TextContent;

    private sealed record Case(Type Type, string? Select, params (string Name, object Value)[] Data);

    // Whether the chart's selection callback passes the app's own record: its argument is not an *EventArgs.
    private static bool OwnRecord(Case c) =>
        c.Select is { } select && !c.Type.GetProperty(select)!.PropertyType.GetGenericArguments()[0].Name.EndsWith("EventArgs", StringComparison.Ordinal);

#pragma warning disable BL0006 // a Renderer of its own, as a host that is not bUnit has one
    // Like the base class, it sets no RendererInfo. It keeps what a render throws and the roles it writes.
    private sealed class PlainRenderer(IServiceProvider services) : Renderer(services, NullLoggerFactory.Instance)
    {
        public List<Exception> Errors { get; } = [];

        public List<string?> Roles { get; } = [];

        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        public Task RenderAsync(RenderFragment content) =>
            Dispatcher.InvokeAsync(() => RenderRootComponentAsync(AssignRootComponentId(new Host { Content = content })));

        protected override void HandleException(Exception exception) => Errors.Add(exception);

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch)
        {
            for (int i = 0; i < renderBatch.ReferenceFrames.Count; i++)
            {
                RenderTreeFrame frame = renderBatch.ReferenceFrames.Array[i];
                if (frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == "role")
                {
                    Roles.Add(frame.AttributeValue as string);
                }
            }

            return Task.CompletedTask;
        }
    }
#pragma warning restore BL0006

    private sealed class Host : ComponentBase
    {
        public RenderFragment? Content { get; init; }

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Content);
    }
}
