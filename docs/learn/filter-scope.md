# Linked filtering — Concept → Code → Why

**Demo:** `/dashboard` · **Source:** [`FilterState.cs`](../../src/BlazorDX.Components/FilterState.cs),
[`DxFilterScope.cs`](../../src/BlazorDX.Components/DxFilterScope.cs),
[`DxFilterBar.cs`](../../src/BlazorDX.Components/DxFilterBar.cs)

## Concept

Click a bar and the grid and the other charts beside it narrow to it: the core interaction of
Power BI, Tableau and Domo. One `FilterState` holds the selection (for each field, the values a user
picked) and every visual inside a `DxFilterScope` reads it. No chart or grid knows about filtering;
the host passes each visual rows that are already filtered, and its selection event writes back.

```razor
<DxFilterScope State="filters">
    <DxFilterBar />
    <DxBarChart Points="RegionBars" OnPointSelected='e => filters.Toggle("Region", e)' />
    <DxPieChart Points="ProductSlices" OnPointSelected='e => filters.Toggle("Product", e)' />
    <DxDataGrid TRow="OrderRow" Items='filters.Apply(orders, keys, except: "Order")' Accessor="accessor"
                Selectable="true" SelectionChanged='rows => filters.Set("Order", rows.Select(o => o.Order))' />
</DxFilterScope>
```

`keys` maps each field to a row's value of it (`["Region"] = o => o.Region`), and `RegionBars` sums
`filters.Apply(orders, keys, except: "Region")` per region.

## Code

- **The state** ([`FilterState.cs:22`](../../src/BlazorDX.Components/FilterState.cs)) is a sorted
  map of field to sorted value set. A field with no value is not filtering. `Toggle` (`:65`) adds or
  removes one value; `Toggle(field, ChartPointEventArgs)` (`:93`) reads a string `Tag` before the
  `Category`, so a chart can label a bar "North (42%)" and still filter by "North"; `Set` (`:105`)
  replaces a field's values (a grid's selection); `SetMatch` (`:132`) filters a field by a predicate
  under one label, such as a slicer's range ("420–700", set by `SetRange`, `:151`), until a
  `Toggle`, `Set` or `Clear` of it;
  `Clear` and `ClearAll` stop filtering. Each raises `Changed` only when the selection really changed.
- **Cross-filtering** is `Apply(rows, keys, except)` (`:279`): a row matches when each filtering
  field's value is among that field's selected values, or its `SetMatch` predicate accepts it
  (values of one field OR, fields AND). A visual
  passes its own field as `except`, so the region chart keeps all four regions while products narrow
  it, and selecting the selected bar again is possible (and clears it). A filtering field missing
  from `keys` does not narrow that visual.
- **The scope** ([`DxFilterScope.cs:12`](../../src/BlazorDX.Components/DxFilterScope.cs)) cascades the
  state and subscribes to `Changed` (`:34`), re-rendering its content. That matters when the change
  does not come from the page itself: a `DxFilterBar` chip, or any component deeper down.
- **The bar** ([`DxFilterBar.cs:12`](../../src/BlazorDX.Components/DxFilterBar.cs)) renders one chip
  per field ("Region: North, South") with the `dx-chip` look, a Clear all button, and a
  `role="status"` region (`:117`) whose text it sets in `OnChanged` (`:41`), so it says nothing on
  load and "Filtered by Product: Widgets; Region: South" or "No filters applied" after each change.

## Why (accessibility + non-negotiables)

- **A change elsewhere is announced (ADR 0012).** Selecting a bar redraws a pie and a grid the
  screen-reader user is not on; the polite live region says what the filters now are.
- **Not colour alone (WCAG 1.4.1).** The demo fades the values a chart is not filtered to and
  outlines the selected ones (its charts' `Highlight` and `Selected`, see
  [cross-highlighting.md](cross-highlighting.md)), and the filter bar states every active filter in words.
- **Named controls, kept focus.** Each chip's remove button is named for its filter ("Remove filter
  Region: South"), which is why the bar renders the `dx-chip` markup itself: `DxChip`'s button is
  named "Remove" on every chip. Removing a chip moves focus to Clear all (`RemoveAsync`, `:127`),
  which uses `aria-disabled` rather than `disabled` (`:109`) so it can hold focus once nothing filters.
- **Localized and RTL-clean (ADR 0016).** Every string is in `DxFilterBar.resx` with German and
  French (the chip's "{0}: {1}" is a resource too, so French gets its no-break space before the
  colon); field names and values are the host's own strings. `dx-filterbar.css` uses logical
  properties only.
- **The grid caveat.** `DxDataGrid` keys its ticked rows and sort by row index, so the demo gives it
  a `@key` that changes with the region and product filters and clears the "Order" filter at that
  moment; otherwise ticks would outlive the rows they named. The grid has no parameter for its
  ticks either, so the demo keeps the orders it last reported and also changes the `@key` when the
  "Order" filter stops matching them (its chip removed, Clear all); otherwise the grid would keep
  those rows ticked and send them back on the next tick. Its own ticks never change the key, so
  focus stays on the checkbox.
- **Verified by** [`DxFilterScopeTests.cs`](../../tests/BlazorDX.Components.Tests/DxFilterScopeTests.cs)
  (toggle, set, clear, cross-filter, chart tag, scope re-render, chips, focus, live region, a bar
  chart toggling through the scope) and the axe gate on `/dashboard` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
