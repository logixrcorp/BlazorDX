# Chart tooltips — Concept → Code → Why

**Demo:** `/chart-tooltips` · **Source:** [`ChartTooltip.cs`](../../src/BlazorDX.Components/ChartTooltip.cs),
[`ChartSelectionPrimitive.cs`](../../src/BlazorDX.Primitives/Charts/ChartSelectionPrimitive.cs),
[`positioning.ts`](../../src/BlazorDX.Interop.Ts/src/positioning.ts),
[`overlay.ts`](../../src/BlazorDX.Interop.Ts/src/overlay.ts),
[`dx-chart.css`](../../src/BlazorDX.Components/wwwroot/dx-chart.css)

## Concept

A chart mark used to carry only an SVG `<title>`: the browser's own tooltip, unformatted, late, and
out of reach of a keyboard. Every chart can now show a tooltip next to the mark the pointer is on,
or the one the keyboard reached: an interactive chart does, as do the line, area, combo, box plot
and histogram charts; a plain chart, with no callback and no template, keeps its `<title>`. `TooltipTemplate` renders anything over the mark's data; for a
`ChartPoint` chart the point's `Tag` can carry your own record, so a template can draw another chart
from it (Power BI's report-page tooltip):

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

The template's `context` is each chart's own mark:

| Chart | `context` | How the keyboard reaches a mark |
|-------|-----------|---------------------------------|
| bar, stacked bar, pie, scatter, bubble, funnel, waterfall, candlestick, heatmap, radar | `ChartPoint` | the arrow keys on the chart |
| line, area | `ChartPoint` of a drawn point (the downsample's) | the arrow keys on the chart |
| combo | `ChartPoint` of a bar or line marker | the arrow keys on the plot |
| histogram | `ChartPoint`: `X` the bin's start, `Y` its count, `Category` its range | the arrow keys on the chart |
| bullet | `BulletPoint` | the arrow keys on the chart |
| box plot | `BoxPlotGroup` (`BoxPlotStatistics.Compute` gives its quartiles) | the arrow keys on the chart |
| treemap, sunburst | `ChartTreeNodeEventArgs` (the node and its path) | Tab to the cell or segment |
| Sankey, chord, network | `SankeyNode`, `ChordNode`, `GraphNode` | Tab to the node |
| parallel coordinates, word cloud | `ParallelCoordinateRow`, `WordCloudEntry` | Tab to the line or word |

Without a template an interactive chart (one with a selection or hover callback) shows the mark's
own label ("North: 3,450.5", "Online: 46%"), and so does a chart whose only interaction is its tooltip:
line, area, combo, box plot and histogram charts are always a tab stop whose arrow keys move between
marks. A template makes any other chart interactive by itself, so a keyboard can reach its marks. A
line or area chart draws a round target on each point its downsample keeps; with `Zoomable`,
Shift+arrows pan and Shift+Home (or 0) resets, as the plain keys move between points. A label's
numbers are in the reader's culture (`ChartSeries.Num`, `#,0.##`, as the map's): "Nord: 3.450,5" in
German, a scatter's pair split by the list separator ("(4,5; 820)"), and an unlabelled line point's
X without grouping, so a year reads "2020".

## Code

- **One state, in the primitive** ([`ChartSelectionPrimitive.cs:27`](../../src/BlazorDX.Primitives/Charts/ChartSelectionPrimitive.cs)):
  `TipIndex` is the mark last hovered (`SetHovered`, `:41`), moved to by a key (`MoveActive`) or
  focused (`ShowTip`, `:71`); leaving a mark keeps it, so the pointer can reach the panel. A
  pointer that crosses another mark does not move a tooltip it opened: `SettleTip` (`:54`) moves
  it once the pointer rests there, or closes it. `ShowActiveTip` (`:61`) reopens it for the
  active mark when the chart takes focus, `CloseTip` (`:78`) closes it.
- **One helper per chart, not per-chart copies** ([`ChartTooltip.cs:17`](../../src/BlazorDX.Components/ChartTooltip.cs)):
  each chart holds a `ChartTip<T>` over its own mark type beside its selection. `Mark` (`:31`) at
  each interactive mark remembers the tooltip mark's data and label and says whether the mark keeps
  its `<title>`; `Focus` (`:52`) adds focus and blur once a mark is active; `Escape` (`:127`) in
  the key handler; `Render` (`:139`) after the `svg`. A chart whose marks are tab stops adds
  `Own` (`:110`) at each mark for its hover, focus and blur. A chart whose only interaction is the
  tooltip gets its tab stop and keys from `Keys` (`:66`) and names each mark with `Point`
  (`:96`, a `role="img"`: it only describes). The line chart's targets are zero-length lines with
  round caps (`DxLineChart.cs:375`), so a stretched or zoomed plot keeps them round.
- **The panel** (`ChartTooltip`, `:175`): a `div role="tooltip"` the positioning bridge places above
  its mark (flipped below when there is no room) and a 300 ms grace (`:178`) closes once the
  pointer has left both mark and panel, or moves to the mark the pointer rests on. The overlay
  bridge's one Escape listener closes it, opened with `returnFocus: false` (`:255`,
  [`overlay.ts:128`](../../src/BlazorDX.Interop.Ts/src/overlay.ts)): the panel never takes focus, so
  its close leaves focus where it is. Both bridges are optional services: without them (bUnit, a
  host without the interop) the panel still renders.
- **Late content** ([`positioning.ts:104`](../../src/BlazorDX.Interop.Ts/src/positioning.ts)): a
  `ResizeObserver` re-places a floating element whose size changes, so a chart drawn inside a
  tooltip after it opened does not grow it over its mark. Every popover gains it.
- **Style** ([`dx-chart.css:526`](../../src/BlazorDX.Components/wwwroot/dx-chart.css)): surface,
  text and a muted-text border from the theme tokens, at most `20rem` and never wider than the
  viewport; logical properties only. The line and area targets (`:542`) show as a disc while
  hovered or active.

## Why (accessibility + non-negotiables)

- **Content on hover or focus (WCAG 1.4.13).** Hoverable: the pointer can move onto the panel and it
  stays, even across another mark in the gap (it moves only once the pointer rests on one).
  Persistent: it stays while the pointer is on the mark or the panel, or while the mark or chart has
  focus. Dismissible: Escape closes it wherever focus is, without moving the pointer or focus.
- **Focus (2.4.3, 3.2.1).** It never takes focus, and its close never moves it: a click on the page
  that put focus on the body leaves it there, and the page does not scroll.
- **Keyboard (2.1.1).** The keys that move the active mark, or Tab onto a mark that is a tab stop,
  open its tooltip; Tab away closes it and Tab back reopens it. Focus stays on the chart
  (`aria-activedescendant`) or the mark, never in the panel: `ChartTooltip` cascades itself, so a
  line, area, combo, box plot or histogram chart in a template draws as a `role="img"` with no tab
  stop or keys, and a legend's buttons there take `tabindex="-1"` (2.4.3: Tab from the chart would
  otherwise land in the panel, whose close on blur drops focus to the body).
- **Announced once.** A default tooltip says what the mark's name says, so the mark is not pointed
  at it; a template's panel is the mark's `aria-describedby`, so a screen reader reads it after the
  mark's name. The mark the tooltip stands for drops its `<title>` (a word keeps its title's text as
  its `aria-label`), and a templated chart's marks carry none, so neither the browser's tooltip nor
  a second description repeats it. A bar-like chart that is not interactive (no callback, no
  template) keeps its `<title>` fallback.
- **No markup change until used, where a chart had a way in.** An interactive chart without a
  template renders as before until a mark is hovered or a key moves. A line or area chart had none,
  so it gained its tab stop and targets (`ChartSingleSeriesPinTests` records the change), as the
  combo, box plot and histogram gained theirs.
- **RTL.** The panel is placed by its mark's box, so it sits over the mark under `dir="rtl"` too.
- **Verified by** [`ChartTooltipTests.cs`](../../tests/BlazorDX.Components.Tests/ChartTooltipTests.cs)
  (every chart: a template's data on the first arrow key or focus, `aria-describedby`, Escape, hover;
  the default label, by key and hover on line, area, combo, box plot and histogram charts; a chart
  in a template; the grace and the panel's hover; a crossed mark; blur and focus), [`overlay.test.ts`](../../src/BlazorDX.Interop.Ts/test/overlay.test.ts) (no focus return),
  [`positioning.test.ts`](../../src/BlazorDX.Interop.Ts/test/positioning.test.ts) (re-placed on
  resize) and [`ChartTooltipsE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/ChartTooltipsE2ETests.cs)
  (above its bar after the inner chart draws, kept with the pointer on it, Escape with focus on the
  page, the arrow keys with focus kept on the chart, focus and scroll kept after a page click, a pie
  slice's tooltip reached across the slice under the gap).

Skipped: `DxMap` and `DxTileMap` (map regions, not chart marks; they keep their `<title>`), the
gauges (one value, already in their name) and the decorative sparkline.
