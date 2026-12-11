using System.Globalization;

namespace BlazorDX.Primitives.Grid;

// Finding and editing a cell by what its column's format shows; beside the core grid file, which stays under the 1000-line cap.
public partial class DataGridPrimitive<TRow>
{
    // What a formatted number shows and what finds it, by column and by the value's text. A filter reads every row on
    // every key, and the browser's interpreter takes a second to format 100,000 numbers.
    private readonly Dictionary<int, Dictionary<string, (string Shown, string Search)>> numberTexts = new();
    private (object?, object?) numberTextsOf;

    private bool IsFormattedNumber(int columnIndex) => Columns[columnIndex] is { IsNumeric: true, Format: not null };

    private Func<TRow, (string Shown, string Search)> NumberText(int columnIndex)
    {
        (object?, object?) source = (Accessor, CultureInfo.CurrentCulture);
        if (numberTextsOf != source)
        {
            numberTextsOf = source;
            numberTexts.Clear();
        }

        // Rows whose values keep changing would fill it without end.
        if (!numberTexts.TryGetValue(columnIndex, out Dictionary<string, (string, string)>? texts) || texts.Count > Items.Count)
        {
            numberTexts[columnIndex] = texts = new();
        }

        return row =>
        {
            string value = Accessor.GetCellText(row, columnIndex);
            if (!texts.TryGetValue(value, out (string, string) text))
            {
                string shown = CellText(row, columnIndex);
                string edited = EditText(row, columnIndex);
                texts[value] = text = (shown, GridColumnInfo.Typed(edited.Contains(shown) ? edited : $"{shown}\n{edited}"));
            }

            return text;
        };
    }

    // The rows whose cell holds the text typed in a column's filter. A formatted number is found as it shows and as its
    // editor writes it: "182.000" and "182000" both find a German 182.000. A date is found only as it shows: its
    // invariant text has the month first, so "01/02/2026" would find 2 January as well as a British 1 February.
    private Predicate<TRow> TextFilter(int columnIndex, string text)
    {
        if (Columns[columnIndex].Format is null)
        {
            return row => Accessor.GetCellText(row, columnIndex).Contains(text, StringComparison.OrdinalIgnoreCase);
        }

        text = GridColumnInfo.Typed(text);
        if (!IsFormattedNumber(columnIndex))
        {
            return row => GridColumnInfo.Typed(CellText(row, columnIndex)).Contains(text, StringComparison.OrdinalIgnoreCase);
        }

        Func<TRow, (string Shown, string Search)> number = NumberText(columnIndex);
        return row => number(row).Search.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    // The rows that show none of the texts unchecked in a column's filter menu.
    private Predicate<TRow> ValueFilter(int columnIndex, HashSet<string> excluded)
    {
        if (!IsFormattedNumber(columnIndex))
        {
            return row => !excluded.Contains(CellText(row, columnIndex));
        }

        Func<TRow, (string Shown, string Search)> number = NumberText(columnIndex);
        return row => !excluded.Contains(number(row).Shown);
    }

    // A formatted number shows in the current culture, so it is edited in it: "190.000" typed over a German
    // "182.000" is 190000, which the accessor's invariant parse would read as 190.
    private string EditText(TRow row, int columnIndex)
    {
        string value = Accessor.GetCellText(row, columnIndex);
        return IsFormattedNumber(columnIndex) ? value.Replace(".", Separators(columnIndex).Point) : value;
    }

    // Null refuses the text: a group separator where the culture writes none is another culture's decimal point, so a
    // German "12.5" leaves the cell as it was rather than making it 125.
    private string? InvariantText(string typed, int columnIndex)
    {
        if (!IsFormattedNumber(columnIndex))
        {
            return typed;
        }

        (string group, string point, int[] sizes) = Separators(columnIndex);
        (typed, group) = (GridColumnInfo.Typed(typed), GridColumnInfo.Typed(group));
        return NumberGroups.Fit(typed, group, sizes) ? string.Concat(typed.Split(group)).Replace(GridColumnInfo.Typed(point), ".") : null;
    }

    // Austria, for one, writes 182 000 as a number and 182.000 as a price.
    private (string Group, string Point, int[] Sizes) Separators(int columnIndex)
    {
        NumberFormatInfo format = CultureInfo.CurrentCulture.NumberFormat;
        return Columns[columnIndex].Format is ['C' or 'c', .. string digits] && digits.All(char.IsAsciiDigit)
            ? (format.CurrencyGroupSeparator, format.CurrencyDecimalSeparator, format.CurrencyGroupSizes)
            : (format.NumberGroupSeparator, format.NumberDecimalSeparator, format.NumberGroupSizes);
    }
}
