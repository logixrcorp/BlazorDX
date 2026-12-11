using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A network/force-directed graph: nodes settle into a stable layout (<see cref="ForceDirectedLayout"/>)
/// where connected nodes cluster together and unconnected ones drift apart. Pure SVG, pure C# — no
/// Rust/wasm kernel (see the layout's own remarks for why); styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The graph is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between
/// the nodes in the order <see cref="Nodes"/> lists them (<see cref="Primitives.Charts.ChartSelectionPrimitive"/>),
/// and the active or hovered node shows its tooltip. Wiring <see cref="OnNodeSelected"/> or <see cref="OnSelected"/> makes the nodes
/// buttons that a click, Enter or Space select (with Ctrl, a multi-select); otherwise each is a named image. Until the page is
/// interactive (static rendering, or before hydration), and inside another chart's tooltip, the graph is an image whose nodes keep their SVG titles.
/// </remarks>
public sealed class DxNetworkGraph : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    private IReadOnlyList<ForceNodeLayout> layout = [];
    private (object? Nodes, object? Edges, int Width, int Height, int Iterations)? built;   // what layout came from (CH-01)

    [Parameter, EditorRequired] public IReadOnlyList<GraphNode> Nodes { get; set; } = [];

    [Parameter, EditorRequired] public IReadOnlyList<GraphEdge> Edges { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 400;

    [Parameter] public int Iterations { get; set; } = 300;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a node is the active one, with the node as you listed it. It does not say
    /// whether Ctrl was held: <see cref="OnSelected"/> does.
    /// </summary>
    [Parameter] public EventCallback<GraphNode> OnNodeSelected { get; set; }

    /// <summary>
    /// Raised after <see cref="OnNodeSelected"/>, with the node in <see cref="ChartItemEventArgs{T}.Item"/>, and
    /// <see cref="ChartItemEventArgs{T}.MultiSelect"/> set for Ctrl+click, Ctrl+Enter and Ctrl+Space (Cmd+click on a Mac),
    /// Power BI's multi-select. Wiring either makes the nodes buttons.
    /// </summary>
    [Parameter] public EventCallback<ChartItemEventArgs<GraphNode>> OnSelected { get; set; }

    /// <summary>The nodes to highlight, by <see cref="GraphNode.Id"/>; an edge fades when it reaches neither end (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected nodes, by <see cref="GraphNode.Id"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a node, over its <see cref="GraphNode"/> (see <see cref="DxBarChart.TooltipTemplate"/>).
    /// It opens on hover, when the arrow keys make the node active, and on Ctrl+H; unset, the tooltip shows
    /// the node's label.
    /// </summary>
    [Parameter] public RenderFragment<GraphNode>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a node shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the graph stays a tab stop
    /// whose arrow keys move between its named nodes; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The name of the field a node shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// its label ("Service: Billing").
    /// </summary>
    [Parameter] public IReadOnlyDictionary<ChartField, string>? FieldNames { get; set; }

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    private readonly string chartId = $"dx-network-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<GraphNode> tip;

    public DxNetworkGraph() => tip = new(selection, $"{chartId}-tip");

    protected override void OnParametersSet()
    {
        if (built == (Nodes, Edges, Width, Height, Iterations))
        {
            return;
        }

        built = (Nodes, Edges, Width, Height, Iterations);

        Dictionary<string, int> indexOf = Nodes.Select((n, i) => (n.Id, i)).ToDictionary(t => t.Id, t => t.i);
        List<ForceEdgeInput> edgeInputs = Edges
            .Where(e => indexOf.ContainsKey(e.Source) && indexOf.ContainsKey(e.Target))
            .Select(e => new ForceEdgeInput(indexOf[e.Source], indexOf[e.Target]))
            .ToList();

        layout = ForceDirectedLayout.Compute(Nodes.Count, edgeInputs, Width, Height, Iterations);
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        IReadOnlyList<GraphNode> nodes = Nodes;
        Dictionary<string, int> indexOf = Nodes.Select((n, i) => (n.Id, i)).ToDictionary(t => t.Id, t => t.i);

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        builder.AddAttribute(6, "aria-label", S["NetworkGraphLabel", "Network graph with {0} nodes and {1} edges", Nodes.Count, Edges.Count]);
        tip.Target(builder, 50, this, () => RendererInfo, InTooltip, ShowTooltips, Math.Min(nodes.Count, layout.Count), NodeId,
            ChartSeries.Select(OnNodeSelected, OnSelected, i => nodes[i]));

        for (int i = 0; i < Edges.Count; i++)
        {
            GraphEdge edge = Edges[i];
            if (!indexOf.TryGetValue(edge.Source, out int s) || !indexOf.TryGetValue(edge.Target, out int t) ||
                layout.Count <= Math.Max(s, t))
            {
                continue;
            }

            builder.OpenElement(10, "line");
            builder.SetKey($"edge{i}");
            builder.AddAttribute(11, "class", "dx-network-edge dx-chart-drawin" + ChartSeries.Dim(Highlight, edge.Source, edge.Target));
            builder.AddAttribute(12, "x1", F(layout[s].X));
            builder.AddAttribute(13, "y1", F(layout[s].Y));
            builder.AddAttribute(14, "x2", F(layout[t].X));
            builder.AddAttribute(15, "y2", F(layout[t].Y));
            if (edge.Color is { } c)
            {
                builder.AddAttribute(16, "stroke", c);
            }

            builder.CloseElement();
        }

        for (int i = 0; i < Nodes.Count && i < layout.Count; i++)
        {
            GraphNode node = Nodes[i];
            ForceNodeLayout pos = layout[i];
            string color = node.Color ?? Palette[i % Palette.Length];
            string label = ChartSeries.Label(S, FieldNames, (ChartField.Category, node.Label));

            builder.OpenElement(20, "circle");
            builder.SetKey($"node{i}");
            builder.AddAttribute(21, "class", "dx-network-node dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, node.Id) + tip.State(i));
            builder.AddAttribute(22, "cx", F(pos.X));
            builder.AddAttribute(23, "cy", F(pos.Y));
            builder.AddAttribute(24, "r", "9");
            builder.AddAttribute(25, "fill", color);
            builder.AddAttribute(26, "style", $"animation-delay:{i * 15}ms");
            bool titled = tip.Point(builder, 27, this, i, NodeId(i), node, label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 228, Selected, node.Id);
            }

            if (titled)
            {
                builder.OpenElement(40, "title");
                builder.AddContent(41, label);
                builder.CloseElement();
            }

            builder.CloseElement();

            builder.OpenElement(33, "text");
            builder.AddAttribute(34, "class", "dx-network-label");
            builder.AddAttribute(35, "x", F(pos.X));
            builder.AddAttribute(36, "y", F(pos.Y - 13));
            builder.AddAttribute(37, "text-anchor", "middle");
            builder.AddContent(38, node.Label);
            builder.CloseElement();
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, NodeId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, id => indexOf.TryGetValue(id, out int i) ? Nodes[i].Label : null);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private string NodeId(int index) => $"{chartId}-p{index}";
}
