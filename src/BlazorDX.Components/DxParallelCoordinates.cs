using System.Globalization;
using System.Text;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// A parallel coordinates chart: one vertical axis per dimension, each row drawn as a polyline
/// crossing every axis at its own value (independently min/max-normalized per axis). Good for
/// spotting clusters and correlations across many dimensions at once — something no single 2-D
/// chart in the family shows. Pure SVG; styling via dx-chart.css.
/// </summary>
public sealed class DxParallelCoordinates : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    /// <summary>Dimension names, left to right; each <see cref="ParallelCoordinateRow.Values"/> must have one value per axis.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<string> Axes { get; set; } = [];

    [Parameter, EditorRequired] public IReadOnlyList<ParallelCoordinateRow> Rows { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 320;

    [Parameter] public string? Class { get; set; }

    [Parameter] public EventCallback<ParallelCoordinateRow> OnRowSelected { get; set; }

    /// <summary>The rows to highlight, by <see cref="ParallelCoordinateRow.Label"/>: the rest fade, these draw thicker (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected rows, by <see cref="ParallelCoordinateRow.Label"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>The tooltip's content for a row's line, over its <see cref="ParallelCoordinateRow"/> (see <see cref="DxTreemap.TooltipTemplate"/>).</summary>
    [Parameter] public RenderFragment<ParallelCoordinateRow>? TooltipTemplate { get; set; }

    private readonly string chartId = $"dx-parallel-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<ParallelCoordinateRow> tip;

    public DxParallelCoordinates() => tip = new(selection, $"{chartId}-tip");

    private bool Interactive => OnRowSelected.HasDelegate || TooltipTemplate is not null;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        bool interactive = Interactive;
        int n = Axes.Count;

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        builder.AddAttribute(5, "role", interactive ? "application" : "img");
        builder.AddAttribute(6, "aria-label", S["ParallelCoordinatesLabel", "Parallel coordinates chart of {0} rows over {1} axes", Rows.Count, n]);

        if (n < 2 || Rows.Count == 0)
        {
            builder.CloseElement();
            builder.CloseElement();
            return;
        }

        const double top = 16;
        const double bottom = 26;
        double plotH = Height - top - bottom;
        double left = 12;
        double right = Width - 12;

        double X(int a) => n == 1 ? left : left + (a * (right - left) / (n - 1));

        double[] min = new double[n];
        double[] max = new double[n];
        for (int a = 0; a < n; a++)
        {
            min[a] = Rows.Min(r => r.Values.Count > a ? r.Values[a] : 0);
            max[a] = Rows.Max(r => r.Values.Count > a ? r.Values[a] : 0);
            if (max[a] - min[a] < 1e-9)
            {
                max[a] = min[a] + 1;
            }
        }

        double Y(int a, double value) => top + plotH - ((value - min[a]) / (max[a] - min[a]) * plotH);

        for (int a = 0; a < n; a++)
        {
            builder.OpenElement(10, "line");
            builder.SetKey($"axis{a}");
            builder.AddAttribute(11, "class", "dx-parallel-axis");
            builder.AddAttribute(12, "x1", F(X(a)));
            builder.AddAttribute(13, "y1", F(top));
            builder.AddAttribute(14, "x2", F(X(a)));
            builder.AddAttribute(15, "y2", F(top + plotH));
            builder.CloseElement();

            builder.OpenElement(16, "text");
            builder.AddAttribute(17, "class", "dx-parallel-axis-label");
            builder.AddAttribute(18, "x", F(X(a)));
            builder.AddAttribute(19, "y", F(Height - 6));
            builder.AddAttribute(20, "text-anchor", "middle");
            builder.AddContent(21, Axes[a]);
            builder.CloseElement();
        }

        for (int r = 0; r < Rows.Count; r++)
        {
            ParallelCoordinateRow row = Rows[r];
            string color = row.Color ?? Palette[r % Palette.Length];
            StringBuilder points = new();
            for (int a = 0; a < n; a++)
            {
                double value = row.Values.Count > a ? row.Values[a] : min[a];
                points.Append(F(X(a))).Append(',').Append(F(Y(a, value))).Append(' ');
            }

            string css = "dx-parallel-line dx-chart-reveal" + ChartSeries.Emphasis(Highlight, Selected, row.Label);
            bool titled = true;
            builder.OpenElement(30, "polyline");
            builder.SetKey($"row{r}");
            builder.AddAttribute(31, "class", css);
            builder.AddAttribute(32, "points", points.ToString().TrimEnd());
            builder.AddAttribute(33, "fill", "none");
            builder.AddAttribute(34, "stroke", color);

            if (interactive)
            {
                ParallelCoordinateRow captured = row;
                builder.AddAttribute(35, "tabindex", "0");
                builder.AddAttribute(136, "role", "button");
                builder.AddAttribute(36, "aria-label", row.Label);
                ChartSeries.Pressed(builder, 236, Selected, row.Label);
                builder.AddAttribute(37, "onclick", EventCallback.Factory.Create(this, () => OnRowSelected.InvokeAsync(captured)));
                builder.AddAttribute(137, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(
                    this, e => !tip.Escape(e) && e.Key is "Enter" or " " ? OnRowSelected.InvokeAsync(captured) : Task.CompletedTask));
                builder.AddAttribute(1371, "data-dx-nav-keys", string.Empty);   // Space selects without scrolling the page
                builder.AddAttribute(1372, "id", $"{chartId}-p{r}");
                tip.Own(builder, 1373, this, r);
                titled = tip.Mark(builder, 1377, r, row, row.Label, TooltipTemplate is not null);
            }

            if (titled)
            {
                builder.OpenElement(38, "title");
                builder.AddContent(39, row.Label);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, $"{chartId}-p{selection.TipIndex}", TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
