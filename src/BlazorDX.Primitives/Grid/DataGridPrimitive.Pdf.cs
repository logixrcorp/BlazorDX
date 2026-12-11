namespace BlazorDX.Primitives.Grid;

/// <summary>
/// PDF export for <see cref="DataGridPrimitive{TRow}"/>. Sits beside the CSV and
/// Excel exports so the core grid file stays under the 1000-line cap; the actual
/// PDF generation lives in <see cref="PdfWriter"/>.
/// </summary>
/// <typeparam name="TRow">The row type, bound through a generated accessor.</typeparam>
public partial class DataGridPrimitive<TRow>
{
    /// <summary>
    /// Builds a paginated table PDF of the grid in display-column order over the
    /// currently filtered rows in their sorted order. A cell prints what it shows, in
    /// its column's format, or its value where the column shows a character the PDF's font
    /// lacks; the CSV and Excel exports keep the value. Hidden columns, group headers, and
    /// aggregates are excluded, as they are there. It covers the rows of <c>Items</c>; a remote
    /// grid's export button (<see cref="ExportPdfAsync"/>) fetches its rows from the data source.
    /// </summary>
    protected byte[] BuildPdf() => BuildPdf(VisibleItems());

    private byte[] BuildPdf(IReadOnlyList<TRow> source)
    {
        List<string> headers = new();
        List<int> exportedColumns = new();
        for (int display = 0; display < Columns.Count; display++)
        {
            int column = ColumnOrder[display];
            if (IsColumnHidden(column))   // exclude hidden columns from export
            {
                continue;
            }

            exportedColumns.Add(column);
            headers.Add(Columns[column].Header);
        }

        // By column, so that one never mixes a date as it shows with a month-first value.
        bool[] asShown = [.. exportedColumns.Select(column => Columns[column].Format is null
            || source.All(row => PdfWriter.Prints(CellText(row, column))))];

        List<IReadOnlyList<string>> rows = new();
        foreach (TRow row in source)
        {
            string[] cells = new string[exportedColumns.Count];
            for (int c = 0; c < exportedColumns.Count; c++)
            {
                cells[c] = asShown[c]
                    ? CellText(row, exportedColumns[c])
                    : Accessor.GetCellText(row, exportedColumns[c]);
            }

            rows.Add(cells);
        }

        return PdfWriter.Write(headers, rows);
    }

    /// <summary>Generates the PDF of every row that passes the filters and triggers a client-side download.</summary>
    protected async Task ExportPdfAsync()
    {
        if (await ExportRowsAsync() is { } rows)
        {
            await Dom.DownloadBytesAsync(PdfFileName, PdfWriter.MimeType, BuildPdf(rows));
        }
    }
}
