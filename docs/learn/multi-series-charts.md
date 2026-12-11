# Multi-series and combo charts — Concept → Code → Why

**Demo:** `/charts-multi` · **Source:** [`DxComboChart.cs`](../../src/BlazorDX.Components/DxComboChart.cs),
[`ChartSeries.cs`](../../src/BlazorDX.Components/ChartSeries.cs),
[`DxBarChart.cs`](../../src/BlazorDX.Components/DxBarChart.cs),
[`DxLineChart.cs`](../../src/BlazorDX.Components/DxLineChart.cs)

## Concept

`ChartPoint.Series` names the series a point belongs to. Give it two or more distinct names and
`DxBarChart` draws clustered bars (one band per `Category`, the series side by side inside it),
`DxLineChart` draws one line per series, and the new `DxComboChart` draws some series as bars and
the ones named in `LineSeries` as lines over the same categories — with `SecondaryAxis`, those
lines read against their own value axis on the inline-end side. Each chart's legend hides or
restores a series and raises `OnLegendToggled`, as `DxStackedBarChart`'s does. One series (or no
`Series` at all) renders exactly as it did before.

```razor
<DxBarChart Points="sales" />        @* new ChartPoint(Category: "Q1", Y: 40, Series: "North") *@
<DxLineChart Points="readings" />    @* new ChartPoint(X: t, Y: v, Series: "Sensor A") *@
<DxComboChart Points="points" LineSeries="@(["Margin %"])" SecondaryAxis="true" />
```

## Code

- **Shared series bookkeeping.** `ChartSeries` finds the series and categories in first-seen order,
  gives each series a stable colour (an explicit `ChartPoint.Color`, else the palette colour of its
  index among *all* series, so hiding one never recolours the rest) and, for lines, a dash pattern,
  and renders the toggle legend.
- **Clustered bars.** `DxBarChart.Layout()` builds the draw order — category-major, visible series
  minor, a missing (series, category) pair skipped — and the keyboard walks the bars in that order.
  A selection event still reports the point's index into `Points`.
- **Lines.** `DxLineChart` downsamples each series on its own through `IGridCompute.DownsampleAsync`
  (one LTTB pass per series), plots them over a shared X domain (zoom/pan unchanged) and a Y range
  fitted to the visible series.
- **Combo.** `DxComboChart` scales each axis to a 1-2-5 step over `[min(0, data min), max(0, data max)]`,
  so 0 is always a tick: a bar grows up or down from zero and a line dips below it. With
  `SecondaryAxis` and a negative value on either axis, both axes take the larger step count above
  zero and the larger below it, so they share one zero line and every gridline (the shorter axis
  reaches past its data to match). With no negative value each axis keeps its own steps. Ticks read
  as the marks' labels do, grouped in the current culture ("6,000").
- **Negative values.** A negative value draws a zero line over the bars, in `DxComboChart` and in
  `DxBarChart`, whose bars (single, clustered or `Horizontal`) grow from it either way. With no
  negative value there is no zero line, and single-series bars render as before.

## Why (accessibility + non-negotiables)

- **Not by colour alone (WCAG 1.4.1).** Lines differ by dash pattern as well as colour, and each
  legend swatch draws the same dash; bar series keep the legend's order inside every band; a series
  on the second axis says "(second axis)" in its legend entry; a hidden series is struck through;
  the zero line is twice a gridline's width as well as darker.
- **Keyboard and state.** Legend entries are native buttons with `aria-pressed`; the chart's
  accessible summary counts the visible series.
- **RTL (ADR 0016).** The combo chart's axes and category labels are HTML in a logical grid around a
  marks-only SVG, so `dir="rtl"` swaps the axes and reverses the categories, and one
  `[dir="rtl"]` transform mirrors the marks to match. Tick labels, and `DxBarChart`'s value labels, keep
  `direction: ltr`, so a negative value reads "-20", not "20-", and a horizontal bar's label stays
  clear of its bar. A horizontal chart's category labels keep reading right to left; under
  `:dir(rtl)` their text-anchor turns from `end` to `start`, which is their right edge there, so
  they still end before the bars, negative value or not (`ComboChartE2ETests`).
- **One series is pinned.** `ChartSingleSeriesPinTests` compares single-series bar and line markup
  with what the charts rendered before multi-series support.
- **Verified by** [`DxMultiSeriesChartsTests.cs`](../../tests/BlazorDX.Components.Tests/DxMultiSeriesChartsTests.cs)
  and the axe gate on `/charts-multi` and `/charts-multi?dir=rtl` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
