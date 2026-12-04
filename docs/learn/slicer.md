# Slicers — Concept → Code → Why

**Demo:** `/slicers` · **Source:** [`DxSlicer.cs`](../../src/BlazorDX.Components/DxSlicer.cs),
[`FilterState.cs`](../../src/BlazorDX.Components/FilterState.cs)

## Concept

A slicer is the panel of checkboxes or the date range beside a Power BI, Tableau or Domo dashboard:
it picks the values of one field, and every visual narrows to them. `DxSlicer` is that panel for a
[linked-filtering](filter-scope.md) scope. It reads its field's selection from the scope's
`FilterState` and writes the user's choice back, so a chart click, a `DxFilterBar` chip or another
slicer on the same field moves it too.

```razor
<DxFilterScope State="filters">
    <DxFilterBar />
    <DxSlicer Field="Region" Items="regions" />
    <DxSlicer Field="Product" Items="products" Mode="SlicerMode.Dropdown" />
    <DxSlicer Field="Date" Label="Order date" Items="dates" Mode="SlicerMode.DateRange" />
    <DxSlicer Field="Amount" Items="amounts" Mode="SlicerMode.NumberRange" />
    <DxDataGrid TRow="SaleRow" Items="filters.Apply(orders, keys)" Accessor="accessor" />
</DxFilterScope>
```

`Items` are the field's values as `FilterState` holds them: strings, the same ones `keys` maps a row
to. A date field's values are ISO dates (`yyyy-MM-dd`), a number field's invariant-culture numbers.

## Code

- **Reading and writing** ([`DxSlicer.cs:33`](../../src/BlazorDX.Components/DxSlicer.cs)): the
  slicer takes the cascaded `FilterState` through a private `[CascadingParameter]`, as `DxFilterBar`
  does. It needs no `Changed` handler of its own: `DxFilterScope` re-renders on every change, and its
  cascade sets the slicer's parameters again (`OnParametersSet`, `:68`) however deeply it is nested,
  so a change made anywhere redraws it. A checkbox calls `Toggle`, the dropdown `Set`, Clear `Clear`;
  Select all (`:103`) adds the values the search shows to the ones already selected.
- **A range filters by the range** (`SetBound`, `:111`): it calls `FilterState.SetRange` (`:125`)
  with the bounds as typed, which sets a predicate on them, so a value its `Items` did not hold when it was
  typed still matches: `Items` cross-filtered by another field (`Apply(..., except: "Amount")`), or a
  data refresh. The chip reads "Amount: 420–700", a range with no value inside matches no row, and a
  URL or bookmark rebuilds the range from that label ([filter state in the URL](filter-url.md)).
- **Reading a range back** (`SyncRange`, `:76`): the range's "from–to" label goes back into the
  inputs as typed, so new `Items` never rewrite them; any other selection (a chart click, a preset)
  shows as its lowest and highest value, and none empties them.
- **Count and Clear**: "n of m selected" counts the `Items` the field's filter accepts (`:138`,
  through `Apply`, so a range counts too). Clear uses `aria-disabled` (`:199`) so focus stays on it once nothing is selected. The dropdown mode leaves
  both Select all and Clear to `DxMultiSelect`.

## Why (accessibility + non-negotiables)

- **Native controls, so no keyboard trap (WCAG 2.1.1, 2.1.2).** The list is a `fieldset` of native
  checkboxes, the ranges native `date` and `number` inputs, the search a native `search` input; Tab,
  Space and the arrow keys are the browser's own. It does not build on `DxListbox`, `DxSelect` or
  `DxDatePicker`, which cancelled every keydown, Tab included, until DX-16. The dropdown is DX-9's
  `DxMultiSelect`, whose Tab leaves.
- **Status messages (WCAG 4.1.3).** The count is a `role="status"` region (`:154`), so Select all
  and Clear, which change the selection without moving focus, are announced; the dropdown mode
  leaves that to `DxMultiSelect`'s own status. A search with no match says "No matches" in a second
  status (`:243`) that is always in the document.
- **Named, sized and visible.** The legend names the group, the search is "Search Region", the range
  inputs are labelled From and To. Each checkbox row is a 28px label target (WCAG 2.5.8), every
  control shows a focus outline, and selection is a tick, not a colour (WCAG 1.4.1).
- **Localized and RTL-clean (ADR 0016).** Strings in `DxSlicer.resx` with German and French;
  `dx-slicer.css` uses logical properties only.
- **Verified by** [`DxSlicerTests.cs`](../../tests/BlazorDX.Components.Tests/DxSlicerTests.cs)
  (ticks, count, search, Select all, Clear, a change from outside, a nested slicer, the dropdown,
  number and date ranges, an empty range, cross-filtered and refreshed range `Items`) and the axe gate on `/slicers` and `/slicers?dir=rtl` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
