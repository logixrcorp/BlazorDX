using System.Globalization;
using BlazorDX.Compute;
using BlazorDX.Primitives.Grid;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// Tier 2 styled pivot table built on <see cref="PivotGridPrimitive{TRow}"/>. It
/// renders a cross-tab: pivot-row keys down the side, pivot-column keys across the
/// top, aggregated value cells in the body, and row/column/grand totals. With two or
/// more <c>RowFields</c> the table is a WAI-ARIA treegrid, as <see cref="DxTreeGrid{TRow}"/>:
/// a single tab stop whose active row moves by arrow keys, Right/Left expanding and
/// collapsing, plus Expand all and Collapse all buttons announced in a polite status.
/// With two or more <c>ColumnFields</c> the column headers nest over several header rows: a
/// parent column's header spans its children and holds a native disclosure button (in Tab
/// order) that collapses it to its subtotal column, and a "{0} Total" column follows its children.
/// Styling is class- and CSS-variable-based (see dx-datagrid.css).
/// </summary>
/// <typeparam name="TRow">The row type, bound via a generated accessor.</typeparam>
public sealed class DxPivotGrid<TRow> : PivotGridPrimitive<TRow>
{
    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Conditional formatting for the measure (see <see cref="ConditionalFormat"/>). It applies to the
    /// innermost levels' body cells only, and its range is theirs: subtotal rows and columns, the Total
    /// column, the totals row and the grand total stay plain, since a Sum subtotal would top every scale.
    /// </summary>
    [Parameter] public ConditionalFormat? ConditionalFormat { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    // DxPivotGridResources, not DxPivotGrid<TRow>: the default factory derives the resource name from the closed
    // generic type, so localizing against the component would look for a different
    // resource per TRow. See docs/localization.md.
    private DxStrings<DxPivotGridResources>? s;

    private DxStrings<DxPivotGridResources> S => s ??= new(Services);

    private string status = string.Empty;

    private ConditionalFormatter? formatter;
    private (double Min, double Max) formatRange;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (HasRowHierarchy || HasColumnHierarchy)
        {
            BuildTools(builder);
        }

        builder.OpenElement(0, "table");
        builder.AddAttribute(1, "class", $"dx-pivot {Class}".TrimEnd());
        if (HasRowHierarchy)
        {
            // The table is the single tab stop; aria-activedescendant names the active row.
            builder.AddAttribute(60, "role", "treegrid");
            builder.AddAttribute(61, "tabindex", "0");
            if (HasActiveRow)
            {
                builder.AddAttribute(62, "aria-activedescendant", ActiveRowId);
            }

            builder.AddAttribute(63, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnRowKeyDown));
            builder.AddAttribute(69, "data-dx-nav-keys", string.Empty);   // arrows, Home and End move rows, not the page
        }

        builder.OpenElement(2, "caption");
        builder.AddAttribute(3, "class", "dx-pivot-caption");
        builder.AddContent(4, S["PivotCaption", "{0} of {1} · {2}", Aggregate, ValueFieldHeader, Backend]);
        builder.CloseElement();

        BuildHead(builder);
        BuildBody(builder);
        BuildFoot(builder);

        builder.CloseElement();
    }

    // One header row per visible column level. A node's header sits in its level's row: a leaf or a
    // collapsed node spans down to the last row; an expanded node spans its children's columns and is
    // followed by its subtotal header, which spans down. The corner and Total span every row.
    private void BuildHead(RenderTreeBuilder builder)
    {
        int levels = VisibleColumns.Count == 0 ? 1 : VisibleColumns.Max(column => column.Depth) + 1;
        builder.OpenElement(5, "thead");
        for (int level = 0; level < levels; level++)
        {
            builder.OpenElement(6, "tr");
            if (level == 0)
            {
                HeaderCell(builder, "dx-pivot-corner", levels, $"{RowFieldHeader} \\ {ColumnFieldHeader}");
            }

            int start = 0;   // the first column under the next node at this level
            for (int i = 0; i < VisibleColumns.Count; i++)
            {
                TreeGridRow<string> column = VisibleColumns[i];
                if (column.Depth == level)
                {
                    ColumnHeader(builder, column, column.Expanded ? i - start : 1, column.Expanded ? 1 : levels - level);
                    if (column.Expanded)
                    {
                        builder.OpenElement(11, "th");
                        builder.SetKey((column.Row, "total"));
                        builder.AddAttribute(12, "class", "dx-pivot-colhead");
                        builder.AddAttribute(13, "scope", "col");
                        Span(builder, levels - level);
                        builder.AddContent(14, S["ColumnTotal", "{0} Total", RowLabel(column.Row)]);
                        builder.CloseElement();
                    }
                }

                if (column.Depth <= level)
                {
                    start = i + 1;
                }
            }

            if (level == 0)
            {
                HeaderCell(builder, "dx-pivot-colhead dx-pivot-total", levels, S["Total", "Total"]);
            }

            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static void HeaderCell(RenderTreeBuilder builder, string cssClass, int rowSpan, string text)
    {
        builder.OpenElement(7, "th");
        builder.AddAttribute(8, "class", cssClass);
        builder.AddAttribute(9, "scope", "col");
        Span(builder, rowSpan);
        builder.AddContent(10, text);
        builder.CloseElement();
    }

    // A column node's header: a parent holds a disclosure button that expands or collapses it.
    private void ColumnHeader(RenderTreeBuilder builder, TreeGridRow<string> column, int colSpan, int rowSpan)
    {
        string key = column.Row;
        string label = RowLabel(key);
        builder.OpenElement(94, "th");
        builder.SetKey(key);
        builder.AddAttribute(95, "class", "dx-pivot-colhead");
        builder.AddAttribute(96, "scope", "col");
        if (colSpan > 1)
        {
            builder.AddAttribute(97, "colspan", colSpan);
        }

        Span(builder, rowSpan);
        if (column.HasChildren)
        {
            bool expanded = column.Expanded;
            builder.OpenElement(98, "button");
            builder.AddAttribute(99, "type", "button");
            builder.AddAttribute(100, "class", "dx-pivot-colbtn");
            builder.AddAttribute(101, "aria-expanded", expanded ? "true" : "false");
            builder.AddAttribute(102, "onclick", EventCallback.Factory.Create(this, () =>
            {
                ToggleColumn(key);
                status = expanded ? S["ColumnCollapsed", "Column {0} collapsed", label] : S["ColumnExpanded", "Column {0} expanded", label];
            }));
            // Keep arrow keys on the button from bubbling to the treegrid's row navigation.
            builder.AddEventStopPropagationAttribute(110, "onkeydown", true);
            builder.OpenElement(103, "span");
            builder.AddAttribute(104, "class", "dx-pivot-twisty");
            builder.AddAttribute(105, "aria-hidden", "true");
            builder.AddContent(106, expanded ? "▾" : "▸");
            builder.CloseElement();
            builder.AddContent(107, label);
            builder.CloseElement();
        }
        else
        {
            builder.AddContent(108, label);
        }

        builder.CloseElement();
    }

    private static void Span(RenderTreeBuilder builder, int rowSpan)
    {
        if (rowSpan > 1)
        {
            builder.AddAttribute(109, "rowspan", rowSpan);
        }
    }

    private void BuildBody(RenderTreeBuilder builder)
    {
        builder.OpenElement(19, "tbody");
        formatRange = ConditionalFormat is null ? default : ConditionalFormatter.Range(LeafCells);

        for (int index = 0; index < VisibleRows.Count; index++)
        {
            TreeGridRow<string> node = VisibleRows[index];
            string rowKey = node.Row;
            builder.OpenElement(20, "tr");
            builder.SetKey(rowKey);
            if (HasRowHierarchy)
            {
                BuildTreeRowAttributes(builder, index, node);
            }

            builder.OpenElement(21, "th");
            builder.AddAttribute(22, "class", "dx-pivot-rowhead");
            builder.AddAttribute(23, "scope", "row");
            if (HasRowHierarchy)
            {
                BuildTreeLabel(builder, node);
            }
            else
            {
                builder.AddContent(24, rowKey);
            }

            builder.CloseElement();

            foreach (TreeGridRow<string> column in VisibleColumns)
            {
                ValueCell(builder, column.Row, column.HasChildren ? "dx-pivot-cell dx-pivot-subtotal" : "dx-pivot-cell",
                    Cell(rowKey, column.Row), formatted: !node.HasChildren && !column.HasChildren);
            }

            ValueCell(builder, null, "dx-pivot-cell dx-pivot-total", RowTotal(rowKey));
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private void BuildFoot(RenderTreeBuilder builder)
    {
        builder.OpenElement(31, "tfoot");
        builder.OpenElement(32, "tr");

        builder.OpenElement(33, "th");
        builder.AddAttribute(34, "class", "dx-pivot-rowhead dx-pivot-total");
        builder.AddAttribute(35, "scope", "row");
        builder.AddContent(36, S["Total", "Total"]);
        builder.CloseElement();

        foreach (TreeGridRow<string> column in VisibleColumns)
        {
            ValueCell(builder, column.Row, "dx-pivot-cell dx-pivot-total", ColumnTotal(column.Row));
        }

        ValueCell(builder, null, "dx-pivot-cell dx-pivot-grand", GrandTotal);

        builder.CloseElement();
        builder.CloseElement();
    }

    // Every value cell -- body, subtotal, total and grand total -- renders here; conditional
    // formatting reaches only those marked formatted, the innermost levels' body cells.
    private void ValueCell(RenderTreeBuilder builder, string? colKey, string cssClass, double value, bool formatted = false)
    {
        CellLook? look = formatted && ConditionalFormat is not null
            ? (formatter ??= new(Services)).Look(
                ConditionalFormat, value, formatRange, Aggregate == GridAggregateKind.Count ? null : ValueColumn)   // a count has no unit
            : null;
        builder.OpenElement(25, "td");
        if (colKey is not null)
        {
            builder.SetKey(colKey);
        }

        builder.AddAttribute(26, "class", cssClass + look?.Class);
        if (look is { } cell)
        {
            if (cell.Style.Length > 0)
            {
                builder.AddAttribute(28, "style", cell.Style);
            }

            ConditionalFormatter.Content(builder, 29, Format(value), cell);
        }
        else
        {
            builder.AddContent(27, Format(value));
        }

        builder.CloseElement();
    }

    private void BuildTreeRowAttributes(RenderTreeBuilder builder, int index, TreeGridRow<string> node)
    {
        bool active = IsActiveRow(index);
        string css = $"{(node.HasChildren ? "dx-pivot-subtotal" : string.Empty)} {(active ? "dx-grid-row-active" : string.Empty)}".Trim();
        if (css.Length > 0)
        {
            builder.AddAttribute(64, "class", css);
        }

        if (active)
        {
            builder.AddAttribute(65, "id", ActiveRowId);
        }

        builder.AddAttribute(66, "aria-level", node.Depth + 1);
        if (node.HasChildren)
        {
            builder.AddAttribute(67, "aria-expanded", node.Expanded ? "true" : "false");
        }

        builder.AddAttribute(68, "onclick", EventCallback.Factory.Create(this, () => SetActiveRow(index)));
    }

    // The row header of a tree row: indentation by depth, a twisty on parents, the level's value.
    private void BuildTreeLabel(RenderTreeBuilder builder, TreeGridRow<string> node)
    {
        string label = RowLabel(node.Row);
        builder.AddAttribute(70, "style", string.Create(CultureInfo.InvariantCulture, $"--dx-pivot-depth:{node.Depth}"));
        if (node.HasChildren)
        {
            string key = node.Row;
            builder.OpenElement(71, "button");
            builder.AddAttribute(72, "type", "button");
            builder.AddAttribute(73, "class", "dx-tree-toggle");
            builder.AddAttribute(74, "tabindex", "-1");   // the keys reach it through the treegrid
            builder.AddAttribute(75, "aria-label", node.Expanded ? S["CollapseRow", "Collapse {0}", label] : S["ExpandRow", "Expand {0}", label]);
            builder.AddAttribute(76, "onclick", EventCallback.Factory.Create(this, () => Toggle(key)));
            builder.AddContent(77, node.Expanded ? "▾" : "▸");
            builder.CloseElement();
        }
        else
        {
            builder.OpenElement(78, "span");
            builder.AddAttribute(79, "class", "dx-tree-spacer");
            builder.AddAttribute(80, "aria-hidden", "true");
            builder.CloseElement();
        }

        builder.AddContent(81, label);
    }

    private void BuildTools(RenderTreeBuilder builder)
    {
        builder.OpenElement(82, "div");
        builder.AddAttribute(83, "class", "dx-pivot-tools");
        if (HasRowHierarchy)
        {
            ToolButton(builder, S["ExpandAll", "Expand all"], () =>
            {
                ExpandAll();
                status = S["AllExpanded", "All rows expanded"];
            });
            ToolButton(builder, S["CollapseAll", "Collapse all"], () =>
            {
                CollapseAll();
                status = S["AllCollapsed", "All rows collapsed"];
            });
        }

        if (HasColumnHierarchy)
        {
            ToolButton(builder, S["ExpandAllColumns", "Expand all columns"], () =>
            {
                ExpandAllColumns();
                status = S["AllColumnsExpanded", "All columns expanded"];
            });
            ToolButton(builder, S["CollapseAllColumns", "Collapse all columns"], () =>
            {
                CollapseAllColumns();
                status = S["AllColumnsCollapsed", "All columns collapsed"];
            });
        }

        // Polite status: the tools and the column buttons change cells the button itself does not describe.
        builder.OpenElement(84, "span");
        builder.AddAttribute(85, "class", "dx-pivot-sr");
        builder.AddAttribute(86, "role", "status");
        builder.AddAttribute(87, "aria-live", "polite");
        builder.AddContent(88, status);
        builder.CloseElement();
        builder.CloseElement();
    }

    private void ToolButton(RenderTreeBuilder builder, string text, Action onClick)
    {
        builder.OpenElement(89, "button");
        builder.AddAttribute(90, "type", "button");
        builder.AddAttribute(91, "class", "dx-btn dx-btn-secondary");
        builder.AddAttribute(92, "onclick", EventCallback.Factory.Create(this, onClick));
        builder.AddContent(93, text);
        builder.CloseElement();
    }

    private GridColumnInfo? ValueColumn => Accessor.Columns.ElementAtOrDefault(ValueField);

    private string Format(double value) => ValueColumn.Aggregate(Aggregate, value);
}

/// <summary>
/// Resource-name anchor for <see cref="DxPivotGrid{TRow}"/>, which is generic: the default localizer
/// factory derives a resource name from the <i>closed</i> type, so localizing against the
/// component itself would look for a different resource per type argument.
/// </summary>
public sealed class DxPivotGridResources;
