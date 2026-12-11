using BlazorDX.Compute;

namespace BlazorDX.Primitives.Grid;

/// <summary>
/// Footer and per-group aggregates for <see cref="DataGridPrimitive{TRow}"/>. Kept in
/// its own partial so the core grid file stays under the 1000-line cap (this is the
/// aggregation concern). Aggregates are computed via the compute backend over the rows
/// that pass the filters: the footer over all of them, each group header over its own.
/// In remote mode the server computes the group subtotals and there is no footer.
/// </summary>
/// <typeparam name="TRow">The row type, bound through a generated accessor.</typeparam>
public partial class DataGridPrimitive<TRow>
{
    private (object? Items, int Count, int GroupColumn, object? Kinds) aggregatedFor;
    private int aggregateVersion;   // bumped per computation so a superseded one is discarded

    // Whether the data, the grouping or the statistics asked for changed since the last computation.
    private bool AggregatesStale => aggregatedFor != (Items, Items.Count, GroupByColumn, Aggregations);

    // Recomputes the footer over the visible rows and each group's subtotals over its rows. RebuildSlots
    // calls it, so every filter change, edit and new data set refreshes them.
    private async Task RefreshAggregatesAsync()
    {
        aggregatedFor = (Items, Items.Count, GroupByColumn, Aggregations);
        int version = ++aggregateVersion;
        if (Aggregations is not { Count: > 0 })
        {
            return;
        }

        (IReadOnlyList<TRow> items, int[] visible, List<Group> grouped) = (Items, visibleOrder, groups);
        Dictionary<int, GridAggregate> footer = await AggregateAsync(items, visible);
        Dictionary<string, Dictionary<int, GridAggregate>> perGroup = new(StringComparer.OrdinalIgnoreCase);
        foreach (Group group in grouped)
        {
            perGroup[group.Key] = await AggregateAsync(items, group.RowIndices);
        }

        if (version == aggregateVersion)
        {
            aggregates = footer;
            groupAggregates = perGroup;
            StateHasChanged();
        }
    }

    private async Task<Dictionary<int, GridAggregate>> AggregateAsync(IReadOnlyList<TRow> items, IReadOnlyList<int> rows)
    {
        Dictionary<int, GridAggregate> computed = new();
        foreach (int column in Aggregations!.Keys)
        {
            if (column < 0 || column >= Columns.Count || !Columns[column].IsNumeric)
            {
                continue;
            }

            double[] values = new double[rows.Count];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = Accessor.GetCellValue(items[rows[i]], column);
            }

            computed[column] = await Compute.AggregateAsync(values);
        }

        return computed;
    }

    /// <summary>Whether an aggregate footer should render (totals over the filtered rows; in-memory only).</summary>
    protected bool HasAggregations => !RemoteMode && Aggregations is { Count: > 0 };

    /// <summary>
    /// Whether per-group subtotals should render in group headers. True for in-memory
    /// grouping and for server-side grouping (where the server computes them).
    /// </summary>
    protected bool ShowGroupAggregates => (HasAggregations || RemoteGrouped) && Aggregations is { Count: > 0 };

    /// <summary>The aggregate statistic configured for a column, or null.</summary>
    protected GridAggregateKind? AggregationKind(int columnIndex) =>
        Aggregations is not null && Aggregations.TryGetValue(columnIndex, out GridAggregateKind kind)
            ? kind
            : null;

    /// <summary>The computed aggregate for a column (empty until computed).</summary>
    protected GridAggregate AggregateFor(int columnIndex) =>
        aggregates.TryGetValue(columnIndex, out GridAggregate value) ? value : GridAggregate.Empty;

    /// <summary>The computed subtotal for one column within one group (in-memory or server).</summary>
    protected GridAggregate GroupAggregate(int groupIndex, int columnIndex) =>
        RemoteGrouped
            ? RemoteGroupAggregate(groupIndex, columnIndex)
            : groupAggregates.TryGetValue(groups[groupIndex].Key, out Dictionary<int, GridAggregate>? perColumn)
              && perColumn.TryGetValue(columnIndex, out GridAggregate value)
                ? value
                : GridAggregate.Empty;
}
