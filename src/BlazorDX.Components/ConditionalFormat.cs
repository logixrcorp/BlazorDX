using System.Globalization;
using BlazorDX.Compute;
using BlazorDX.Primitives.Grid;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// Conditional formatting for one <see cref="DxDataGrid{TRow}"/> column (its <c>ConditionalFormats</c>,
/// keyed by column index) or for the <see cref="DxPivotGrid{TRow}"/> measure (its <c>ConditionalFormat</c>):
/// a data bar, a two- or three-colour scale, an icon set and threshold rules, in any combination.
/// The value always stays as text. A cell given a background colour gets black or white text,
/// whichever contrasts more (never below 4.58:1, so WCAG AA in either theme); icons and matched
/// thresholds carry screen-reader text and a cue other than colour.
/// </summary>
public sealed record ConditionalFormat
{
    /// <summary>A bar along the cell's foot, its length the value's place in the range (from zero, or <see cref="Min"/>).</summary>
    public bool DataBar { get; init; }

    /// <summary>Two or three <c>#rrggbb</c> colours, low to high (the second of three sits at the middle of the range).</summary>
    public IReadOnlyList<string>? ColorScale { get; init; }

    /// <summary>▲, ● or ▼ for the top, middle and bottom third of the range, read as High, Medium or Low.</summary>
    public bool IconSet { get; init; }

    /// <summary>Threshold rules, in order. Each match adds its class and label; the last matching colour wins over the scale.</summary>
    public IReadOnlyList<CellThreshold> Thresholds { get; init; } = [];

    /// <summary>The low end of the range; unset, the lowest value formatted.</summary>
    public double? Min { get; init; }

    /// <summary>The high end of the range; unset, the highest value formatted.</summary>
    public double? Max { get; init; }
}

/// <summary>How a <see cref="CellThreshold"/> compares a value.</summary>
public enum ThresholdOperator
{
    /// <summary>Above <see cref="CellThreshold.Value"/>.</summary>
    GreaterThan,

    /// <summary>Below <see cref="CellThreshold.Value"/>.</summary>
    LessThan,

    /// <summary>From <see cref="CellThreshold.Value"/> to <see cref="CellThreshold.Upper"/>, both included.</summary>
    Between,
}

/// <summary>
/// A threshold rule: a matching cell turns bold (the cue that is not colour), takes
/// <see cref="CssClass"/> and the <see cref="Color"/> background, and screen readers hear
/// <see cref="Label"/> ("above 80" when unset) after the value.
/// </summary>
/// <param name="Operator">The comparison.</param>
/// <param name="Value">The bound, or the lower bound of <see cref="ThresholdOperator.Between"/>.</param>
/// <param name="Upper">The upper bound of <see cref="ThresholdOperator.Between"/>.</param>
public sealed record CellThreshold(ThresholdOperator Operator, double Value, double Upper = double.NaN)
{
    /// <summary>A class added to a matching cell. Its colours are yours to keep at 4.5:1.</summary>
    public string? CssClass { get; init; }

    /// <summary>A <c>#rrggbb</c> background for a matching cell; the text turns black or white to suit it.</summary>
    public string? Color { get; init; }

    /// <summary>What screen readers hear after a matching value.</summary>
    public string? Label { get; init; }

    internal bool Matches(double value) => Operator switch
    {
        ThresholdOperator.GreaterThan => value > Value,
        ThresholdOperator.LessThan => value < Value,
        _ => value >= Value && value <= Upper,
    };
}

/// <summary>
/// Resource-name anchor for the conditional formatting strings both grids render (icon and
/// threshold labels), so they live in one <c>DxConditionalFormatResources.resx</c>.
/// </summary>
public sealed class DxConditionalFormatResources;

/// <summary>What the grids show by a column's format and alignment, besides its cells.</summary>
internal static class GridColumnLook
{
    /// <summary>The class of an end-aligned column's cells, with a leading space, or empty.</summary>
    public static string AlignClass(this GridColumnInfo column) =>
        column.Align == GridColumnAlign.End || (column.Align == GridColumnAlign.Auto && column.IsNumeric) ? " dx-grid-end" : string.Empty;

    /// <summary>A total of the column's values, in the column's format; empty for NaN.</summary>
    public static string Aggregate(this GridColumnInfo? column, GridAggregateKind kind, double value) =>
        double.IsNaN(value) ? string.Empty
        : kind == GridAggregateKind.Count ? value.ToString("N0", column?.Format is null ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture)
        : column.Number(value);

    /// <summary>A number in the column's format, as its cells show theirs.</summary>
    public static string Number(this GridColumnInfo? column, double value) => column?.Format switch
    {
        null => value.ToString("0.##", CultureInfo.InvariantCulture),
        // "D5" and "X" format integers only, and throw for a double.
        ['D' or 'd' or 'X' or 'x' or 'B' or 'b', .. string digits] when digits.All(char.IsAsciiDigit) =>
            value.ToString("0.##", CultureInfo.CurrentCulture),
        string format => value.ToString(format, CultureInfo.CurrentCulture),
    };
}

/// <summary>What a <see cref="ConditionalFormat"/> does to one cell.</summary>
/// <param name="Class">Classes to append to the cell's own, with a leading space.</param>
/// <param name="Style">Inline background and text colour, or empty.</param>
/// <param name="Bar">The data bar's length, 0 to 1, or null for none.</param>
/// <param name="Icon">The icon glyph, or null.</param>
/// <param name="Spoken">Screen-reader text read after the value, or null.</param>
internal readonly record struct CellLook(string Class, string Style, double? Bar, string? Icon, string? Spoken);

/// <summary>Evaluates a <see cref="ConditionalFormat"/> for a cell and renders the cell's content.</summary>
internal sealed class ConditionalFormatter(IServiceProvider services)
{
    private DxStrings<DxConditionalFormatResources>? s;

    private DxStrings<DxConditionalFormatResources> S => s ??= new(services);

    /// <summary>The lowest and highest finite number in <paramref name="values"/>; NaN when there is none.</summary>
    public static (double Min, double Max) Range(IEnumerable<double> values)
    {
        double min = double.NaN, max = double.NaN;
        foreach (double value in values.Where(double.IsFinite))
        {
            min = double.IsNaN(min) ? value : Math.Min(min, value);
            max = double.IsNaN(max) ? value : Math.Max(max, value);
        }

        return (min, max);
    }

    /// <summary>The look of one of a column's cells, or null when no rule touches it (or it holds no number).</summary>
    public CellLook? Look(ConditionalFormat format, double value, (double Min, double Max) data, GridColumnInfo? column)
    {
        if (double.IsNaN(value))
        {
            return null;
        }

        double lo = format.Min ?? data.Min;
        double hi = format.Max ?? data.Max;
        bool ranged = !double.IsNaN(lo) && !double.IsNaN(hi);
        double t = hi > lo ? Math.Clamp((value - lo) / (hi - lo), 0, 1) : 0.5;

        string? background = ranged && format.ColorScale is { } scale ? Scale(scale, t) : null;
        string css = string.Empty;
        List<string> spoken = [];
        string? icon = null;
        if (ranged && format.IconSet)
        {
            (icon, string label) = t >= 0.67 ? ("▲", S["IconHigh", "High"])
                : t >= 0.33 ? ("●", S["IconMedium", "Medium"])
                : ("▼", S["IconLow", "Low"]);
            spoken.Add(label);
        }

        foreach (CellThreshold rule in format.Thresholds.Where(rule => rule.Matches(value)))
        {
            css += $" dx-cf-match {rule.CssClass}".TrimEnd();
            background = rule.Color is null ? background : Hex(Parse(rule.Color));
            spoken.Add(rule.Label ?? rule.Operator switch
            {
                ThresholdOperator.GreaterThan => S["ThresholdAbove", "above {0}", Bound(rule.Value)],
                ThresholdOperator.LessThan => S["ThresholdBelow", "below {0}", Bound(rule.Value)],
                _ => S["ThresholdBetween", "between {0} and {1}", Bound(rule.Value), Bound(rule.Upper)],
            });
        }

        // "182,000, above 150,000": the rule is heard in the format the cell shows.
        object Bound(double bound) => column?.Format is null ? bound : column.Number(bound);

        // The bar grows from zero (or a set Min), so 40 and 50 do not look a world apart. ponytail: a
        // negative value is a short bar, not one drawn the other way from a zero axis; add the axis when asked.
        double origin = format.Min ?? Math.Min(lo, 0);
        double? bar = ranged && format.DataBar ? (hi > origin ? Math.Clamp((value - origin) / (hi - origin), 0, 1) : 1) : null;

        if (background is null && bar is null && icon is null && css.Length == 0)
        {
            return null;
        }

        string style = background is null ? string.Empty : $"background-color:{background};color:{TextOn(background)};";
        return new CellLook(" dx-cf" + css, style, bar, icon, spoken.Count > 0 ? string.Join(", ", spoken) : null);
    }

    /// <summary>Renders a formatted cell's content (icon, value, screen-reader text, data bar) as a region at <paramref name="sequence"/>.</summary>
    public static void Content(RenderTreeBuilder builder, int sequence, string text, CellLook look)
    {
        builder.OpenRegion(sequence);
        if (look.Icon is not null)
        {
            builder.OpenElement(1, "span");
            builder.AddAttribute(2, "class", "dx-cf-icon");
            builder.AddAttribute(3, "aria-hidden", "true");   // read through Spoken, after the value
            builder.AddContent(4, look.Icon);
            builder.CloseElement();
        }

        builder.AddContent(5, text);
        if (look.Spoken is not null)
        {
            builder.OpenElement(6, "span");
            builder.AddAttribute(7, "class", "dx-cf-sr");
            builder.AddContent(8, $", {look.Spoken}");
            builder.CloseElement();
        }

        if (look.Bar is double bar)
        {
            builder.OpenElement(9, "span");
            builder.AddAttribute(10, "class", "dx-cf-bar");
            builder.AddAttribute(11, "aria-hidden", "true");   // the value is the text beside it
            builder.AddAttribute(12, "style", string.Create(CultureInfo.InvariantCulture, $"inline-size:{bar * 100:0.#}%"));
            builder.CloseElement();
        }

        builder.CloseRegion();
    }

    /// <summary>
    /// Black or white, whichever contrasts more with <paramref name="background"/>; null when that is
    /// not a #rrggbb or #rgb colour.
    /// </summary>
    internal static string? TextOn(string background)
    {
        if (TryParse(background) is not { } colour)
        {
            return null;
        }

        // WCAG 2 contrast is (L1 + 0.05) / (L2 + 0.05). Against black that is (L + 0.05) / 0.05, against
        // white 1.05 / (L + 0.05); the larger of the two is never below 4.58, where they cross.
        double l = Luminance(colour);
        return (l + 0.05) / 0.05 >= 1.05 / (l + 0.05) ? "#000000" : "#ffffff";
    }

    private static double Luminance((int R, int G, int B) c) =>
        (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));

    private static double Linear(int channel)
    {
        double v = channel / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    // Interpolates in sRGB between the stops. ponytail: three stops meet at the middle of the range, not
    // at the median or a set value (Excel's 50th percentile); add a Mid when a diverging scale needs zero.
    private static string Scale(IReadOnlyList<string> stops, double t)
    {
        if (stops.Count is not (2 or 3))
        {
            throw new ArgumentException($"A ColorScale takes two or three colours, not {stops.Count}.", nameof(stops));
        }

        (string from, string to, double at) = stops.Count == 2 ? (stops[0], stops[1], t)
            : t <= 0.5 ? (stops[0], stops[1], t * 2) : (stops[1], stops[2], (t * 2) - 1);
        (int R, int G, int B) a = Parse(from), b = Parse(to);
        return Hex((Mix(a.R, b.R, at), Mix(a.G, b.G, at), Mix(a.B, b.B, at)));
    }

    private static int Mix(int a, int b, double t) => (int)Math.Round(a + ((b - a) * t));

    private static string Hex((int R, int G, int B) c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    // Colours are parsed and re-emitted, never echoed, so nothing but a hex colour reaches the style attribute.
    private static (int R, int G, int B) Parse(string color) =>
        TryParse(color) ?? throw new ArgumentException($"\"{color}\" is not a #rrggbb or #rgb colour.", nameof(color));

    private static (int R, int G, int B)? TryParse(string color)
    {
        string hex = color.Length == 4 && color[0] == '#'
            ? string.Concat(color[1], color[1], color[2], color[2], color[3], color[3])
            : color.Length == 7 && color[0] == '#' ? color[1..] : string.Empty;
        return int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb) && hex.Length == 6
            ? ((rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff)
            : null;
    }
}
