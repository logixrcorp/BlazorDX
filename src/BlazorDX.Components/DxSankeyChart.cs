using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A Sankey diagram: nodes as columns of rectangles, links as thickness-scaled ribbons flowing
/// between them. Layered layout via <see cref="SankeyLayout"/> — see its remarks for what
/// "layered" does and doesn't do (not full crossing-minimization). Pure SVG; styling via
/// dx-chart.css.
/// </summary>
/// <remarks>
/// The diagram is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between
/// the nodes in the order <see cref="Nodes"/> lists them (<see cref="Primitives.Charts.ChartSelectionPrimitive"/>),
/// and the active or hovered node shows its tooltip. Wiring <see cref="OnNodeSelected"/> or <see cref="OnSelected"/> makes the nodes
/// buttons that a click, Enter or Space select (with Ctrl, a multi-select); otherwise each is a named image. A flow is not a mark:
/// its SVG title shows its value, and the node it leaves lists it after its own value ("A: 15 (→ B: 10, → C: 5)"),
/// so the arrow keys reach every flow. Until the page is interactive (static rendering, or before
/// hydration), and inside another chart's tooltip, the diagram is an image whose nodes keep their SVG titles.
/// </remarks>
public sealed class DxSankeyChart : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    [Parameter, EditorRequired] public IReadOnlyList<SankeyNode> Nodes { get; set; } = [];

    [Parameter, EditorRequired] public IReadOnlyList<SankeyLink> Links { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 360;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a node is the active one, with the node as you listed it. It does not say
    /// whether Ctrl was held: <see cref="OnSelected"/> does.
    /// </summary>
    [Parameter] public EventCallback<SankeyNode> OnNodeSelected { get; set; }

    /// <summary>
    /// Raised after <see cref="OnNodeSelected"/>, with the node in <see cref="ChartItemEventArgs{T}.Item"/>, and
    /// <see cref="ChartItemEventArgs{T}.MultiSelect"/> set for Ctrl+click, Ctrl+Enter and Ctrl+Space (Cmd+click on a Mac),
    /// Power BI's multi-select. Wiring either makes the nodes buttons.
    /// </summary>
    [Parameter] public EventCallback<ChartItemEventArgs<SankeyNode>> OnSelected { get; set; }

    /// <summary>The nodes to highlight, by <see cref="SankeyNode.Id"/>; a flow fades when it reaches neither end (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected nodes, by <see cref="SankeyNode.Id"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a node, over its <see cref="SankeyNode"/> (see <see cref="DxBarChart.TooltipTemplate"/>).
    /// It opens on hover, when the arrow keys make the node active, and on Ctrl+H; unset, the tooltip shows
    /// the node's label and value, then the flows that leave it.
    /// </summary>
    [Parameter] public RenderFragment<SankeyNode>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a node shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off, and the flows' titles too. On an interactive page, outside another chart's tooltip, the
    /// diagram stays a tab stop whose arrow keys move between its named nodes; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a node shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// its label, and <see cref="ChartField.Y"/>, its value, the larger of its inflow and outflow, which its height shows
    /// ("Stage: Visits, Users: 5,000"). A flow keeps its own wording, in its title and in its node's list ("→ Trial: 400").
    /// </summary>
    [Parameter] public IReadOnlyDictionary<ChartField, string>? FieldNames { get; set; }

    /// <summary>
    /// The .NET numeric format of the values the chart's data labels and default tooltips show, as
    /// <see cref="double.ToString(string, IFormatProvider)"/> reads it: "P1" shows 0.764 as "76.4%", "C0" a whole
    /// currency amount, "$#,0,,.0M" 1,200,000 as "$1.2M". Unset, <c>#,0.##</c>. A format .NET cannot read throws, as
    /// ToString does.
    /// </summary>
    [Parameter] public string? ValueFormat { get; set; }

    /// <summary>The culture the chart's values and shares are written in; unset, <see cref="CultureInfo.CurrentCulture"/>.</summary>
    [Parameter] public CultureInfo? Culture { get; set; }

    private string Num(double v) => ChartSeries.Num(v, ValueFormat, Culture);

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly string chartId = $"dx-sankey-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<SankeyNode> tip;

    public DxSankeyChart() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        List<string> nodeIds = Nodes.Select(n => n.Id).ToList();
        List<SankeyLinkInput> linkInputs = Links.Select(l => new SankeyLinkInput(l.Source, l.Target, l.Value)).ToList();
        (IReadOnlyList<SankeyNodeLayout> nodeLayout, IReadOnlyList<SankeyLinkLayout> linkLayout) =
            SankeyLayout.Compute(nodeIds, linkInputs, Width, Height);

        Dictionary<string, SankeyNode> nodeById = Nodes.ToDictionary(n => n.Id);
        Dictionary<string, string> colorById = nodeIds
            .Select((id, i) => (id, color: nodeById[id].Color ?? Palette[i % Palette.Length]))
            .ToDictionary(t => t.id, t => t.color);

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        builder.AddAttribute(6, "aria-label", S["SankeyChartLabel", "Sankey diagram with {0} nodes and {1} flows", Nodes.Count, Links.Count]);
        tip.Target(builder, 50, this, () => RendererInfo, InTooltip, ShowTooltips, nodeLayout.Count, NodeId,
            ChartSeries.Select(OnNodeSelected, OnSelected, i => nodeById[nodeLayout[i].Id]));

        for (int i = 0; i < linkLayout.Count; i++)
        {
            SankeyLinkLayout link = linkLayout[i];
            SankeyLink source = Links[link.LinkIndex];
            string color = source.Color ?? colorById.GetValueOrDefault(source.Source, "#94a3b8");
            string title = $"{source.Source} → {source.Target}: {Num(source.Value)}";
            double midX = (link.SourceX + link.TargetX) / 2;

            builder.OpenElement(10, "path");
            builder.SetKey(i);
            builder.AddAttribute(11, "class", "dx-sankey-link dx-chart-drawin" + ChartSeries.Dim(Highlight, source.Source, source.Target));
            builder.AddAttribute(12, "d",
                $"M {F(link.SourceX)} {F(link.SourceY)} C {F(midX)} {F(link.SourceY)} {F(midX)} {F(link.TargetY)} {F(link.TargetX)} {F(link.TargetY)}");
            builder.AddAttribute(13, "stroke", color);
            builder.AddAttribute(14, "stroke-width", F(link.Thickness));
            builder.AddAttribute(15, "fill", "none");
            builder.AddAttribute(16, "style", $"animation-delay:{i * 15}ms");
            if (ShowTooltips)
            {
                builder.OpenElement(17, "title");
                builder.AddContent(18, title);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        for (int i = 0; i < nodeLayout.Count; i++)
        {
            SankeyNodeLayout n = nodeLayout[i];
            SankeyNode node = nodeById[n.Id];
            string color = colorById[n.Id];
            double value = Math.Max(Links.Where(l => l.Source == n.Id).Sum(l => l.Value), Links.Where(l => l.Target == n.Id).Sum(l => l.Value));   // its height, as SankeyLayout sizes it
            // Each drawn flow once, after the node it leaves, so the arrow keys reach every value (ADR 0022).
            // ponytail: a node with many flows reads them all; make flows marks of their own if that grows long.
            string flows = string.Join(", ", linkLayout.Select(l => Links[l.LinkIndex]).Where(l => l.Source == n.Id)
                .Select(l => ChartSeries.Named(S, $"→ {nodeById[l.Target].Label}", Num(l.Value))));
            // Joined as the reader's language writes it ("A : 15" in French), which the bare label it replaced needed no join for.
            string title = (FieldNames is null
                    ? ChartSeries.Named(S, node.Label, Num(value))
                    : ChartSeries.Label(S, FieldNames, (ChartField.Category, node.Label), (ChartField.Y, Num(value))))
                + (flows.Length > 0 ? $" ({flows})" : string.Empty);

            builder.OpenElement(20, "rect");
            builder.SetKey($"node{i}");
            builder.AddAttribute(21, "class", "dx-sankey-node dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, node.Id) + tip.State(i));
            builder.AddAttribute(22, "x", F(n.X));
            builder.AddAttribute(23, "y", F(n.Y));
            builder.AddAttribute(24, "width", F(n.Width));
            builder.AddAttribute(25, "height", F(Math.Max(1, n.Height)));
            builder.AddAttribute(26, "fill", color);
            builder.AddAttribute(27, "style", $"animation-delay:{i * 20}ms");
            bool titled = tip.Point(builder, 28, this, i, NodeId(i), node, title, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 229, Selected, node.Id);
            }

            if (titled)
            {
                builder.OpenElement(36, "title");
                builder.AddContent(37, title);
                builder.CloseElement();
            }

            builder.CloseElement();

            bool labelOnRight = n.X < Width / 2.0;
            Text(builder, labelOnRight ? n.X + n.Width + 6 : n.X - 6, n.Y + (n.Height / 2) + 4, node.Label, labelOnRight ? "start" : "end");
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, NodeId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, id => nodeById.TryGetValue(id, out SankeyNode named) ? named.Label : null);
        builder.CloseElement();
    }

    private static void Text(RenderTreeBuilder builder, double x, double y, string content, string anchor)
    {
        builder.OpenElement(40, "text");
        builder.AddAttribute(41, "class", "dx-sankey-label");
        builder.AddAttribute(42, "x", F(x));
        builder.AddAttribute(43, "y", F(y));
        builder.AddAttribute(44, "text-anchor", anchor);
        builder.AddContent(45, content);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private string NodeId(int index) => $"{chartId}-p{index}";
}
