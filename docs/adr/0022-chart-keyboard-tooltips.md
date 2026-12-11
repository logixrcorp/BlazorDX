# ADR 0022 — Charts as Power BI visuals: one tab stop, a tooltip on hover and from the keyboard

**Status:** Accepted. The owner's decision on DX-20, 2026-12-05: "Mirror what PowerBI does". Built in
`ChartTip<T>`, every chart that takes a `TooltipTemplate`, both maps (through `MapFrame`) and `DxGraph`.
Out of scope: the gauges, the KPI card, the sparkline and the Gantt chart (see "Out of scope" below).

## Context

Microsoft Learn documents Power BI's report visuals this way. Tab moves from object to object on a
page, charts included, and all visuals support keyboard navigation. A visual shows a tooltip on hover
by default, with the field name and value of each field it uses, and an author can turn a visual's
tooltips off. Ctrl+H shows or hides a tooltip from the keyboard. Enter or Space selects a data point.
Esc leaves the visual. A report-page tooltip is not interactive and holds no tab stop.

Before this, on main 381df04, a chart was a tab stop with a rich tooltip only when something was wired
(a selection or hover callback, a `TooltipTemplate`, or `Zoomable` on the scatter and bubble charts),
apart from the line, area, combo, box plot and histogram charts, which always were. A plain chart was a `role="img"` with SVG titles, but the plain
scatter and radar charts and every stacked bar and funnel chart had none. The treemap, sunburst, Sankey, chord,
network, parallel coordinates and word cloud made each mark its own tab stop.

## Decision

Every chart that takes a `TooltipTemplate`, and the maps:

- is exactly one tab stop, whatever it has wired, apart from its legend's buttons (and a map's zoom
  buttons and data table, or a zoomed chart's Reset zoom button): a `role="application"` whose arrow
  keys, Home and End move the active mark (`aria-activedescendant`);
- keeps its legend (`ChartSeries.RenderLegend`, or the pie's, stacked bar's and radar's own) outside
  that tab stop. Each legend button hides or shows a series, so it stays a tab stop of its own, after
  the chart's. In another chart's tooltip the legend's buttons take `tabindex="-1"` through
  `ChartSeries.LegendButton`, and no press (`dx-chart.css`), which would move focus into the panel;
- shows the active or hovered mark's tooltip: the `TooltipTemplate`, else the mark's own label. It
  opens on hover, when an arrow key makes a mark active, and on Ctrl+H, which shows or hides the active
  mark's tooltip and makes the first mark active when none is;
- leaves its marks on Escape, as Power BI's Esc leaves the visual: the tooltip closes and no mark stays
  active, so `aria-activedescendant`, the active ring and `select` go, and Enter and Space are the
  page's again, as on a chart just tabbed to. Focus stays on the chart, where Power BI's stays on the
  visual, and Tab leaves it. The next arrow key or Ctrl+H comes back in at the first mark;
- takes `[Parameter] public IReadOnlyDictionary<ChartField, string>? FieldNames { get; set; }`, Power
  BI's field names. Set, a mark's label (its name, title and default tooltip) gives each value after
  its field's name, "Region: East, Sales: 10", and a field the map leaves out shows its value alone,
  but a candlestick's price keeps its word ("high 12"), as "12" alone would not say which price it is.
  Null keeps the values alone, "East: 10", and shows the same fields, with three exceptions: a pie
  slice, a 100% stacked bar and a 100% stacked area add the value before its share when named
  ("Sales: 10 (25%)"), where null shows the share alone. Six labels changed from main with null
  too: a tile map adds the
  postal code to a tile's name, title and status line ("Texas TX: 3"), a parallel coordinates line
  names each axis's value ("Sedan, Price: 20,000, MPG: 30"), a scatter dot leads with its category
  ("Widget (4.5, 820)"), a bubble gives its X and Y after its category ("Omaha (4.5, 820): size
  30"), and a Sankey node and a chord arc, their label alone on main ("A"), give their value and
  their flows ("A: 15 (→ B: 10, → C: 5)", see Consequences). Power BI takes the
  names from its data model; `ChartPoint` carries none, so the app passes them. `ChartSeries.Label`
  builds the labels, and joins a field's name to its value as the reader's language writes it
  (`ChartSeries.Named`: French puts a no-break space before the colon). A chart whose label without
  names is a sentence of its own (the bullet, candlestick and box plot charts and the maps), or a name
  joined to its value by `Named` (a Sankey node, a chord arc and their flows), keeps it when
  `FieldNames` is null and calls `Label` only when names are given;
- cancels only the keys it uses, so the page keeps the rest. The focus target's `data-dx-nav-keys`
  names them, and the module cancels nothing else: `chart` the arrows, Home and End; `select` Enter
  and Space, with or without Ctrl, where a selection callback is wired and a mark is active for them
  to select; `tip` Ctrl+H, while tooltips are on (the browser's Ctrl+H opens its history). So PageUp
  and PageDown always scroll the page from a chart, and Enter and Space do where nothing selects, and
  on a chart that selects until an arrow key, Ctrl+H or a click makes a mark active, and again after
  Escape. Under Blazor
  Server a Space pressed before that key's render arrives selects and scrolls the page too (a
  `ponytail:` note in `Target` names the fix if it matters). A chart with no marks (no data, or every series
  hidden) uses none of these keys: it writes no `data-dx-nav-keys` at all, or `chart` where a zoom
  has keys of its own (`onKey`). Every other user of `data-dx-nav-keys` (grids,
  scheduler, calendar, tabs and menus) writes an empty
  value, and the module still cancels the arrows, Home, End, PageUp, PageDown, Enter and Space there;
- makes a mark a `role="button"` with `aria-pressed` only where selecting it does something (a
  selection callback), and Enter, Space or a click then select it. Every other mark is a named
  `role="img"`. Ctrl+Enter, Ctrl+Space and Ctrl+click (Cmd+click on a Mac, where Ctrl+click is a
  right click) select it as Power BI's multi-select: the callback's arguments say so in
  `MultiSelect`, and the app adds the mark to its `Selected` or takes it out, where a plain selection
  replaces it. A callback that passes the app's own record (`SankeyNode`, `ChordNode`, `GraphNode`,
  `ParallelCoordinateRow`, `WordCloudEntry`) passes it as listed, so the record's equality, `ToString`
  and JSON stay as on main; those charts also take `OnSelected`, raised after it with
  `ChartItemEventArgs<T>`: the record in `Item`, and `MultiSelect`. The chart keeps no selection of
  its own, as before. `FilterState.Toggle(field, e)` follows Power BI: a plain selection selects the mark alone, or
  clears it when it was the only one selected, and Ctrl adds it or takes it out; `Toggle(field, value, multiSelect)`
  does the same for a map's id or a tree node's label. `dx-chart.css` shows the pointer cursor on
  a hovered mark only when it is a button;
- takes `[Parameter] public bool ShowTooltips { get; set; } = true;`. False shows no rich tooltip and
  no SVG title, and Ctrl+H stays the browser's. The chart stays a tab stop over named marks;
- keeps a mark's SVG title while no rich tooltip stands in for it, so a page without interactivity
  (static rendering, or before hydration) still shows the browser's own tooltip;
- until the page is interactive (`RendererInfo.IsInteractive` false: static rendering, or before
  hydration) is a `role="img"` with no tab stop, as in another chart's tooltip. Its marks keep
  their titles unless `ShowTooltips` is false.
  No key would do anything there, so a tab stop would only take the page's scroll keys and Ctrl+H.
  `ChartTip.Target` reads `RendererInfo`, and a renderer that sets none counts as interactive, as a
  bUnit page is: bUnit 2 throws its `MissingRendererInfoException` until a test calls
  `SetRendererInfo`, and the base `Renderer` leaves it null, which `RenderHandle` turns into an
  `InvalidOperationException`. A chart never reads `RendererInfo` itself, or an app's own bUnit test
  that renders it throws where it rendered before;
- inside another chart's tooltip (the `InTooltip` cascade) is a `role="img"` and nothing more: no tab
  stop, no keys, no hover tooltip of its own, no button marks, and a legend that takes neither focus
  nor a press. Its marks keep their titles.

## The shared calls

`ChartTip<T>` in `ChartTooltip.cs` holds all of it. Every chart makes three calls:

1. On its focus target, before any mark:

   ```csharp
   tip.Target(builder, seq, this, () => RendererInfo, InTooltip, ShowTooltips, count, MarkId,
       select: OnXSelected.HasDelegate ? SelectAsync : null,   // (i, multi): the callback for draw index i
       hover: OnPointHovered.HasDelegate ? HoverAsync : null,  // charts with a hover callback only
       onKey: null);                                           // a chart with zoom keys passes its own handler
   ```

   It writes the role, `tabindex`, `aria-activedescendant`, the key handler (`KeyDownAsync`:
   Ctrl+H, Escape, arrows, Home, End, and Enter or Space, with Ctrl a multi-select, where `select` is
   given; Escape, in `ChartTip.Escape`, closes the tooltip and clears the active mark,
   `ChartSelectionPrimitive.ClearActive`, and an `onKey` passes it to `Key` or `Escape` first, so a chart
   with keys of its own leaves its marks too), `data-dx-nav-keys` (`"chart"`, then `" select"` where `select` is given and a mark is
   active, and `" tip"` with tooltips on; with `count` 0, none, or `"chart"` where `onKey` is given)
   and focus and blur. It
   uses seven sequence numbers from `seq`. `count` is the number of marks this render draws. Pass
   `() => RendererInfo` as it is: `Target` reads it safely. Number those seven above every attribute
   written before the call and below every one written after it, or call it after the focus target's
   other attributes: Blazor matches an element's attributes by sequence number, in order, so a chart
   name numbered below `Target`'s but written after it leaves the page when Escape removes the active
   mark's attributes (bUnit draws the whole tree and cannot show it; `ChartTooltipsE2ETests` does).

2. On each mark, numbered from 0 in drawing order:

   ```csharp
   string label = ChartSeries.Label(S, FieldNames, (ChartField.Series, series), (ChartField.Category, category),
       (ChartField.Y, ChartSeries.Num(value)));   // the fields the mark shows, its measure last; null skips one
   bool titled = tip.Point(builder, seq, this, i, MarkId(i), mark, label, TooltipTemplate is not null);
   if (tip.Selects)
   {
       ChartSeries.Pressed(builder, seqPressed, Selected, keys...);
   }

   if (titled) { /* <title>label</title> */ }
   ```

   `S` is the chart's `DxStrings<DxChartResources>`, which joins a field's name to its value in the
   reader's language. `Point` writes the id, the role, `aria-label`, the hover, the click (where it selects) and
   `aria-describedby` for a template's panel. It uses eight sequence numbers; number `Pressed` and any
   attribute written after `Point` above them, as for `Target`. The click is a
   multi-select with Ctrl or Cmd held. Add `tip.State(i)` to the
   mark's classes for the active and hovered rings.

3. Last, after the svg: `tip.Render(builder, 980, this, MarkId(selection.TipIndex), TooltipTemplate);`.
   When a zoom, a pan or new data moves the marks, `positioning.ts` places the open panel again over
   its mark: it watches the svg the mark is drawn in.

`SelectAsync(int i, bool multi)` and `HoverAsync(int i)` only raise the callback, the first with
`MultiSelect = multi` in its arguments: `ChartTip` makes the mark active and tracks the hover itself. A chart with keys of its own (a zoom's) passes `onKey:` its
handler, which gives the tip its keys first, as `DxLineChart.OnKeyDownAsync` does:
`if (tip.Toggle(e) || (!e.ShiftKey && !e.CtrlKey && tip.Key(e)))`, then Enter or Space to
`tip.KeyDownAsync(e)` if it selects, then its zoom keys, and any key its zoom does not use to
`tip.Key(e)` (Ctrl+End or Shift+End reaches the last mark). A zoomable chart pans to the active mark
(`ChartTip.Reveal`) only where `tip.Toggle` or `tip.Key` returned true: a bare Shift or Ctrl keydown,
which comes before every Shift+arrow pan, moves no mark and leaves the view where the pan put it.

## The recipe, per family

Every chart and map below follows this; these are the steps each conversion took, kept for a chart
added later. Every chart: add `ShowTooltips` with the summary `DxBarChart` has (name the chart's marks), and
`[CascadingParameter] private ChartTooltip? InTooltip { get; set; }` if it lacks one. Add `FieldNames`
with a summary naming the `ChartField`s its marks show (the candlestick's are `Y` to `Y4`; a chart
whose marks are not `ChartPoint`s picks the nearest, as the treemap takes `Category` for its path and
`Y` for its value), and build each mark's label with `ChartSeries.Label` in the order the label has
today, so it reads the same with no names (the six labels the Decision lists are the ones that
changed). Set `MultiSelect` on the selection callback's arguments and
say so in the callback's summary: `ChartPointEventArgs` and `ChartTreeNodeEventArgs` have it;
`BulletPointEventArgs` and `MapSelectionEventArgs` got it the same way, an `init`
property, so their constructors and deconstruction stay as they are. A callback that passes the app's
own record passes it as listed
(`ChartKeyboardTooltipFactsTests.A_chart_that_passes_the_apps_own_record_passes_it_as_listed`), and the
chart adds `OnSelected` over `ChartItemEventArgs<T>`, raised through `ChartSeries.Select`. Delete
`Interactive` and every `interactive` branch. Update the `TooltipTemplate` summary: the template no
longer makes the chart interactive, and Ctrl+H opens it. Delete the chart's own `tabindex` and
`data-dx-nav-keys` on its focus target: `Target` writes them. A zoom's keys need nothing more: its
arrows are cancelled already, and +, - and 0 scroll nothing.

- **Application charts** (pie, stacked bar, scatter, bubble, funnel, waterfall, candlestick, heatmap,
  radar, bullet), as `DxBarChart`: replace the role line and the `if (interactive)` block on the svg
  with `tip.Target`. On each mark replace id, role, `aria-label`, the click, the hovers and `tip.Mark`
  with `tip.Point`, then `Pressed` under `tip.Selects`. Delete `OnKeyDownAsync`. Draw the title where
  `Point` says so: the stacked bar and funnel draw none today, the scatter only when interactive, the
  bubble whenever `Mark` allows, and the candlestick only when not (on its body). In `dx-chart.css`,
  move the mark from the cursor rule that names it (`.dx-funnel-stage`, `.dx-candle` and the rest) to
  one for `[role="button"]`, or a plain chart's image marks show the pointer. Scatter and bubble keep
  their zoom keys through `onKey:`; their plain arrows move the active mark now, and Shift or Ctrl
  with an arrow pans or zooms.
- **Keys charts** (area, combo, box plot, histogram), as `DxLineChart`: replace the role line and
  `tip.Keys` with `tip.Target`. They already call `tip.Point`; draw the title it asks for (the area
  chart ignores it today). A zoomable area chart passes `onKey:` as the line chart does. Leave the box
  plot's highlight and selection code alone.
- **Charts whose marks are each a tab stop** (sunburst, Sankey, chord, network, parallel coordinates,
  word cloud), as `DxTreemap`: `tip.Target` on the svg with the mark count; on each mark drop
  `tabindex`, `onkeydown`, `data-dx-nav-keys`, `tip.Own` and `tip.Mark` for `tip.Point`; select
  through a lambda over this render's layout (`(i, multi) => SelectAsync(cells, i, multi)`). In `dx-chart.css`, move
  the mark from the `[tabindex]` cursor rule to `[role="button"]` and drop its `:focus-visible` line.
- **Maps** (`DxMap`, `DxTileMap` through `MapFrame`): already one tab stop with arrow keys and
  typeahead. Give `MapFrame` a `ChartTip<MapSelectionEventArgs>` over its own `ChartSelectionPrimitive`, call
  `tip.Target` with `onKey:` the frame's handler (Ctrl+H and Escape to the tip first) and
  `select: onSelected.HasDelegate ? (i, multi) => dragged ? KeepActive() : SelectAsync(i, multi, onSelected) : null`
  (the click that ends a drag-pan selects nothing, as `AddClick` did). In the frame's handler
  send Enter and Space to `tip.KeyDownAsync(e)` in place of its own branch, so they select, and are
  cancelled, only where `select` is given; without it, Space would select and scroll the page too.
  Hover, name and title each mark through `tip.Point`, which adds the click where it selects (drop
  `AddClick`), add `Pressed` under `tip.Selects`, and `tip.Render` after the svg. Update both maps'
  `Selected` summaries, which say a region takes no `aria-pressed`. Both maps take `ShowTooltips`
  and pass it to the frame. The status line stays.
- **`DxGraph`** passes `ShowTooltips`, `FieldNames` and a template to every kind with tooltips (all
  but the sparkline and the gauges), as it passes `Highlight` and `Selected`: `TooltipTemplate` over
  `ChartPoint`, and `TreeTooltipTemplate` over `ChartTreeNodeEventArgs` for the treemap and
  sunburst, as their own templates are. A parameter a kind does not have throws when it renders, so
  the sparkline and the gauges get none.

With every chart converted, what nothing called is gone: `ChartTip.Keys`, `Own` (`Point` writes the
hover) and `ChartSelectionPrimitive.ShowTip`; `Mark`, `Focus` and `Active` are private. The user
docs were rewritten for this model in one change of their own (ae07778): `CHANGELOG.md`'s DX-20
entry, `docs/learn/chart-tooltips.md`, `docs/COMPONENTS.md`'s chart tooltips row and
`blazordx-llms.md`'s chart tooltips section. The demo's `/chart-tooltips` page shows `FieldNames`,
a multi-select and tooltips turned off (2983adf).

## Out of scope

- The gauges (`DxRadialGauge`, `DxLinearGauge`) and the KPI card each show one value, which their
  `role="meter"` or their text already names: there is no mark to move between and nothing a
  tooltip would add.
- The sparkline is a small trend beside a figure, with no axes or labels; it is a named
  `role="img"`, and a KPI card can hold it, so a tab stop there would add one per card for no data a
  reader can name.
- The Gantt chart is a `role="table"` whose task rows a screen reader already reads cell by cell,
  each bar named with its dates and progress. It belongs with the scheduler, not the charts.
- The histogram takes no `Highlight` or `Selected` (DX-19): those name marks by a value in the
  app's rows, and no row holds a bin's name (`DxHistogram`'s remarks). It follows the rest of this
  decision.
- Selecting on the line, area, combo, box plot and histogram charts. None of them has a selection
  callback, on main or here, so Enter and Space select nothing there and stay the page's keys; their
  marks are named images. A selection callback on the box plot or the combo chart, whose marks are
  discrete, waits for the owner's word.

## Tests

- Add the chart to `Cases` in `ChartKeyboardTooltipFactsTests`, one line: its type, its selection
  callback's parameter (null for none) and minimal data with at least two marks. The facts there
  then hold for it: one tab stop besides the legend's buttons, the keys its `data-dx-nav-keys`
  names (`select` only once a mark is active), the arrow keys and the pointer show the tooltip,
  Ctrl+H, Escape (the tooltip closes, no mark stays active, `select` goes and Enter and Space select
  nothing), the role rule with Ctrl+Enter, Ctrl+Space, Ctrl+click and Cmd+click raising the
  callback with `MultiSelect` (read by reflection, so any argument type with the property works),
  `ShowTooltips` false, titles, `FieldNames` (add the chart to `Named` too: one label one of its
  marks shows with every field named, from Region, Day, Product and Sales), a `TooltipTemplate` over the mark's own data (built for the chart's
  mark type; a new mark type adds a line to `Template`'s switch naming data the mark's `aria-label`
  holds), no key cancelled with no marks (`Empty` empties each data parameter: a list, or a tree;
  another kind adds a line there), the chart in a tooltip and on a page that is not interactive
  (each drawn twice, with `ShowTooltips` false drawing no titles, and with `Selected` set where the
  chart has it, so a stray `aria-pressed` shows), and the chart in a plain bUnit context that sets
  no renderer info and under a `Renderer` of its own that sets none (the base class's null).
  `AsyncBunitContext` sets no renderer info either, as an app's own bUnit test does; a test of
  static output sets `Rendering = new RendererInfo("Static", false)` first.
  A chart that draws a series legend only for two series or more (the bar, line and area charts)
  also gets a line with two series, as `"bar, two series"` does.
- The same facts check every element's attributes are numbered in the order they are written
  (`Each_elements_attributes_are_numbered_in_the_order_they_are_written`), a hover callback's point
  and -1 when the pointer leaves, an own record passed as listed and its `OnSelected` with
  `MultiSelect`, and a key that makes a mark outside a zoomed view active panning to it. An open
  tooltip placed again after a zoom is checked in a browser by
  `ChartZoomE2ETests.A_zoom_places_an_open_tooltip_again_over_its_mark`: the svg's
  `MutationObserver` in `positioning.ts` places it, and the `positioning.test.ts` cases cover that
  observer and the lookup of the mark by its id.
- The tests that pinned the old model are gone or moved: `ChartTooltipTests.TabStops`,
  `DxTier3ChartsTests.Every_focusable_mark_carries_the_nav_keys_marker`, the selectors in
  `AriaNamingTests`, and the E2E lists in `KeyboardExitE2ETests` (Space on a mark), which now press
  an arrow key on the chart first. A pin of the chart's focus target (`DxStackedChartsTests`,
  `ChartSingleSeriesPinTests`) takes its `data-dx-nav-keys` value.
- `KeyboardExitE2ETests.A_chart_leaves_the_page_the_scroll_keys_it_does_not_use` proves the key
  rule in a browser on `/charts`: PageDown and Space on the line chart scroll the page, Space on the
  selecting bar chart just tabbed to scrolls it too, and so does Space after an arrow key and Escape,
  selecting nothing; once an arrow key has made a bar active Space selects it and the page stays put,
  and PageDown and PageUp still scroll the page. A test that presses Space or Enter after an arrow key
  waits for `data-dx-nav-keys` to hold `select` first, as the render can come after the next key. The module has no vitest suite (the
  vitest one covers `BlazorDX.Interop.Ts`), so the E2E fact is its test.
- Change a pin or a test that a chart change breaks on purpose, and say why in the commit.

## Consequences

- Tab order: a page gains a stop for each chart that had none and loses all but one for each chart
  whose marks were stops. With the first three charts alone, `/charts` went from 65 tab stops to 58
  (the treemap's 9 cells became 1; `DxGraph`'s plain bar chart became 1).
- The browser scrolled a mark that took focus into view, and it does not scroll to an
  `aria-activedescendant`. The module scrolls instead: when a key makes a mark active, the chart
  takes a key that leaves the mark where it is (End on the last mark), or Tab or Shift+Tab comes back
  to a chart with an active mark, it scrolls the page and any
  scrolling region around the chart the least it can to show the mark
  (`BlazorDX.Components.lib.module.js`), with tooltips on or off. A click scrolls nothing until a key
  has been used on the chart, Shift+arrows (a pan) scroll nothing, and nothing scrolls to a mark a zoom
  has left outside its svg, where the chart pans instead. A zoom can draw a map's region larger than
  the map: while the part the svg shows is in the viewport, nothing scrolls. Once that part leaves the viewport, the module scrolls to the region's whole box, which can scroll further than the shown part needs. The same listener scrolls `DxScheduler`'s active slot into view in its
  time grid, the other `role="application"` with `aria-activedescendant`, which did not scroll on main.
- A hover callback alone no longer makes the marks buttons.
- Escape on a chart leaves its marks, where on main it only closed the tooltip and the active mark
  kept Enter and Space.
- A chart in another chart's tooltip shows no tooltip of its own, where the line chart did before.
- A chart on a statically rendered page, or before hydration, is an image with titled marks and no
  tab stop, the line chart included (it was a tab stop whose keys did nothing). On a page that
  becomes interactive it turns into the tab stop once it hydrates.
- PageUp and PageDown scroll the page from a chart, and so do Enter and Space where it
  selects nothing, or before a mark is active. On main a chart with a tab stop cancelled all four,
  the line chart included.
- An app's own bUnit test renders a chart as it did on main, with no `SetRendererInfo`,
  and gets the interactive chart.
- Ctrl+Enter, Ctrl+Space and Ctrl+click select as Enter, Space and a click do, with `MultiSelect`
  set. An app whose handler replaces its selection on any call (`selected = e.Point.Category`) does
  the same on Ctrl until it reads `MultiSelect`. A chart that passes the app's own record says
  whether Ctrl was held only in its `OnSelected`.
- A zoom or pan places an open tooltip again over its mark, over the part of it that shows. On main a zoomed chart's tooltip stayed
  where it was placed, and the maps had no tooltip. A tooltip whose mark is out of sight, scrolled
  out of the viewport (PageDown on the chart does that) or out of a scrolling region around the
  chart, or panned out of its svg, hides until the
  mark comes back (`positioning.ts`, for an element with `data-dx-hide-away`). A key that makes a
  mark outside a zoomed view active pans the view to it (`ChartTip.Reveal`), as `MapFrame` does.
  Ctrl+H on an active mark that a pan has left outside does the same and shows its tooltip, where it
  would otherwise close a tooltip nobody can see. On a mark the page or a region has scrolled out of
  sight, the module keeps Ctrl+H from the chart while its tooltip is open, and scrolls the mark back
  with the tooltip showing. New data that moves a mark under its open tooltip places the tooltip again
  too: `positioning.ts` watches the svg the mark is drawn in, and follows the mark's id to the element
  that has it after a hidden series renumbers the marks.
- A chart in another chart's tooltip takes no press on its legend's buttons (`dx-chart.css`), and a
  press anywhere on a tooltip but a template's own control moves no focus, so a tooltip the keyboard
  opened stays open. A template's own control keeps its click but takes no tab stop: the module sets
  its `tabindex` to -1 before Tab moves focus, so Tab from the chart goes past the panel. Its close on
  blur would otherwise drop focus to the body. As in Power BI, the tooltip is not interactive from the
  keyboard, so a template holds nothing a keyboard user needs.
- The default tooltip names its fields only where the app passes `FieldNames`: a chart has no data
  model to take them from. Without them it shows the values, as before.
- Not built: Ctrl+H on a non-Latin keyboard layout (the key's letter is matched, not its position).
- A Sankey flow or a chord ribbon is not a mark, so the node it leaves lists it after its own value,
  in the node's label and default tooltip: "A: 15 (→ B: 10, → C: 5)". The arrow keys reach every
  flow that way, each one once. A flow keeps its own wording, which `FieldNames` leaves alone, and
  its SVG title for the pointer. A node with many flows reads them all; flows as marks of their own
  are the upgrade if that grows too long.
