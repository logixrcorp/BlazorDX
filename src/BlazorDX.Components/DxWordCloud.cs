using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// A word cloud: words sized by <see cref="WordCloudEntry.Weight"/>, spiral-packed
/// (<see cref="WordCloudLayout"/>) so they fill the available space without overlapping. A word
/// that can't find room within the chart's bounds is silently dropped by the layout — no
/// truncation error, it just doesn't appear (a caller with a `Words.Count` vs. rendered-count
/// mismatch can detect this). Pure SVG; styling via dx-chart.css.
/// </summary>
public sealed class DxWordCloud : ComponentBase
{
    private static readonly string[] Palette =
        ["#2563eb", "#16a34a", "#d97706", "#dc2626", "#7c3aed", "#0891b2", "#db2777", "#65a30d"];

    [Parameter, EditorRequired] public IReadOnlyList<WordCloudEntry> Words { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 360;

    [Parameter] public double MinFontSize { get; set; } = 12;

    [Parameter] public double MaxFontSize { get; set; } = 56;

    [Parameter] public string? Class { get; set; }

    [Parameter] public EventCallback<WordCloudEntry> OnWordSelected { get; set; }

    /// <summary>The words to highlight, by <see cref="WordCloudEntry.Text"/>: the rest fade, these are underlined (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected words, by <see cref="WordCloudEntry.Text"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>The tooltip's content for a word, over its <see cref="WordCloudEntry"/> (see <see cref="DxTreemap.TooltipTemplate"/>).</summary>
    [Parameter] public RenderFragment<WordCloudEntry>? TooltipTemplate { get; set; }

    private readonly string chartId = $"dx-wordcloud-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<WordCloudEntry> tip;

    public DxWordCloud() => tip = new(selection, $"{chartId}-tip");

    private bool Interactive => OnWordSelected.HasDelegate || TooltipTemplate is not null;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        bool interactive = Interactive;
        List<WordCloudInput> inputs = Words.Select(w => new WordCloudInput(w.Text, w.Weight)).ToList();
        IReadOnlyList<WordCloudPlacement> placements = WordCloudLayout.Compute(inputs, Width, Height, MinFontSize, MaxFontSize);

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        // An img may not hold focusable buttons (nested-interactive), so an interactive cloud is an
        // application, as DxSunburst is.
        builder.AddAttribute(5, "role", interactive ? "application" : "img");
        builder.AddAttribute(6, "aria-label", S["WordCloudLabel", "Word cloud with {0} of {1} words placed", placements.Count, Words.Count]);

        for (int i = 0; i < placements.Count; i++)
        {
            WordCloudPlacement p = placements[i];
            WordCloudEntry word = Words[p.Index];
            string color = word.Color ?? Palette[p.Index % Palette.Length];
            string title = $"{word.Text}: {ChartSeries.Num(word.Weight)}";
            bool titled = true;

            builder.OpenElement(10, "text");
            builder.SetKey(p.Index);
            builder.AddAttribute(11, "class", "dx-wordcloud-word dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, word.Text));
            builder.AddAttribute(12, "x", F(p.X));
            builder.AddAttribute(13, "y", F(p.Y));
            builder.AddAttribute(14, "font-size", F(p.FontSize));
            builder.AddAttribute(15, "fill", color);
            builder.AddAttribute(16, "text-anchor", "middle");
            builder.AddAttribute(17, "dominant-baseline", "middle");
            builder.AddAttribute(18, "style", $"animation-delay:{i * 20}ms");

            if (interactive)
            {
                WordCloudEntry captured = word;
                builder.AddAttribute(19, "tabindex", "0");
                builder.AddAttribute(191, "role", "button");   // named by its <title>, "word: weight"
                ChartSeries.Pressed(builder, 192, Selected, word.Text);
                builder.AddAttribute(20, "onclick", EventCallback.Factory.Create(this, () => OnWordSelected.InvokeAsync(captured)));
                builder.AddAttribute(201, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(
                    this, e => !tip.Escape(e) && e.Key is "Enter" or " " ? OnWordSelected.InvokeAsync(captured) : Task.CompletedTask));
                builder.AddAttribute(202, "data-dx-nav-keys", string.Empty);   // Space selects without scrolling the page
                builder.AddAttribute(203, "id", $"{chartId}-p{i}");
                tip.Own(builder, 204, this, i);
                titled = tip.Mark(builder, 208, i, word, title, TooltipTemplate is not null);
                if (!titled)
                {
                    builder.AddAttribute(209, "aria-label", title);   // the name its title gave it
                }
            }

            builder.AddContent(21, word.Text);
            if (titled)
            {
                builder.OpenElement(22, "title");
                builder.AddContent(23, title);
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
