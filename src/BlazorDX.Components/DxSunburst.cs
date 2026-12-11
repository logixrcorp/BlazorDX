using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A sunburst: a radial treemap — every node (not just leaves) draws as its own ring segment at
/// its depth, angular width proportional to <see cref="ChartTreeNode.Value"/> (via
/// <see cref="SunburstLayout"/>). Reads the same <see cref="ChartTreeNode"/> shape as
/// <see cref="DxTreemap"/>. Pure SVG; styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The sunburst is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between
/// the segments in drawing order (each segment, then the segments inside it;
/// <see cref="Primitives.Charts.ChartSelectionPrimitive"/>), and the active or hovered segment shows its
/// tooltip. Wiring <see cref="OnNodeSelected"/> makes the segments buttons that a click, Enter or Space
/// select; otherwise each is a named image. Until the page is interactive (static rendering, or before
/// hydration), and inside another chart's tooltip, the sunburst is an image whose segments keep their SVG titles.
/// </remarks>
public sealed class DxSunburst : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    [Parameter, EditorRequired] public ChartTreeNode Root { get; set; } = new("Root");

    [Parameter] public int Size { get; set; } = 360;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a segment is the active one; Ctrl+click, Ctrl+Enter and Ctrl+Space raise it with
    /// <see cref="ChartTreeNodeEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartTreeNodeEventArgs> OnNodeSelected { get; set; }

    /// <summary>The segments to highlight, by the label of the node or any node above it (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected segments, by the same labels as <see cref="Highlight"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a segment, over its node and path (see <see cref="DxBarChart.TooltipTemplate"/>).
    /// It opens on hover, when the arrow keys make the segment active, and on Ctrl+H; unset, the tooltip shows
    /// the segment's path and value.
    /// </summary>
    [Parameter] public RenderFragment<ChartTreeNodeEventArgs>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a segment shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off, and the hub's title too. On an interactive page, outside another chart's tooltip, the
    /// sunburst stays a tab stop whose arrow keys move between its named segments; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a segment shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// its path, and <see cref="ChartField.Y"/>, its value ("Region: East / Boston, Sales: 3").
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

    private readonly string chartId = $"dx-sunburst-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ChartTreeNodeEventArgs> tip;

    public DxSunburst() => tip = new(selection, $"{chartId}-tip");

    private readonly record struct Arc(ChartTreeNode Node, double Start, double End, int Depth, IReadOnlyList<string> Path, string Color);

    private static double EffectiveValue(ChartTreeNode node) =>
        node.Children is { Count: > 0 } children ? children.Sum(EffectiveValue) : Math.Max(0, node.Value);

    private static int MaxDepth(ChartTreeNode node) =>
        node.Children is { Count: > 0 } children ? 1 + children.Max(MaxDepth) : 0;

    private List<Arc> Flatten()
    {
        List<Arc> output = [];
        if (Root.Children is not { Count: > 0 } topChildren)
        {
            return output;
        }

        double[] values = topChildren.Select(EffectiveValue).ToArray();
        IReadOnlyList<SunburstSlice> slices = SunburstLayout.Compute(values, 0, 2 * Math.PI);
        foreach (SunburstSlice s in slices)
        {
            ChartTreeNode child = topChildren[s.Index];
            string color = child.Color ?? Palette[s.Index % Palette.Length];
            LayoutRecursive(child, s.StartAngle, s.EndAngle, 1, [child.Label], color, output);
        }

        return output;
    }

    private static void LayoutRecursive(
        ChartTreeNode node, double start, double end, int depth, IReadOnlyList<string> path, string color, List<Arc> output)
    {
        output.Add(new Arc(node, start, end, depth, path, node.Color ?? color));
        if (node.Children is not { Count: > 0 } children)
        {
            return;
        }

        double[] values = children.Select(EffectiveValue).ToArray();
        IReadOnlyList<SunburstSlice> slices = SunburstLayout.Compute(values, start, end);
        foreach (SunburstSlice s in slices)
        {
            ChartTreeNode child = children[s.Index];
            LayoutRecursive(child, s.StartAngle, s.EndAngle, depth + 1, [.. path, child.Label], child.Color ?? color, output);
        }
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        List<Arc> arcs = Flatten();
        int maxDepth = Math.Max(1, MaxDepth(Root));
        double cx = Size / 2.0;
        double cy = Size / 2.0;
        double hubR = Size * 0.08;
        double maxR = (Size / 2.0) - 4;
        double ringThickness = (maxR - hubR) / maxDepth;

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Size} {Size}");
        builder.AddAttribute(6, "aria-label", S["SunburstLabel", "Sunburst chart with {0} segments", arcs.Count]);
        tip.Target(builder, 40, this, () => RendererInfo, InTooltip, ShowTooltips, arcs.Count, ArcId, OnNodeSelected.HasDelegate ? (i, multi) => SelectAsync(arcs, i, multi) : null);

        builder.OpenElement(7, "circle");
        builder.AddAttribute(8, "class", "dx-sunburst-hub");
        builder.AddAttribute(9, "cx", F(cx));
        builder.AddAttribute(10, "cy", F(cy));
        builder.AddAttribute(11, "r", F(hubR));
        if (ShowTooltips)
        {
            builder.OpenElement(12, "title");
            builder.AddContent(13, $"{Root.Label}: {Num(EffectiveValue(Root))}");
            builder.CloseElement();
        }

        builder.CloseElement();

        for (int i = 0; i < arcs.Count; i++)
        {
            Arc arc = arcs[i];
            double innerR = hubR + ((arc.Depth - 1) * ringThickness);
            double outerR = innerR + ringThickness;
            string title = ChartSeries.Label(S, FieldNames, (ChartField.Category, string.Join(" / ", arc.Path)), (ChartField.Y, Num(EffectiveValue(arc.Node))));

            builder.OpenElement(20, "path");
            builder.SetKey(i);
            builder.AddAttribute(21, "class", "dx-sunburst-arc dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, [.. arc.Path]) + tip.State(i));
            builder.AddAttribute(22, "d", ArcPath(cx, cy, innerR, outerR, arc.Start, arc.End));
            builder.AddAttribute(23, "fill", arc.Color);
            builder.AddAttribute(24, "style", $"animation-delay:{i * 10}ms");
            bool titled = tip.Point(builder, 25, this, i, ArcId(i), new(arc.Node, arc.Path), title, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 226, Selected, [.. arc.Path]);
            }

            if (titled)
            {
                builder.OpenElement(33, "title");
                builder.AddContent(34, title);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, ArcId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight);
        builder.CloseElement();
    }

    // An annulus segment; a segment spanning (near) the full circle is split into two half-arcs
    // to avoid the degenerate same-point arc SVG renders as nothing (same issue DxPieChart guards).
    private static string ArcPath(double cx, double cy, double innerR, double outerR, double start, double end)
    {
        if (end - start >= (2 * Math.PI) - 0.001)
        {
            double mid = start + Math.PI;
            return ArcPath(cx, cy, innerR, outerR, start, mid) + " " + ArcPath(cx, cy, innerR, outerR, mid, end);
        }

        int largeArc = end - start > Math.PI ? 1 : 0;
        (double ox1, double oy1) = Point(cx, cy, outerR, start);
        (double ox2, double oy2) = Point(cx, cy, outerR, end);
        (double ix1, double iy1) = Point(cx, cy, innerR, start);
        (double ix2, double iy2) = Point(cx, cy, innerR, end);
        return
            $"M {F(ox1)} {F(oy1)} A {F(outerR)} {F(outerR)} 0 {largeArc} 1 {F(ox2)} {F(oy2)} " +
            $"L {F(ix2)} {F(iy2)} A {F(innerR)} {F(innerR)} 0 {largeArc} 0 {F(ix1)} {F(iy1)} Z";
    }

    private static (double X, double Y) Point(double cx, double cy, double r, double angle) =>
        (cx + (r * Math.Cos(angle - (Math.PI / 2))), cy + (r * Math.Sin(angle - (Math.PI / 2))));

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private string ArcId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(List<Arc> arcs, int index, bool multi) =>
        OnNodeSelected.InvokeAsync(new ChartTreeNodeEventArgs(arcs[index].Node, arcs[index].Path) { MultiSelect = multi });
}
