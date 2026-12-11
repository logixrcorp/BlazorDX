# Pivot grid — Concept → Code → Why

**Demo:** `/pivot` · **Source:** [`DxPivotGrid.cs`](../../src/BlazorDX.Components/DxPivotGrid.cs),
[`PivotGridPrimitive.cs`](../../src/BlazorDX.Primitives/Grid/PivotGridPrimitive.cs)

## Concept

A cross-tab (a Power BI "matrix"): one field's values down the side, another's across the top, and
each cell the chosen aggregate (`Sum`, `Mean`, `Count`, `Min`, `Max`) of a numeric field, with row,
column and grand totals. Give `RowFields` two or more column indices, outermost first
(`Region`, `Country`, `City`), and the rows nest: every parent row shows its level's subtotal and
expands or collapses, and Expand all / Collapse all sit above the table. With one row field
(`RowField`, or a single `RowFields` entry) it is the flat cross-tab it always was.

`ColumnFields` nests the columns the same way (`Year`, `Quarter`): the headers take one row per
level, a parent's header spans its children and holds a button that collapses it to one column
showing its subtotal, and an expanded parent is followed by its "2025 Total" subtotal column.
Expand all columns / Collapse all columns join the tools. With one column field (`ColumnField`, or a
single `ColumnFields` entry) the header is the one row it always was.

```razor
<DxPivotGrid TRow="Sale" Items="sales" Accessor="accessor"
             RowFields="@(new[] { 0, 1, 2 })" ColumnFields="@(new[] { 3, 4 })" ValueField="5"
             Aggregate="GridAggregateKind.Sum" />
```

## Code

- **Tier split (ADR 0001).** Bucketing, aggregation, expand state and the active row live in the
  headless [`PivotGridPrimitive.cs`](../../src/BlazorDX.Primitives/Grid/PivotGridPrimitive.cs);
  the table markup lives in [`DxPivotGrid.cs`](../../src/BlazorDX.Components/DxPivotGrid.cs).
- **Subtotals are buckets, not sums of cells.** `RecomputeAsync` puts each row index into one
  bucket per level on each axis, keyed by the level's path (`Europe`, `Europe`+`Germany`, ...), and
  aggregates each bucket from the raw values through the compute backend. A parent's `Cell`,
  `RowTotal` and `ColumnTotal` are its subtotals, and a `Mean` subtotal is the mean of its rows, not
  of its children's means. Every bucket, key and total compares case-insensitively, as `DxDataGrid`'s
  groups do, so "East" and "east" are one row (spelt as it first appears) that holds both.
- **The tree is the sorted keys.** A node key joins its fields with `'\0'`, so sorting the keys
  ordinally lists each parent before its children and its next sibling. `Flatten` keeps the nodes
  under expanded ancestors and puts the active row back on its node, or on the nearest visible
  ancestor when Collapse all hides it. The columns are the same tree: `FlattenColumns` moves each
  expanded column node after its children, so `VisibleColumns` is the body's column order with
  every subtotal column in place, and `BuildHead` lays the header rows out from it (a node's
  `colspan` is the number of columns since the previous node of its level).
- **One key handler for both tree tables.** `TreeGridKeys.Next` (in
  [`TreeGridPrimitive.cs`](../../src/BlazorDX.Primitives/Grid/TreeGridPrimitive.cs)) maps
  Up/Down/Home/End/Right/Left to a new active row or a toggle; `DxTreeGrid` and the pivot both
  call it.
- **One place renders every value cell.** `ValueCell` in `DxPivotGrid.cs` draws body, subtotal,
  total and grand-total cells, so a per-cell class or style has one hook. `ConditionalFormat` uses
  it for the innermost level's cells only; see [Conditional formatting](conditional-formatting.md).

## Why (accessibility + non-negotiables)

- **WAI-ARIA treegrid (ADR 0012).** A nested pivot is a `<table role="treegrid">`, as
  [`DxTreeGrid`](../../src/BlazorDX.Components/DxTreeGrid.cs) is: rows carry `aria-level` and,
  on parents, `aria-expanded`; the table is the single tab stop and `aria-activedescendant` names
  the active row, ringed by an outline while the keyboard is on the table. The twisty buttons take `tabindex="-1"` and a name
  ("Collapse Europe") because the keys already reach them through the treegrid.
- **Column buttons are plain disclosure buttons.** The treegrid's keys move rows, not columns, so
  each parent column header holds a native `<button aria-expanded>` named by its label, in Tab
  order (after the treegrid's own tab stop when the rows nest). The row treegrid is unchanged.
- **Announced, not silent.** Expand all and Collapse all change many rows at once, and a column
  button changes cells far from itself, so a polite `role="status"` says what happened ("All rows
  collapsed", "Column 2024 collapsed").
- **Not colour alone (1.4.1).** A subtotal row is marked by its twisty and bold figures, a subtotal
  column by its "Total" header and bold figures; state is `aria-expanded` and the ▸/▾ glyph, which
  mirrors under `dir="rtl"`. Indentation uses `padding-inline-start`.
- **Targets (2.5.8).** The twisty and the column buttons are at least 24 × 24 px.
- **Verified by** [`DxPivotGridTests.cs`](../../tests/BlazorDX.Components.Tests/DxPivotGridTests.cs)
  (the flat markup pinned from before hierarchies and the nested-row markup from before column
  hierarchies, subtotals per level, twisty, Expand all / Collapse all with the active row
  re-anchored, Right/Left/Up/Down/Home/End, nested column headers with their spans, a column button
  and Expand / Collapse all columns announced) and the axe gate on
  `/pivot` in [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
