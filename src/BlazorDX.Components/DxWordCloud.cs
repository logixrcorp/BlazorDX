using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A word cloud: words sized by <see cref="WordCloudEntry.Weight"/>, spiral-packed
/// (<see cref="WordCloudLayout"/>) so they fill the available space without overlapping. A word
/// that can't find room within the chart's bounds is silently dropped by the layout — no
/// truncation error, it just doesn't appear (a caller with a `Words.Count` vs. rendered-count
/// mismatch can detect this). Pure SVG; styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The cloud is one tab stop, as a Power BI visual is: the arrow keys, Home and End move between the
/// placed words, largest first, and the active or hovered word shows its tooltip. Wiring
/// <see cref="OnWordSelected"/> or <see cref="OnSelected"/> makes the words buttons that a click, Enter or Space select
/// (with Ctrl, a multi-select); otherwise each
/// is a named image. Until the page is interactive (static rendering, or before hydration), and inside another chart's tooltip, the cloud is an
/// image whose words keep their SVG titles.
/// </remarks>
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

    /// <summary>
    /// Raised on click or Enter/Space when a word is the active one, with the word as you listed it. It does not say
    /// whether Ctrl was held: <see cref="OnSelected"/> does.
    /// </summary>
    [Parameter] public EventCallback<WordCloudEntry> OnWordSelected { get; set; }

    /// <summary>
    /// Raised after <see cref="OnWordSelected"/>, with the word in <see cref="ChartItemEventArgs{T}.Item"/>, and
    /// <see cref="ChartItemEventArgs{T}.MultiSelect"/> set for Ctrl+click, Ctrl+Enter and Ctrl+Space (Cmd+click on a Mac),
    /// Power BI's multi-select. Wiring either makes the words buttons.
    /// </summary>
    [Parameter] public EventCallback<ChartItemEventArgs<WordCloudEntry>> OnSelected { get; set; }

    /// <summary>The words to highlight, by <see cref="WordCloudEntry.Text"/>: the rest fade, these are underlined (see <see cref="DxBarChart.Highlight"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The selected words, by <see cref="WordCloudEntry.Text"/> (see <see cref="DxBarChart.Selected"/>).</summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a word, over its <see cref="WordCloudEntry"/> (see <see cref="DxBarChart.TooltipTemplate"/>).
    /// It opens on hover, when the arrow keys make the word active, and on Ctrl+H; unset, the tooltip shows the word
    /// and its weight.
    /// </summary>
    [Parameter] public RenderFragment<WordCloudEntry>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a word shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the cloud stays a tab stop whose
    /// arrow keys move between its named words; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a word shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// the word, and <see cref="ChartField.Y"/>, its weight ("Topic: data, Mentions: 100").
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

    private readonly string chartId = $"dx-wordcloud-{Guid.NewGuid():N}";
    private readonly ChartSelectionPrimitive selection = new();
    private readonly ChartTip<WordCloudEntry> tip;

    public DxWordCloud() => tip = new(selection, $"{chartId}-tip");

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        List<WordCloudInput> inputs = Words.Select(w => new WordCloudInput(w.Text, w.Weight)).ToList();
        IReadOnlyList<WordCloudPlacement> placements = WordCloudLayout.Compute(inputs, Width, Height, MinFontSize, MaxFontSize);

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-chart {Class}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "class", "dx-chart-svg");
        builder.AddAttribute(4, "viewBox", $"0 0 {Width} {Height}");
        builder.AddAttribute(6, "aria-label", S["WordCloudLabel", "Word cloud with {0} of {1} words placed", placements.Count, Words.Count]);
        tip.Target(builder, 40, this, () => RendererInfo, InTooltip, ShowTooltips, placements.Count, WordId,
            ChartSeries.Select(OnWordSelected, OnSelected, i => Words[placements[i].Index]));

        for (int i = 0; i < placements.Count; i++)
        {
            WordCloudPlacement p = placements[i];
            WordCloudEntry word = Words[p.Index];
            string color = word.Color ?? Palette[p.Index % Palette.Length];
            string title = ChartSeries.Label(S, FieldNames, (ChartField.Category, word.Text), (ChartField.Y, Num(word.Weight)));

            builder.OpenElement(10, "text");
            builder.SetKey(p.Index);
            builder.AddAttribute(11, "class", "dx-wordcloud-word dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, word.Text) + tip.State(i));
            builder.AddAttribute(12, "x", F(p.X));
            builder.AddAttribute(13, "y", F(p.Y));
            builder.AddAttribute(14, "font-size", F(p.FontSize));
            builder.AddAttribute(15, "fill", color);
            builder.AddAttribute(16, "text-anchor", "middle");
            builder.AddAttribute(17, "dominant-baseline", "middle");
            builder.AddAttribute(18, "style", $"animation-delay:{i * 20}ms");
            bool titled = tip.Point(builder, 30, this, i, WordId(i), word, title, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 192, Selected, word.Text);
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
        tip.Render(builder, 980, this, WordId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight);
        builder.CloseElement();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private string WordId(int index) => $"{chartId}-p{index}";
}
