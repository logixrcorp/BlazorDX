using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Charts;
using Bunit;
using Bunit.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DX-20: every discrete-mark chart shows a tooltip for the mark the pointer is on or a key made
/// active: its <c>TooltipTemplate</c> over the point, else the mark's label. It stays while the
/// pointer is on it and closes on Escape, on blur, and a moment after the pointer has gone.
/// </summary>
public sealed class ChartTooltipTests : AsyncBunitContext
{
    private static readonly IReadOnlyList<ChartPoint> Abc =
        [new(X: 0, Y: 10, Category: "A"), new(X: 1, Y: 20, Category: "B"), new(X: 2, Y: 5, Category: "C")];

    private static readonly IReadOnlyList<ChartPoint> TwoSeries =
    [
        new(X: 0, Y: 10, Category: "A", Series: "North"), new(X: 1, Y: 20, Category: "B", Series: "North"),
        new(X: 0, Y: 5, Category: "A", Series: "South"), new(X: 1, Y: 8, Category: "B", Series: "South"),
    ];

    private static readonly RenderFragment<ChartPoint> Template = p => b =>
    {
        b.OpenElement(0, "b");
        b.AddContent(1, $"{p.Category}={p.Y}");
        b.CloseElement();
    };

    // A chart with only a template (no callback), and what the template shows for its first mark.
    private static readonly Dictionary<string, (Type Type, Dictionary<string, object> Parameters, string First)> Cases = new()
    {
        ["bar"] = (typeof(DxBarChart), new() { ["Points"] = Abc }, "A=10"),
        ["stacked bar"] = (typeof(DxStackedBarChart), new() { ["Categories"] = (IReadOnlyList<string>)["A", "B"], ["Points"] = TwoSeries }, "A=10"),
        ["pie"] = (typeof(DxPieChart), new() { ["Points"] = Abc }, "A=10"),
        ["scatter"] = (typeof(DxScatterChart), new() { ["Points"] = Abc }, "A=10"),
        ["bubble"] = (typeof(DxBubbleChart), new() { ["Points"] = Abc }, "A=10"),
        ["funnel"] = (typeof(DxFunnelChart), new() { ["Points"] = Abc }, "A=10"),
        ["waterfall"] = (typeof(DxWaterfallChart), new() { ["Points"] = Abc }, "A=10"),
        ["candlestick"] = (typeof(DxCandlestickChart), new()
        {
            ["Points"] = (IReadOnlyList<ChartPoint>)[.. Abc.Select(p => p with { Y2 = p.Y + 4, Y3 = p.Y - 4, Y4 = p.Y + 1 })],
        }, "A=10"),
        ["heatmap"] = (typeof(DxHeatmap), new() { ["Points"] = TwoSeries }, "A=10"),
        ["radar"] = (typeof(DxRadarChart), new()
        {
            ["Axes"] = (IReadOnlyList<string>)["X", "Y", "Z"],
            ["Points"] = (IReadOnlyList<ChartPoint>)[new(Y: 10, Category: "X", Series: "S"), new(Y: 4, Category: "Y", Series: "S"), new(Y: 7, Category: "Z", Series: "S")],
        }, "X=10"),
    };

    public ChartTooltipTests()
    {
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();   // scatter, bubble, line, area
        Services.AddScoped<IGridCompute, ManagedGridCompute>();   // line, area, histogram, box plot
    }

    public static TheoryData<string> Charts => [.. Cases.Keys];

    private IRenderedComponent<ContainerFragment> RenderChart(string chart) =>
        Render(b =>
        {
            b.OpenComponent(0, Cases[chart].Type);
            foreach ((string name, object value) in Cases[chart].Parameters)
            {
                b.AddComponentParameter(1, name, value);
            }

            b.AddComponentParameter(2, "TooltipTemplate", Template);
            b.CloseComponent();
        });

    private static IElement Svg(IRenderedComponent<ContainerFragment> cut) => cut.Find("svg[role=application]");

    [Theory]
    [MemberData(nameof(Charts))]
    public void A_template_makes_the_chart_keyboard_operable_and_shows_the_active_marks_point(string chart)
    {
        IRenderedComponent<ContainerFragment> cut = RenderChart(chart);
        Assert.Empty(cut.FindAll(".dx-chart-tip"));
        Assert.Empty(cut.FindAll("[role=button] > title"));   // the rich tooltip stands in for the browser's

        Svg(cut).KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        IElement tip = cut.Find(".dx-chart-tip[role=tooltip]");
        Assert.Equal(Cases[chart].First, tip.TextContent);
        IElement active = cut.Find($"#{Svg(cut).GetAttribute("aria-activedescendant")}");
        Assert.Equal(tip.Id, active.GetAttribute("aria-describedby"));   // read as the mark's description
        Assert.Null(tip.GetAttribute("tabindex"));

        Svg(cut).KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll(".dx-chart-tip"));
        Assert.Empty(cut.FindAll("[aria-describedby]"));
    }

    [Fact]
    public void Without_a_template_an_interactive_chart_shows_the_marks_label_once()
    {
        IRenderedComponent<DxBarChart> cut = Render<DxBarChart>(p => p.Add(c => c.Points, Abc).Add(c => c.OnPointSelected, _ => { }));
        Assert.Equal(3, cut.FindAll("rect > title").Count);   // unchanged until a mark is hovered

        cut.FindAll("rect.dx-bar-rect")[1].MouseOver();

        Assert.Equal("B: 20", cut.Find(".dx-chart-tip").TextContent);
        IElement hovered = cut.FindAll("rect.dx-bar-rect")[1];
        Assert.Empty(hovered.QuerySelectorAll("title"));   // no second, native tooltip under the rich one
        Assert.Null(hovered.GetAttribute("aria-describedby"));   // its name already says it
        Assert.Equal(2, cut.FindAll("rect > title").Count);
    }

    [Fact]
    public void A_template_can_hold_a_chart()
    {
        RenderFragment<ChartPoint> mini = p => b =>
        {
            b.OpenComponent<DxBarChart>(0);
            b.AddComponentParameter(1, nameof(DxBarChart.Points), (IReadOnlyList<ChartPoint>)[new(Category: "Q1", Y: p.Y), new(Category: "Q2", Y: p.Y * 2)]);
            b.AddComponentParameter(2, nameof(DxBarChart.Width), 160);
            b.CloseComponent();
        };
        IRenderedComponent<DxBarChart> cut = Render<DxBarChart>(p => p.Add(c => c.Points, Abc).Add(c => c.TooltipTemplate, mini));

        cut.FindAll("rect.dx-bar-rect")[0].MouseOver();

        Assert.Equal("Bar chart with 2 categories", cut.Find(".dx-chart-tip svg[role=img]").GetAttribute("aria-label"));
    }

    // The panel never takes focus: a line, area, combo, box plot or histogram chart (otherwise always a
    // tab stop) draws as an image there, and a legend's buttons take the pointer but are no tab stop,
    // or Tab from the chart lands in the panel and the chart's blur removes it, dropping focus to <body>.
    [Fact]
    public void A_chart_in_a_template_holds_no_tab_stop()
    {
        IReadOnlyList<ChartPoint> trend = [new(X: 0, Y: 2, Series: "A"), new(X: 1, Y: 3, Series: "A"), new(X: 0, Y: 1, Series: "B"), new(X: 1, Y: 4, Series: "B")];
        RenderFragment<ChartPoint> mini = p => b =>
        {
            b.OpenComponent<DxLineChart>(0);
            b.AddComponentParameter(1, nameof(DxLineChart.Points), (IReadOnlyList<ChartPoint>)[new(X: 0, Y: p.Y), new(X: 1, Y: p.Y * 2)]);
            b.CloseComponent();
            b.OpenComponent<DxLineChart>(2);
            b.AddComponentParameter(3, nameof(DxLineChart.Points), trend);
            b.CloseComponent();
            b.OpenComponent<DxAreaChart>(4);
            b.AddComponentParameter(5, nameof(DxAreaChart.Points), trend);
            b.CloseComponent();
            b.OpenComponent<DxComboChart>(6);
            b.AddComponentParameter(7, nameof(DxComboChart.Points), TwoSeries);
            b.AddComponentParameter(8, nameof(DxComboChart.LineSeries), (IReadOnlyList<string>)["South"]);
            b.CloseComponent();
            b.OpenComponent<DxHistogram>(9);
            b.AddComponentParameter(10, nameof(DxHistogram.Values), (IReadOnlyList<double>)[1, 2, 2, 3]);
            b.CloseComponent();
            b.OpenComponent<DxBoxPlot>(11);
            b.AddComponentParameter(12, nameof(DxBoxPlot.Groups), (IReadOnlyList<BoxPlotGroup>)[new("G", [1, 2, 3, 4])]);
            b.CloseComponent();
            b.OpenComponent<DxPieChart>(13);
            b.AddComponentParameter(14, nameof(DxPieChart.Points), Abc);
            b.CloseComponent();
            b.OpenComponent<DxBarChart>(15);
            b.AddComponentParameter(16, nameof(DxBarChart.Points), TwoSeries);
            b.CloseComponent();
            b.OpenComponent<DxStackedBarChart>(17);
            b.AddComponentParameter(18, nameof(DxStackedBarChart.Categories), (IReadOnlyList<string>)["A", "B"]);
            b.AddComponentParameter(19, nameof(DxStackedBarChart.Points), TwoSeries);
            b.CloseComponent();
        };
        IRenderedComponent<DxBarChart> cut = Render<DxBarChart>(p => p.Add(c => c.Points, Abc).Add(c => c.TooltipTemplate, mini));

        cut.Find("svg[role=application]").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        cut.WaitForAssertion(() => Assert.Equal(9, cut.FindAll(".dx-chart-tip :is(svg, .dx-combo-plot)[role=img]").Count));
        Assert.Empty(cut.FindAll(".dx-chart-tip [role=application], .dx-chart-tip [tabindex='0'], .dx-chart-tip [aria-activedescendant]"));
        Assert.NotEmpty(cut.FindAll(".dx-chart-tip button"));
        Assert.All(cut.FindAll(".dx-chart-tip button"), b => Assert.Equal("-1", b.GetAttribute("tabindex")));

        IRenderedComponent<DxLineChart> alone = Render<DxLineChart>(p => p.Add(c => c.Points, trend));   // outside a tooltip, as before
        Assert.Equal("0", alone.Find("svg[role=application]").GetAttribute("tabindex"));
        Assert.All(alone.FindAll("button"), b => Assert.Null(b.GetAttribute("tabindex")));
    }

    [Fact]
    public async Task The_pointer_can_move_onto_the_tooltip_and_it_closes_once_the_pointer_has_left_both()
    {
        IRenderedComponent<DxBarChart> cut = Render<DxBarChart>(p => p.Add(c => c.Points, Abc).Add(c => c.TooltipTemplate, Template));

        cut.FindAll("rect.dx-bar-rect")[0].MouseOver();
        cut.FindAll("rect.dx-bar-rect")[0].MouseOut();
        Assert.Single(cut.FindAll(".dx-chart-tip"));   // a moment to reach it
        cut.Find(".dx-chart-tip").MouseEnter();
        await Task.Delay(600);
        Assert.Equal("A=10", cut.Find(".dx-chart-tip").TextContent);   // kept while the pointer is on it

        cut.Find(".dx-chart-tip").MouseLeave();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".dx-chart-tip")), TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void The_tooltip_moves_to_another_mark_once_the_pointer_rests_on_it()
    {
        IRenderedComponent<DxBarChart> cut = Render<DxBarChart>(p => p.Add(c => c.Points, Abc).Add(c => c.TooltipTemplate, Template));

        cut.FindAll("rect.dx-bar-rect")[0].MouseOver();
        cut.FindAll("rect.dx-bar-rect")[0].MouseOut();
        cut.FindAll("rect.dx-bar-rect")[2].MouseOver();

        Assert.Equal("A=10", cut.Find(".dx-chart-tip").TextContent);   // the pointer may only be crossing it
        cut.WaitForAssertion(() => Assert.Equal("C=5", cut.Find(".dx-chart-tip").TextContent), TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task A_mark_the_pointer_crosses_on_its_way_to_the_tooltip_does_not_take_it()
    {
        IRenderedComponent<DxBarChart> cut = Render<DxBarChart>(p => p.Add(c => c.Points, Abc).Add(c => c.TooltipTemplate, Template));

        cut.FindAll("rect.dx-bar-rect")[1].MouseOver();
        cut.FindAll("rect.dx-bar-rect")[1].MouseOut();
        cut.FindAll("rect.dx-bar-rect")[0].MouseOver();   // a neighbour under the gap to the panel (WCAG 1.4.13)
        cut.FindAll("rect.dx-bar-rect")[0].MouseOut();
        cut.Find(".dx-chart-tip").MouseEnter();
        await Task.Delay(600);

        Assert.Equal("B=20", cut.Find(".dx-chart-tip").TextContent);
    }

    [Fact]
    public void Blur_closes_a_keyboard_tooltip_and_focus_brings_it_back()
    {
        IRenderedComponent<DxBarChart> cut = Render<DxBarChart>(p => p.Add(c => c.Points, Abc).Add(c => c.TooltipTemplate, Template));
        Assert.Null(cut.Find("svg").GetAttribute("blazor:onfocus"));   // nothing until a mark is active

        cut.Find("svg").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });   // seeds the first mark
        cut.Find("svg").KeyDown(new KeyboardEventArgs { Key = "End" });
        Assert.Equal("C=5", cut.Find(".dx-chart-tip").TextContent);

        cut.Find("svg").Blur();
        Assert.Empty(cut.FindAll(".dx-chart-tip"));

        cut.Find("svg").Focus();
        Assert.Equal("C=5", cut.Find(".dx-chart-tip").TextContent);
    }

    [Fact]
    public void The_primitive_moves_a_pointer_tip_to_another_point_only_when_it_settles()
    {
        ChartSelectionPrimitive s = new();
        s.SetHovered(1);
        s.SetHovered(2);
        Assert.Equal((1, 2), (s.TipIndex, s.HoveredIndex));

        s.SettleTip();
        Assert.Equal(2, s.TipIndex);
        s.SetHovered(-1);
        s.SettleTip();
        Assert.Equal(-1, s.TipIndex);

        Assert.True(s.MoveActive("ArrowRight", 3));
        s.SetHovered(2);
        Assert.Equal((2, true), (s.TipIndex, s.TipByPointer));   // the pointer takes over a key's tooltip at once
    }

    [Fact]
    public void The_primitive_keeps_a_pointer_tip_past_leaving_and_a_key_takes_it_over()
    {
        ChartSelectionPrimitive s = new();
        s.SetHovered(1);
        s.SetHovered(-1);
        Assert.Equal((1, true), (s.TipIndex, s.TipByPointer));

        Assert.True(s.MoveActive("ArrowRight", 3));
        Assert.Equal((0, false), (s.TipIndex, s.TipByPointer));

        s.CloseTip();
        s.ShowActiveTip();
        Assert.Equal(0, s.TipIndex);

        s.ClampTo(0);
        Assert.Equal(-1, s.TipIndex);
    }

    private static RenderFragment<T> Tip<T>(Func<T, string> text) => v => b =>
    {
        b.OpenElement(0, "b");
        b.AddContent(1, text(v));
        b.CloseElement();
    };

    private static readonly ChartTreeNode Tree = new("All", Children:
        [new("East", Children: [new("Boston", 3), new("Miami", 2)]), new("West", 4)]);

    // The charts whose only interaction is a tooltip, or that are not ChartPoint charts: each with only
    // a template, the template, and what it shows for the first mark.
    private static readonly Dictionary<string, (Type Type, Dictionary<string, object> Parameters, object Template, string First)> Roving = new()
    {
        ["bullet"] = (typeof(DxBulletChart), new() { ["Points"] = (IReadOnlyList<BulletPoint>)[new("Revenue", 80, 90), new("Cost", 40, 50)] },
            Tip<BulletPoint>(p => p.Label), "Revenue"),
        ["histogram"] = (typeof(DxHistogram), new() { ["Values"] = (IReadOnlyList<double>)[1, 2, 2, 3, 5], ["Bins"] = 2 },
            Tip<ChartPoint>(p => $"{p.Category}={p.Y}"), "1–3=3"),
        ["box plot"] = (typeof(DxBoxPlot), new() { ["Groups"] = (IReadOnlyList<BoxPlotGroup>)[new("G", [1, 2, 3, 4, 9]), new("H", [2, 3])] },
            Tip<BoxPlotGroup>(g => g.Label), "G"),
        ["combo"] = (typeof(DxComboChart), new() { ["Points"] = TwoSeries, ["LineSeries"] = (IReadOnlyList<string>)["South"] },
            Template, "A=10"),
        ["line"] = (typeof(DxLineChart), new() { ["Points"] = Abc }, Template, "A=10"),
        ["line, two series"] = (typeof(DxLineChart), new() { ["Points"] = TwoSeries }, Template, "A=10"),
        ["line, two series, zoomable"] = (typeof(DxLineChart), new() { ["Points"] = TwoSeries, ["Zoomable"] = true }, Template, "A=10"),
        ["area"] = (typeof(DxAreaChart), new() { ["Points"] = Abc }, Template, "A=10"),
        ["area, two series (stacked, DX-25)"] = (typeof(DxAreaChart), new() { ["Points"] = TwoSeries }, Template, "A=10"),
    };

    // The charts whose marks are each a tab stop: a template for their own mark type, naming the mark.
    private static readonly Dictionary<string, (Type Type, Dictionary<string, object> Parameters, object Template)> TabStops = new()
    {
        ["treemap"] = (typeof(DxTreemap), new() { ["Root"] = Tree }, Tip<ChartTreeNodeEventArgs>(n => n.Node.Label)),
        ["sunburst"] = (typeof(DxSunburst), new() { ["Root"] = Tree }, Tip<ChartTreeNodeEventArgs>(n => n.Node.Label)),
        ["sankey"] = (typeof(DxSankeyChart), new()
        {
            ["Nodes"] = (IReadOnlyList<SankeyNode>)[new("a", "Alpha"), new("b", "Beta")], ["Links"] = (IReadOnlyList<SankeyLink>)[new("a", "b", 5)],
        }, Tip<SankeyNode>(n => n.Label)),
        ["chord"] = (typeof(DxChordDiagram), new()
        {
            ["Nodes"] = (IReadOnlyList<ChordNode>)[new("Alpha"), new("Beta")], ["Links"] = (IReadOnlyList<ChordLink>)[new(0, 1, 5)],
        }, Tip<ChordNode>(n => n.Label)),
        ["network"] = (typeof(DxNetworkGraph), new()
        {
            ["Nodes"] = (IReadOnlyList<GraphNode>)[new("a", "Alpha"), new("b", "Beta")], ["Edges"] = (IReadOnlyList<GraphEdge>)[new("a", "b")],
        }, Tip<GraphNode>(n => n.Label)),
        ["parallel coordinates"] = (typeof(DxParallelCoordinates), new()
        {
            ["Axes"] = (IReadOnlyList<string>)["X", "Y"],
            ["Rows"] = (IReadOnlyList<ParallelCoordinateRow>)[new("Alpha", [1, 2]), new("Beta", [2, 1])],
        }, Tip<ParallelCoordinateRow>(r => r.Label)),
        ["word cloud"] = (typeof(DxWordCloud), new() { ["Words"] = (IReadOnlyList<WordCloudEntry>)[new("Alpha", 3), new("Beta", 2)] },
            Tip<WordCloudEntry>(w => w.Text)),
    };

    // New data for each, with fewer marks than End reaches on the first.
    private static readonly Dictionary<string, Dictionary<string, object?>> Fewer = new()
    {
        ["bullet"] = new() { ["Points"] = (IReadOnlyList<BulletPoint>)[new("Revenue", 80, 90)] },
        ["histogram"] = new() { ["Values"] = (IReadOnlyList<double>)[1, 2], ["Bins"] = 1 },
        ["box plot"] = new() { ["Groups"] = (IReadOnlyList<BoxPlotGroup>)[new("G", [1, 2, 3])] },
        ["combo"] = new() { ["Points"] = (IReadOnlyList<ChartPoint>)[.. TwoSeries.Take(3)] },
        ["line"] = new() { ["Points"] = (IReadOnlyList<ChartPoint>)[.. Abc.Take(2)] },
        ["line, two series"] = new() { ["Points"] = (IReadOnlyList<ChartPoint>)[.. Abc.Take(2)] },
        ["line, two series, zoomable"] = new() { ["Points"] = (IReadOnlyList<ChartPoint>)[.. Abc.Take(2)] },
        ["area"] = new() { ["Points"] = (IReadOnlyList<ChartPoint>)[.. Abc.Take(2)] },
        ["area, two series (stacked, DX-25)"] = new() { ["Points"] = (IReadOnlyList<ChartPoint>)[.. Abc.Take(2)] },
    };

    public static TheoryData<string> RovingCharts => [.. Roving.Keys];

    public static TheoryData<string> LegendCharts => ["line, two series", "line, two series, zoomable", "area, two series (stacked, DX-25)", "combo"];

    public static TheoryData<string> TabStopCharts => [.. TabStops.Keys];

    // A bullet chart without a callback or a template is a plain image, like a bar chart.
    public static TheoryData<string> TooltipOnlyCharts => [.. Roving.Keys.Where(k => k != "bullet")];

    private IRenderedComponent<ContainerFragment> RenderWith(Type type, Dictionary<string, object> parameters, object? template) =>
        Render(b =>
        {
            b.OpenComponent(0, type);
            foreach ((string name, object value) in parameters)
            {
                b.AddComponentParameter(1, name, value);
            }

            if (template is not null)
            {
                b.AddComponentParameter(2, "TooltipTemplate", template);
            }

            b.CloseComponent();
        });

    [Theory]
    [MemberData(nameof(RovingCharts))]
    public void A_template_gives_every_other_chart_a_keyboard_tooltip_over_its_own_marks(string chart)
    {
        (Type type, Dictionary<string, object> parameters, object template, string first) = Roving[chart];
        IRenderedComponent<ContainerFragment> cut = RenderWith(type, parameters, template);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[aria-label][id$='-p0']")));
        Assert.Empty(cut.FindAll(".dx-chart-tip"));
        IElement target = cut.Find("[role=application][tabindex='0']");

        target.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        IElement tip = cut.Find(".dx-chart-tip[role=tooltip]");
        Assert.Equal(first, tip.TextContent);
        IElement active = cut.Find($"#{cut.Find("[role=application][tabindex='0']").GetAttribute("aria-activedescendant")}");
        Assert.Equal(tip.Id, active.GetAttribute("aria-describedby"));
        Assert.Contains("dx-chart-mark-active", active.GetAttribute("class"), StringComparison.Ordinal);
        Assert.Contains(active.GetAttribute("role"), new[] { "img", "button" });   // a role that may be named

        cut.Find("[role=application][tabindex='0']").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll(".dx-chart-tip"));

        cut.FindAll("[aria-label][id$='-p1']")[0].MouseOver();
        Assert.Single(cut.FindAll(".dx-chart-tip"));
    }

    [Theory]
    [MemberData(nameof(TooltipOnlyCharts))]
    public void Without_a_template_a_chart_whose_only_interaction_is_its_tooltip_shows_the_marks_label(string chart)
    {
        (Type type, Dictionary<string, object> parameters, _, _) = Roving[chart];
        IRenderedComponent<ContainerFragment> cut = RenderWith(type, parameters, template: null);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[aria-label][id$='-p0']")));
        Assert.Empty(cut.FindAll(".dx-chart-tip"));

        cut.Find("[role=application][tabindex='0']").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        IElement active = cut.Find($"#{cut.Find("[role=application][tabindex='0']").GetAttribute("aria-activedescendant")}");
        Assert.Equal(active.GetAttribute("aria-label"), cut.Find(".dx-chart-tip[role=tooltip]").TextContent);
        Assert.Null(active.GetAttribute("aria-describedby"));   // its name already says it
        Assert.Empty(active.QuerySelectorAll("title"));

        cut.Find("[role=application][tabindex='0']").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll(".dx-chart-tip"));

        cut.FindAll("[aria-label][id$='-p1']")[0].MouseOver();
        Assert.Equal(cut.FindAll("[aria-label][id$='-p1']")[0].GetAttribute("aria-label"), cut.Find(".dx-chart-tip").TextContent);
    }

    [Theory]
    [MemberData(nameof(TabStopCharts))]
    public void A_template_shows_a_tab_stop_marks_tooltip_on_focus_and_hover(string chart)
    {
        (Type type, Dictionary<string, object> parameters, object template) = TabStops[chart];
        IRenderedComponent<ContainerFragment> cut = RenderWith(type, parameters, template);
        IElement mark = cut.FindAll("[role=button][tabindex='0']")[0];
        Assert.Empty(cut.FindAll(".dx-chart-tip"));

        mark.Focus();

        IElement tip = cut.Find(".dx-chart-tip[role=tooltip]");
        mark = cut.FindAll("[role=button][tabindex='0']")[0];
        Assert.Contains(tip.TextContent, mark.GetAttribute("aria-label") ?? mark.TextContent, StringComparison.Ordinal);
        Assert.Equal(tip.Id, mark.GetAttribute("aria-describedby"));

        mark.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll(".dx-chart-tip"));

        cut.FindAll("[role=button][tabindex='0']")[1].MouseOver();
        Assert.Single(cut.FindAll(".dx-chart-tip"));
        cut.FindAll("[role=button][tabindex='0']")[1].Blur();   // a pointer's tooltip outlasts a blur
        Assert.Single(cut.FindAll(".dx-chart-tip"));
    }

    [Fact]
    public void A_tab_stop_charts_default_tooltip_shows_the_marks_label_and_blur_closes_it()
    {
        IRenderedComponent<DxWordCloud> cut = Render<DxWordCloud>(p => p
            .Add(c => c.Words, [new WordCloudEntry("Alpha", 3)]).Add(c => c.OnWordSelected, _ => { }));

        cut.Find("text[role=button]").Focus();

        Assert.Equal("Alpha: 3", cut.Find(".dx-chart-tip").TextContent);
        Assert.Equal("Alpha: 3", cut.Find("text[role=button]").GetAttribute("aria-label"));   // its title's name, kept
        cut.Find("text[role=button]").Blur();
        Assert.Empty(cut.FindAll(".dx-chart-tip"));
    }

    [Theory]
    [MemberData(nameof(RovingCharts))]
    public void New_data_with_fewer_marks_leaves_the_active_mark_on_one_still_drawn(string chart)
    {
        (Type type, Dictionary<string, object> parameters, object template, _) = Roving[chart];
        IRenderedComponent<ContainerFragment> cut = RenderWith(type, parameters, template);
        string gone = ActivateLast(cut);

        cut.FindComponent<IComponent>().Render(ParameterView.FromDictionary(Fewer[chart]));   // the chart

        AssertActiveMarkIsDrawn(cut, gone);
    }

    [Theory]
    [MemberData(nameof(LegendCharts))]
    public void Hiding_the_active_marks_series_leaves_the_active_mark_on_one_still_drawn(string chart)
    {
        (Type type, Dictionary<string, object> parameters, object template, _) = Roving[chart];
        IRenderedComponent<ContainerFragment> cut = RenderWith(type, parameters, template);
        string gone = ActivateLast(cut);

        cut.FindAll(".dx-pie-legend-btn")[^1].Click();   // hides the last series, which holds the active mark

        AssertActiveMarkIsDrawn(cut, gone);
    }

    // The value as the chart's value format reads it (two decimals), never the one-decimal coordinate
    // format, and a single-series area chart names an unlabelled point by its X, not its index.
    [Fact]
    public void A_line_or_area_charts_default_tooltip_and_mark_name_keep_two_decimals_and_the_points_X()
    {
        using CultureScope _ = CultureScope.Invariant();
        IRenderedComponent<DxLineChart> line = Render<DxLineChart>(p => p.Add(c => c.Points,
            [new(X: 0, Y: 0.04, Category: "Jan"), new(X: 1, Y: 0.25, Category: "Feb"), new(X: 2, Y: 1234.56, Category: "Mar")]));
        line.WaitForAssertion(() => Assert.NotEmpty(line.FindAll("[id$='-p0']")));
        List<string> tips = [];
        for (int i = 0; i < 3; i++)
        {
            line.Find("[role=application][tabindex='0']").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
            tips.Add(line.Find(".dx-chart-tip").TextContent);
        }

        Assert.Equal(["Jan: 0.04", "Feb: 0.25", "Mar: 1,234.56"], tips);
        Assert.Equal("Feb: 0.25", line.Find("[id$='-p1']").GetAttribute("aria-label"));

        IRenderedComponent<DxAreaChart> area = Render<DxAreaChart>(p => p.Add(c => c.Points, [new(X: 2020, Y: 0.04), new(X: 2021, Y: 0.25)]));
        area.WaitForAssertion(() => Assert.NotEmpty(area.FindAll("[id$='-p0']")));
        area.Find("[role=application][tabindex='0']").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        Assert.Equal("2020: 0.04", area.Find(".dx-chart-tip").TextContent);
    }

    // The default tooltip reads numbers as the reader's culture writes them, a pair split by its list separator.
    [Theory]
    [InlineData("de-DE", "Nord: 3.450,5", "(4,5; 820)")]
    [InlineData("en-US", "Nord: 3,450.5", "(4.5, 820)")]
    public void The_default_tooltip_formats_numbers_in_the_current_culture(string culture, string bar, string pair)
    {
        using CultureScope _ = CultureScope.For(culture);
        IRenderedComponent<DxBarChart> bars = Render<DxBarChart>(p => p.Add(c => c.Points, [new(Category: "Nord", Y: 3450.5)]).Add(c => c.OnPointSelected, _ => { }));
        bars.Find("rect.dx-bar-rect").MouseOver();
        Assert.Equal(bar, bars.Find(".dx-chart-tip").TextContent);

        IRenderedComponent<DxScatterChart> scatter = Render<DxScatterChart>(p => p.Add(c => c.Points, [new(X: 4.5, Y: 820)]).Add(c => c.OnPointSelected, _ => { }));
        scatter.Find("[role=button]").MouseOver();
        Assert.Equal(pair, scatter.Find(".dx-chart-tip").TextContent);
    }

    private static IElement Target(IRenderedComponent<ContainerFragment> cut) => cut.Find("[role=application][tabindex='0']");

    // Makes the last mark active (the first key only seeds the first), closes its tooltip, and returns its id.
    private static string ActivateLast(IRenderedComponent<ContainerFragment> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[aria-label][id$='-p0']")));
        Target(cut).KeyDown(new KeyboardEventArgs { Key = "End" });
        Target(cut).KeyDown(new KeyboardEventArgs { Key = "End" });
        Target(cut).Blur();
        return Target(cut).GetAttribute("aria-activedescendant")!;
    }

    // The active mark is gone, yet the focus target names a mark it draws (never a missing id: WCAG 4.1.2),
    // and focus shows that mark's tooltip.
    private static void AssertActiveMarkIsDrawn(IRenderedComponent<ContainerFragment> cut, string gone)
    {
        Assert.Empty(cut.FindAll($"#{gone}"));
        string? id = Target(cut).GetAttribute("aria-activedescendant");
        Assert.NotNull(id);
        Assert.Contains("dx-chart-mark-active", cut.Find($"#{id}").GetAttribute("class"), StringComparison.Ordinal);

        Target(cut).Focus();

        Assert.Equal(cut.Find(".dx-chart-tip").Id, cut.Find($"#{id}").GetAttribute("aria-describedby"));
    }
}
