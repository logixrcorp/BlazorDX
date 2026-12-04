# KPI card — Concept → Code → Why

**Demo:** `/kpi` · **Source:** [`DxKpiCard.cs`](../../src/BlazorDX.Components/DxKpiCard.cs),
[`dx-kpi.css`](../../src/BlazorDX.Components/wwwroot/dx-kpi.css)

## Concept

The most common tile on a dashboard: one number, what it measures, how it moved since the last
period, how close it is to its target, and the recent trend. `Label` and `Value` are all it needs;
`Previous` adds the change, `Target` the progress, `Trend` the sparkline, and `OnClick` makes the
tile a drill-down. `Format` is a .NET numeric format string ("C0", "N1", "P1") applied with the
current culture, so the same card reads `1 284 000 €` in French and `$1,284,000` in American
English.

## Code

- **Composition, not a new surface.** The tile is a [`DxCard`](../../src/BlazorDX.Components/DxCard.cs)
  with class `dx-kpi`; the target bar is a [`DxProgress`](../../src/BlazorDX.Components/DxProgress.cs)
  and the trend a [`DxSparkline`](../../src/BlazorDX.Components/DxSparkline.cs).
- **The change** is in `BuildChange`: a percentage of `Previous` (`P1`), or the absolute change in
  `Format` when `Previous` is zero. Up, down and flat each get a glyph (`▲`, `▼`, `=`) and words
  ("Up 12.4% vs last month"); `HigherIsBetter` turns up or down into the `dx-kpi-good` or
  `dx-kpi-bad` class.
- **The target** shows the value as a percentage of a positive `Target` in text and in the bar,
  which clamps at 100%. A zero or negative target is not drawn.
- **Drill-down.** With `OnClick` set, the label renders as `<button type="button">`; its `::after`
  is stretched over the card (the card is `position: relative`), so the whole tile is the target
  and the focus ring is drawn around it.

## Why (accessibility + non-negotiables)

- **Never colour alone (WCAG 1.4.1).** Direction is carried by the glyph and the words, and the
  good or bad judgement by a visible word ("▲ Up 10.5% vs last month, unfavorable"); green and red
  are an extra cue.
- **A real button, named by what it shows (WCAG 4.1.2, 2.5.3).** A drillable card is not a `div`
  with a click handler: it is reachable by Tab, activates on Enter and Space, and its name is the
  visible label. The stretched hit area clears the 24 by 24 px target size (2.5.8).
- **Live updates are announced.** The label, value and change sit in one `aria-live="polite"`,
  `aria-atomic="true"` region, so a value pushed by the app is read as "Revenue, $1,290,000, Up
  13.0% vs last month" rather than missed.
- **RTL and localization.** [`dx-kpi.css`](../../src/BlazorDX.Components/wwwroot/dx-kpi.css) uses
  logical properties only; the component's strings are in `DxKpiCard.resx` with German and French.
- **Verified by** [`DxKpiCardTests.cs`](../../tests/BlazorDX.Components.Tests/DxKpiCardTests.cs)
  and the axe gate on `/kpi` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
