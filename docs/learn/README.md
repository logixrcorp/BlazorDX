# Learn: Phase-1 documents-track components

Three styled (Tier 2) components shipped in Phase 1 of the documents & reporting
track. Each "learn" page below follows one shape — **Concept → Code → Why** — so
you can go from "what is this" to the exact line that implements it to the reason
it was built that way.

**How to read these:** start at the Concept (one paragraph: what the component is
for), skim the Code section (annotated `file:line` deep links into `src/`), and
read the Why (how the decision ties back to a non-negotiable or an ADR). The
`file:line` references point at the current `src/` tree; if a line drifts, search
for the quoted member name.

## Lookup table

| Component | Demo route | Key source (`file:line`) | ADRs |
|---|---|---|---|
| [File manager](file-manager.md) | `/files` | [`DxFileManager.cs:25`](../../src/BlazorDX.Components/DxFileManager.cs) · [`FileManagerPrimitive.cs:39`](../../src/BlazorDX.Primitives/Files/FileManagerPrimitive.cs) | [0013](../adr/0013-render-mode-selection.md), [0012](../adr/0012-wcag-conformance-gate.md), [0007](../adr/0007-security-baseline.md), [0001](../adr/0001-two-tier-headless.md) |
| [Scheduler](scheduler.md) | `/scheduler` | [`DxScheduler.cs:27`](../../src/BlazorDX.Components/DxScheduler.cs) · `SchedulerPrimitive.cs` | [0013](../adr/0013-render-mode-selection.md), [0012](../adr/0012-wcag-conformance-gate.md), [0011](../adr/0011-speed-vs-size-rust-profile.md), [0001](../adr/0001-two-tier-headless.md) |
| [Linked filtering](filter-scope.md) | `/dashboard` | [`FilterState.cs`](../../src/BlazorDX.Components/FilterState.cs) · [`DxFilterScope.cs`](../../src/BlazorDX.Components/DxFilterScope.cs) · [`DxFilterBar.cs`](../../src/BlazorDX.Components/DxFilterBar.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |
| [Slicers](slicer.md) | `/slicers` | [`DxSlicer.cs`](../../src/BlazorDX.Components/DxSlicer.cs) · [`FilterState.cs`](../../src/BlazorDX.Components/FilterState.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |
| [Filter state in the URL](filter-url.md) | `/filter-url`, `/filter-url/orders` | [`DxFilterUrl.cs`](../../src/BlazorDX.Components/DxFilterUrl.cs) · [`DxFilterBookmarks.cs`](../../src/BlazorDX.Components/DxFilterBookmarks.cs) · [`FilterState.cs`](../../src/BlazorDX.Components/FilterState.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md), [0002](../adr/0002-zero-reflection-source-generation.md) |
| [Multi-select](multi-select.md) | `/select` | [`DxMultiSelect.cs`](../../src/BlazorDX.Components/DxMultiSelect.cs) · [`MultiSelectPrimitive.cs`](../../src/BlazorDX.Primitives/Overlays/MultiSelectPrimitive.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0001](../adr/0001-two-tier-headless.md) |
| [KPI card](kpi-card.md) | `/kpi` | [`DxKpiCard.cs`](../../src/BlazorDX.Components/DxKpiCard.cs) | [0012](../adr/0012-wcag-conformance-gate.md) |
| [Calendar](calendar.md) | `/calendar` | [`DxCalendar.cs`](../../src/BlazorDX.Components/DxCalendar.cs) · [`CalendarPrimitive.cs`](../../src/BlazorDX.Primitives/Inputs/CalendarPrimitive.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0001](../adr/0001-two-tier-headless.md) |
| [PDF / document viewer](document-viewer.md) | `/docviewer` | [`DxDocumentViewer.cs:59`](../../src/BlazorDX.Components/DxDocumentViewer.cs) | [0013](../adr/0013-render-mode-selection.md), [0012](../adr/0012-wcag-conformance-gate.md), [0007](../adr/0007-security-baseline.md), [0010](../adr/0010-documents-and-reporting-integration.md) |
| [Multi-series and combo charts](multi-series-charts.md) | `/charts-multi` | [`DxComboChart.cs`](../../src/BlazorDX.Components/DxComboChart.cs) · [`ChartSeries.cs`](../../src/BlazorDX.Components/ChartSeries.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |
| [Maps](maps.md) | `/maps` | [`DxMap.cs`](../../src/BlazorDX.Components/DxMap.cs) · [`DxTileMap.cs`](../../src/BlazorDX.Components/DxTileMap.cs) · [`GeoProjection.cs`](../../src/BlazorDX.Primitives/Geo/GeoProjection.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0002](../adr/0002-zero-reflection-source-generation.md), [0001](../adr/0001-two-tier-headless.md) |
| [Pivot grid](pivot-grid.md) | `/pivot` | [`DxPivotGrid.cs`](../../src/BlazorDX.Components/DxPivotGrid.cs) · [`PivotGridPrimitive.cs`](../../src/BlazorDX.Primitives/Grid/PivotGridPrimitive.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0008](../adr/0008-shared-primitive-engine.md), [0001](../adr/0001-two-tier-headless.md) |
| [Conditional formatting](conditional-formatting.md) | `/formatting`, `/pivot` | [`ConditionalFormat.cs`](../../src/BlazorDX.Components/ConditionalFormat.cs) · [`DxDataGrid.cs`](../../src/BlazorDX.Components/DxDataGrid.cs) · [`DxPivotGrid.cs`](../../src/BlazorDX.Components/DxPivotGrid.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |
| [Chart export and region print](export.md) | `/export` | [`DxChartExport.cs`](../../src/BlazorDX.Components/DxChartExport.cs) · [`DxPrintRegion.cs`](../../src/BlazorDX.Components/DxPrintRegion.cs) · [`export.ts`](../../src/BlazorDX.Interop.Ts/src/export.ts) | [0012](../adr/0012-wcag-conformance-gate.md), [0007](../adr/0007-security-baseline.md), [0013](../adr/0013-render-mode-selection.md) |
| [Chart drill-down](drill-down.md) | `/drilldown` | [`DxDrillDown.cs`](../../src/BlazorDX.Components/DxDrillDown.cs) · [`DxBreadcrumbs.cs`](../../src/BlazorDX.Components/DxBreadcrumbs.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |
| [Cross-highlighting and selected marks](cross-highlighting.md) | `/dashboard` | [`ChartSeries.cs`](../../src/BlazorDX.Components/ChartSeries.cs) · [`FilterState.cs`](../../src/BlazorDX.Components/FilterState.cs) · [`dx-chart.css`](../../src/BlazorDX.Components/wwwroot/dx-chart.css) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |
| [Small multiples](small-multiples.md) | `/small-multiples` | [`DxSmallMultiples.cs`](../../src/BlazorDX.Components/DxSmallMultiples.cs) · [`DxBarChart.cs`](../../src/BlazorDX.Components/DxBarChart.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |
| [Chart tooltips and keys](chart-tooltips.md) | `/chart-tooltips` | [`ChartTooltip.cs`](../../src/BlazorDX.Components/ChartTooltip.cs) · [`ChartSelectionPrimitive.cs`](../../src/BlazorDX.Primitives/Charts/ChartSelectionPrimitive.cs) · [`positioning.ts`](../../src/BlazorDX.Interop.Ts/src/positioning.ts) | [0022](../adr/0022-chart-keyboard-tooltips.md), [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |
| [100% stacked bars and stacked areas](stacked-charts.md) | `/charts-stacked` | [`DxStackedBarChart.cs`](../../src/BlazorDX.Components/DxStackedBarChart.cs) · [`DxAreaChart.cs`](../../src/BlazorDX.Components/DxAreaChart.cs) | [0012](../adr/0012-wcag-conformance-gate.md), [0016](../adr/0016-localization-rtl-strategy.md) |

## The non-negotiables these pages tie back to

- **Two-tier headless** ([ADR 0001](../adr/0001-two-tier-headless.md)): a Tier 1
  headless primitive owns logic/state; the Tier 2 `Dx*` component owns DOM + styling.
- **Render mode is a per-component choice** ([ADR 0013](../adr/0013-render-mode-selection.md)).
- **WCAG 2.2 AA is a gate, not a nice-to-have** ([ADR 0012](../adr/0012-wcag-conformance-gate.md)) —
  notably a drag-free move alternative (2.5.7), correct ARIA roles, and visible focus.
- **Security baseline** ([ADR 0007](../adr/0007-security-baseline.md)) — untrusted
  values never become live `src`/`href` without passing an allowlist.
- **1000-line file cap** ([ADR 0006](../adr/0006-1000-line-file-cap.md)).
