using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A chord diagram: nodes as arcs around a circle (<see cref="ChordLayout"/>, sized by each node's
/// total involvement), links as ribbons connecting a proportional slice of each endpoint's arc.
/// Pure SVG; styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The diagram is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between
/// the nodes' arcs in the order <see cref="Nodes"/> lists them (<see cref="Primitives.Charts.ChartSelectionPrimitive"/>),
/// and the active or hovered arc shows its tooltip. Wiring <see cref="OnNodeSelected"/> or <see cref="OnSelected"/> makes the arcs
/// buttons that a click, Enter or Space select (with Ctrl, a multi-select); otherwise each is a named image. A ribbon is not a mark:
/// its SVG title shows its flow, and the arc of the node it leaves lists it after the arc's value ("A: 10 (→ B: 10)"),
/// so the arrow keys reach every flow. Until the page is interactive (static rendering, or before
/// hydration), and inside another chart's tooltip, the diagram is an image whose arcs keep their SVG titles.
/// </remarks>
public sealed class DxChordDiagram : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    [Parameter, EditorRequired] public IReadOnlyList<ChordNode> Nodes { get; set; } = [];

    [Parameter, EditorRequired] public IReadOnlyList<ChordLink> Links { get; set; } = [];

    [Parameter] public int Size { get; set; } = 400;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a node's arc is the active one, with the node as you listed it. It does not say
    /// whether Ctrl was held: <see cref="OnSelected"/> does.
    /// </summary>
    [Parameter] public EventCallback<ChordNode> OnNodeSelected { get; set; }

    /// <summary>
    /// Raised after <see cref="OnNodeSelected"/>, with the node in <see cref="ChartItemEventArgs{T}.Item"/>, and
    /// <see cref="ChartItemEventArgs{T}.MultiSelect"/> set for Ctrl+click, Ctrl+Enter and Ctrl+Space (Cmd+click on a Mac),
    /// Power BI's multi-select. Wiring either makes the arcs buttons.
    /// </summary>
    [Parameter] public EventCallback<ChartItemEventArgs<ChordNode>> OnSelected { get; set; }

    /// <summary>The nodes to highlight, by <see cref="ChordNode.Label"/>; a ribbon fades when it reaches neither end (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected nodes, by <see cref="ChordNode.Label"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a node's arc, over its <see cref="ChordNode"/> (see <see cref="DxBarChart.TooltipTemplate"/>).
    /// It opens on hover, when the arrow keys make the arc active, and on Ctrl+H; unset, the tooltip shows
    /// the node's label and value, then the ribbons that leave it.
    /// </summary>
    [Parameter] public RenderFragment<ChordNode>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether an arc shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off, and the ribbons' titles too. On an interactive page, outside another chart's tooltip, the
    /// diagram stays a tab stop whose arrow keys move between its named arcs; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields an arc shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// its node's label, and <see cref="ChartField.Y"/>, its value, the sum of the flows to and from the node, which the
    /// arc's length shows ("Team: Sales, Calls: 40"). A ribbon keeps its own wording, in its title and in its arc's list ("→ Support: 12").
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

    private readonly string chartId = $"dx-chord-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ChordNode> tip;

    public DxChordDiagram() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        IReadOnlyList<ChordNode> nodes = Nodes;
        List<ChordLinkInput> linkInputs = Links.Select(l => new ChordLinkInput(l.From, l.To, l.Value)).ToList();
        (IReadOnlyList<ChordArc> arcs, IReadOnlyList<ChordRibbon> ribbons) = ChordLayout.Compute(Nodes.Count, linkInputs);

        double cx = Size / 2.0;
        double cy = Size / 2.0;
        double outerR = (Size / 2.0) - 34;
        double innerR = outerR - 14;

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Size} {Size}");
        builder.AddAttribute(6, "aria-label", S["ChordDiagramLabel", "Chord diagram with {0} nodes and {1} flows", Nodes.Count, Links.Count]);
        tip.Target(builder, 50, this, () => RendererInfo, InTooltip, ShowTooltips, Math.Min(arcs.Count, nodes.Count), ArcId,
            ChartSeries.Select(OnNodeSelected, OnSelected, i => nodes[i]));

        for (int i = 0; i < ribbons.Count; i++)
        {
            ChordRibbon r = ribbons[i];
            string color = Nodes.Count > r.From ? (Nodes[r.From].Color ?? Palette[r.From % Palette.Length]) : "#94a3b8";
            string title = Nodes.Count > Math.Max(r.From, r.To)
                ? $"{Nodes[r.From].Label} → {Nodes[r.To].Label}: {Num(Links[r.LinkIndex].Value)}"
                : string.Empty;

            builder.OpenElement(10, "path");
            builder.SetKey($"ribbon{i}");
            builder.AddAttribute(11, "class", "dx-chord-ribbon dx-chart-drawin"
                + (Nodes.Count > Math.Max(r.From, r.To) ? ChartSeries.Dim(Highlight, Nodes[r.From].Label, Nodes[r.To].Label) : string.Empty));
            builder.AddAttribute(12, "d", RibbonPath(cx, cy, innerR, r));
            builder.AddAttribute(13, "fill", color);
            builder.AddAttribute(14, "style", $"animation-delay:{i * 20}ms");
            if (ShowTooltips)
            {
                builder.OpenElement(15, "title");
                builder.AddContent(16, title);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        for (int i = 0; i < arcs.Count && i < Nodes.Count; i++)
        {
            ChordArc arc = arcs[i];
            ChordNode node = Nodes[i];
            string color = node.Color ?? Palette[i % Palette.Length];
            double total = ribbons.Where(r => r.From == i || r.To == i).Sum(r => Links[r.LinkIndex].Value);   // its arc's length, as ChordLayout sizes it
            // Each drawn ribbon once, after the node it leaves, so the arrow keys reach every flow (ADR 0022).
            // ponytail: a node with many ribbons reads them all; make ribbons marks of their own if that grows long.
            string flows = string.Join(", ", ribbons.Where(r => r.From == i && r.To < Nodes.Count)
                .Select(r => ChartSeries.Named(S, $"→ {Nodes[r.To].Label}", Num(Links[r.LinkIndex].Value))));
            // Joined as the reader's language writes it, as DxSankeyChart's node is.
            string label = (FieldNames is null
                    ? ChartSeries.Named(S, node.Label, Num(total))
                    : ChartSeries.Label(S, FieldNames, (ChartField.Category, node.Label), (ChartField.Y, Num(total))))
                + (flows.Length > 0 ? $" ({flows})" : string.Empty);

            builder.OpenElement(20, "path");
            builder.SetKey($"arc{i}");
            builder.AddAttribute(21, "class", "dx-chord-arc dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, node.Label) + tip.State(i));
            builder.AddAttribute(22, "d", ArcPath(cx, cy, innerR, outerR, arc.StartAngle, arc.EndAngle));
            builder.AddAttribute(23, "fill", color);
            builder.AddAttribute(24, "style", $"animation-delay:{i * 10}ms");
            bool titled = tip.Point(builder, 25, this, i, ArcId(i), node, label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 226, Selected, node.Label);
            }

            if (titled)
            {
                builder.OpenElement(37, "title");
                builder.AddContent(38, label);
                builder.CloseElement();
            }

            builder.CloseElement();

            double labelAngle = (arc.StartAngle + arc.EndAngle) / 2;
            (double lx, double ly) = Point(cx, cy, outerR + 12, labelAngle);
            builder.OpenElement(31, "text");
            builder.AddAttribute(32, "class", "dx-chord-label");
            builder.AddAttribute(33, "x", F(lx));
            builder.AddAttribute(34, "y", F(ly));
            builder.AddAttribute(35, "text-anchor", "middle");
            builder.AddContent(36, node.Label);
            builder.CloseElement();
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, ArcId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight);
        builder.CloseElement();
    }

    private static string ArcPath(double cx, double cy, double innerR, double outerR, double start, double end)
    {
        int largeArc = end - start > Math.PI ? 1 : 0;
        (double ox1, double oy1) = Point(cx, cy, outerR, start);
        (double ox2, double oy2) = Point(cx, cy, outerR, end);
        (double ix1, double iy1) = Point(cx, cy, innerR, start);
        (double ix2, double iy2) = Point(cx, cy, innerR, end);
        return
            $"M {F(ox1)} {F(oy1)} A {F(outerR)} {F(outerR)} 0 {largeArc} 1 {F(ox2)} {F(oy2)} " +
            $"L {F(ix2)} {F(iy2)} A {F(innerR)} {F(innerR)} 0 {largeArc} 0 {F(ix1)} {F(iy1)} Z";
    }

    // A ribbon: an arc along each endpoint's inner edge, joined by quadratic curves through the
    // circle's center — the classic chord-diagram "lens" shape.
    private static string RibbonPath(double cx, double cy, double innerR, ChordRibbon r)
    {
        int fromLarge = r.FromEnd - r.FromStart > Math.PI ? 1 : 0;
        int toLarge = r.ToEnd - r.ToStart > Math.PI ? 1 : 0;
        (double fx1, double fy1) = Point(cx, cy, innerR, r.FromStart);
        (double fx2, double fy2) = Point(cx, cy, innerR, r.FromEnd);
        (double tx1, double ty1) = Point(cx, cy, innerR, r.ToStart);
        (double tx2, double ty2) = Point(cx, cy, innerR, r.ToEnd);
        return
            $"M {F(fx1)} {F(fy1)} A {F(innerR)} {F(innerR)} 0 {fromLarge} 1 {F(fx2)} {F(fy2)} " +
            $"Q {F(cx)} {F(cy)} {F(tx1)} {F(ty1)} " +
            $"A {F(innerR)} {F(innerR)} 0 {toLarge} 1 {F(tx2)} {F(ty2)} " +
            $"Q {F(cx)} {F(cy)} {F(fx1)} {F(fy1)} Z";
    }

    private static (double X, double Y) Point(double cx, double cy, double r, double angle) =>
        (cx + (r * Math.Cos(angle - (Math.PI / 2))), cy + (r * Math.Sin(angle - (Math.PI / 2))));

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private string ArcId(int index) => $"{chartId}-p{index}";
}
