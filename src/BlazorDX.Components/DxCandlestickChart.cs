using System.Globalization;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A candlestick (OHLC) chart: a high-low wick and an open-close body per candle,
/// coloured up or down. Reuses the shared <see cref="ChartPoint"/> model: <see cref="ChartPoint.Category"/>
/// is the candle's label and <see cref="ChartPoint.Y"/>/<see cref="ChartPoint.Y2"/>/
/// <see cref="ChartPoint.Y3"/>/<see cref="ChartPoint.Y4"/> are Open/High/Low/Close. Pure SVG;
/// styling via dx-chart.css.
/// </summary>
/// <remarks>
/// The chart is one tab stop, as a Power BI visual is (see <see cref="DxBarChart"/>'s remarks): the arrow keys,
/// Home and End move between the candles, each a named image (the whole wick and body group), and the active or
/// hovered candle shows its tooltip (<see cref="ShowTooltips"/>). Wiring <see cref="OnPointSelected"/> makes the
/// candles buttons that a click, Enter or Space select. Until the page is interactive (static rendering, or before
/// hydration), and inside another chart's tooltip, the chart is an image whose candles keep their SVG titles.
/// </remarks>
public sealed class DxCandlestickChart : ComponentBase
{
    /// <summary>The candles, left to right.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<ChartPoint> Points { get; set; } = [];

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 280;

    /// <summary>Colour for candles that closed at or above their open.</summary>
    [Parameter] public string UpColor { get; set; } = "#16a34a";

    /// <summary>Colour for candles that closed below their open.</summary>
    [Parameter] public string DownColor { get; set; } = "#dc2626";

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised on click or Enter/Space when a candle is the active (keyboard-focused) point; Ctrl+click, Ctrl+Enter and
    /// Ctrl+Space raise it with <see cref="ChartPointEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<ChartPointEventArgs> OnPointSelected { get; set; }

    [Parameter] public EventCallback<ChartPointEventArgs> OnPointHovered { get; set; }

    /// <inheritdoc cref="DxBarChart.Highlight"/>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <inheritdoc cref="DxBarChart.Selected"/>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a candle, over its point (see <see cref="DxBarChart.TooltipTemplate"/>). It opens on
    /// hover, when the arrow keys make the candle active, and on Ctrl+H; unset, the tooltip shows the candle's label
    /// (its category, open, high, low and close).
    /// </summary>
    [Parameter] public RenderFragment<ChartPoint>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a candle shows its tooltip, and its SVG <c>title</c> until then (see <see cref="DxBarChart.ShowTooltips"/>).
    /// False turns both off. On an interactive page, outside another chart's tooltip, the chart stays a tab stop
    /// whose arrow keys move between its named candles; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a candle shows (see <see cref="DxBarChart.FieldNames"/>): <see cref="ChartField.Category"/>,
    /// then <see cref="ChartField.Y"/>, <see cref="ChartField.Y2"/>, <see cref="ChartField.Y3"/> and
    /// <see cref="ChartField.Y4"/>, its open, high, low and close ("Day: Mon, Open: 10, High: 12, Low: 9, Close: 11"). A
    /// price the map leaves out keeps its word ("high 12"). Null (the default) reads "Mon: open 10, high 12, low 9, close 11".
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
    private readonly string chartId = $"dx-candle-{Guid.NewGuid():N}";
    private readonly ChartTip<ChartPoint> tip;

    public DxCandlestickChart() => tip = new(selection, $"{chartId}-tip");

    private const double Pad = 12;

    // Open/High/Low/Close for a point, with High/Low/Close defensively falling back to Open so a
    // malformed candle (e.g. constructed with only Y set) degenerates to a flat doji rather than
    // producing a nonsensical wick.
    private static (double Open, double High, double Low, double Close) Ohlc(ChartPoint p) =>
        (p.Y, p.Y2 ?? p.Y, p.Y3 ?? p.Y, p.Y4 ?? p.Y);

    protected override void OnParametersSet() => selection.ClampTo(Points.Count);

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxChartResources>? s;

    private DxStrings<DxChartResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        int n = Points.Count;
        double min = double.MaxValue;
        double max = double.MinValue;
        foreach (ChartPoint p in Points)
        {
            (_, double high, double low, _) = Ohlc(p);
            min = Math.Min(min, low);
            max = Math.Max(max, high);
        }

        if (n == 0)
        {
            min = 0;
            max = 1;
        }

        double span = Math.Max(1e-9, max - min);
        double plotH = Height - (2 * Pad);
        double slot = n > 0 ? (Width - (2 * Pad)) / n : Width;
        double bodyW = Math.Max(2, slot * 0.6);

        double Y(double v) => Height - Pad - ((v - min) / span * plotH);

        builder.OpenElement(0, "svg");
        builder.AddAttribute(1, "xmlns", "http://www.w3.org/2000/svg");
        builder.AddAttribute(2, "class", $"dx-chart-svg dx-candlestick {Class}".TrimEnd());
        builder.AddAttribute(3, "viewBox", Inv($"0 0 {Width} {Height}"));
        tip.Target(builder, 4, this, () => RendererInfo, InTooltip, ShowTooltips, n, PointId,
            OnPointSelected.HasDelegate ? SelectAsync : null, OnPointHovered.HasDelegate ? HoverAsync : null);
        builder.AddAttribute(11, "aria-label", S["CandlestickChartLabel", "Candlestick chart with {0} candles", n]);

        for (int i = 0; i < n; i++)
        {
            (double open, double high, double low, double close) = Ohlc(Points[i]);
            double x = Pad + (i * slot) + (slot / 2);
            bool up = close >= open;
            string color = up ? UpColor : DownColor;
            string label = FieldNames is null
                ? S["CandlestickPointLabel", "{0}: open {1}, high {2}, low {3}, close {4}", Points[i].Category ?? string.Empty,
                    Num(open), Num(high), Num(low), Num(close)]
                : ChartSeries.Label(S, FieldNames, (ChartField.Category, Points[i].Category), Price(ChartField.Y, open, S["CandlestickOpen", "open {0}", Num(open)]),
                    Price(ChartField.Y2, high, S["CandlestickHigh", "high {0}", Num(high)]),
                    Price(ChartField.Y3, low, S["CandlestickLow", "low {0}", Num(low)]),
                    Price(ChartField.Y4, close, S["CandlestickClose", "close {0}", Num(close)]));

            builder.OpenElement(20, "g");
            builder.SetKey(i);
            builder.AddAttribute(21, "class", "dx-candle dx-chart-drawin" + ChartSeries.Emphasis(Highlight, Selected, ChartSeries.Key(Points[i]), Points[i].Series) + tip.State(i));
            builder.AddAttribute(121, "style", Inv($"animation-delay:{i * 25}ms"));
            bool titled = tip.Point(builder, 122, this, i, PointId(i), Points[i], label, TooltipTemplate is not null);
            if (tip.Selects)
            {
                ChartSeries.Pressed(builder, 223, Selected, ChartSeries.Key(Points[i]), Points[i].Series);
            }

            // Wick (high → low).
            builder.OpenElement(27, "line");
            builder.AddAttribute(28, "x1", Inv($"{x:0.#}"));
            builder.AddAttribute(29, "y1", Inv($"{Y(high):0.#}"));
            builder.AddAttribute(30, "x2", Inv($"{x:0.#}"));
            builder.AddAttribute(31, "y2", Inv($"{Y(low):0.#}"));
            builder.AddAttribute(32, "stroke", color);
            builder.CloseElement();

            // Body (open ↔ close); ensure a minimum height so dojis stay visible.
            double top = Y(Math.Max(open, close));
            double bottom = Y(Math.Min(open, close));
            double h = Math.Max(1, bottom - top);
            builder.OpenElement(33, "rect");
            builder.AddAttribute(34, "x", Inv($"{x - (bodyW / 2):0.#}"));
            builder.AddAttribute(35, "y", Inv($"{top:0.#}"));
            builder.AddAttribute(36, "width", Inv($"{bodyW:0.#}"));
            builder.AddAttribute(37, "height", Inv($"{h:0.#}"));
            builder.AddAttribute(38, "fill", color);

            if (titled)
            {
                builder.OpenElement(39, "title");
                builder.AddContent(40, label);
                builder.CloseElement();
            }

            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
        tip.Render(builder, 980, this, PointId(selection.TipIndex), TooltipTemplate);
        ChartSeries.Announce(builder, 990, Selected, Highlight, ChartSeries.NameOf(Points));
    }

    private static string Inv(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

    // A price as FieldNames shows it: after its field's name, or after its word where the map leaves the field out.
    private (ChartField, string?) Price(ChartField field, double value, string worded) =>
        (field, FieldNames!.ContainsKey(field) ? Num(value) : worded);

    // ---- Interaction ----

    private string PointId(int index) => $"{chartId}-p{index}";

    private Task SelectAsync(int index, bool multi) =>
        OnPointSelected.InvokeAsync(new ChartPointEventArgs(index, Points[index]) { MultiSelect = multi });

    private Task HoverAsync(int index) =>
        OnPointHovered.InvokeAsync(new ChartPointEventArgs(index, index >= 0 && index < Points.Count ? Points[index] : default));
}
