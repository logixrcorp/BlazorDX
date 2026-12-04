using System.Globalization;
using System.Text;

namespace BlazorDX.Primitives.Grid;

/// <summary>
/// The RFC 4180 CSV that DxDataGrid's export writes: a header row, then one row per item, CRLF line
/// ends, a field holding a comma, quote or line break quoted with its quotes doubled, and a field a
/// spreadsheet would run as a formula prefixed with <c>'</c> (CWE-1236).
/// </summary>
public static class CsvWriter
{
    /// <summary>The media type a .csv download is given.</summary>
    public const string MimeType = "text/csv;charset=utf-8";

    /// <summary>
    /// The CSV of <paramref name="headers"/> then <paramref name="rows"/>, every field neutralized
    /// and quoted as described on <see cref="CsvWriter"/>.
    /// </summary>
    public static string Write(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        StringBuilder csv = new();
        AppendRow(csv, headers);
        foreach (IReadOnlyList<string> row in rows)
        {
            AppendRow(csv, row);
        }

        return csv.ToString();
    }

    private static void AppendRow(StringBuilder csv, IReadOnlyList<string> cells)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                csv.Append(',');
            }

            csv.Append(Escape(NeutralizeFormula(cells[i])));
        }

        csv.Append("\r\n");
    }

    // CSV/Formula injection (CWE-1236): when a spreadsheet opens a CSV/TSV, a cell whose first
    // character is one of these is evaluated as a formula or command. Prefixing a single quote
    // forces the cell to text and defeats it, while leaving the visible value otherwise intact.
    internal static string NeutralizeFormula(string value)
    {
        if (value.Length == 0)
        {
            return value;
        }

        char first = value[0];
        if (first is not ('=' or '+' or '-' or '@' or '\t' or '\r' or '\n'))
        {
            return value;
        }

        // A leading + or - on an otherwise-numeric value is a signed number, not a formula — don't
        // mangle legitimate data. '=', '@', and the control characters are never valid leading data.
        if (first is '+' or '-'
            && double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out _))
        {
            return value;
        }

        return "'" + value;
    }

    internal static string Escape(string value)
    {
        // Quote fields containing a delimiter, quote, or newline; double inner quotes.
        if (value.IndexOfAny([',', '"', '\n', '\r']) < 0)
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
