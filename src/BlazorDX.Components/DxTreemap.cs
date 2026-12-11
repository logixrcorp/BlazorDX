using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A treemap: nested rectangles sized proportionally to <see cref="ChartTreeNode.Value"/>, laid out
/// with the squarified algorithm (<see cref="TreemapLayout"/>) so cells stay close to square
/// instead of degenerating into slivers. Only leaves are drawn; a leaf's color comes from its
/// nearest ancestor with a <see cref="ChartTreeNode.Color"/> override, or a palette color assigned
/// per top-level branch. Pure SVG; styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The treemap is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between
/// the cells in drawing order (<see cref="Primitives.Charts.ChartSelectionPrimitive"/>), and the
/// active or hovered cell shows its tooltip. Wiring <see cref="OnNodeSelected"/> makes the cells
/// buttons that a click, Enter or Space select; otherwise each is a named image. Until the page is
/// interactive (static rendering, or before hydration), and inside another chart's tooltip, the treemap is an image whose cells keep their
/// SVG titles.
/// </remarks>
public sealed class DxTreemap : ComponentBase
{
    private readonly string chartId = $"dx-treemap-{Guid.NewGuid():N}";

    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    [Parameter, EditorRequired] public ChartTreeNode Root { get; set; } = new("Root");

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 360;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a cell is the active one; Ctrl+click, Ctrl+Enter and Ctrl+Space raise it with
    /// <see cref="ChartTreeNodeEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartTreeNodeEventArgs> OnNodeSelected { get; set; }

    /// <summary>The cells to highlight, by the label of the node or any node above it (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected cells, by the same labels as <see cref="Highlight"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a cell, over its node and path (see <see cref="DxBarChart.TooltipTemplate"/>).
    /// It opens on hover, when the arrow keys make the cell active, and on Ctrl+H; unset, the tooltip shows
    /// the cell's path and value.
    /// </summary>
    [Parameter] public RenderFragment<ChartTreeNodeEventArgs>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a cell shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the treemap stays a tab stop
    /// whose arrow keys move between its named cells; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a cell shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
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

    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ChartTreeNodeEventArgs> tip;

    public DxTreemap() => tip = new(selection, $"{chartId}-tip");

    private readonly record struct Cell(ChartTreeNode Node, double X, double Y, double Width, double Height, IReadOnlyList<string> Path, string Color);

    private static double EffectiveValue(ChartTreeNode node) =>
        node.Children is { Count: > 0 } children ? children.Sum(EffectiveValue) : Math.Max(0, node.Value);

    private List<Cell> Flatten()
    {
        List<Cell> output = [];
        if (Root.Children is not { Count: > 0 } topChildren)
        {
            return output;
        }

        double[] values = topChildren.Select(EffectiveValue).ToArray();
        IReadOnlyList<TreemapRect> rects = TreemapLayout.Compute(values, 0, 0, Width, Height);
        foreach (TreemapRect r in rects)
        {
            ChartTreeNode child = topChildren[r.Index];
            string color = child.Color ?? Palette[r.Index % Palette.Length];
            LayoutRecursive(child, r.X, r.Y, r.Width, r.Height, [child.Label], color, output);
        }

        return output;
    }

    private static void LayoutRecursive(
        ChartTreeNode node, double x, double y, double w, double h, IReadOnlyList<string> path, string color,
        List<Cell> output)
    {
        if (node.Children is not { Count: > 0 } children)
        {
            output.Add(new Cell(node, x, y, w, h, path, node.Color ?? color));
            return;
        }

        double[] values = children.Select(EffectiveValue).ToArray();
        IReadOnlyList<TreemapRect> rects = TreemapLayout.Compute(values, x, y, w, h);
        foreach (TreemapRect r in rects)
        {
            ChartTreeNode child = children[r.Index];
            LayoutRecursive(child, r.X, r.Y, r.Width, r.Height, [.. path, child.Label], child.Color ?? color, output);
        }
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        List<Cell> cells = Flatten();

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        builder.AddAttribute(6, "aria-label", S["TreemapLabel", "Treemap with {0} cells", cells.Count]);
        tip.Target(builder, 40, this, () => RendererInfo, InTooltip, ShowTooltips, cells.Count, CellId, OnNodeSelected.HasDelegate ? (i, multi) => SelectAsync(cells, i, multi) : null);

        for (int i = 0; i < cells.Count; i++)
        {
            Cell cell = cells[i];
            string label = cell.Node.Label;
            string title = ChartSeries.Label(S, FieldNames, (ChartField.Category, string.Join(" / ", cell.Path)), (ChartField.Y, Num(EffectiveValue(cell.Node))));
            string css = "dx-treemap-cell dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, [.. cell.Path]) + tip.State(i);
            builder.OpenElement(10, "rect");
            builder.SetKey(i);
            builder.AddAttribute(11, "class", css);
            builder.AddAttribute(12, "x", F(cell.X));
            builder.AddAttribute(13, "y", F(cell.Y));
            builder.AddAttribute(14, "width", F(Math.Max(0, cell.Width - 1)));
            builder.AddAttribute(15, "height", F(Math.Max(0, cell.Height - 1)));
            builder.AddAttribute(16, "fill", cell.Color);
            builder.AddAttribute(17, "style", $"animation-delay:{i * 12}ms");
            bool titled = tip.Point(builder, 18, this, i, CellId(i), new(cell.Node, cell.Path), title, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 219, Selected, [.. cell.Path]);
            }

            if (titled)
            {
                builder.OpenElement(22, "title");
                builder.AddContent(23, title);
                builder.CloseElement();
            }

            builder.CloseElement();

            if (cell.Width > 44 && cell.Height > 18)
            {
                Text(builder, cell.X + 4, cell.Y + 14, label, ConditionalFormatter.TextOn(cell.Color) == "#000000");
            }
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, CellId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight);
        builder.CloseElement();
    }

    private static void Text(RenderTreeBuilder builder, double x, double y, string content, bool dark)
    {
        builder.OpenElement(30, "text");
        builder.AddAttribute(31, "class", dark ? "dx-treemap-label dx-treemap-label-dark" : "dx-treemap-label");
        builder.AddAttribute(32, "x", F(x));
        builder.AddAttribute(33, "y", F(y));
        builder.AddContent(34, content);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private string CellId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(List<Cell> cells, int index, bool multi) =>
        OnNodeSelected.InvokeAsync(new ChartTreeNodeEventArgs(cells[index].Node, cells[index].Path) { MultiSelect = multi });
}

/// <summary>
/// The node a click/Enter/Space interaction occurred on, for <see cref="DxTreemap"/>/<see cref="DxSunburst"/>,
/// and the one their <c>TooltipTemplate</c> shows.
/// </summary>
/// <param name="Node">The node itself.</param>
/// <param name="Path">Breadcrumb of labels from the root's direct child down to (and including) this node.</param>
public readonly record struct ChartTreeNodeEventArgs(ChartTreeNode Node, IReadOnlyList<string> Path)
{
    /// <summary>Whether Ctrl was held: Power BI's multi-select (see <see cref="ChartPointEventArgs.MultiSelect"/>).</summary>
    public bool MultiSelect { get; init; }
}
