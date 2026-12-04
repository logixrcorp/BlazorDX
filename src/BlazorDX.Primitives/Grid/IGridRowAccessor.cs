using System.Text;

namespace BlazorDX.Primitives.Grid;

/// <summary>Describes one grid column. Emitted by the source generator.</summary>
/// <param name="Header">Column header text.</param>
/// <param name="Order">Left-to-right position.</param>
/// <param name="IsNumeric">Whether the column's values are numeric (and sortable by the Rust kernels).</param>
public sealed record GridColumnInfo(string Header, int Order, bool IsNumeric)
{
    /// <summary>The column's <see cref="GridColumnAttribute.Format"/>, or null when it has none.</summary>
    public string? Format { get; init; }

    /// <summary>The column's <see cref="GridColumnAttribute.Align"/>.</summary>
    public GridColumnAlign Align { get; init; }

    // Cultures write numbers with marks no keyboard types and the PDF's font lacks: the no-break spaces of French,
    // the ’ of Swiss German, the minus sign of Swedish, and the separators and direction marks of Arabic and Persian.
    internal static string Typed(string text) => Ascii.IsValid(text)
        ? text
        : text.Replace('\u202f', ' ').Replace('\u00a0', ' ').Replace('’', '\'').Replace('\u2212', '-')
            .Replace('\u066c', ',').Replace('\u066b', '.').Replace('\u066a', '%')
            .Replace("\u200e", null).Replace("\u200f", null).Replace("\u061c", null);
}

/// <summary>
/// Strongly-typed, reflection-free access to a row type's columns. The source
/// generator implements this for every <see cref="GridRowAttribute"/> type, so
/// the grid reads cell text and numeric values through generated <c>switch</c>
/// expressions rather than <c>PropertyInfo.GetValue</c>.
/// </summary>
/// <typeparam name="TRow">The row type being bound.</typeparam>
public interface IGridRowAccessor<in TRow>
{
    /// <summary>The columns, already ordered by <see cref="GridColumnInfo.Order"/>.</summary>
    IReadOnlyList<GridColumnInfo> Columns { get; }

    /// <summary>Returns a cell's value as invariant text: what is exported, edited and compared.</summary>
    string GetCellText(TRow row, int columnIndex);

    /// <summary>
    /// Returns the text a cell shows: its value in the column's <see cref="GridColumnInfo.Format"/> and the
    /// current culture, or <see cref="GetCellText"/> without one. A number's text in a format depends on
    /// nothing else in the row: the grid's filters keep it by value.
    /// </summary>
    string GetDisplayText(TRow row, int columnIndex) => GetCellText(row, columnIndex);

    /// <summary>
    /// Orders two rows by a column: numbers, dates and times by their value, the rest by
    /// <see cref="GetCellText"/>, ignoring case.
    /// </summary>
    int CompareCells(TRow left, TRow right, int columnIndex) => Columns[columnIndex].IsNumeric
        ? GetCellValue(left, columnIndex).CompareTo(GetCellValue(right, columnIndex))
        : string.Compare(GetCellText(left, columnIndex), GetCellText(right, columnIndex), StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns a cell's numeric value, or <see cref="double.NaN"/> for non-numeric columns.</summary>
    double GetCellValue(TRow row, int columnIndex);

    /// <summary>Whether a column can be edited (its property has a usable setter).</summary>
    bool CanEditColumn(int columnIndex);

    /// <summary>
    /// Parses <paramref name="value"/> and writes it back to the row's property for
    /// an editable column. No-op for non-editable columns or unparseable input.
    /// Generated as a typed <c>switch</c> — no reflection.
    /// </summary>
    void SetCellText(TRow row, int columnIndex, string value);
}
