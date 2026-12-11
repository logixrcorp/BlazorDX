# Chart tooltips and keys — Concept → Code → Why

**Demo:** `/chart-tooltips` · **Source:** [`ChartTooltip.cs`](../../src/BlazorDX.Components/ChartTooltip.cs),
[`ChartSelectionPrimitive.cs`](../../src/BlazorDX.Primitives/Charts/ChartSelectionPrimitive.cs),
[`BlazorDX.Components.lib.module.js`](../../src/BlazorDX.Components/wwwroot/BlazorDX.Components.lib.module.js),
[`positioning.ts`](../../src/BlazorDX.Interop.Ts/src/positioning.ts),
[`overlay.ts`](../../src/BlazorDX.Interop.Ts/src/overlay.ts),
[`dx-chart.css`](../../src/BlazorDX.Components/wwwroot/dx-chart.css) · **Decision:**
[ADR 0022](../adr/0022-chart-keyboard-tooltips.md)

## Concept

A chart mark used to carry only an SVG `<title>`: the browser's own tooltip, unformatted, late, and
out of reach of a keyboard. Every BlazorDX chart that takes a `TooltipTemplate`, and both maps, now
works as a Power BI report visual does. Tab reaches the chart as one stop, whatever it has wired. A
tooltip opens next to the mark the pointer is on or the keys made active, with the field names and
values the mark shows. Ctrl+H shows or hides it from the keyboard, Enter or Space selects a mark,
Ctrl multi-selects, and Escape leaves the chart's marks. An app can turn a chart's tooltips off.

| Key | On a chart |
|-----|------------|
| Tab | Moves to the chart, one stop, then to its legend's buttons (a map's zoom buttons and data table, a zoomed chart's Reset zoom), then on |
| Arrow keys, Home, End | Make a mark active and open its tooltip; the first press starts at the first mark, and a zoomed chart pans to a mark outside its view |
| Ctrl+H | Shows or hides the active mark's tooltip, making the first mark active when none is (only while `ShowTooltips` is true) |
| Escape | Closes the tooltip and leaves the marks: no mark stays active, and focus stays on the chart |
| Enter, Space, a click | Select the active mark, where a selection callback is wired |
| Ctrl+Enter, Ctrl+Space, Ctrl+click (Cmd+click on a Mac) | Raise the same callback with `MultiSelect` true |
| A letter (maps) | Moves to the next region or point whose name starts with it |
| Shift+arrows, + and -, 0 (with `Zoomable`) | Pan, zoom and reset a line, area, scatter or bubble chart or a map; Ctrl+Up and Ctrl+Down zoom too |

The page keeps every other key. A chart cancels the arrows, Home and End; Enter and Space only where
they select a mark that is active; Ctrl+H only while tooltips are on, as the browser's Ctrl+H opens
its history. PageUp and PageDown scroll the page from a chart, and so do Enter and Space where
nothing selects, before a mark is active and after Escape.

**The tooltip** shows the chart's `TooltipTemplate` over the mark's data, else the mark's label. For
a `ChartPoint` chart the point's `Tag` can carry your own record, so a template can draw another
chart from it (Power BI's report-page tooltip):

```razor
<DxBarChart Points="regionBars" OnPointSelected="Select">
    <TooltipTemplate>
        @if (context.Tag is Region region)
        {
            <strong>@region.Name</strong>
            <DxBarChart Points="Quarters(region)" Width="220" Height="110" />
        }
    </TooltipTemplate>
</DxBarChart>
```

**Field names.** Power BI's default tooltip names each field. A chart has no data model to take the
names from, so the app passes them in `FieldNames`. Set, a mark's label (its accessible name, title
and default tooltip) gives each value after its field's name; a field the map leaves out shows its
value alone. Null keeps the values alone:

```razor
<DxBarChart Points="regionBars" FieldNames="names" />   @* "North: 302" reads "Region: North, Revenue: 302" *@
@code {
    private static readonly Dictionary<ChartField, string> names = new()
    {
        [ChartField.Category] = "Region",
        [ChartField.Y] = "Revenue",
    };
}
```

Each chart's `FieldNames` summary lists the fields its marks show. A candlestick's prices keep their
word when the map leaves them out ("high 12"); the scatter and bubble charts lead with the point's
category with or without names; named, a pie slice, a 100% stacked bar and a 100% stacked area give
the value before its share; a Sankey flow and a chord ribbon keep their own wording. A name and its value are joined as
the reader's language writes it: "Ventes : 10" in French.

**Tooltips off.** `ShowTooltips="false"` shows no tooltip and no SVG title, as a Power BI visual's
Tooltips switch does, and Ctrl+H stays the browser's. The chart is still one tab stop whose arrow
keys move between its named marks.

**Selecting more than one mark.** A mark is a `role="button"` with `aria-pressed` only where a
selection callback is wired; every other mark is a named `role="img"`. Ctrl+Enter, Ctrl+Space and
Ctrl+click raise the callback with `MultiSelect` set, and the app decides what that means. The chart
keeps no selection of its own. Power BI's rule, as the demo's handler has it:

```razor
<DxBarChart Points="regionBars" Selected="picked" OnPointSelected="Pick" />
@code {
    private readonly SortedSet<string> picked = new(StringComparer.Ordinal);

    private void Pick(ChartPointEventArgs e)
    {
        string region = e.Point.Category ?? string.Empty;
        if (!e.MultiSelect)
        {
            bool again = picked.Count == 1 && picked.Contains(region);   // a plain click on the one selected bar clears it
            picked.Clear();
            if (again)
            {
                return;
            }
        }

        if (!picked.Remove(region))
        {
            picked.Add(region);
        }
    }
}
```

`FilterState.Toggle(field, e)` applies the same rule, and `Toggle(field, value, e.MultiSelect)` applies it to a
map's id or a tree node's label. A handler that replaces its selection on every call
(`selected = e.Point.Category`) does that on Ctrl too, until it reads `MultiSelect`.

**Which chart passes what.** The template's `context` is each chart's own mark, and so is its
selection callback's argument:

| Chart | `context` | Selection callback | The arrow keys walk |
|-------|-----------|--------------------|---------------------|
| bar, stacked bar, pie, funnel, waterfall, candlestick, heatmap, radar, scatter, bubble | `ChartPoint` | `OnPointSelected`, `ChartPointEventArgs` | the marks in drawing order (a radar series by series) |
| line, area | `ChartPoint` of a drawn point (the downsample's) | none | the drawn points, series by series |
| combo | `ChartPoint` of a bar or line marker | none | the bars, then each line's markers |
| histogram | `ChartPoint`: `X` the bin's start, `Y` its count, `Category` its range | none | the bins |
| box plot | `BoxPlotGroup` (`BoxPlotStatistics.Compute` gives its quartiles) | none | the boxes |
| bullet | `BulletPoint` | `OnPointSelected`, `BulletPointEventArgs` | the rows |
| treemap, sunburst | `ChartTreeNodeEventArgs` (the node and its path) | `OnNodeSelected`, `ChartTreeNodeEventArgs` | the cells, or each segment then the segments inside it |
| Sankey, chord, network | `SankeyNode`, `ChordNode`, `GraphNode` | `OnNodeSelected`, the node | the nodes in list order |
| parallel coordinates, word cloud | `ParallelCoordinateRow`, `WordCloudEntry` | `OnRowSelected`, `OnWordSelected`, the record | the lines in list order, the words largest first |
| `DxMap`, `DxTileMap` | `MapSelectionEventArgs` | `OnSelected`, `MapSelectionEventArgs` | the regions then the points, or the nearest tile on that side |

`MultiSelect` is on `ChartPointEventArgs`, `BulletPointEventArgs`, `ChartTreeNodeEventArgs` and
`MapSelectionEventArgs`. A callback that passes the app's own record passes it as listed, so the
record's equality, `ToString` and JSON stay as they were; those five charts also raise `OnSelected`
after it, with `ChartItemEventArgs<T>`: the record in `Item`, and `MultiSelect`. `DxGraph`
passes `ShowTooltips`, `FieldNames`, `TooltipTemplate` and `TreeTooltipTemplate` to its kind.

**Static pages and charts in a tooltip.** Until the page is interactive (static rendering, or before
hydration), a chart is a `role="img"` with no tab stop: no key would do anything there. Its marks
keep their SVG titles, so the browser's own tooltip still shows, unless `ShowTooltips` is false. It
turns into the tab stop once it hydrates. A chart inside another chart's tooltip is an image too,
with no hover tooltip of its own, and its legend's buttons take `tabindex="-1"` and no press, so the
panel never holds a tab stop and a press on it moves no focus. A tooltip whose mark is scrolled out of
the viewport or out of a scrolling region around the chart, or panned out of its chart, hides until the
mark comes back. A key that makes a mark active, or that the chart takes while it is, scrolls the page,
and any region around the chart, the least it can to show the mark, as the browser scrolls to a focused
element. So does Tab or Shift+Tab back onto a chart with an active mark. A map's region that a zoom draws larger than the map scrolls nothing while the part the map
shows is in view; once that part is out of view, it scrolls to the whole region, which can go further than needed. Ctrl+H on an active mark scrolled out of sight brings it back with its tooltip showing. An open
tooltip follows its mark when new data or a zoom moves it.

Numbers in a label are in the reader's culture (`ChartSeries.Num`, `#,0.##`, as the map's): "Nord:
3.450,5" in German, a scatter's pair split by the list separator ("(4,5; 820)"), and an unlabelled
line point's X without grouping, so a year reads "2020".

## Code

- **One state, in the primitive** ([`ChartSelectionPrimitive.cs:27`](../../src/BlazorDX.Primitives/Charts/ChartSelectionPrimitive.cs)):
  `TipIndex` is the mark last hovered (`SetHovered`, `:41`) or made active by a key (`MoveActive`,
  `:142`); leaving a mark keeps it, so the pointer can reach the panel. A pointer that crosses
  another mark does not move a tooltip it opened: `SettleTip` (`:54`) moves it once the pointer
  rests there, or closes it. `ShowActiveTip` (`:61`) reopens it for the active mark when the chart
  takes focus, `CloseTip` (`:71`) closes it, `ClearActive` (`:77`) leaves the marks on Escape and
  `ToggleTip` (`:83`) is Ctrl+H.
- **Three calls per chart, no per-chart copies** (`ChartTip<T>`, [`ChartTooltip.cs:18`](../../src/BlazorDX.Components/ChartTooltip.cs)):
  each chart holds a `ChartTip` over its own mark type beside its selection. `Target` (`:51`) on the
  focus target writes the role, `tabindex`, `aria-activedescendant`, the keys (`KeyDownAsync`,
  `:104`; `Toggle`, `:119`; `Key`, `:196`) and `data-dx-nav-keys` (`:75`). `Interactive` (`:86`)
  reads `RendererInfo`, and a renderer that sets none counts as interactive, so an app's own bUnit
  test renders the chart as before. `Point` (`:206`) on each mark writes its id, role, name, hover,
  click and a template's `aria-describedby`, and says whether the mark keeps its title. `Render`
  (`:251`) draws the panel after the `svg`. ADR 0022 lists the steps for a new chart.
- **A mark's label** (`Label`, [`ChartSeries.cs:289`](../../src/BlazorDX.Components/ChartSeries.cs)):
  the values of the fields the mark shows, its measure last, each after its name where `FieldNames`
  has one.
- **The key rule** (`cancels`, [`BlazorDX.Components.lib.module.js:17`](../../src/BlazorDX.Components/wwwroot/BlazorDX.Components.lib.module.js)):
  the module cancels a key on an element with `data-dx-nav-keys` only when the value names it:
  `chart` the arrows, Home and End, `select` Enter and Space, `tip` Ctrl+H. A grid, tab list or menu
  writes an empty value and keeps the full set. A chart with no marks writes none, or `chart` where a
  zoom has keys of its own.
- **The panel** (`ChartTooltip`, [`ChartTooltip.cs:301`](../../src/BlazorDX.Components/ChartTooltip.cs)): a
  `div role="tooltip"` the positioning bridge places above its mark (flipped below when there is no
  room) and a 300 ms grace (`GraceMs`, `:304`) closes once the pointer has left both mark and panel,
  or moves to the mark the pointer rests on. The overlay bridge's one Escape listener closes it,
  opened with `returnFocus` false (`:391`; [`overlay.ts:172`](../../src/BlazorDX.Interop.Ts/src/overlay.ts)):
  the panel never takes focus, so its close leaves focus where it is. Both bridges are optional
  services: without them (bUnit, a host without the interop) the panel still renders.
- **A click on it is the mark's behind it** (DX-44): the panel takes the pointer, so the pointer can rest
  there, but it lies over the marks above its own. `markBehindTip`
  ([`BlazorDX.Components.lib.module.js:131`](../../src/BlazorDX.Components/wwwroot/BlazorDX.Components.lib.module.js))
  passes the click and its focus on to the chart or map behind (or a drill-down's breadcrumb), and
  the tooltip moves to the mark it selects. A template's own controls keep their clicks: native
  controls, and anything with a `tabindex` or a widget role. Give a clickable `div` in a template one
  of those, or its click goes to the mark behind. The mouse cannot select the panel's text there.
  They take no tab stop: before Tab moves focus, the module sets their `tabindex` to -1. As in Power
  BI, a tooltip is not interactive from the keyboard, so put nothing in a template that a keyboard
  user needs.
- **Late content** ([`positioning.ts:153`](../../src/BlazorDX.Interop.Ts/src/positioning.ts)): a
  `ResizeObserver` re-places a floating element whose size changes, so a chart drawn inside a
  tooltip after it opened does not grow it over its mark. Every popover gains it. A `MutationObserver` on
  the svg a mark is drawn in re-places its tooltip when new data or a zoom moves the mark, and the
  tooltip follows the mark's id to the element that has it after a hidden series renumbers the marks.
  A chart's tooltip is placed by the box of the part of its mark that shows, so the tooltip of a map's
  region that a zoom draws larger than the map stays by what the map shows of it. It is a box, not the
  shape: a sprawling region's tooltip can sit some way off its nearest drawn pixel.
- **Style** ([`dx-chart.css:536`](../../src/BlazorDX.Components/wwwroot/dx-chart.css)): surface,
  text and a muted-text border from the theme tokens, at most `20rem` and never wider than the
  viewport; logical properties only. The line and area targets (`:558`) show as a disc while
  hovered or active; they are zero-length lines with round caps (`DxLineChart.cs:371`), so a
  stretched or zoomed plot keeps them round. The pointer cursor shows only over a mark a click
  selects ([`dx-chart.css:346`](../../src/BlazorDX.Components/wwwroot/dx-chart.css)).

## Why (accessibility + non-negotiables)

- **Content on hover or focus (WCAG 1.4.13).** Hoverable: the pointer can move onto the panel and it
  stays, even across another mark in the gap (it moves only once the pointer rests on one).
  Persistent: it stays while the pointer is on the mark or the panel, or while the chart has focus.
  Dismissible: Escape closes it wherever focus is, without moving the pointer or focus.
- **Keyboard (2.1.1).** Every chart is reachable by Tab and every mark by the arrow keys, with or
  without a callback, as Power BI's visuals all are. Ctrl+H opens a tooltip without moving.
- **Focus (2.4.3, 3.2.1).** Focus stays on the chart (`aria-activedescendant`), never in the panel.
  A chart in a tooltip draws as an image with no tab stop, and a template's own control takes none,
  so Tab from the chart never lands in the panel, whose close on blur would drop focus to the body.
  The panel's close never moves focus, and the page does not scroll.
- **Name, role, value (4.1.2).** A mark is a button only where a click selects it, and only a button
  carries `aria-pressed`. A hover callback alone leaves the marks images. New data or a hidden series
  never leaves `aria-activedescendant` naming a mark that is gone.
- **Announced once.** A default tooltip says what the mark's name says, so the mark is not pointed
  at it; a template's panel is the mark's `aria-describedby`, so a screen reader reads it after the
  mark's name. The mark a tooltip stands for drops its `<title>`, and a templated chart's marks
  carry none, so neither the browser's tooltip nor a second description repeats it.
- **The page keeps its keys.** A chart cancels only the keys it uses, so PageUp and PageDown scroll
  from a chart, and Enter and Space do wherever they would select nothing.
- **RTL.** The panel is placed by its mark's box, so it sits over the mark under `dir="rtl"` too.
  The combo chart's plot is mirrored there, so its ArrowLeft and ArrowRight swap and each arrow
  moves the active mark the way it points.
- **Verified by** [`ChartKeyboardTooltipFactsTests.cs`](../../tests/BlazorDX.Components.Tests/ChartKeyboardTooltipFactsTests.cs)
  (every chart and map: one tab stop, the keys `data-dx-nav-keys` names, the arrow keys and the
  pointer, Ctrl+H, Escape, the role rule and multi-select, `ShowTooltips`, titles, `FieldNames`, a
  template, no marks, a static page, a chart in a tooltip, a renderer with no renderer info),
  [`ChartTooltipTests.cs`](../../tests/BlazorDX.Components.Tests/ChartTooltipTests.cs) (the grace,
  the panel's hover, a crossed mark, blur and focus), [`overlay.test.ts`](../../src/BlazorDX.Interop.Ts/test/overlay.test.ts)
  (no focus return), [`positioning.test.ts`](../../src/BlazorDX.Interop.Ts/test/positioning.test.ts)
  (re-placed on resize and when its mark's svg changes), [`ChartTooltipsE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/ChartTooltipsE2ETests.cs)
  (above its bar after the inner chart draws, Ctrl+H without the browser's history, Escape and every
  chart's name, the pointer cursor, the demo's field names, multi-select and tooltips off) and
  [`KeyboardExitE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/KeyboardExitE2ETests.cs) (the scroll
  keys a chart leaves the page).

Skipped: the gauges and the KPI card (one value, which their `role="meter"` or text already names),
the sparkline (a small trend beside a figure: a tab stop per KPI card for no value a reader can name)
and the Gantt chart (a `role="table"` read cell by cell). A network graph's edges carry no value and
no node lists the nodes it links to, so a keyboard reaches the nodes but not the links. Ctrl+H
matches the key's letter, so a non-Latin layout's Ctrl+H is not it.
