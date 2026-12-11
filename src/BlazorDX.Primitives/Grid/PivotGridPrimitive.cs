using BlazorDX.Compute;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Primitives.Grid;

/// <summary>
/// Tier 1 headless pivot table (cross-tab). Buckets rows by a row field and a
/// column field, then aggregates a numeric value field within each bucket using
/// the compute backend (Rust in the browser, managed C# on the server) — the same
/// kernels the data grid uses. Row, column, and grand totals are aggregated from
/// the underlying values (not from the cells), so means stay correct. With two or
/// more <see cref="RowFields"/> the rows nest (Region &gt; Country &gt; City): every
/// parent row carries its level's subtotal, expands and collapses, and the active
/// row moves by the WAI-ARIA treegrid keys <see cref="TreeGridPrimitive{TRow}"/> uses.
/// With two or more <see cref="ColumnFields"/> the columns nest the same way (Year &gt; Quarter):
/// every parent column expands and collapses, and its subtotal column follows its children.
/// Renders nothing itself; a Tier 2 component supplies the table markup.
/// </summary>
/// <typeparam name="TRow">The row type, bound through a generated accessor.</typeparam>
public class PivotGridPrimitive<TRow> : ComponentBase
{
    // Joins a row's field values into its node key.
    private const char PathSeparator = '\0';

    // Keys, buckets and totals all compare as DxDataGrid's groups do, case-insensitively: "East" and
    // "east" are one row (shown as spelt first), and its cells and totals hold both.
    private static readonly StringComparer KeyComparer = StringComparer.OrdinalIgnoreCase;
    private static readonly IEqualityComparer<(string Row, string Col)> CellComparer =
        EqualityComparer<(string Row, string Col)>.Create(
            (left, right) => KeyComparer.Equals(left.Row, right.Row) && KeyComparer.Equals(left.Col, right.Col),
            key => HashCode.Combine(KeyComparer.GetHashCode(key.Row), KeyComparer.GetHashCode(key.Col)));

    private readonly HashSet<string> collapsed = new(KeyComparer);
    private readonly HashSet<string> collapsedColumns = new(KeyComparer);
    private List<TreeGridRow<string>> nodes = [];
    private List<TreeGridRow<string>> columnNodes = [];
    private List<TreeGridRow<string>> visibleColumns = [];
    private List<TreeGridRow<string>> visibleRows = [];
    private int activeIndex = -1;
    private int[] lastRowFields = [];
    private int[] lastColumnFields = [];
    private readonly Dictionary<(string Row, string Col), double> cells = new(CellComparer);
    private readonly Dictionary<string, double> rowTotals = new(KeyComparer);
    private readonly Dictionary<string, double> colTotals = new(KeyComparer);
    private double grandTotal = double.NaN;
    private object? lastItems;
    private (int Row, int Col, int Value, GridAggregateKind Kind) lastConfig = (-1, -1, -1, default);

    [Parameter, EditorRequired] public IReadOnlyList<TRow> Items { get; set; } = [];

    [Parameter, EditorRequired] public IGridRowAccessor<TRow> Accessor { get; set; } = default!;

    /// <summary>Column index whose distinct values become pivot rows.</summary>
    [Parameter] public int RowField { get; set; }

    /// <summary>
    /// Column indices nested as the row hierarchy, outermost first (Region, Country, City).
    /// Two or more turn the rows into a tree with a subtotal on every parent row; unset,
    /// <see cref="RowField"/> alone gives the flat cross-tab.
    /// </summary>
    [Parameter] public IReadOnlyList<int>? RowFields { get; set; }

    /// <summary>Column index whose distinct values become pivot columns.</summary>
    [Parameter] public int ColumnField { get; set; } = 1;

    /// <summary>
    /// Column indices nested as the column hierarchy, outermost first (Year, Quarter). Two or more
    /// give every parent column a subtotal column after its children; unset,
    /// <see cref="ColumnField"/> alone gives one row of column headers.
    /// </summary>
    [Parameter] public IReadOnlyList<int>? ColumnFields { get; set; }

    /// <summary>Numeric column index aggregated into the cells.</summary>
    [Parameter] public int ValueField { get; set; } = 2;

    [Parameter] public GridAggregateKind Aggregate { get; set; } = GridAggregateKind.Sum;

    [Inject] private IGridCompute Compute { get; set; } = default!;

    /// <summary>Active compute backend name, for diagnostics UI.</summary>
    protected string Backend => Compute.Backend;

    /// <summary>Distinct pivot-row keys, sorted; with a hierarchy, every node's key, parents first.</summary>
    protected IReadOnlyList<string> RowKeys { get; private set; } = [];

    /// <summary>Whether the rows nest (two or more <see cref="RowFields"/>).</summary>
    protected bool HasRowHierarchy => lastRowFields.Length > 1;

    /// <summary>The row nodes whose ancestors are all expanded, depth-first; <c>Row</c> is the node key.</summary>
    protected IReadOnlyList<TreeGridRow<string>> VisibleRows => visibleRows;

    /// <summary>Element id of the active row, for <c>aria-activedescendant</c>.</summary>
    protected string ActiveRowId { get; } = $"dx-pivot-{Guid.NewGuid():N}-active";

    /// <summary>Whether a row is active (false only when the pivot has no rows).</summary>
    protected bool HasActiveRow => activeIndex >= 0;

    /// <summary>Whether the visible row at <paramref name="index"/> is the active row.</summary>
    protected bool IsActiveRow(int index) => index == activeIndex;

    /// <summary>Distinct pivot-column keys, sorted; with a hierarchy, every node's key, parents first.</summary>
    protected IReadOnlyList<string> ColumnKeys { get; private set; } = [];

    /// <summary>Whether the columns nest (two or more <see cref="ColumnFields"/>).</summary>
    protected bool HasColumnHierarchy => lastColumnFields.Length > 1;

    /// <summary>
    /// The value columns in display order; <c>Row</c> is the column node key. A leaf or a collapsed
    /// node is one column; an expanded node comes after its children, as its subtotal column.
    /// </summary>
    protected IReadOnlyList<TreeGridRow<string>> VisibleColumns => visibleColumns;

    /// <summary>The row field's header; with a hierarchy, each level's joined by " › ".</summary>
    protected string RowFieldHeader => string.Join(" › ", lastRowFields.Select(Header));

    /// <summary>The column field's header; with a hierarchy, each level's joined by " › ".</summary>
    protected string ColumnFieldHeader => string.Join(" › ", lastColumnFields.Select(Header));

    protected string ValueFieldHeader => Header(ValueField);

    private string Header(int column) =>
        column >= 0 && column < Accessor.Columns.Count ? Accessor.Columns[column].Header : string.Empty;

    /// <summary>The aggregated value of one cell, or NaN when the bucket is empty.</summary>
    protected double Cell(string rowKey, string colKey) =>
        cells.TryGetValue((rowKey, colKey), out double value) ? value : double.NaN;

    protected double RowTotal(string rowKey) =>
        rowTotals.TryGetValue(rowKey, out double value) ? value : double.NaN;

    protected double ColumnTotal(string colKey) =>
        colTotals.TryGetValue(colKey, out double value) ? value : double.NaN;

    protected double GrandTotal => grandTotal;

    /// <summary>The body cells of the innermost levels, collapsed or not: no subtotal rows or columns, no totals.</summary>
    protected IEnumerable<double> LeafCells =>
        nodes.Where(node => !node.HasChildren).SelectMany(node =>
            columnNodes.Where(column => !column.HasChildren).Select(column => Cell(node.Row, column.Row)));

    /// <summary>The text of a node's own level: the last field value in its key.</summary>
    protected static string RowLabel(string key) => key[(key.LastIndexOf(PathSeparator) + 1)..];

    /// <summary>Expands a collapsed node, or collapses an expanded one.</summary>
    protected void Toggle(string key)
    {
        if (!collapsed.Remove(key))
        {
            collapsed.Add(key);
        }

        Flatten();
    }

    /// <summary>Expands every node.</summary>
    protected void ExpandAll()
    {
        collapsed.Clear();
        Flatten();
    }

    /// <summary>Collapses every parent node, leaving the outermost level.</summary>
    protected void CollapseAll()
    {
        collapsed.UnionWith(nodes.Where(node => node.HasChildren).Select(node => node.Row));
        Flatten();
    }

    /// <summary>Expands a collapsed column node, or collapses an expanded one.</summary>
    protected void ToggleColumn(string key)
    {
        if (!collapsedColumns.Remove(key))
        {
            collapsedColumns.Add(key);
        }

        FlattenColumns();
    }

    /// <summary>Expands every column node.</summary>
    protected void ExpandAllColumns()
    {
        collapsedColumns.Clear();
        FlattenColumns();
    }

    /// <summary>Collapses every parent column node, leaving the outermost level.</summary>
    protected void CollapseAllColumns()
    {
        collapsedColumns.UnionWith(columnNodes.Where(node => node.HasChildren).Select(node => node.Row));
        FlattenColumns();
    }

    /// <summary>Makes the visible row at <paramref name="index"/> the active row (e.g. on click).</summary>
    protected void SetActiveRow(int index) => activeIndex = index;

    /// <summary>Treegrid row keys: Up/Down/Home/End move, Right/Left expand/collapse or descend/ascend.</summary>
    protected void OnRowKeyDown(KeyboardEventArgs args)
    {
        if (!HasActiveRow || TreeGridKeys.Next(visibleRows, activeIndex, args.Key, out bool toggle) is not int next)
        {
            return;
        }

        if (toggle)
        {
            Toggle(visibleRows[activeIndex].Row);
        }
        else
        {
            activeIndex = next;
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        int[] rowFields = RowFields is { Count: > 0 } ? [.. RowFields] : [RowField];
        int[] columnFields = ColumnFields is { Count: > 0 } ? [.. ColumnFields] : [ColumnField];
        (int, int, int, GridAggregateKind) config = (RowField, ColumnField, ValueField, Aggregate);
        if (ReferenceEquals(lastItems, Items) && lastConfig.Equals(config) && lastRowFields.SequenceEqual(rowFields)
            && lastColumnFields.SequenceEqual(columnFields))
        {
            return;
        }

        lastItems = Items;
        lastConfig = (RowField, ColumnField, ValueField, Aggregate);
        lastRowFields = rowFields;
        lastColumnFields = columnFields;
        await RecomputeAsync();
    }

    private async Task RecomputeAsync()
    {
        // Bucket row indices by (rowKey, colKey); also keep per-row, per-col, and
        // all-index lists so totals aggregate the raw values, not the cell results.
        // One bucket per level on each axis: a parent node's cells and total are its level's subtotals.
        Dictionary<(string, string), List<int>> byCell = new(CellComparer);
        Dictionary<string, List<int>> byRow = new(KeyComparer);
        Dictionary<string, List<int>> byCol = new(KeyComparer);
        List<int> all = new(Items.Count);

        for (int i = 0; i < Items.Count; i++)
        {
            string[] colKeys = Paths(Items[i], lastColumnFields);
            foreach (string colKey in colKeys)
            {
                Bucket(byCol, colKey, i);
            }

            all.Add(i);
            foreach (string rowKey in Paths(Items[i], lastRowFields))
            {
                Bucket(byRow, rowKey, i);
                foreach (string colKey in colKeys)
                {
                    Bucket(byCell, (rowKey, colKey), i);
                }
            }
        }

        RowKeys = Sorted(byRow, lastRowFields);
        ColumnKeys = Sorted(byCol, lastColumnFields);
        nodes = Tree(RowKeys);
        columnNodes = Tree(ColumnKeys);
        Flatten();
        FlattenColumns();

        cells.Clear();
        rowTotals.Clear();
        colTotals.Clear();

        foreach (KeyValuePair<(string, string), List<int>> entry in byCell)
        {
            cells[entry.Key] = await AggregateAsync(entry.Value);
        }

        foreach (KeyValuePair<string, List<int>> entry in byRow)
        {
            rowTotals[entry.Key] = await AggregateAsync(entry.Value);
        }

        foreach (KeyValuePair<string, List<int>> entry in byCol)
        {
            colTotals[entry.Key] = await AggregateAsync(entry.Value);
        }

        grandTotal = all.Count > 0 ? await AggregateAsync(all) : double.NaN;
        StateHasChanged();
    }

    // The item's node key at each level, outermost first: "Europe", "Europe\0Germany", ...
    private string[] Paths(TRow item, int[] fields)
    {
        string[] paths = new string[fields.Length];
        for (int level = 0; level < fields.Length; level++)
        {
            string value = Accessor.GetDisplayText(item, fields[level]);
            paths[level] = level == 0 ? value : paths[level - 1] + PathSeparator + value;
        }

        return paths;
    }

    // The node keys of one axis, depth-first: parents before their children, siblings in the order of
    // their field's values (its first item's), since a formatted date's text does not sort in its order.
    private string[] Sorted(Dictionary<string, List<int>> items, int[] fields) =>
    [
        .. items.Keys.Order(Comparer<string>.Create((left, right) =>
        {
            string[] l = left.Split(PathSeparator), r = right.Split(PathSeparator);
            int level = l.Zip(r).TakeWhile(pair => pair.First.Equals(pair.Second, StringComparison.OrdinalIgnoreCase)).Count();
            if (level == l.Length || level == r.Length)
            {
                return l.Length - r.Length;
            }

            int order = Accessor.CompareCells(FirstOf(l), FirstOf(r), fields[level]);
            return order != 0 ? order : string.Compare(l[level], r[level], StringComparison.OrdinalIgnoreCase);

            TRow FirstOf(string[] path) => Items[items[string.Join(PathSeparator, path.Take(level + 1))][0]];
        })),
    ];

    // Sorted node keys as tree nodes: a key has children when the next key extends it.
    private static List<TreeGridRow<string>> Tree(IReadOnlyList<string> keys) =>
        keys.Select((key, index) => new TreeGridRow<string>(
            key,
            key.Count(c => c == PathSeparator),
            index + 1 < keys.Count && keys[index + 1].StartsWith(key + PathSeparator, StringComparison.OrdinalIgnoreCase),
            false)).ToList();

    // The nodes under expanded ancestors, parents first, each with its expanded state.
    private static List<TreeGridRow<string>> Visible(List<TreeGridRow<string>> tree, HashSet<string> closed)
    {
        List<TreeGridRow<string>> visible = new(tree.Count);
        int hideBelow = int.MaxValue;
        foreach (TreeGridRow<string> node in tree)
        {
            if (node.Depth > hideBelow)
            {
                continue;
            }

            bool open = node.HasChildren && !closed.Contains(node.Row);
            hideBelow = open ? int.MaxValue : node.Depth;
            visible.Add(node with { Expanded = open });
        }

        return visible;
    }

    // The visible column nodes in display order: an expanded node moves after its children,
    // where its subtotal column goes.
    private void FlattenColumns()
    {
        List<TreeGridRow<string>> columns = new(columnNodes.Count);
        Stack<TreeGridRow<string>> open = new();
        foreach (TreeGridRow<string> node in Visible(columnNodes, collapsedColumns))
        {
            while (open.Count > 0 && open.Peek().Depth >= node.Depth)
            {
                columns.Add(open.Pop());
            }

            if (node.Expanded)
            {
                open.Push(node);
            }
            else
            {
                columns.Add(node);
            }
        }

        columns.AddRange(open);   // a stack enumerates top first: the deepest open node closes first
        visibleColumns = columns;
    }

    // Keeps the rows under expanded ancestors, then puts the active row back on the node it was
    // on, or on its nearest visible ancestor when a collapse hid it.
    private void Flatten()
    {
        string? activeKey = activeIndex >= 0 && activeIndex < visibleRows.Count ? visibleRows[activeIndex].Row : null;
        List<TreeGridRow<string>> rows = Visible(nodes, collapsed);
        visibleRows = rows;
        activeIndex = rows.Count > 0 ? 0 : -1;
        while (activeKey is not null)
        {
            string key = activeKey;
            int index = rows.FindIndex(row => KeyComparer.Equals(row.Row, key));
            if (index >= 0)
            {
                activeIndex = index;
                return;
            }

            int cut = key.LastIndexOf(PathSeparator);
            activeKey = cut < 0 ? null : key[..cut];
        }
    }

    private async Task<double> AggregateAsync(List<int> indices)
    {
        double[] values = new double[indices.Count];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Accessor.GetCellValue(Items[indices[i]], ValueField);
        }

        GridAggregate result = await Compute.AggregateAsync(values);
        return result.Value(Aggregate);
    }

    private static void Bucket<TKey>(Dictionary<TKey, List<int>> map, TKey key, int index)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out List<int>? list))
        {
            list = new List<int>();
            map[key] = list;
        }

        list.Add(index);
    }
}
