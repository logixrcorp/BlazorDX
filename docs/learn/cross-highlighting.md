# Cross-highlighting and selected marks — Concept → Code → Why

**Demo:** `/dashboard` · **Source:** [`ChartSeries.cs`](../../src/BlazorDX.Components/ChartSeries.cs),
[`FilterState.cs`](../../src/BlazorDX.Components/FilterState.cs),
[`dx-chart.css`](../../src/BlazorDX.Components/wwwroot/dx-chart.css)

## Concept

Linked filtering ([filter-scope.md](filter-scope.md)) removes what a selection leaves out. Power BI's
default is gentler: the other visuals keep all their data and *fade* what the selection does not
reach, so the context stays on screen. Every BlazorDX chart with discrete marks, `DxGraph` (which
hands them to its kind) and the maps (`DxMap`, `DxTileMap`) take the same two parameters for that:

- `Highlight`: the keys of the marks to emphasise. The rest fade; these are outlined, and a polite
  status names them.
- `Selected`: the keys of the selected marks. They are outlined, carry `aria-pressed`, and the
  status names them.

Both are `IReadOnlySet<string>?`, and null (the default) leaves a chart's markup exactly as before.

```razor
<DxFilterScope State="filters">
    <DxRadioGroup TValue="bool" Items="modes" Value="filters.Highlighting" AriaLabel="Selection"
                  ValueChanged="@((bool on) => filters.Highlighting = on)" />
    <DxFilterBar />
    <DxBarChart Points="RegionBars" Highlight='filters.Highlight(Rows("Region"), keys, "Region")'
                Selected='filters.Values("Region")' OnPointSelected='e => filters.Toggle("Region", e)' />
</DxFilterScope>
@code {
    // Every order in highlight mode; in filter mode the orders every other field allows.
    private IReadOnlyList<OrderRow> Rows(string field) =>
        filters.Highlighting ? orders : filters.Apply(orders, keys, except: field);
}
```

## Code

- **One key per mark** ([`ChartSeries.cs:174`](../../src/BlazorDX.Components/ChartSeries.cs)):
  `Key(point)` is a `ChartPoint`'s string `Tag`, else its `Category`, the value
  `FilterState.Toggle(field, ChartPointEventArgs)` records, so `filters.Values(field)` is already a
  chart's `Selected`. A point also matches by its `Series`. The other shapes key by what their
  selection event returns: a bullet row's `Tag` or `Label`, a tree node's label or any ancestor's
  (so highlighting "East" lights its cities), a Sankey or network node's `Id` (a network edge fades
  as a Sankey flow does), a map region's or point's id (a tile's postal code), a chord node's,
  parallel row's or word's text, a radar series by name and a radar vertex by its axis (an axis holds a vertex of
  every series, so it fades no series: the vertices off it fade and its label is bold and underlined).
- **Shared helpers, not per-chart copies.** `Emphasis(highlight, selected, keys…)` (`:195`) returns
  the class suffix: `" dx-chart-hl"` when the selection or the highlight holds a key,
  `" dx-chart-dim"` when a highlight leaves it out, else nothing. `Dim` (`:199`) fades a Sankey flow
  or a chord ribbon that reaches neither highlighted end (no outline: its width is its value).
  `Pressed` (`:203`) adds `aria-pressed` inside each chart's `role="button"` branch, so it never
  lands on a role that forbids it. `Announce` (`:217`) renders `ChartSelectionStatus` (`:277`), a
  visually hidden `role="status"` with "Selected: North, South" or "Nothing selected", then, while a
  highlight fades marks, "Highlighted: Widgets, Gadgets" for the highlighted keys the selection does
  not already name (or "Nothing highlighted"), naming each key as its mark shows it: `NameOf` (`:238`) gives a `Tag`-keyed point's `Category`, a bullet its
  row's `Label`, a Sankey or network its node's `Label`, a map its mark's name. Each chart calls the helpers once, next to its existing
  active and hovered classes.
- **The two cues** (`dx-chart.css:501`): a faded mark is at 30 % opacity (a faded group fades its
  shapes, never its label nor a mark inside it that is emphasised itself), and a faded word, which
  is text, takes the muted text colour instead (4.5:1 or more); an emphasised filled shape gets a 2 px outline in the text colour, a
  line or a stroked marker draws thicker, a word is bold and underlined. A white label on a faded
  treemap cell, heatmap cell or funnel stage switches to the text colour.
- **Highlight mode** ([`FilterState.cs:44`](../../src/BlazorDX.Components/FilterState.cs)):
  `Highlighting` raises `Changed`, so `DxFilterScope` redraws every visual and `DxFilterBar` says
  "Highlighting Region: North" instead of "Filtered by …". `Highlight(rows, keys, field)` (`:293`) is
  the field's values among the rows that match every filtering field, or null when every row does.
  Given every row (highlight mode) it fades whatever any selection does not reach; given
  `Apply(rows, keys, except: field)` (filter mode) only the chart's own selection fades the rest of
  its marks, which replaces the demo's old slate recolouring.

## Why (accessibility + non-negotiables)

- **Never colour alone (WCAG 1.4.1).** Opacity is a colour change, so the emphasised marks are also
  outlined (or thickened, or underlined), and the filter bar says what is active in words.
- **Contrast stays on the data that matters (1.4.11).** The emphasised marks keep their full colour
  plus a text-colour outline; only the de-emphasised shapes fade, and text never does: a label
  keeps its colour and a faded word turns the muted text colour (1.4.3).
- **State on the mark (4.1.2).** A selectable mark is a `role="button"`, which may carry
  `aria-pressed`; once a host passes `Selected`, every mark says `true` or `false`, so a screen
  reader hears "North: 3200, toggle button, pressed". A map's marks are `role="img"` inside its one
  tab stop (`aria-activedescendant`), which takes no `aria-pressed`, so its status says the selection
  (`MapFrame`'s `ClassOf` and `Render` call the same helpers, and `dx-map.css` draws the two cues for
  a page without `dx-chart.css`).
- **A highlight is in words too (1.3.1).** The fade and the outline are visual, so the status names
  the highlighted marks: a screen reader hears "Nothing selected. Highlighted: Widgets, Gadgets,
  Gizmos" when North's selection reaches three of the pie's four products.
- **A change elsewhere is announced (ADR 0012).** The chart's status speaks when its selection or
  highlight changes, whether the user pressed Enter on it, removed a chip or cleared all; the filter bar's
  status says the mode and the filters.
- **No markup change until asked.** With neither parameter, `ChartSingleSeriesPinTests` still match
  their b0c2b19 markup byte for byte (but for the line chart's DX-20 tooltip targets).
- **Grids stay filtered.** A grid cannot fade a row, so in highlight mode the demo keeps passing it
  `Apply`'s rows, as Power BI does for a table.
- **Localized (ADR 0016).** "Selected: {0}", "Nothing selected", "Highlighted: {0}", "Nothing
  highlighted" and "Highlighting {0}" are in the
  chart and filter-bar resources with German and French.
- **Verified by** [`ChartHighlightTests.cs`](../../tests/BlazorDX.Components.Tests/ChartHighlightTests.cs)
  (every chart: unchanged with neither set, outline and fade counts, `aria-pressed` only on buttons,
  the status by name, the highlight in the status, a radar highlighted by axis, `DxGraph` passing
  both on), [`DxMapTests.cs`](../../tests/BlazorDX.Components.Tests/DxMapTests.cs) (a map's and a
  tile map's two cues and status, no `aria-pressed`), [`DxFilterScopeTests.cs`](../../tests/BlazorDX.Components.Tests/DxFilterScopeTests.cs)
  (mode, `Highlight`, the bar's wording) and
  [`DashboardE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/DashboardE2ETests.cs) (computed opacity and
  outline after a keyboard selection, the pie fading in highlight mode and its status, an outlined
  radar vertex at full opacity inside a faded series, and a faded word at 4.5:1 or more).

Skipped: Power BI's partial highlight (the selected share of each bar drawn inside its full,
faded bar); a highlight here is a set of whole marks. So the box plot and histogram take neither
parameter: a box or bin sums many rows, and no key names it whole (add them with partial highlight);
nor do the line and area charts, which draw each series as one shape.
