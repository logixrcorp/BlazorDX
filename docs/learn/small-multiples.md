# Small multiples — Concept → Code → Why

**Demo:** `/small-multiples` · **Source:** [`DxSmallMultiples.cs`](../../src/BlazorDX.Components/DxSmallMultiples.cs),
[`DxBarChart.cs`](../../src/BlazorDX.Components/DxBarChart.cs), [`DxLineChart.cs`](../../src/BlazorDX.Components/DxLineChart.cs)

## Concept

Four regions' quarterly sales in one clustered chart is a thicket; the same chart drawn once per
region, side by side, reads at a glance, as long as every copy uses the same scale. Fitted to its
own data, a region selling 200 a quarter would draw bars as tall as one selling 900.
`DxSmallMultiples<TRow>` splits the rows by a facet, hands each facet's points and the scale across
all of them to a chart template, and lays the charts out in a grid.

```razor
<DxSmallMultiples TRow="Sale" Rows="sales" Facet="s => s.Region" Point="s => new ChartPoint(Category: s.Quarter, Y: s.Amount)">
    <DxBarChart Points="context.Points" Min="context.Min" Max="context.Max" Width="240" Height="160" />
</DxSmallMultiples>
```

## Code

- **Facets** (`OnParametersSet`, [`DxSmallMultiples.cs:54`](../../src/BlazorDX.Components/DxSmallMultiples.cs))
  are the rows grouped by `Facet`, in first-seen order, each row turned into a point by `Point`.
  The scale is the lowest and highest `Y` across every facet.
- **The template** runs once per facet (`:93`) with a `SmallMultipleContext`: the facet, its points
  and the shared `Min` and `Max`.
- **The charts take the scale.** `DxBarChart` and `DxLineChart` gained optional `Min` and `Max`
  that stand in for the data's own extremes ([`DxBarChart.cs:220`](../../src/BlazorDX.Components/DxBarChart.cs),
  [`DxLineChart.cs:363`](../../src/BlazorDX.Components/DxLineChart.cs)). A bar chart's scale still
  holds zero, so a positive `Min` does not move it; a negative one puts every multiple's zero line
  at the same height. Unset, both draw as they do without them (`ChartSingleSeriesPinTests`).
- **The grid** (`dx-small-multiples.css`) is `repeat(auto-fill, min(100%, var(--dx-small-multiple-size)))`:
  as many columns as fit, each the size you set (240px by default; make it the charts' `Width` so
  each draws at its own size), one column on a phone.

## Why (accessibility + non-negotiables)

- **Reading order, Tab order and layout agree (WCAG 1.3.2, 2.4.3).** The multiples are in the DOM in
  facet order and the grid places them in that order, a row at a time, with no dense packing or
  `order`, so what is read, what Tab reaches next and what is seen next are the same chart. Under
  `dir="rtl"` the grid's rows run right to left, as the text does.
- **Each multiple is named (WCAG 1.3.1, 2.4.6).** It is a `role="group"` labelled by its heading
  (`DxSmallMultiples.cs:84`), so a screen reader says "North, group" on entering it, and heading navigation jumps
  between facets. `HeadingLevel` (`:77`) keeps the page's outline.
- **The shared scale is said in words (WCAG 1.4.1).** A note above the grid says every chart shares
  one scale; nothing depends on colour, and each bar keeps its value label.
- **Localized and RTL-clean (ADR 0016).** The note is in `DxSmallMultiplesResources.resx` with German
  and French; facet values are the host's. `dx-small-multiples.css` uses logical properties only.
- **Verified by** [`DxSmallMultiplesTests.cs`](../../tests/BlazorDX.Components.Tests/DxSmallMultiplesTests.cs)
  (facets, groups and headings, the shared scale, both charts' `Min`/`Max`, strings in German and
  French), [`SmallMultiplesE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/SmallMultiplesE2ETests.cs)
  (the layout's order and Tab order in LTR and RTL, each chart at its own Width, one column on a
  phone) and the axe gate on `/small-multiples` and `/small-multiples?dir=rtl` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
