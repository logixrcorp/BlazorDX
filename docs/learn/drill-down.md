# Chart drill-down — Concept → Code → Why

**Demo:** `/drilldown` · **Source:** [`DxDrillDown.cs`](../../src/BlazorDX.Components/DxDrillDown.cs),
[`DxBreadcrumbs.cs`](../../src/BlazorDX.Components/DxBreadcrumbs.cs)

## Concept

Click 2025 and the chart shows its quarters; click Q2 and it shows April to June; the trail above
climbs back. Every BI tool does this on a date or any other hierarchy. `DxDrillDown<TRow>` owns the
hierarchy and the path; the chart inside it is any chart that takes `Points` and raises
`OnPointSelected`, and knows nothing about drilling.

```razor
<DxFilterScope State="filters">
    <DxFilterBar />
    <DxDrillDown TRow="Sale" Rows="sales" Levels="levels" Value="s => s.Amount" RootLabel="All years">
        <DxBarChart Points="context.Points" OnPointSelected="context.OnPointSelected" />
    </DxDrillDown>
    <DxPieChart Points="RegionSlices" />   @* sums filters.Apply(sales, keys) per region *@
</DxFilterScope>

@code {
    private static readonly DrillLevel<Sale>[] levels =
    [
        new("Year", s => s.Year.ToString(CultureInfo.InvariantCulture)),
        new("Quarter", s => "Q" + ((s.Month + 2) / 3).ToString(CultureInfo.InvariantCulture)),
        new("Month", s => DateTimeFormatInfo.InvariantInfo.GetAbbreviatedMonthName(s.Month)),
    ];
    private static readonly Dictionary<string, Func<Sale, string>> keys = levels.ToDictionary(l => l.Name, l => l.Key);
}
```

Without a `DxFilterScope` around it, it drills on its own.

## Code

- **Levels** are `DrillLevel<TRow>(Name, Key)`: the name is announced and is the filter field the
  level writes; the key is a row's value at that level and becomes the point's `Category`.
- **Points** (`Points()`, [`DxDrillDown.cs:122`](../../src/BlazorDX.Components/DxDrillDown.cs)) are
  the rows inside the path, grouped by the current level's key in first-seen order (so pass the rows
  sorted), each folded with `Aggregate` over `Value`: the sum unless you pass another
  (`Aggregate="v => v.Average()"`).
- **Drilling** (`Drill`, `:85`) appends the selected point's `Category` to the path; the last level
  does not drill. The child gets the points, the level's name and this handler through
  `DrillDownContext`. **Climbing** (`Climb`, `:103`) is `DxBreadcrumbs`' new `OnItemSelected`: with
  it wired, a crumb without `Href` is a button that raises its index
  ([`DxBreadcrumbs.cs:35`](../../src/BlazorDX.Components/DxBreadcrumbs.cs)). `Path` exposes the
  drilled values.
- **The scope.** Inside a `DxFilterScope`, drilling calls `Set(level, [value])`, which replaces what
  a slicer had there, and climbing clears what drilling wrote, and only that (`written`). On every
  parameter set (`DxDrillDown.cs:68`, which the scope triggers on each change) it keeps only the drilled levels the
  scope still holds, so removing the "Year" chip or Clear all climbs it to the top and drops the
  quarter it had written below.
- **Other controls on its fields.** A slicer, a chart, a second drill-down, a bookmark or the URL can
  filter a level's field too. The drill-down leaves such a filter alone. If it changes a level
  the drill-down is in, the drill-down climbs out of that level and the new filter stays. Leaving the
  page while drilled leaves the filter in an app-level `FilterState`, as a selected bar does. On return
  the drill-down starts at the top with that filter still on, and its chip or slicer removes it.

## Why (accessibility + non-negotiables)

- **Full keyboard operation (WCAG 2.1.1, 2.1.2).** Drilling uses the chart's own keys (Tab to it,
  arrows, Enter), and the chart stays focused through the drill, since the same element re-renders
  with new points. Climbing is a real `<button>` in the trail. The clicked crumb becomes the current
  item, a `<span aria-current="page">`, so `DxBreadcrumbs` moves focus to it (`tabindex="-1"`,
  `OnAfterRenderAsync`, `DxBreadcrumbs.cs:124`) rather than letting it fall to the page; Tab then reaches the chart.
- **A level change is announced (ADR 0012).** A polite `role="status"` region (`DxDrillDown.cs:148`) is empty on
  load, then says "Showing Quarter in 2025" or "Showing Year" after each step, whichever way it came
  (the chart, the trail, a filter chip).
- **Targets and focus (WCAG 2.5.8, 2.4.7).** The crumb buttons are at least 24 by 24 px, with a
  visible focus outline (`dx-structure.css`).
- **Not colour alone (WCAG 1.4.1).** The current level is in words in the trail, bold and marked
  `aria-current`; the path is also in the filter bar's chips.
- **Localized and RTL-clean (ADR 0016).** "All", the trail's name ("Drill-down path") and both
  announcements are in `DxDrillDownResources.resx` with German and French; level names and values
  are the host's. `dx-drilldown.css` uses logical properties only.
- **Verified by** [`DxDrillDownTests.cs`](../../tests/BlazorDX.Components.Tests/DxDrillDownTests.cs)
  (aggregation, drill by click and by Enter, the last level, a custom aggregate, climb and focus,
  the scope's path and a removed chip, filters others set on its levels, two drill-downs, strings in
  German and French) and the axe gate on `/drilldown` and `/drilldown?dir=rtl` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
