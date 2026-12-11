using System.Text;
using BlazorDX.Primitives.Diagnostics;

namespace BlazorDX.Primitives.Grid;

/// <summary>
/// CSV export for <see cref="DataGridPrimitive{TRow}"/>. Kept in its own partial so
/// the core grid file stays under the 1000-line cap (this is the export concern,
/// not the data/ordering concern).
/// </summary>
/// <typeparam name="TRow">The row type, bound through a generated accessor.</typeparam>
public partial class DataGridPrimitive<TRow>
{
    private const int ExportPageSize = 1000;

    /// <summary>
    /// Builds RFC 4180 CSV of the grid in display-column order over the currently
    /// filtered rows of <c>Items</c> in their sorted order. Cell text comes from the generated
    /// accessor — no reflection. Hidden columns, group headers, and aggregates are
    /// excluded. A remote grid holds only a window of rows; its export button
    /// (<see cref="ExportCsvAsync"/>) fetches every row from the data source.
    /// </summary>
    protected string BuildCsv() => BuildCsv(VisibleItems());

    private string BuildCsv(IReadOnlyList<TRow> rows)
    {
        StringBuilder csv = new();
        AppendCsvRow(csv, display => Columns[ColumnOrder[display]].Header);
        foreach (TRow row in rows)
        {
            AppendCsvRow(csv, display => Accessor.GetCellText(row, ColumnOrder[display]));
        }

        return csv.ToString();
    }

    /// <summary>Generates the CSV of every row that passes the filters and triggers a client-side download.</summary>
    protected async Task ExportCsvAsync()
    {
        if (await ExportRowsAsync() is { } rows)
        {
            await Dom.DownloadTextAsync(ExportFileName, CsvWriter.MimeType, BuildCsv(rows));
        }
    }

    // The rows that pass the filters, in the sort's order. A remote grid holds only a window of them, so it
    // pages through the data source with the grid's sort and filters; null when the source fails (reported).
    // ponytail: every matching row is held in memory for the export; stream pages to the writers if sources outgrow that.
    private async Task<IReadOnlyList<TRow>?> ExportRowsAsync()
    {
        if (DataSource is null)
        {
            return VisibleItems();
        }

        (GridSortKey[] sort, GridColumnFilter[] filters) = (BuildRemoteSort(), BuildRemoteFilters());
        List<TRow> rows = [];
        try
        {
            while (true)
            {
                GridDataPage<TRow> page = await DataSource.GetRowsAsync(
                    new GridDataRequest(rows.Count, ExportPageSize, sort, filters), CancellationToken.None);
                rows.AddRange(page.Rows);
                if (page.Rows.Count == 0 || rows.Count >= page.TotalCount)
                {
                    return rows;
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.TryReportError("DxDataGrid.RemoteExport", ex.Message, ex);
            if (OnDataError.HasDelegate)
            {
                await OnDataError.InvokeAsync(ex);
            }

            return null;
        }
    }

    private List<TRow> VisibleItems() => [.. visibleOrder.Select(rowIndex => Items[rowIndex])];

    private void AppendCsvRow(StringBuilder csv, Func<int, string> cell)
    {
        bool first = true;
        for (int display = 0; display < Columns.Count; display++)
        {
            if (IsColumnHidden(ColumnOrder[display]))   // exclude hidden columns from export
            {
                continue;
            }

            if (!first)
            {
                csv.Append(',');
            }

            first = false;
            csv.Append(CsvWriter.Escape(Field(cell(display))));
        }

        csv.Append("\r\n");
    }

    // Applies formula-injection neutralization (when enabled) before any CSV/TSV quoting.
    private string Field(string value) => SanitizeExportFormulas ? CsvWriter.NeutralizeFormula(value) : value;

    /// <summary>
    /// Builds tab-separated text (header + rows) for the clipboard. Copies the
    /// selected rows, or all visible rows of <c>Items</c> when nothing is selected. Hidden columns
    /// are excluded; tabs/newlines inside cells collapse to spaces.
    /// </summary>
    protected string BuildSelectionTsv() =>
        BuildTsv(selectedRows.Count > 0 ? [.. rowOrder.Where(selectedRows.Contains).Select(rowIndex => Items[rowIndex])] : VisibleItems());

    private string BuildTsv(IReadOnlyList<TRow> rows)
    {
        StringBuilder tsv = new();
        AppendTsvRow(tsv, display => Columns[ColumnOrder[display]].Header);
        foreach (TRow row in rows)
        {
            AppendTsvRow(tsv, display => Accessor.GetCellText(row, ColumnOrder[display]));
        }

        return tsv.ToString();
    }

    /// <summary>
    /// Copies <see cref="BuildSelectionTsv"/> to the system clipboard, reporting a failure. A remote grid,
    /// which has no selection, copies every row that passes the filters, fetched from the data source.
    /// </summary>
    protected async Task CopySelectionAsync()
    {
        string? tsv = !RemoteMode ? BuildSelectionTsv() : await ExportRowsAsync() is { } rows ? BuildTsv(rows) : null;
        if (tsv is null)
        {
            return;   // the source failed, which ExportRowsAsync reported
        }

        bool ok = await Dom.WriteClipboardAsync(tsv);
        if (!ok)
        {
            Diagnostics.TryReportError("DxDataGrid.Clipboard", "Clipboard write failed (no permission, an insecure context, or not running in the browser).");
        }
    }

    private void AppendTsvRow(StringBuilder tsv, Func<int, string> cell)
    {
        bool first = true;
        for (int display = 0; display < Columns.Count; display++)
        {
            if (IsColumnHidden(ColumnOrder[display]))
            {
                continue;
            }

            if (!first)
            {
                tsv.Append('\t');
            }

            first = false;
            tsv.Append(Field(cell(display)).Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '));
        }

        tsv.Append('\n');
    }
}
