namespace BlazorDX.Primitives.Grid;

/// <summary>
/// Marks a row type as bindable by BlazorDX's grid. The
/// <c>BlazorDX.SourceGen</c> generator emits a strongly-typed accessor for each
/// type carrying this attribute, so the grid never reflects over the type at runtime.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
public sealed class GridRowAttribute : Attribute
{
}

/// <summary>
/// Declares a property as a grid column. The generator reads the header and order
/// and infers whether the column is numeric (and therefore sortable by the Rust
/// kernels) from the property's type.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class GridColumnAttribute : Attribute
{
    public GridColumnAttribute(string header)
    {
        Header = header;
    }

    /// <summary>Column header text.</summary>
    public string Header { get; }

    /// <summary>Left-to-right column order; lower comes first.</summary>
    public int Order { get; set; }

    /// <summary>
    /// The .NET format string a cell is shown in, in the current culture: <c>"N0"</c> shows 182000 as
    /// 182,000 in English and 182.000 in German, and <c>"d"</c> a date as the reader writes it. The value
    /// itself is unchanged: sorting, CSV, Excel and the clipboard keep it. The PDF prints what the cells show,
    /// or the column's values where its fonts lack a character. The text filter finds a number in either form
    /// and a date as it shows; a remote data source gets the text as typed. A type that takes no format
    /// (<c>string</c>, <c>bool</c>) ignores this.
    /// </summary>
    public string? Format { get; set; }

    /// <summary>The side the column's text lines up on; by default numbers at the end, the rest at the start.</summary>
    public GridColumnAlign Align { get; set; }
}

/// <summary>The side a grid column's header, filter, cells, editor and footer line up on.</summary>
public enum GridColumnAlign
{
    /// <summary>A numeric column at the end, any other at the start.</summary>
    Auto,

    /// <summary>The start: the left, or the right under <c>dir="rtl"</c>.</summary>
    Start,

    /// <summary>The end: the right, or the left under <c>dir="rtl"</c>.</summary>
    End,
}
