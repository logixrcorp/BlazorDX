# 100% stacked bars and stacked areas — Concept → Code → Why

**Demo:** `/charts-stacked` · **Source:** [`DxStackedBarChart.cs`](../../src/BlazorDX.Components/DxStackedBarChart.cs),
[`DxAreaChart.cs`](../../src/BlazorDX.Components/DxAreaChart.cs), [`ChartSeries.cs`](../../src/BlazorDX.Components/ChartSeries.cs)

## Concept

A stacked bar shows how big each category is and what it is made of; when the sizes differ a lot,
the mix is hard to compare. A 100% stacked bar drops the size and keeps the mix: every category is
the same height, split by share. A stacked area does the same over a continuous X, and a 100% stacked
area shows how the shares move. Power BI has all four; BlazorDX's stacked bar and area charts now do.

```razor
<DxStackedBarChart Categories="quarters" Points="sales" Percent="true" />   @* new ChartPoint(Category: "Q1", Y: 120, Series: "Stores") *@
<DxAreaChart Points="visits" />                   @* new ChartPoint(X: day, Y: 420, Series: "Mobile"): stacked *@
<DxAreaChart Points="visits" Percent="true" />    @* each X stacked to 100% *@
```

## Code

- **100% stacked bars.** `DxStackedBarChart.Percent` ([`DxStackedBarChart.cs:50`](../../src/BlazorDX.Components/DxStackedBarChart.cs))
  divides each value by its category's total over the *visible* series (`:242`), so hiding a series
  in the legend spreads the rest over 100%, and draws against a scale of 1. It stacks whatever
  `Stacked` says. A bar's label reads its share with one decimal (`:248`, `"P1"`), and `PercentAxis`
  (`:350`) puts a tick and a gridline every 25% in a 40-unit gutter before the bars (`"P0"`). Both
  format in `CultureInfo.CurrentCulture`, so German reads "25,0 %". Without `Percent` nothing moves:
  the gutter is 0 and the markup is pinned.
- **Values.** `ShowValues` prints each column's total above it, over the series the legend shows, or each
  bar's own value with `Stacked="false"`. `Percent` prints none: its axis and labels read shares.
  `DxWaterfallChart.ShowValues` prints each bar's signed change the same way. Both use `DxBarChart`'s
  label style and number format, and keep 16 units above the highest bar for its label.
- **Stacked areas.** With two or more `Series` names, `DxAreaChart.StackAsync` (`DxAreaChart.cs:172`)
  aligns the series by `X`: every distinct X, ascending, is one column, laid out evenly by its index,
  as the one-series chart lays out its points. A series with no point at an X adds 0 there (no
  interpolation), and a repeated X keeps its first Y (the `ponytail:` note at `:169`). Each series is
  LTTB-downsampled on its own through `IGridCompute.DownsampleAsync` and every band is drawn at the
  union of the X they keep (`:192`), so one series' spike is not lost to another's pass.
- **Bands.** `BuildLayers` (`:408`) stacks the visible series in first-seen order: each band is a
  polygon from the top of the one below (the zero line for the first) to its own top, and its top
  edge is a polyline in the series' colour and dash. `Percent` divides each X's tops by its total.
  The Y scale runs from zero to the highest top, so a 100% chart always reaches the top. A negative
  value stacks downward over the band below it (the `ponytail:` note there). Each band's top edge
  carries DX-20's tooltip targets, drawn by `BuildTargets` (`:475`), numbered band by band, each
  reading its series' own value (its share under `Percent`, after the value with `FieldNames`) and
  handing `TooltipTemplate` the point
  behind it (a zero point where the series has none at that X).
- **Legend and zoom.** The legend is `ChartSeries.RenderLegend` (`:307`), as `DxLineChart`'s:
  a toggle button per series with a line swatch in its dash, raising `OnLegendToggled`. Zoom and pan
  work as before, in column-index units.
- **One series** (or none, or `Percent` with one series) draws the plain area chart, with no stacking.

## Why (accessibility + non-negotiables)

- **Not by colour alone (WCAG 1.4.1).** Each band's top edge has the series' dash pattern, and its
  legend swatch draws the same dash; stacked bars keep the legend's order in every column; a hidden
  series is struck through in the legend, not only dimmed.
- **Values in words.** A 100% bar's accessible name reads its share ("North, Q1: 25.0%"), or with
  `FieldNames` its value and then its share ("Region: North, Quarter: Q1, Sales: 10 (25.0%)"); each chart's summary says which kind it is ("100% stacked bar chart, 3 series across 4
  categories", "Stacked area chart, 3 series, …") and counts the visible series, with whole-sentence
  keys in English, German and French.
- **Keyboard.** Legend entries are native buttons with `aria-pressed`. A stacked bar chart and a
  stacked area chart are each one tab stop: the arrow keys move between the bars, or between the
  bands' targets as a one-series chart's move between its points, and the area chart's zoom keys
  are unchanged (DX-20, [chart-tooltips.md](chart-tooltips.md)).
- **RTL (ADR 0016).** The percent ticks keep `direction: ltr` (`.dx-stacked-tick` in `dx-chart.css`),
  so "100 %" never shows as "% 100" and a tick still ends before the bars under `dir="rtl"`.
- **Verified by** [`DxStackedChartsTests.cs`](../../tests/BlazorDX.Components.Tests/DxStackedChartsTests.cs)
  (the pins, shares and axis in English and German, the legend re-spreading to 100%, bands stacked
  on each other, alignment by X, the downsampling union, the layers' tooltip targets, the summaries' keys
  and their German and French),
  [`StackedChartsE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/StackedChartsE2ETests.cs) (the ticks in
  LTR and RTL) and the axe gate on `/charts-stacked` and `/charts-stacked?dir=rtl` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
