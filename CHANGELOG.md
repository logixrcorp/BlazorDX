# Changelog

All notable changes to BlazorDX are documented here. The format is loosely based on
[Keep a Changelog](https://keepachangelog.com/), and the project aims to follow
[Semantic Versioning](https://semver.org/) once it reaches 1.0.

> **Beta.** BlazorDX is pre-1.0 and built with substantial AI assistance. Breaking
> changes can land in any minor release until 1.0.

## [Unreleased]

## [0.8.0] — 2026-12-12

### Added

- **`ValueFormat` and `Culture` on every chart and map (DX-58).** A .NET numeric format writes the values
  in a chart's data labels, titles, accessible names and default tooltips: `"P1"` shows 0.764 as "76.4%",
  `"C0"` a whole currency amount, `"$#,0,,.0M"` 1,200,000 as "$1.2M". Unset, values keep `#,0.##`.
  `Culture` writes them, and a pie's or 100% chart's shares, in a culture other than the current one.
  `DxComboChart` uses the format for its value axis ticks too (unset, its ticks keep their own decimals),
  and takes a `SecondaryValueFormat` for the lines and the second axis when `SecondaryAxis` is on.
  `DxScatterChart` and `DxBubbleChart` format Y only (X and a bubble's size keep `#,0.##`). `DxHistogram`
  formats the values its bins span; its counts stay whole. `DxMap` and `DxTileMap` format their tiles,
  regions, legend and data table. `DxGraph` passes both parameters to the kind it draws (not the
  sparkline or the gauges, which take `Format`). New: `ChartSeries.Num(double, string?, CultureInfo?)`
  and `ChartSeries.Pair(double, double, string?, CultureInfo?)`.
- **`ShowValues` on `DxWaterfallChart` and `DxStackedBarChart` (DX-44).** The waterfall prints each
  change with its sign. The stacked chart prints each column's total, or each bar's value when
  grouped. `DxGraph` passes its own `ShowValues` to both.
- **A sales report in the demo (DX-45).** `/sales` is a Power BI-style report on 33,000 made-up rows:
  slicers, KPI cards, charts, maps, a pivot grid and a data grid that filter each other.
- **`Highlight` and `Selected` on `DxBoxPlot` (DX-19),** keyed by each group's `Label`, as on the other
  charts. The boxes a highlight leaves out fade with their whiskers, median, outliers and violin. The
  boxes the highlight or the selection holds draw a thicker outline, and a polite status names them.
  A box is an image inside the plot's one tab stop, so the status says what is selected, with no
  `aria-pressed`. `/dashboard` adds a box plot of order amounts by product. `DxHistogram` still takes
  neither, and its docs now say why: no row holds a bin's name, which the chart works out from the values.

### Changed

- **Every chart and map takes the keyboard and shows tooltips as a Power BI visual does (DX-20).** ADR 0022
  has the design. On an interactive page a chart is one tab stop (`role="application"`), whatever it has
  wired, and its legend's buttons come after it (and a map's zoom buttons and data table, or a zoomed
  chart's Reset zoom button). The arrow keys, Home and End move the active mark and
  open its tooltip. Ctrl+H shows or hides the tooltip, making the first mark active when none is. Escape
  closes it and leaves the marks; focus stays on the chart. Where a selection callback is wired, a click,
  Enter or Space selects the active mark, and Ctrl+click, Ctrl+Enter or Ctrl+Space (Cmd+click on a Mac)
  raises the same callback with `MultiSelect` set, so the app can add the mark to its selection or take
  it out. This covers `DxBarChart`, `DxStackedBarChart`, `DxPieChart`, `DxLineChart`, `DxAreaChart`,
  `DxComboChart`, `DxScatterChart`, `DxBubbleChart`, `DxFunnelChart`, `DxWaterfallChart`,
  `DxCandlestickChart`, `DxHeatmap`, `DxRadarChart`, `DxBulletChart`, `DxBoxPlot`, `DxHistogram`,
  `DxTreemap`, `DxSunburst`, `DxSankeyChart`, `DxChordDiagram`, `DxNetworkGraph`,
  `DxParallelCoordinates`, `DxWordCloud`, `DxMap`, `DxTileMap` and `DxGraph`.
  - New on each of them: `ShowTooltips` (default true; false shows no tooltip and no SVG title, as a
    Power BI visual's Tooltips switch does, and the chart stays a tab stop over named marks) and
    `FieldNames`, an `IReadOnlyDictionary<ChartField, string>`. Set, a mark's tooltip, title and
    accessible name give each value after its field's name ("Region: East, Sales: 10"); null keeps
    "East: 10", but named, a pie slice, a 100% stacked bar and a 100% stacked area add the value before
    its share ("Sales: 10 (25%)"). `DxMap` and `DxTileMap` take a `TooltipTemplate` over `MapSelectionEventArgs`. `DxGraph`
    passes `ShowTooltips`, `FieldNames`, `TooltipTemplate` and, to the treemap and sunburst,
    `TreeTooltipTemplate` to the kind it draws (not the sparkline or the gauges).
  - New members: `MultiSelect` on `ChartPointEventArgs`, `BulletPointEventArgs`, `ChartTreeNodeEventArgs`
    and `MapSelectionEventArgs`, an `init` property, so their constructors and deconstruction stay as
    they were; it is false on a hover. It does change their `ToString` and JSON, which now include
    `MultiSelect`, and their equality: a Ctrl selection's arguments do not equal a plain one's. The
    Sankey, chord, network, parallel coordinates and word cloud callbacks pass the app's own record as
    before; each of those charts gains `OnSelected`, raised after it with `ChartItemEventArgs<T>`, a new
    type that holds the record in `Item` and `MultiSelect`. `ChartSelectionPrimitive` gains `ClearActive`
    and `ToggleTip`, and `ChartZoomPrimitive` gains `Reveal`. **Breaking:**
    `ChartSelectionPrimitive.ShowTip` is removed; no chart calls it now.
  - With `FieldNames` null, six marks' names changed: a `DxTileMap` tile adds its postal code to its
    name, title and status line ("Texas TX: 3"), a `DxParallelCoordinates` line names each axis's value
    ("Sedan, Price: 20,000, MPG: 30"), a `DxScatterChart` dot leads with its category ("Widget (4.5,
    820)"), a `DxBubbleChart` dot gives its X and Y after its category ("Omaha (4.5, 820): size
    30"), and a `DxSankeyChart` node and a `DxChordDiagram` arc, named by their label alone before
    ("A"), give their value and their flows ("A: 15 (→ B: 10, → C: 5)"). A test that reads these
    names, titles or the tile map's status needs the new text.
  - Until the page is interactive (static rendering, or before hydration), and inside another chart's
    tooltip, a chart is a `role="img"` with no tab stop, and its marks keep their SVG titles.
  - A chart that had no tab stop has one now: a bar, stacked bar, pie, funnel, waterfall,
    candlestick, heatmap, radar or bullet chart with no callback and no template, a scatter or
    bubble chart with no zoom either, and a treemap, sunburst, Sankey, chord, network, parallel
    coordinates or word cloud chart with no callback and no template. With a callback or template
    those seven made each mark a tab stop; each is one tab stop now.
  - A mark is a `role="button"` with `aria-pressed` only where a selection callback is wired. A chart
    with only a hover callback or a `TooltipTemplate` drew button marks; they are named `role="img"`
    marks now, and the pointer cursor shows only over a mark a click selects. No mark takes focus or
    draws a focus ring of its own. A click selects only where a selection callback is wired: on a chart
    with only a hover callback or a `TooltipTemplate`, or a map without `OnSelected`, a click no longer
    makes the mark active (no ring, no `aria-activedescendant`, and on a map no status line); the hover
    tooltip shows the mark instead. A bUnit test that clicks such a mark finds no `onclick` handler.
  - A chart or map cancels only the keys it uses: the arrows, Home and End; Enter and Space, with or
    without Ctrl, where a callback selects and a mark is active; Ctrl+H while tooltips are on. PageUp
    and PageDown scroll the page from a chart, and so do Enter and Space where nothing selects, before
    a mark is active and after Escape. A chart with a tab stop used to cancel all of these.
  - Escape leaves the marks, so Enter and Space select nothing until an arrow key or Ctrl+H makes a mark
    active again. It used to close the tooltip and keep the active mark.
  - `FilterState.Toggle(field, ChartPointEventArgs)` selects as Power BI does: a plain selection selects
    the mark alone, or clears it when it was the only one selected, and Ctrl adds it or takes it out.
    Before, every selection added the mark or took it out, with or without Ctrl. The new `Toggle(field, value, multiSelect)` does the
    same for a map's id or a tree node's label; `Toggle(field, value)` still adds or takes out one value,
    as a slicer's list does.
  - A mark's SVG `<title>` is left out while its own tooltip shows, so the browser does not show the
    same text twice, and a chart with a `TooltipTemplate` draws no titles on an interactive page. The
    line, area, stacked bar, funnel and plain scatter charts, a radar chart with nothing wired and a
    candlestick chart with a selection or hover callback now draw titles where they had none.
  - A zoomable scatter or bubble chart with no callback panned with the plain arrow keys and reset its
    zoom with Home. They move the active dot now, as with a callback, and Home moves to the first dot;
    Shift+arrows pan, Ctrl+Up and Ctrl+Down zoom, and Ctrl+Home or 0 resets the zoom. On a zoomed
    line, area, scatter or bubble chart, a key that makes a mark outside the view active pans the view
    to it, as a map does. A zoom or pan places an open tooltip again over its mark, over the part of
    it that shows.
  - A tooltip whose mark is out of sight, scrolled out of the viewport or out of a scrolling region, or
    panned out of its chart, hides until the mark comes back. A key that makes a mark active scrolls it
    into view, as the browser scrolled to a mark that took focus on main, and so does any other key the
    chart takes, such as End on the last mark, and Tab or Shift+Tab back onto a chart with an active
    mark. Ctrl+H on an active mark scrolled out of sight brings it
    back with its tooltip showing, where it would otherwise close a tooltip nobody can see. The same
    listener scrolls `DxScheduler`'s active slot into view in its time grid, which the arrow keys could
    move out of sight before. A press on a tooltip, a legend in it included, moves no focus, so a
    tooltip the keyboard opened stays open; a legend in a tooltip takes no press. A template's own
    control in a tooltip keeps its click but takes no tab stop, so Tab from the chart goes past the
    tooltip, where it went into it and dropped focus to the page when the tooltip closed.
  - A map shows a tooltip on hover and from the keyboard. With `OnSelected` its regions and points are
    buttons, with `aria-pressed` once `Selected` is passed; its status line still names the selection.
  - A Sankey node and a chord arc give their value and list the flows that leave them after it,
    "A: 15 (→ B: 10, → C: 5)", in their accessible name and default tooltip, so the arrow keys reach
    every flow.
  - Under `dir="rtl"`, where the combo chart's plot is mirrored and its first category is at the right,
    ArrowLeft moves to the next mark and ArrowRight to the one before, so each arrow moves the way it
    points. They moved the other way before.
  - A chart inside another chart's tooltip shows no tooltip of its own; the line chart did.
  - Out of scope, with the reasons in ADR 0022: the gauges and the KPI card, whose one value their
    `role="meter"` or text already names; the sparkline, a small trend beside a figure that would add a
    tab stop per KPI card; and the Gantt chart, a `role="table"` read cell by cell. The line, area,
    combo, box plot and histogram charts still raise no selection, so Enter and Space select nothing
    there. New strings in English, German and French: the box plot's statistics under `FieldNames`, a
    field's name joined to its value (French spaces the colon), and the words a mark's name adds to its
    values, which were English in every language: a candle's prices, a waterfall's total and running
    total, a bubble's size and a bullet row's target. `/chart-tooltips` shows `FieldNames`,
    `ShowTooltips="false"` and a Ctrl multi-select.
- **The demo loads htmx 2.0.11 (PLAT-273).** `/htmx`, `/htmx/doc` and `/reports` loaded 2.0.3. The
  script tag carries the new file's sha384. The Rust compute crate's benchmarks build with criterion
  0.8.2, up from 0.5. No package ships either one.
- **The README's warning no longer says BlazorDX is "largely untested" (DX-C1).** It says BlazorDX was
  built with substantial AI assistance and is published for evaluation and testing only. Each NuGet
  package carries this README. The README's Status section, docs/ROADMAP.md and the /faq page now say
  the same, where they said "only limited testing", "only limited real-world testing" and "only
  lightly tested".

### Fixed

- **`DxDocumentViewer` and `DxHtmxDocumentViewer` refuse a `javascript:` source split by a tab, a newline
  or a control character (DX-49: CO-03, IN-04).** `IsSafeSource` read `java<TAB>script:` and
  `<U+0001>javascript:` as relative paths, which the browser reads as `javascript:`, so they reached the
  download and open links. It now reads the URL as the browser does, through one helper the other URL
  checks share. The htmx viewer checks `Endpoint` with the same function.
- **`DxReportViewer` refuses a `RenderBasePath` or `RenderEndpoint` that the browser reads as another host
  or a scheme (DX-49: DI-16).** `\\host`, `/\host`, a leading control character and a tab inside the
  scheme used to pass as relative URLs.
- **Markdown no longer puts emphasis inside a link's URL or a snake_case word (DX-49: CO-06).**
  `[docs](https://example.com/a_b_c)` keeps its URL, and `query_orders_v2` stays as written in `DxChat`
  and `DxMarkdown`. As in GitHub's Markdown, an underscore starts or ends emphasis only next to a space
  or punctuation. A link to `/<TAB>/host`, which the browser reads as `//host`, is dropped like `//host`.
- **`WordHtml.ToHtml` escapes the font name, colors, shading and image type it writes into attributes, and
  `DocxReader` keeps only http, https and mailto links (DX-49: DI-08).** A font name in a .docx could
  close the `style` attribute and add an event handler, an image type from `FromHtml` could do the same
  in `src`, and a `javascript:` hyperlink in a .docx came through as a link. `DocxReader` also drops a
  font name with a character outside letters, digits, spaces and `-_,.'"`, so a name such as
  `x;background-image:url(…)` can no longer add a CSS declaration to the run's `style`.
- **`DxWordEditor` edits its own copy of the document (DX-50, DI-01).** It edited its `Document`
  parameter, so a host that loaded a file through `DocxBytes` showed 0 words, and its Download,
  `GetDocxBytes()` and first toolbar command (through `DocumentChanged` and `OnSave`) all gave an empty
  document. A host that passed `Document` without `@bind` lost each edit, typing included, at the next
  command. The editor now takes `Document` or `DocxBytes` again only when the host passes a new one,
  and then shows it.
- **`DxWordEditor` commands keep the formatting they do not change (DX-50, DI-02).** Replace reset the
  alignment, line spacing and indent of every heading and paragraph, and the shading and merge of every
  table cell, even when it found nothing. A character command such as Bold in a table cell dropped that
  cell's shading and merge, and a list toggle dropped the line spacing and indent of every other
  paragraph. Replace now leaves the document alone when nothing matches.
- **`DxWordEditor` commands after a merged table cell act on what the user selected (DX-50, DI-03).** The
  editor counted the cell a merge covers, which the page does not show. So after a merged cell, every
  character, alignment, heading, list and indent command changed a different paragraph or cell, Cell
  shading coloured the hidden cell, and inserting or deleting a column used the wrong column.
- **An editable `DxSpreadsheetViewer` keeps the user's sheet and every sheet's edits (DX-50, DI-06).** It
  applied `ActiveSheetIndex` again on every parent re-render, so in a host that did not bind it, such as
  the `/excel-edit` demo, committing a cell on the second sheet jumped back to the first and dropped the
  edit. It also kept only the open sheet's edits, so a tab switch lost them, in view and in the
  download. `ActiveSheetIndex` now applies when its value changes, each sheet keeps its own edits until
  the host passes a new workbook, and `BuildEditedWorkbook` returns them all.
- **The generated `Validate()` checks what a model's DataAnnotations check (DX-55, IN-02).** It reads
  `MinimumLength` on `[StringLength]`, and `[MinLength]`. A pattern must match the whole value, as
  `RegularExpressionAttribute` requires: `[RegularExpression("[0-9]{5}")]` passed "abc12345xyz". An
  attribute's `ErrorMessage` is kept, with its `{0}`, `{1}` and `{2}` filled in as DataAnnotations fills
  them. AI tool and MCP arguments go through the same `Validate()`. A `[DxField]` `Pattern` must match the
  whole value too. Any other validation attribute on a field (`[Url]`, `[Phone]`, `[Compare]`,
  `[CreditCard]`, a custom one, a `[Range]` over a `Type`) used to be dropped without a word; it now runs
  through DataAnnotations itself.
- **A long value no longer holds the generated `Validate()` (DX-55, IN-05).** A field reports only its first
  failing rule, so a value over its maximum length never reaches the pattern, and a pattern still running
  after two seconds, `RegularExpressionAttribute`'s default timeout, fails the field. The email pattern took
  half a second on 40,000 characters, and four times as long for each doubling.
- **The AOT CI job runs AOT-compiled code (DX-54, TD-02).** Its one test loaded the home page, which is
  static SSR, so the WebAssembly runtime never started and the AOT-compiled, trimmed client never ran.
  It now also opens `/chart-tooltips` and drives a chart's keyboard tooltip, so a fault that shows only
  at run time in the AOT or trimmed build fails the job.
- **E2E fails in CI when it cannot test (DX-54, TD-15).** When the demo server did not answer or the
  browser did not launch, every E2E test skipped and the job passed. Under `CI=true`, which GitHub and
  Gitea Actions set, every test now fails and names the reason; outside CI they still skip. GitHub's
  steps that start the demo also fail when nothing serves it after 2 minutes, where their wait loops used
  to end without an error.
- **CI type-checks the TypeScript bridge and runs its unit tests (DX-54).** esbuild strips the types
  without checking them and no workflow ran `tsc` or vitest, so `tsc --noEmit` failed on 4 errors in the
  tests and nobody saw. Both build-and-unit jobs now run `npm run typecheck` and `npm test` in
  `src/BlazorDX.Interop.Ts`, and the 4 errors are fixed.
- **A click on a chart's tooltip selects the mark behind it (DX-44).** The tooltip used to take the
  click. It still stays while the pointer rests on it, and Escape closes it without opening the
  tooltip of the mark behind it.
- **A mouse click no longer leaves a focus ring on a chart's mark, or a dark frame around a chart or map
  (DX-44).** The ring shows for the keyboard, also when a key follows a click. `DxPivotGrid` and
  `DxTreeGrid` ring their active row, and `DxDataGrid` its active cell, only once they have focus.
- **`DxDrillDown` no longer clears other controls' filters (DX-44).** A filter that a slicer, a chart, a
  bookmark, the URL or a second drill-down sets on a level's field now stays. Climbing clears only
  what drilling wrote.
- **`DxFilterUrl` no longer undoes a quick second change on a slow Blazor Server connection (DX-44).**
- **`DxMap` without bubbles fills its view (DX-44).** It kept room on every side for bubbles it did not
  have.
- **`DxTileMap` shows the whole border and focus outline of its outer tiles (DX-44).** Its viewBox is now
  572 by 416.
- **Labels on coloured marks are readable (DX-44).** A `DxTreemap` label is black on a light cell.
  `DxHeatmap` values and `DxFunnelChart` labels take the text colour with an edge in the surface's, as
  `DxTileMap`'s do; white on a pale cell was close to invisible.
- **Chart and map legends keep their colours in forced colors (DX-44),** as their marks do.
- **An exported `DxTileMap` has readable labels (DX-44).** The export painted their edges over the letters.
- **`DxComboChart`'s value axis groups thousands in the current culture (DX-44),** as its bars' labels do.
- **A horizontal `DxBarChart` keeps room for its longest value (DX-44).** It kept 40 px, so a wide font
  such as DejaVu Sans cut the last digit of "24,931".
- **The demo's code samples match the library (DX-32).** The read-only viewer on `/excel` reads
  `XlsxReader.ReadValues`, so a copy shows the saved values, and the editable one reads
  `XlsxReader.Read`. `/reports` names `ReportFormat.Html5`, `/htmx/doc` passes the workbook's bytes and
  `/docs/markdown` passes its variable. In `blazordx-llms.md`, `DxDialog`, `DxAvatar`, `DxCard`,
  `DxTreeView` and `DxTabs` get parameters that exist, `DxSplitter` gets its `First` and `Second` panes,
  and the `DxEditorialTagList`, `DxEditorialStatRow` and `DxEditorialFootnotes` samples compile: their
  lists now sit inside `@( )`, since Razor ends any other value at its next quote. `DemoSampleTests`
  checks each sample on the site and in that guide against the library's types: each tag, its
  parameters and what sits between its tags.
- **A zoomed `DxAreaChart` keeps its size (DX-20).** Its svg had no `width` or `height`, so each zoom
  step made it taller. The svg now carries both, as `DxLineChart`'s does, so a test that pins an area
  chart's markup sees the two new attributes.
- **A chart's first tooltip sits over the mark the keys moved to (DX-20).** Two quick arrow keys on a
  page that had shown no tooltip yet could leave it over the first mark, showing the second mark's
  text, until the next key.
- **An open chart tooltip follows its mark when new data moves it (DX-20).** It stayed where it was
  placed, so a cross-filter that changed a bar's height left the bar's tooltip high above it or over it.
  A legend button that hid a series and renumbered the marks sent it to the viewport's top-left corner.
- **The pointer on a box plot's median line, or on a combo chart's line where it crosses a bar, shows
  the box's or the bar's tooltip (DX-20).** The line took the pointer, so no tooltip opened there and
  an open one closed.
- **A deeply nested formula in an `.xlsx` no longer crashes the process (DX-48, DI-04).** A 2 KB file
  with 100,000 nested parentheses overflowed the stack when an editable `DxSpreadsheetViewer` opened
  it or `XlsxWorkbookWriter` saved it, and a stack overflow ends the process, on Blazor Server every
  user's circuit with it. The formula engine now keeps Excel's limits: a formula longer than 8,192
  characters, or nested deeper than 64 levels, is `#NAME?`. A long flat chain such as `=A1+1+1+…`
  is evaluated with a loop, so the longest one Excel allows fits in a 256 KB stack.
- **A formula range costs only the cells the sheet has (DX-48, DI-07).** The engine walked every cell a
  range names, so one `=SUM(B1:XFD1048576)` in an uploaded workbook held a core for about 20 seconds,
  then threw when the cell count wrapped to a negative number; `=SUM(A1:A2147483647)` threw
  `OutOfMemoryException`. Ranges are now clipped to the sheet before they are read, and a reference
  past Excel's grid (column `XFD`, row 1,048,576) is a name, as in Excel, so the formula is `#NAME?`.
  `AND` and `OR` now skip empty cells, as Excel does, so clipping cannot change their answer.
- **A `.docx` or `.xlsx` of a few KB no longer expands to gigabytes (DX-48, DI-05).** `DocxReader` made
  one cell per column a `gridSpan` covered, however many: 280 bytes asked for ten million cells, and
  `int.MaxValue` ran out of memory. `XlsxReader` had a cell budget per sheet only, so four sheets, or
  one part listed as four sheets, allocated 1 GB from 7 KB. A span is now clamped to 64 columns, as
  the HTML path already did, a document may hold a million table cells and a workbook 16,777,216
  cells in all, counting the blanks that pad each row to the sheet's width (10,000 empty rows and
  one value at `XFD` were 914 bytes and 164 million cells), and two sheets cannot share a part.
  Past a limit the reader throws `InvalidDataException`, as its other limits do.
- **Cyclic data no longer crashes `DxTreeGrid` or `DxTreeView` (DX-48, GR-09).** A node that was its
  own ancestor, with `InitiallyExpanded` set or the user opening the loop, recursed until the stack
  overflowed, which ends the process, on Blazor Server every user's circuit with it. Both components
  now leave such a node out under itself.
- **Opening a `DxSelect` whose bound value is a disabled option no longer hangs the page (DX-52).** The
  walk to the bound option skipped disabled options, so it never reached that one and never ended. The
  list now opens on the first enabled option.
- **`DxRichTextEditor` shows a `Value` the parent changes after it renders (DX-52).** It read `Value`
  once, so content loaded after the first render never appeared, and a reset or a switch to another
  record left the old text on screen for the next keystroke to write back over the parent's value.
  Typing still keeps the caret: the value it reports comes back unchanged and is not pushed again.
  `DxWordEditor` now shows a `Document` the host swaps in, for the same reason. A host that passes the
  same `Document` or `DocxBytes` again when it re-renders, as one without `@bind-Document` does after
  `OnSave`, or a new copy with the same content, as `Document="@WordHtml.FromHtml(stored)"` or
  `DocxBytes="@Convert.FromBase64String(b64)"` does, no longer resets the editor to it, which wiped each
  keystroke and cleared the undo history.
- **`DxFileManager` takes more than ten files at once, and `DxFileUpload` keeps the first `MaxFiles` of a
  larger selection (DX-52).** `GetMultipleFiles` throws past its limit, so both dropped the whole
  selection without a word, and `DxFileUpload` also emptied its list.
- **`DxLineChart` and `DxAreaChart` redraw when `Points` changes in place or `Threshold` changes (DX-52).**
  They kept their drawing while `Points` was the same list object, so a list that grew or took new
  values showed the old data, a list that shrank threw during render, and a new `Threshold` did
  nothing. They now compare the points' values and draw from their own copy. `DxHistogram`, `DxBoxPlot`
  and `DxNetworkGraph` had the same cache, so a new `Bins` or `Violin` did nothing, and a new `Width`,
  `Height` or `Iterations` left the graph's nodes where the old size put them, some outside the new frame.
  They now also redraw when those change.
- **`DxScheduler` lays overlapping events side by side (DX-52).** Each block filled its day column, so
  a later event covered an earlier one, and the demo's week hid four of its ten blocks, though the docs
  promised an overlap-lane layout. Blocks that overlap now share the column in lanes. `ScheduledBlock`
  gains `Lane` and `LaneCount`, and `Blocks()` returns each day's blocks in start order.
- **Scheduler drag survives a re-render, and a cancelled pointer no longer moves an event (DX-52).** A
  parent re-render during a drag dropped the gesture and left the block out of place. A touch pan that
  the browser took over, which it ends with `pointercancel`, moved the event to the first day at the
  first visible hour, or swept out a new one. Edge auto-scroll now works when the page scrolls and when
  the time grid scrolls inside its own pane, and a drop on a right-to-left page lands on the day under
  the pointer.
- **`DxDataGrid`'s footer totals and group subtotals cover the rows that pass the filters (DX-51, GR-03).**
  The footer summed every row in `Items`, and a filter rebuilt the groups but left their subtotals from
  before it, so a header could show (1) next to a sum over two rows, and a group that a filter had
  hidden came back with a 0. Both are recomputed whenever the filters, the data or a cell change.
- **A new `Items` list in `DxDataGrid` is sorted and filtered as the grid is, and keeps no stale ticks
  (DX-51, GR-07, CO-04).** The grid kept its sort and ticks by row index and reset them only when the
  row count changed. A list of the same length showed its rows unsorted under an "ascending" header,
  with the rows at the old ticked positions ticked, and a host's action on the selection got rows the
  user never ticked. A list of another length threw away the user's sort and typed filters. Now any new
  list (or a change in its length) is sorted and filtered again, and the ticks and open details move to
  the same row objects in it; `SelectionChanged` reports the ticks of rows that went. `/slicers` and
  `/filter-url/orders` no longer rebuild their grids on each filter change to work around it.
- **`DxPivotGrid` adds up when keys differ only in case (DX-51, GR-05).** It bucketed rows by the exact
  text but showed one header per spelling ignoring case, so of "East" 10 and "east" 5 only one row
  showed, while the column and grand totals counted both. Rows, columns, cells and totals now compare
  keys case-insensitively, as `DxDataGrid`'s groups do: "East" and "east" are one row of 15.
- **An expanded server group in `DxDataGrid` shows only its own rows (DX-51, GR-01).** The grid asked
  `GetRowsAsync` for a group's rows with its key as an ordinary column filter, which the sources read
  as "contains", so group "Alpha" showed "Alphabet"'s rows, "1" showed "10"'s, and the blank group the
  first rows of the table. The key now comes as a filter with the new `GridColumnFilter.Exact` set, which
  a source matches by equality; `/remote` and the docs show how. A source that ignores `Exact` behaves
  as before. The grid also keeps each server group's open state and rows under the server's own key,
  so "East" and "east" from a case-sensitive source no longer share them.
- **A sort or filter keeps a server group's rows showing in `DxDataGrid` (DX-51, GR-08).** It dropped
  the fetched rows but left the groups open, so each open group read as expanded over no rows until it
  was clicked twice, and a row fetch still out when the sort or filter came cached its rows in the old
  order or under the old filter. The grid now fetches the open groups' rows again after every sort or
  filter, and drops a group's rows that a newer sort or filter overtook.
- **A `DxDataGrid` bound to a `DataSource` exports, copies and takes the keyboard (DX-51, GR-06).** Its
  Export CSV, Excel and PDF buttons and Copy wrote only the header, as they read the in-memory rows a
  remote grid does not hold, and keyboard navigation never found a row to stand on. The exports and
  Copy now page through `GetRowsAsync` with the grid's sort and filters and write every matching row,
  and the arrow keys move through a remote grid's rows and its server groups. Group headers are now
  arrow-key stops in every grid: Right opens a group and Left closes it, as in the tree grid.
- **Off the browser, BlazorDX's bridges log what they skip, and the grid's Copy button no longer reports
  success (DX-56, GR-02).** The DOM features run only in the browser. Off it, each `Null*` bridge did
  nothing and said nothing, so on Interactive Server a `DxDataGrid` of 1,000 rows showed its first 31
  above blank space, its exports saved nothing and Copy copied nothing. Each bridge now logs a warning
  the first time it skips a feature, once per circuit, naming the feature; it has a second constructor
  that takes an `ILogger<T>`, which dependency injection picks. The grid's clipboard write returns
  false, so Copy reports its `DxDataGrid.Clipboard` error. `DxDataGrid`, `DxTreeGrid`, `DxVirtualize`
  and the editable `DxSpreadsheetViewer` leave the browser check to the bridge, so their scroll
  subscription reaches it and is logged. Prerendering makes no bridge call, so it logs nothing. ADR 0003,
  `COMPONENTS.md` and `blazordx-llms.md` said Interactive Server works. They, the README (a new "Render
  mode" section that lists what does nothing there), ADR 0013, the docs home, the home page's quick
  start and the FAQ now say the components need Interactive WebAssembly, or Auto once the page runs on
  WebAssembly.
- **A number typed with another culture's decimal point is refused, not read as ten or a thousand times
  the value (DX-53).** .NET reads a group separator anywhere, so `DxNumeric` took a German "12.5" as 125
  and an English "1,5" as 15, and a formatted `DxDataGrid` column did the same. Both now take a group
  separator only where the culture writes one, and otherwise keep the last value. An unformatted grid
  column and a generated form's `SetString` read invariant text without group separators, so "1,5" and
  "(5)" are refused there, where they were 15 and -5. `DxNumeric.Culture` defaults to the current
  culture, not the UI culture its docs named.
- **The unit tests pass on a German, French or Turkish machine (DX-53).** 20 tests asserted English
  numbers, dates or resources in the machine's culture; they pin the invariant culture with
  `CultureScope`, as docs/localization.md asks. CI runs the unit tests a second time under de-DE.

## [0.7.0] — 2026-12-04

### Added

- **Cross-highlighting and a selected state on every discrete-mark chart (DX-19).** Each chart with
  discrete marks (bar, stacked bar, combo, pie, scatter, bubble, funnel, waterfall, candlestick,
  heatmap, radar, bullet, treemap, sunburst, Sankey, chord, network, parallel coordinates, word
  cloud), `DxGraph` (passed to its kind) and `DxMap` and `DxTileMap` (by region, point or postal
  code; a map's marks are images in its one tab stop, so its status alone says what is selected)
  takes `Highlight`, a set of keys to emphasise: the marks it leaves out fade and the ones it holds are
  outlined (a line thickens, a word is underlined; a faded word turns the muted text colour, not
  30 % opacity, so it keeps 4.5:1), so the two differ by more than colour. Every
  chart but the combo also takes `Selected`: its marks are outlined and carry `aria-pressed`, and a
  polite status says "Selected: North" or "Nothing selected", then "Highlighted: Widgets, Gadgets"
  for the highlighted marks the selection does not name, when it changes, naming each mark as it
  shows (a `Tag`-keyed bar by its `Category`, a Sankey or network node by its `Label`, a map's mark
  by its name). The box plot and histogram take neither: a box or bin sums many rows, which no key
  names. A `ChartPoint` mark is keyed by its string `Tag`, else its `Category`, or its `Series`, as
  `FilterState.Toggle` keys a selection; a tree mark by its label or an ancestor's; a Sankey or
  network node by its `Id`; a map's mark by its id. `FilterState`
  gains a highlight mode (`Highlighting`, which raises `Changed`) and `Highlight(rows, keys, field)`,
  the field's values among the rows that match every filter; `DxFilterBar` then says "Highlighting
  …" instead of "Filtered by …". With neither parameter set a chart renders exactly as before. The
  [`/dashboard`](samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Dashboard.razor) demo switches
  between filter and highlight, and its charts fade and outline instead of greying; English, German
  and French.
- **A chart's data as a table, a CSV or a workbook: `DxChartExport.Points` (DX-21).** Given the
  chart's points, `DxChartExport` swaps its two buttons for one "More options" menu, as on a Power BI
  visual: Download CSV and Download Excel export the points through DxDataGrid's own writers (now
  public as `CsvWriter` and `XlsxWriter` in `BlazorDX.Primitives.Grid`), Show as table lists them in
  a captioned table under the chart (a row per point, the series and category as row headers,
  numbers in the current culture, a negative one still "-4" under `dir="rtl"`), and Download SVG and
  Download PNG stay. `ColumnLabels` and `Caption` name the columns and the table; each action is
  announced. Without `Points` the wrapper is unchanged. English, German and French; demo `/export`.
- **Filter state in the URL, bookmarks, drill-through and synced slicers (DX-22).** `FilterState`
  gains `ToQuery()` (the selection as one compact string) and `LoadQuery(text, fields)`, which reads it
  back as untrusted input: bounded lengths and counts, no control or bidi-override characters, only the
  fields a page declares, and a range rebuilt only from a range label. `SetRange(field, from, to)` is the
  range filter that survives the text; `DxSlicer`'s number and date ranges now use it (same label, same
  matches). New `DxFilterUrl` keeps a `DxFilterScope` and a URL query parameter in step through
  `NavigationManager`: read on load and on a same-page navigation, replaced (never pushed) on every
  change; `DxFilterUrl.Link` builds a drill-through link the target page reads back (it throws for a page with
  a fragment or its own filter parameter). New
  `DxFilterBookmarks` saves, restores and deletes named snapshots (`FilterBookmark`) in a list the app
  can supply, with a status line; English, German and French; laid out by `dx-slicer.css`. A
  `FilterState` registered with `AddScoped<FilterState>()` is shared by every page that injects it, so
  their slicers stay in sync. Demo [`/filter-url`](samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/FilterUrl.razor)
  and its drill-through page `/filter-url/orders`.
- **`DxMap` zooms and pans (DX-23).** `Zoomable` (off by default, as the charts', so the page's
  wheel scroll is never taken unasked) zooms by the wheel, the buttons under the map, `+` and `-`
  or Ctrl+Up and Ctrl+Down, up to 50 times, and pans by a drag or Shift+arrows, while the plain
  arrows still move between regions. `0`, Ctrl+Home or **Reset zoom** show the whole map, and
  **Zoom to …** fits the focused region or point. The level is shown and announced politely; the
  focused mark is brought back into view when a key moves to one outside it; lines and bubbles
  keep their size on screen. It reuses the charts' `ChartRectZoomPrimitive` over the viewBox.
  English, German and French; demo: the world and US maps on [`/maps`](samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/MapsDemo.razor).
  `DxTileMap` does not zoom.
- **Conditional formatting on `DxDataGrid` and `DxPivotGrid` (DX-13).** One `ConditionalFormat`
  per grid column (`ConditionalFormats`, keyed by column index) or for the pivot's measure
  (`ConditionalFormat`): a data bar under the value, a two- or three-colour scale, an icon set
  (▲ ● ▼ for the top, middle and bottom third, read as High, Medium or Low) and threshold rules
  (`CellThreshold`: greater than, less than, between) that add a class or a colour. A coloured cell
  gets black or white text, whichever contrasts more, so it never falls below 4.58:1 in either theme;
  a matched threshold is bold as well as coloured and is read after the value ("above 6" or its
  `Label`). The value always stays as text, and the bar grows from the inline start under
  `dir="rtl"`. On the pivot, only the innermost levels' cells are formatted and ranged; subtotal
  rows and columns and the totals stay plain. New `dx-conditional-format.css`; English, German and French; demo
  [`/formatting`](samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Formatting.razor) and on `/pivot`.
- **`DxBarChart` and `DxLineChart` draw several series, and `DxComboChart` mixes bars and lines (DX-6).**
  `ChartPoint.Series` was ignored by both charts. Now two or more distinct names cluster the bars
  per category and draw one line per series, each LTTB-downsampled on its own; each chart gains
  `OnLegendToggled` and a legend whose entries hide or restore a series, as `DxStackedBarChart`'s
  do. `DxComboChart` draws the series named in `LineSeries` as lines over the same categories as
  the bars, and `SecondaryAxis` gives those lines their own value axis on the inline-end side,
  which mirrors under `dir="rtl"`. Both value axes are signed, spanning zero and the data, and with
  a second axis and a negative value they share one zero line and one set of gridlines (with no
  negative value each keeps its own steps); a negative value draws a zero
  line, from which `DxComboChart`'s and `DxBarChart`'s bars grow up or down (left or right when
  `Horizontal`; under `dir="rtl"` a horizontal chart's category labels still end before the bars
  and read right to left). Lines differ by dash pattern as well as colour. Tab and Shift+Tab
  reach the legend after a keyboard-operable `DxBarChart` or zoomable `DxLineChart` through DX-7's
  `data-dx-nav-keys` (below). Otherwise one series renders exactly as before, apart from the tooltip and Tab stop of DX-20 below. Demo: [`/charts-multi`](samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/ChartsMulti.razor).
- **Linked filtering: `FilterState`, `DxFilterScope` and `DxFilterBar` (DX-7).** Charts and grids can
  now filter each other, the core interaction of a BI dashboard. A `FilterState` holds the selected
  values per field and raises `Changed`; `DxFilterScope` shares it with everything inside and
  re-renders them on change. `Apply(rows, keys, except)` filters a visual's rows by every field but
  its own (cross-filtering), `Toggle(field, ChartPointEventArgs)` toggles a chart selection (a second
  click clears it) and `Set(field, values)` takes a grid's selection. `DxFilterBar` shows the active
  filters as dismissible chips with Clear all and announces each change in a polite live region.
  Charts and the grid are unchanged; the `/dashboard` demo links a bar chart, a pie and a grid.
- **`DxMultiSelect<T>` — multi-select dropdown with chips.** The filter-bar control: chosen values show as
  dismissible chips (past `MaxVisibleChips` they collapse into "+N"), typing filters the options, "Select
  all" toggles every visible option and Clear empties the selection; `@bind-Values` keeps the order they
  were chosen in. Built on a new `MultiSelectPrimitive<T>`: a WAI-ARIA combobox over a multiselectable
  listbox (aria-activedescendant), where Space or Enter toggles, Backspace removes the last chip and Esc
  closes, with a polite status for changes made without moving focus. `DxChip` gained `DismissLabel`
  so each chip's remove button names its value. Demo on `/select`.
- **`DxKpiCard` — dashboard KPI tile (DX-10).** A `DxCard` showing a label, a value formatted for the
  current culture (`Format`), the change against `Previous` by icon and text ("▲ Up 12.4% vs last
  month, favorable"; `HigherIsBetter` decides good or bad, said in a visible word, with colour only
  an extra cue), an optional `Target` with a `DxProgress` bar, and an optional `Trend` sparkline.
  `OnClick` makes the label a real button whose hit area covers the card. The label, value and change
  are a polite live region. New `dx-kpi.css`; demo at `/kpi`; English, German and French.
- **The showcase sends an enforced Content-Security-Policy, and [docs/csp.md](docs/csp.md) says
  what each source is for.** A CSP is the layer that holds when a consumer's own sanitizer policy
  is wrong. The one inline script (the framework's `<ImportMap />`) takes a per-response nonce,
  and the copy-to-clipboard snippet moved to its own file. `style-src` still needs
  `'unsafe-inline'`: 94 component render sites compute a `style` value per element. The doc
  names them and the other sources a consumer needs (PDF viewer, Power BI, htmx).
- **`DxPivotGrid` nests row fields (Region › Country › City) with expand, collapse and a subtotal
  per level.** Set `RowFields` to two or more column indices, outermost first: every parent row
  carries its level's subtotal (aggregated from the raw values, so means stay correct), a twisty
  expands or collapses it, and Expand all / Collapse all sit above the table and announce
  themselves in a polite status. The table becomes a WAI-ARIA treegrid as `DxTreeGrid` is
  (`aria-level`, `aria-expanded`, one tab stop, Up/Down/Home/End, Right/Left expand-collapse or
  step levels; the two now share one key handler). One row field renders exactly as before.
  `ColumnFields` nests the columns the same way (Year › Quarter): one header row per level, a
  parent's header spanning its children with a native disclosure button in Tab order that collapses
  it to its subtotal column, a "2025 Total" subtotal column after each expanded parent, and Expand
  all columns / Collapse all columns, announced in the same polite status. One column field renders
  exactly as before. See [`/pivot`](samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Pivot.razor)
  and [docs/learn/pivot-grid.md](docs/learn/pivot-grid.md).

- **`DxMap` and `DxTileMap` — geographic maps (DX-11).** `DxMap` draws a GeoJSON
  FeatureCollection (Polygon, MultiPolygon, Point) as SVG in equirectangular, Web Mercator or
  Albers equal-area projection, or `AlbersUsa`, which draws the lower 48 in Albers and moves Alaska
  (at 0.35 scale) and Hawaii into thin-framed insets at the lower left, points included
  (`GeoProjection.Insets` gives the frames): regions shaded by value with a five-class legend, and
  a bubble layer of `MapPoint`s placed by latitude and longitude. `DxTileMap` puts the 50 US states
  and DC on a fixed grid of equal tiles, for data without boundaries. Both are one tab stop with
  arrow-key focus per region (`DxMap` in list order, `DxTileMap` to the nearest tile on that side
  of its grid), Home and End, a letter that jumps to the next region whose name starts with it
  (pressed again, it cycles), a polite status line naming the focused region and its value,
  `OnSelected`, and a data table; values are always text, never colour alone. GeoJSON is read by
  `GeoJsonReader` through a source-generated `JsonSerializerContext` (trim/AOT-safe); projections
  are `GeoProjection` in `BlazorDX.Primitives.Geo`, and a map projects again only when its
  shapes, points, projection or size change. No boundary data ships in the library; the `/maps`
  demo draws Natural Earth's countries and US states (the states in `AlbersUsa`, both sorted by
  name) from trimmed public-domain copies in its `wwwroot/geo`, which its static page fetches on
  the server and passes to the interactive maps as parameters, so they never blink to "Loading"
  however the page is reached, and docs/learn/maps.md walks through it. Demo `/maps`; new
  `dx-map.css`; English, German and French strings, including the state names.
- **`DxChartExport` and `DxPrintRegion` — a chart as an image, a dashboard as a PDF.** `DxChartExport`
  wraps any chart with Download SVG and Download PNG buttons: the SVG carries the computed
  `dx-chart.css` styles inline (and the page background), the self-hosted fonts its text uses, and
  the chart's HTML legend and axis labels (mirrored under `dir="rtl"`, as the page shows them), so
  it renders on its own in a slide deck;
  the PNG is drawn on a canvas at the device pixel ratio. `DxPrintRegion` adds a "Print or save as
  PDF" button that prints only its region through print CSS (attribute selectors, no `:has()`, so
  older Firefox and Safari too), with no PDF library. Downloads go
  through blob URLs, with no inline script; a polite live region reports each export. New
  `IExportInterop` (`export.js`) and `dx-export.css`; demo `/export`.
- **`DxSlicer` — a slicer for one field of a `DxFilterScope` (DX-8).** It shows the scope's selection
  of its `Field` and writes the user's choice back, so a chart click, a `DxFilterBar` chip or another
  slicer on the same field updates it. `Mode` picks a native checkbox list with a search box (Select
  all adds the values the search shows), DX-9's `DxMultiSelect` dropdown, or a native date or number
  range, which filters by the range itself through the new `FilterState.SetMatch(field, label,
  predicate)`, so a value its `Items` lack still matches and the chip reads "Amount: 420–700".
  Every mode shows an "n of m selected" count and a Clear (the dropdown its own). Native controls, so
  no key handling of its own; English, German and French strings; new `dx-slicer.css`; demo `/slicers`.
- **`DxDrillDown<TRow>` — chart drill-down (DX-15).** Steps a child chart down a hierarchy of
  `DrillLevel<TRow>(Name, Key)` levels (Year > Quarter > Month) and back. It aggregates the rows
  inside the drilled path into one `ChartPoint` per value of the current level (`Aggregate` over
  `Value`, the sum by default); the child gets them with an `OnPointSelected` that drills into the
  selected category, so any selectable chart works, keys included. A breadcrumb trail climbs back,
  and each level change is announced in a polite live region. Inside a `DxFilterScope` the path is
  written per level, so the other visuals filter to it, and removing a level's chip climbs the drill.
  `DxBreadcrumbs` gained `OnItemSelected`: an item without `Href` becomes a button, and focus moves
  to the item that became current. New `dx-drilldown.css`; demo at `/drilldown`; English, German and
  French.
- **`DxSmallMultiples<TRow>` — small multiples (DX-24).** One chart per facet (`Facet` over `Rows`, in
  first-seen order), each under a heading that names its group, on one shared value scale: the child
  gets a `SmallMultipleContext` with the facet's points (`Point` per row) and the `Min` and `Max`
  across every facet. `DxBarChart` and `DxLineChart` gained optional `Min` and `Max` to take it
  (a bar chart's scale still holds zero); unset, they draw as before. The grid fills a row before
  starting the next, so reading order and Tab order follow the layout, right to left under RTL;
  columns are `--dx-small-multiple-size` wide. `HeadingLevel` (3 by default) fits the page's outline.
  New `dx-small-multiples.css`; demo at `/small-multiples`; English, German and French.
- **Rich chart tooltips: `TooltipTemplate` (DX-20).** Every chart can show a tooltip next to the
  mark the pointer is on or the keyboard reached: an interactive one (a selection or hover callback,
  or a template) and the line, area, combo, box plot and histogram charts do; a plain chart (neither)
  keeps its SVG `<title>`. `TooltipTemplate` renders anything over the mark's data,
  another chart included (Power BI's report-page tooltip): a `RenderFragment<ChartPoint>` on bar,
  stacked bar, pie, scatter, bubble, funnel, waterfall, candlestick, heatmap, radar, line, area,
  combo and histogram charts (the point's `Tag` carries your record; a line or area chart's context
  is the drawn point, a histogram's its bin), and over the chart's own mark on the rest:
  `BulletPoint`, `BoxPlotGroup`, `ChartTreeNodeEventArgs` (treemap, sunburst), `SankeyNode`,
  `ChordNode`, `GraphNode`, `ParallelCoordinateRow`, `WordCloudEntry`. Without one, an interactive
  chart shows the mark's label (its numbers, and the charts' value labels, now in the current culture:
  "3,450.5", "3.450,5" in German), and so do line, area, combo, box plot and histogram charts, which
  are now always a tab stop whose arrow keys move between marks (a line or area chart draws a
  target on each drawn point). A template makes the other charts keyboard-operable on their own:
  the arrow keys move between marks, or each mark is a tab stop where it already was one (treemap,
  sunburst, Sankey, chord, network, parallel coordinates, word cloud). A zoomable line or area chart
  now pans with Shift+arrows and resets with Shift+Home or 0, as the plain arrows and Home move
  between points. A chart inside a template draws as an image with no tab stop (its legend's
  buttons too), so the panel never holds focus. The tooltip stays while the pointer is on it, even
  across another mark on the way (it moves once the pointer rests there), closes on Escape wherever focus is, on blur and once
  the pointer has left mark and panel, and never takes or moves focus (WCAG 1.4.13); a template's
  panel is the mark's `aria-describedby`. The mark a tooltip stands for drops its SVG `<title>` (a
  templated chart's marks carry none).
  `ChartSelectionPrimitive` gains `TipIndex`, `TipByPointer`, `ShowActiveTip`, `ShowTip`, `SettleTip`
  and `CloseTip`, and the positioning bridge re-places a floating element whose size changes.
  **Breaking for custom bridges:** `IOverlayInterop.OpenAsync` takes `returnFocus` (default true), so a
  class that implements it needs the parameter, and a library that calls it has to be rebuilt. Demo at `/chart-tooltips`; no new strings.
- **100% stacked bars and stacked areas (DX-25).** `DxStackedBarChart.Percent` stacks each category's
  visible series to 100% (whatever `Stacked` says): a bar reads its share ("North, Q1: 25.0%") and a
  0–100% axis with gridlines runs before the bars, both formatted in the current culture; hiding a
  series spreads the rest over 100%. `DxAreaChart` stacks two or more `Series`, aligned by `X` (a
  series with no point at an X adds 0 there), each band's top edge in its own colour and dash, with
  a toggle legend and `OnLegendToggled` as `DxLineChart`'s; `Percent` stacks each X to 100%. Each
  series is downsampled on its own and every band drawn at the union of the X they keep. Without
  `Percent`, or with one series, both charts draw as before. Each band's top edge carries DX-20's
  tooltip targets, reading the series' own value (its share under `Percent`). Demo at
  `/charts-stacked`; English, German and French.
- **Grid columns take a format and an alignment (DX-36).** `[GridColumn("Revenue", Format = "N0")]`
  shows 182000 as 182,000, or as 182.000 to a German reader, in `DxDataGrid`, `DxTreeGrid` and
  `DxPivotGrid`. The footer's and the pivot's totals, the group headers, the filter menu and a
  threshold's spoken rule use the same format. Sorting, the Rust kernels, CSV, Excel, the clipboard and
  `GridAiTool` keep the value. The PDF prints what the cells show, or a column's values where its fonts
  lack a character. The text filter finds a number in either form and a date as it shows, and a cell is
  edited with the reader's own decimal separator. `Align` takes `GridColumnAlign.Auto`,
  `Start` or `End`. A hand-written `IGridRowAccessor<TRow>` compiles as before, and can add
  `GetDisplayText` and `CompareCells`.

### Changed

- **`DxForm` shows a field's description under its label,** and screen readers read it. 0.6.1 sent it only
  to an AI tool, so check any text you wrote for that. An enum's options show their `[Display(Name)]`; the
  value that is stored stays the same. `DxForm.InputAttributes` adds attributes to a field's input.
- **`BlazorDX.SourceGen` is no longer a package of its own (DX-41).** The generator comes with
  `BlazorDX.Components` and `BlazorDX.Primitives`. Next to either, the separate package ran it twice and the
  build failed on duplicate types. Remove the reference if you have one.
- **The packages accept ASP.NET Core packages from 10.0.8 (DX-41).** 0.6.1 asked for 10.0.11, so a class
  library that named an older version did not restore (NU1605).
- **Numeric columns line up at the end of the column, with tabular figures (DX-36)**, in `DxDataGrid`
  and `DxTreeGrid`. The header, filter box, editor and footer follow. The column that holds the rows'
  expand buttons keeps to the start. To keep one column as it was, set `Align = GridColumnAlign.Start`
  on it. To keep them all, add this after `dx-datagrid.css`: `.dx-grid-end { text-align: start; }
  .dx-grid-cell.dx-grid-end, .dx-grid-end > .dx-grid-th-label { padding-inline-start: 12px; }
  .dx-grid-end > .dx-grid-th-label { display: flex; }`.
- **A `DxDataGrid` scrolls sideways when its columns do not fit (DX-36).** A column is at least 80 px wide,
  and on a phone the last ones were cut off unless the grid had pinned columns. To cut them off again, add
  `.dx-grid:not(.dx-grid-pinnable) { overflow-x: hidden; }`.
- **Dates sort by date (DX-36).** A `DateTime`, `DateOnly`, `TimeOnly`, `DateTimeOffset` or `TimeSpan`
  column was sorted by its text, "01/02/2026" before "12/31/2025". Group headers, the filter menu and
  the pivot's keys now follow the value too, so 9 comes before 10. A `string` property keeps the order
  of its text.
- **A pivot value stays on one line (DX-36)**, beside its icon, so a wide pivot scrolls sooner. For the
  old wrapping, add `.dx-pivot-cell { white-space: normal; }`.

### Fixed

- **A click on an event in `DxScheduler`'s week or day view selects it (DX-41).** `OnEventSelected` was never
  raised there in WebAssembly; the month view was not affected.
- **`BlazorDX.Analyzers` reports text that skips the localizer (DX1003) as a warning, not an error (DX-41).**
- **A form model that implements `IValidatableObject` no longer causes trim warning IL2026 (DX-41).**
- **Folder rows in `DxFileManager` can be dragged, and the grid's filter button, the carousel's dots and the
  file tree's arrows are at least 24 px (WCAG 2.5.8).**
- **Grid details found on the way (DX-36).** The rows' pinned cells scroll under the header and the
  footer, which they used to cover. Under `dir="rtl"` a grid's or a pivot's negative number reads
  "-12", where it read "12-". The PDF export prints accented Latin letters and the euro sign, which
  came out as "?". A column header may contain a quotation mark or a backslash, which broke the build.
- **The edge of an input, select, checkbox, radio button, switch or slider has at least 3:1 contrast
  (DX-37, WCAG 1.4.11).** It was 1.2:1 to 2.6:1. The colour is half `--dx-border` and half `--dx-text`, as
  they are set where the control stands; `--dx-border` still draws the hairlines. A new variable,
  `--dx-control-border`, replaces it. For edges in `--dx-border`, as inputs had:
  `* { --dx-control-border: var(--dx-border); }`.
- **The dark theme reaches the components that had fixed light colours (DX-37).** Tabs, accordion,
  select, list box, combo box, date picker, dialog, sheet, popover, menu, command palette, pager,
  sortable and transfer lists, stepper, skeleton and a data grid's group rows read the theme's variables.
  With the default light theme they look as before, apart from slightly darker secondary text and
  placeholders. An app that sets `--dx-surface`, `--dx-text`, `--dx-border` or `--dx-accent` sees its own
  colours in them; to keep a white dialog, set `--dx-overlay-panel-bg` and `--dx-overlay-panel-fg` on
  `.dx-dialog`. Text on the accent colour is `--dx-accent-contrast` where several components had white,
  and `DxReportViewer`'s frame stays white. A form's error text is a lighter red in the dark theme; an
  app's own `--dx-danger` still sets it.
- **A rejected submit shows the errors of `DxFormField`s the page lays out itself (DX-37).** They showed
  only once a field was edited.
- **`DxForm`'s, `DxFieldList`'s and `DxStepper`'s buttons are the library's `.dx-btn` (DX-37).** They need
  `dx-display.css`. The stepper had the demo site's `dx-demo-button`, which the library styled only when disabled; an
  app that styles that class can style `.dx-stepper-back` and `.dx-stepper-next` instead.
- **Focus stays in an open dialog when the focused control goes away (DX-37).** A button that removes
  itself, such as Check out, left focus on the page's body. Focus now moves to the dialog's panel, and Tab
  goes on from where the control was. This covers every overlay that traps focus.
- **Outline icons replace the emoji in `DxPassword`, `DxFileManager`, `DxRichTextEditor` and
  `DxDatePicker` (DX-37).** They take the text's colour. The controls keep their names, and a folder row
  in the file manager now says "Folder" to a screen reader.
- **`DxHtmxDocumentViewer`'s Excel header row has its corner cell (DX-37),** so each heading sits over its
  own column.
- **Narrow screens and Windows contrast themes (DX-37).** Tabs wrap onto a second row
  (`.dx-tablist { flex-wrap: nowrap; }` keeps 1), the toolbars of `DxDataGrid`, `DxPivotGrid`, `DxScheduler` and
  `DxDocumentViewer` wrap, and the document list goes above the document below 640 px. A switch and a radio button show their state in
  forced colours. A filled rating star has a darker edge, and the success and warning toasts are darker,
  so their white text reaches 4.5:1.
- **The demo site is laid out as a reference manual (DX-35).** The header is one row: Docs, a Demos
  menu that groups the demo pages, a Sample apps menu and Support. Both menus are native popovers, so
  they open without JavaScript. The home page opens on the real data grid, drawn by the server, and
  lists every component by group with its one-line summary and its demo. The usage examples that were
  on its cards are on each component's docs page. The site's look comes from the library's own tokens,
  set on `body`, and 3 radio buttons on the home page change the accent. The 4 sample apps use the
  site's header and the library's buttons, badges and tabs, with words where they had emoji icons and
  all-caps labels. A bar chart of one measure has one hue on the site; the library's default is
  unchanged. The favicon and share card match.
- **A blank number in a grid or a pivot is no value, not 0 (DX-38).** A null `int?` or `decimal?` counted as
  0 in a column's mean, minimum, maximum and count, in `DxPivotGrid`'s cells and totals, in colour scales and
  threshold rules, and in what `GridAiTool` tells a model. Totals now skip it, so a pivot that counts rows
  leaves out those with a blank `ValueField`. No rule marks a blank cell, and it sorts below every number.
  For the old results, put the column on a property that is 0 where the value is blank, such as
  `public int UnitsOr0 => Units ?? 0;`. Its cells then show 0. To count every row in a pivot, set
  `ValueField` to a number column without blanks, such as the id. In the browser, a `double` column that
  held `NaN` sorted wrongly or stopped the page with an error; it now sorts as it does on the server.
  Rows with equal values keep their order in both, and so do rows with equal text.
- **The grid, pivot and charts work when `dx_grid.wasm` does not load (DX-38).** A deploy that missed the
  file stopped the page at the first numeric sort, total or histogram. They now compute in C# until the
  page reloads, and the browser's console says so.
- **A grid with no rows or with an infinite value no longer stops the page (DX-38).** In the browser, a total
  or a sort threw while the grid was empty, and so did a colour scale over a column that held an infinity.
  The total is now 0, and an infinite value takes the colour at its end of the scale.
- **Each demo-site page has its own title, description and share card (DX-26).** A new
  `PageMeta` component in the demo client sets a page's `<title>`, meta description, `og:` and
  `twitter:` text, and `noindex` where asked; every routed page uses it, and the docs pages take their
  description from the component catalog. Before, 239 of 240 pages carried App.razor's one
  description and share text, 181 titles were under 30 characters and 83 lacked "BlazorDX". The
  canonical and `og:url` are now `https://blazordx.com/` plus the lowercased path, whatever host,
  scheme, case, query or trailing slash served the request, and /faq emits one of each. The JSON-LD
  takes `softwareVersion` from the library's assembly (it said 0.3.0), drops the stale
  `dateModified`, and names Logixr Corp with its own URL and logo. The share image is a 1200x630 PNG
  (`og-image.png`, rendered from `og-image.svg` by headless Chromium, whose text no longer claims
  "zero reflection"), and the site has a favicon (`favicon.svg`, `favicon.ico` holding a 32x32 PNG,
  and a 180x180 `apple-touch-icon.png`). /not-found has a title and an h1, and it, /Error, /audit and
  the Insights pages are `noindex`; their empty states say nothing is published yet, and their
  intros no longer describe pieces that do not exist or use em dashes. 8 catalog summaries lost
  their em dashes, DxChartExport's fits in 160 characters, and the QR and Code 128 ones no longer
  claim more checking than the tests do. `PageHeadE2ETests` reads the served
  head of every route the axe sweep visits, every docs page, every TicketDesk record and the
  `noindex` pages, and fails on a duplicate title or description, a title without "BlazorDX", share
  text that differs, a canonical in another form, or `noindex` missing or misplaced. It also checks
  the favicon files and links, the 1200x630 PNG `og:image`, the JSON-LD version and Organization,
  and /not-found's one h1.

- **The demo site's docs pages carry their parameter descriptions in the server's HTML, fit a phone
  and link to the API reference (DX-28).** `/docs`, `/docs/{slug}` and the guides now render on the
  server, and only the sidebar's search box is interactive. The server reads the libraries' XML doc
  files (`ApiDocs` in the demo host), so a parameter table's descriptions are in the HTML; they used
  to appear only after WebAssembly loaded and fetched `api-docs.xml`. The client no longer parses
  XML, which drops System.Private.Xml.Linq from its download (System.Private.Xml stays, because
  `BlazorDX.Documents.Parsing` reads Office files with `XmlReader`). At 390 px a docs page was 547 to
  722 px wide with its heading about 5,000 px down, under the sidebar. Below 721 px the sidebar now
  folds behind a checkbox toggle labelled "Show components and guides", as the site's main menu
  does, and the toggle works before WebAssembly loads. The parameter table scrolls inside its own
  focusable region, and the page fits the screen with its heading in view. Each component page links to its type in
  the DocFX API reference. That site's footer links back to blazordx.com/docs on every page, its
  titles end in "| BlazorDX" (the home page read "BlazorDX API Reference | BlazorDX API Reference"),
  and a page's meta description names what a `<see cref>` points to instead of leaving a gap. The
  docs pages nested a second `<main>` inside the layout's, and that one is now a `<div>`.
  `DocsE2ETests` fails when a docs page's server HTML leaves a parameter's description blank while
  the api-docs.xml of the library that declares it has one, so inherited rows such as `DxDialog`'s
  `Open` (declared by `DialogPrimitive` in BlazorDX.Primitives) are checked too.
  The XML doc summaries the docs pages show on 26 of them say "highlight" instead of "emphasise",
  and use a full stop or a comma where they had an em-dash aside. The API reference's home page
  no longer calls BlazorDX secure-by-default and AOT-safe, says it "never drifts from the shipped
  code" or promises a live demo of every component; it says a copy describes the commit it was
  built from, and that the GitHub Pages copy is rebuilt when the GitHub repository's main changes.

- **The demo site loads third-party files only where they are used, and /privacy lists them
  (DX-30).** htmx (unpkg) loaded on every page; it now loads only on `/htmx`, `/htmx/doc` and
  `/reports`, in the head tags each passes to `PageMeta` (a page shows only one `HeadContent`).
  The Fraunces and Source Serif 4 web fonts (Google Fonts) loaded on every page; `App.razor` now
  adds them only under `/insights`, the one place `.dx-editorial` renders. `dx-powerbi.js` loaded `powerbi-client@2` (any 2.x) from jsDelivr with
  no integrity check; it now loads 2.25.0 with jsDelivr's published sha256 as its `integrity`, in
  CORS mode, and the CSP already allows it. /privacy said "No analytics or advertising trackers"
  while Cloudflare adds its Web Analytics script to every page; it now names Cloudflare Web
  Analytics, htmx, Google Fonts, Power BI and the one GitHub avatar, with the pages each loads on
  (dated 2026-12-03). The demo's CSP blocked that beacon, so `script-src` now allows
  `https://static.cloudflareinsights.com` (`docs/csp.md`); the beacon reports to the site's own
  `/cdn-cgi/rum`, which `connect-src 'self'` covers. /privacy also says that `/audit` saves what
  you enter in the browser's local storage, and that Blazor keeps a hash of the app's files there.
  `ThirdPartyLoadTests` fails if a file outside the 3 htmx pages references unpkg, the wrapper
  creates a script without the hash, or a file other than `audit.js` writes to browser storage
  while /privacy names only `/audit`; `ThirdPartyLoadsE2ETests` checks the fonts load on Insights
  only, that the served head of `/htmx`, `/htmx/doc` and `/reports` and of no other swept page holds
  the htmx script with its hash, and that the CSP lets the beacon run. Blazor's enhanced navigation
  runs no script the next page adds, so the home page's cards and every other in-site link reached
  `/reports` and `/htmx/doc` without htmx; those 3 pages now answer without the
  `blazor-enhanced-nav: allow` header, so Blazor loads them in full (it logs a warning that it fell
  back). The runtime preload link moved between 2 scripts in `App.razor`: an enhanced navigation's
  response leaves it out, and Blazor's DOM merge turned it into the stylesheet link after it, so the
  first link followed from a page with WebAssembly components logged "Refused to apply style from
  '/_framework/dotnet.<hash>.js'". `ThirdPartyLoadsE2ETests` checks that only the htmx pages refuse
  enhanced navigation and that following the home page's card to `/reports` runs htmx, and
  `SmokeE2ETests` that an enhanced navigation from /docs logs no such error.

- **The demo's /support page and `.github/SUPPORT.md` say what exists (DX-31).** They listed 3 paid
  tiers with no price, an "e.g." response time and IP indemnification. They now offer community
  help through GitHub Discussions and issues, the MIT license, and commercial support by arrangement
  at support@blazordx.com. /support's headings go h1, h2, h3 instead of h1 to h3, and each h2 is
  larger than the h3 card titles under it. The main nav no longer links the 4 Insights pages, which hold no posts; they stay routable. The docs pages of the
  24 `DxEditorial*` components no longer offer "Open live demo" to the empty, `noindex` /insights;
  they show no demo link until a page renders them, and `SitemapE2ETests` fails when a docs page's
  live demo is not a page the sitemap lists.

- **The broken blazordx.com demos work, and `/mail` and `/ecm` meet WCAG 2.2 AA (DX-32).** The
  demo's report and Power BI clients call the in-process mocks at the app's own address
  (`MockReportServerExtensions.SelfBaseUrl`: the first `urls` entry, else `http_ports`, so 8080 in
  the container) instead of a fixed `http://localhost:5296`, which the container could not reach,
  so `/reports` render mode said "Could not reach the report server". The mock prints amounts in
  dollars instead of the invariant culture's "¤1,400". `/reports`' render-mode viewer starts from
  the embed's parameters, so its export links name the required Region (they answered 400), and
  passes a sanitizer that keeps the mock's table (the default encodes all HTML, so the report showed
  as source text). `DxPowerBiReport` clears its loading text once the report renders (it stayed
  above the report) and shows its alert if the report raises an error first: `dx-powerbi.js`'s
  `embed()` now settles on the report's `rendered` or `error` event. `/mail`'s list text and empty
  states (2.56:1) and `/ecm`'s selected folder count (3.86:1) now pass 4.5:1, both join the axe
  sweep, `/mail` has an h1, `/ecm` no longer starts at an h2, and `/structure` and `/app/cmdb` no
  longer skip from h1 to h3. The sample documents on `/markdown`, `/word`, `/word-edit`, `/docviewer`
  and `/htmx/doc` start at an h2, so each page has one h1. New `XlsxReader.ReadValues` reads a formula cell as the value saved in
  the file, and as its formula only when none was saved; `DxHtmxDocumentViewer` uses it, and `Read`
  still keeps formulas for the editor. `/excel` now goes through the file format, and its copy says
  what the viewer shows. `/grid`'s intro no longer names the compute backend, whose longer
  client-side name made it the largest paragraph again after hydration and moved desktop LCP to
  after the runtime started. The copy on these pages and in the TicketDesk, PeopleHub,
  ContentVault and Mailbox apps drops its em dashes and the claims the code does not back.

- **The quick start on the home page and /docs ends in a grid that renders (DX-29).** It called
  `AddBlazorDXInterop()`, which registers no `IGridCompute`, so the documented `DxDataGrid` threw.
  It now calls `AddBlazorDXCompute()`, has the `using` lines it needs, shows the `[GridRow]` row
  type and no longer adds the `BlazorDX.SourceGen` package, which `BlazorDX.Components` already
  brings; the home page reuses the code shown on /docs. `QuickStartTests` reads the
  `builder.Services` calls from that code, makes them and renders the documented grid (it fails
  when the page calls `AddBlazorDXInterop()` alone).
  The home page, /docs, /faq, the 3 docs guides, `llms.txt`, `blazordx-llms.md` and the README now
  say what the code does: Rust runs single-column numeric sorts, totals, histograms and chart
  downsampling in the browser while text sorts, multi-column sorts and filters are C#; the library
  uses no reflection but Blazor and this docs site do; the trim and AOT analyzers fail the library
  build, the WebAssembly SDK hides trim warnings at app publish, and Blazor WebAssembly has
  WebAssembly AOT rather than Native AOT; CI runs axe on the demo pages and there is no
  screen-reader audit or VPAT yet; the 1000-line cap covers .cs and .css files; 150+ components.
  They also give the analyzers' real scope: DX1001 sees `new MarkupString(x)` and
  `(MarkupString)x` in .cs files and no .razor markup, DX1002 reads only the `T` of
  `AddSingleton<T>()` and is a warning, DX1000 skips .razor files and the analyzer and
  source-generator projects, and no analyzer checks for reflection (`SiteClaimsTests`).
  A new FAQ entry says BlazorDX is not affiliated with DevExpress and how to resolve a shared class
  name (CS0104). The star rating, emoji icons, the untestable "900+ tests green" pill and the
  slogans are gone, and FAQ questions are in sentence case. /docs's meta and share description no
  longer says every component has a docs page, since 8 public components have none in the catalog.
  The README's tagline reads "Headless Blazor components for .NET 10, styled through CSS variables"
  (it opened "A secure-by-default, headless component system" and asked what a library "designed to
  be secure-by-default, AOT-safe" would look like), it no longer promises a demo page for every
  component, and it scores 0 on slopcheck.

- **Escape, or choosing an item, gives focus back to what opened a popup, and Tab on an open
  `DxSelect` chooses the focused option (WCAG 2.4.3, DX-17).** `DxSelect`, `DxMenu` (and
  `DxSplitButton`), `DxContextMenu`, `DxDatePicker` (and `DxDateRangePicker`), `DxDialog`, `DxSheet`
  and `DxCommandPalette` removed their panel with focus in it, so focus fell to the page body. The
  overlay bridge now remembers what had focus as a popup opened (the popup's trigger, when a click
  did not focus it: Safari and Firefox on macOS leave focus on the page or on the nearest focusable
  ancestor, such as `DxSkipLink`'s `<main tabindex="-1">`) and focuses it again when the popup closes
  with focus inside, lost, or on an ancestor of the panel, where a click on the popup's text puts it
  (noted as focus leaves the panel, so it holds when the panel is gone first: no exit animation, or a
  slow browser running the exit timer before that check);
  a context menu returns it to the element that had focus when it opened. Tab and a click elsewhere
  leave focus where they put it. Escape on a select, menu or calendar inside a `DxDialog` closes only
  that popup; it closed the dialog too. Escape on `DxDatePicker`'s month buttons now closes the
  calendar too, not only on the day grid. As the select-only combobox pattern says, Tab (or
  Shift+Tab) on an open `DxSelect` chooses the focused option, then focus moves on; it used to drop
  it. `DxKeyboardShortcuts`, a modal that bypassed the overlay bridge, now goes through it as
  `DxDialog` does: focus moves into it as it opens and stays there, Escape closes it wherever focus
  is (it did nothing unless focus was inside), and closing it by Escape, its button or its backdrop
  returns focus to what opened it, in Safari too, where a click leaves no focus on the button: an
  overlay given no trigger takes the element the opening press or key came from. Under Interactive
  Server the overlay bridge is a no-op, so focus is not returned there. `DxKeyboardShortcuts` needs
  `AddBlazorDXCompute()`, as `DxDialog` does.

- **Tab from `DxComboBox`'s input closes its list and moves on, and no popup list is a Tab stop of
  its own (DX-17).** Chromium makes a scrolling list with no focusable item a Tab stop, so on
  `/pickers` Tab from the combo box landed on its open list, which stayed open; in a `DxMultiSelect`
  with nothing chosen, Tab landed on its closing list and then on the page body. Both lists are
  `tabindex="-1"` now (focus stays in the input, which reaches the options through
  `aria-activedescendant`), and Tab or Shift+Tab closes `DxComboBox`'s list as it already closed
  `DxMultiSelect`'s. The other popups hold focusable items (`DxSelect`, the menus, the date pickers'
  grid) or trap focus (`DxCommandPalette`), so none was a stop. `TabLeavesE2ETests` checks both.
  A press anywhere in `DxComboBox`'s list keeps focus in the input, as in `DxMultiSelect`'s; a press
  on its padding or "No matches" took it, and choosing an option then left the input saying
  `aria-expanded="true"` with no list. A popup shown again while its exit animation runs now stays
  (`PresenceBoundary` removed it anyway).

- **Under `dir="rtl"` the row labels of `DxHeatmap` and `DxBulletChart`, `DxTreemap`'s cell labels
  and `DxSankeyChart`'s node labels stay where they are placed.** SVG text takes the page's
  direction, in which `text-anchor` "start" is a text's right edge, so these labels, placed by their
  left edge, ran off the chart or over a neighbour. `dx-chart.css` swaps their anchor under
  `:dir(rtl)`, as it does a horizontal `DxBarChart`'s category labels (DX-6); they still read right
  to left, and an exported chart, which copies each text's anchor and direction, draws them there
  too (`ExportE2ETests`).
- **Under `dir="rtl"` a negative number in `DxHeatmap`'s cells, `DxRadialGauge`'s readout and
  `DxTileMap`'s tiles reads "-26", not "26-", and `DxBarcode`'s and `DxEan13`'s line of text shows
  the encoded value in order (DX-18).** Each took the page's direction, so bidi reordered it: a
  barcode for "123-ABC" was labelled "ABC-123". These texts keep `direction: ltr`, as a bar's value
  already did (DX-6); each is anchored "middle", so nothing moves, and an export copies it.
- **Every chart, map and tile part that carries a name has a role that allows one.** A role-less
  SVG shape, `div` or `span` may not carry `aria-label` (axe `aria-prohibited-attr`): WebKit fails
  it, Chromium only reports it as "incomplete", so CI's WebKit job failed `/maps` and `/dashboard`.
  The keyboard-selected marks of `DxPieChart`, `DxScatterChart`, `DxBubbleChart`, `DxFunnelChart`,
  `DxWaterfallChart`, `DxCandlestickChart`, `DxHeatmap`, `DxStackedBarChart`, `DxRadarChart` and
  `DxBulletChart` are `role="button"`, as `DxBarChart`'s were. The tabbable nodes, arcs and lines of
  `DxSankeyChart`, `DxChordDiagram` and `DxParallelCoordinates` are buttons in an `application` svg,
  as `DxSunburst`'s are, and a parallel line now selects on Enter or Space too. `DxMap`'s regions
  and points and `DxTileMap`'s tiles are `role="img"`, since a button's name would have to hold the
  tile's visible state code. `DxTileLayout`'s tile header is a `group`; `DxChat`'s typing dots,
  `DxScheduler`'s active time slot and `DxSplitButton`'s caret are `img`. `AriaNamingTests` renders
  every chart, map, gauge and tile component and fails on a name where its role allows none.
- **Buttons whose visible text was missing from their accessible name now include it (WCAG 2.5.3,
  Label in Name).** A speech-input user says what they see, and it did not match. `DxWordEditor`'s
  and `DxSpreadsheetViewer`'s toolbar buttons drop their `aria-label`, so the name is the visible
  text ("Delete row") and the longer wording stays as the `title`. `DxRichTextEditor`'s x², x₂ and
  1. buttons end their label with the glyph ("Superscript x²"). A `DxScheduler` event's label
  starts with what the event shows ("Confirmed, 11:00 AM Design review, …"). A day cell of
  `DxCalendar`, `DxDatePicker` or `DxScheduler`'s month view no longer pads the day in its name
  ("Monday, 01 June 2026" under the invariant culture, which a server with no locale prerenders
  in) while it shows "1". **Breaking for tests that select these buttons by their old
  `aria-label`:** select by `title` instead.

- **The rich-text toolbar's Bold, Italic, Underline and Strikethrough now say whether they are
  on (`aria-pressed`, WCAG 4.1.2).** They were toggles that exposed only a name. The state follows
  the selection: `DxWordEditor`'s model-driven core reads it from the `WordDocument` by the rule
  its toggle applies, and the execCommand path reads the browser's `queryCommandState`.
  `DxRichTextEditor` gained a `FormatState` parameter for a model-driven host to answer from its
  own model. **Breaking for custom bridges:** `IRichTextInterop` gained `GetFormatStateAsync` and
  `SubscribeSelectionAsync`.

- **A zoomable chart's drag could leave a full-page overlay stuck, or do nothing, on a slow
  machine.** `DxLineChart`, `DxAreaChart`, `DxScatterChart` and `DxBubbleChart` measured the chart
  (a JS interop round trip) before starting a drag, and only then raised the overlay that tracks
  it. A drag finished during that wait was lost, and a release during it left the overlay up after
  the gesture, invisibly blocking clicks on the whole page until the pointer left the window. Found
  by the LAN CI's WebKit job on a 2009 Xeon; reproduced on a fast machine by holding the browser to
  half a CPU (6 failures in 16 runs, none after). The overlay now goes up at pointer-down, moves
  and a release during the measurement are recorded and applied once it lands, and the chart
  itself handles them too, for the moment before the overlay is in the DOM (or Server rendering's
  round trip). Two bUnit tests hold a measurement open across a whole drag. The zoomable line
  chart also carries `data-dx-interactive` once it is live, which the E2E chart tests now wait for
  instead of assuming a measured box meant hydration.
- **Tab and Shift+Tab leave an interactive chart or `DxCalendar` again (WCAG 2.1.2, DX-7).** Their
  `@onkeydown:preventDefault` cancelled every key, Tab included, so keyboard focus could not leave
  them. The thirteen charts and the calendar grid now carry `data-dx-nav-keys`, and the library's
  JS initializer (`BlazorDX.Components.lib.module.js`, loaded by Blazor with no `<script>` tag)
  cancels only the arrows, Home, End, Page Up/Down, Enter and Space on them, so the page does not
  scroll while they move.
- **Tab and Shift+Tab leave `DxTabs`, `DxListbox`, `DxSelect`, `DxMenu`, `DxContextMenu` and
  `DxDatePicker` (WCAG 2.1.2, DX-16).** The same blanket `@onkeydown:preventDefault` trapped focus in
  them (and in `DxSplitButton`, `DxTransferList` and `DxDateRangePicker`, built on them). The element
  that holds focus (a tab, an option, a menu item, a trigger, the date grid) now carries
  `data-dx-nav-keys`, so the page still does not scroll and Enter does not click a menu item twice.
  As the WAI-ARIA patterns say, Tab closes an open listbox or menu and focus moves on; the context
  menu now closes on Tab as `DxMenu` does. Tab past the date grid, or Shift+Tab back past the month
  buttons, closes the calendar. `DxListbox`'s scrolling list box takes `tabindex="-1"`, since Firefox
  makes any scroller a Tab stop and Shift+Tab from an option stopped on it.
- **Tab and Shift+Tab leave `DxScheduler` and `DxSpreadsheetViewer`, and Space on a chart mark no
  longer scrolls the page (WCAG 2.1.2, DX-16).** The scheduler's Week/Month/Day switch, its time and
  month grids and the spreadsheet's sheet tabs cancelled every key, Tab included. They carry DX-7's
  `data-dx-nav-keys` now; the spreadsheet's cell editor does not, so it still takes every key, and
  a letter typed on a cell to start editing it is no longer entered twice under WebAssembly ("aa"). An
  event button inside the scheduler's grid now opens on Enter or Space, and its keys no longer reach
  the grid, where an arrow moved the active cell out of sight. A key other than an arrow, Home, End
  or Page Up/Down no longer starts the grid's active cell, and an arrow on the view switch moves
  focus to the tab it selects. The focusable marks of `DxSunburst`, `DxTreemap`,
  `DxSankeyChart`, `DxChordDiagram`, `DxNetworkGraph` and `DxParallelCoordinates` select on Space
  without scrolling. `DxWordCloud` with `OnWordSelected` makes each word a button that Enter or
  Space selects, in an `application` svg (it was clickable text in an `img`); `/charts` shows it.
  `DxLinearGauge` without `AriaLabel` and `DxRadialGauge` without `Label` are named "Linear gauge"
  and "Radial gauge" (localized) instead of rendering an unnamed meter.
- **A chart's active mark stays on a mark it draws (DX-20).** After new data or a hidden series took
  the active mark away, the line, area, combo, histogram and box plot charts' `aria-activedescendant`
  named a mark no longer drawn (axe's critical `aria-valid-attr-value`), focus showed no tooltip, and
  Left and Up stepped through indexes past the end; the active mark now moves to the last mark drawn,
  as the bar chart's does, and `ChartSelectionPrimitive.MoveActive` starts from the last mark.
- **The demo site builds its sitemap from its own routes and data, a missing page answers 404, and
  HEAD works (DX-27).** `/sitemap.xml` was a static file of 52 URLs, all dated June 2026. The app now
  builds it from the route table, the component catalog, the docs guides and the sample records and
  employees (275 URLs at this commit, with no `lastmod`, since no page has a date that would be true).
  Insights stays out until it has a post, and its pages are `noindex` for exactly as long: the
  sitemap and the 4 list pages read `InsightsCatalog.IsEmpty`, and a post page is `noindex` only
  when its slug names no entry, so the first post makes them listed and indexable together
  (`DemoIndexingTests`). The sitemap, the docs sidebar and the guide page read the 3 guides from
  `DocsGuide.Guides`. The record type views such as `/app/records/incident` stay
  out too, as filters of `/app/records`, and are `noindex`. An unknown slug or id on `/docs/{slug}`,
  `/docs/guide/{slug}`, `/app/record/{id}`, `/insights/blog/{slug}`, `/insights/whitepapers/{slug}`
  or `/hr/employee/{id}` answered 200 with the page's own "not found" text, and an unknown view on
  `/app/records/{view}` answered 200 with the full list of all records. Each now answers 404 with
  the not-found page (`NavigationManager.NotFound()`). A record created in the browser still opens,
  because Blazor's enhanced navigation gets that page with a 200. HEAD on a page answered 405 and now
  answers as GET does, with no body. The app sends HSTS (Cloudflare does not), now for a year with
  `includeSubDomains` instead of 30 days. The axe sweep now also visits /privacy and the 5 PeopleHub
  pages, so `SitemapE2ETests` checks that the sitemap lists the swept pages, the docs pages and the
  sample records and nothing else, with no list of exceptions. A page a listed page links to is
  listed too, or it is `noindex`, not a 200 or not HTML.
- **Demo page copy says what the code does (DX-33).** /kanban and /app/changes say dragging uses the
  browser's HTML5 drag events through Blazor with no custom JavaScript (they said "no JavaScript");
  /controls names which inputs wrap a native checkbox and which use roving tabindex; /barcodes names
  the published examples the unit tests check and says the Code 128 decoder reads the encoder's own
  table (it said every symbol round-trips through an independent decoder); /word lists what
  `DocxReader` still skips (it listed images, links, nested lists and run colour, which it now
  reads); /audit says axe runs on the component demo pages (it said every route); the /word and
  /word-edit sample documents no longer claim two passed accessibility audits, and say the /word
  document is built in C# (it said parsed) and /word-edit writes each edit out as .docx bytes (it
  said saved to a file); /forms says its tool definition is in the `input_schema` shape Anthropic's
  Messages API reads and that `McpToolServer` serves the model over MCP (it offered the definition to
  MCP hosts, which read `inputSchema`). `DxDocumentViewer`'s
  and `DxHtmxDocumentViewer`'s PDF fallback reads "Some browsers cannot show a PDF inline." before
  the download link, in English, German and French, instead of asking a question. Prose on the other
  demo pages drops its em dashes and "not just" contrasts. The sample text on /layout, /markdown and
  /docviewer no longer calls BlazorDX secure-by-default or AOT-safe or says "Zero reflection"; it says
  the library's own code uses no reflection, and `SiteClaimsTests` fails if a demo page makes one of
  those 3 claims again. /charts says its line chart is downsampled to 400 points (it said "a few
  hundred"), and the card summaries on / and /docs count in digits ("6 variants", "2 resizable
  panes"). In the API reference, `DxKanban` says its drag uses native HTML5 drag events and no custom
  JavaScript (it said "no JS"); `DocxReader`, `DocxWriter` and `WordList` list the images, links,
  nested lists and run formatting they handle (they said all of these were skipped);
  `DxSpreadsheetViewer` no longer says its editing uses no JS interop, nor `DxRadarChart` that it
  uses no JS or DI; and `DxEditorialFooter`'s default card no longer says "zero runtime reflection". The NuGet
  package description and SECURITY.md drop "secure-by-default" and "zero runtime reflection", and
  docs/COMPONENTS.md no longer links the editorial components to an article that does not exist.

### Known limitations

- **A default build does not start in WebKit on a CPU without AVX.** WebKit's JavaScriptCore
  turns WebAssembly SIMD off on such CPUs, and the .NET 10 WebAssembly runtime is built with SIMD
  by default, so it stops with "This browser/engine doesn't support WASM SIMD" before any component
  renders. Chromium and Firefox run the same build on the same machine. Found by the LAN CI's
  WebKit job on a 2009 Xeon (L5520). An app that must reach WebKit on such hardware can build its
  client with `-p:WasmEnableSIMD=false -p:BlazorWebAssemblyJiterpreter=false` (the jiterpreter's
  generated modules fail there too), trading speed for reach; that CI job tests exactly that
  build, and the GitHub WebKit job tests the default one. Server-side code is unaffected: the
  build, every unit suite, the demo server and the AOT publish all pass on that CPU.

## [0.6.1] — 2026-09-08

### Added

- **`ChartPoint`/`BulletPoint` gained a `Tag` field for drill-down to your own data.** Every field
  on `ChartPoint` before this was for the chart to draw with; nothing carried a reference back to
  the caller's own domain object, so a selection handler had to re-correlate `Category`/`X`/`Y`
  back to its source (e.g. `orders.First(o => o.Quarter == args.Point.Category)`) to drill down
  further. `Tag` is `object?`, defaults to `null`, and no chart reads or draws it — it's returned
  unchanged in `ChartPointEventArgs`/`BulletPointEventArgs`. Purely additive: every existing call
  site, positional or named, keeps working unchanged. `[ChartRow]`'s generated `ToChartPoints()`
  also now sets `Tag` to the original row automatically, so a chart bound via `[ChartRow]` gets
  the real domain object back with no extra attribute. See the updated `[ChartRow]` demo on
  [`/charts`](samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Charts.razor).
- **`DxTreeGrid` gained full row navigation, closing a keyboard-parity gap with `DxTreeView`.**
  Previously its only keyboard behavior was ArrowLeft/ArrowRight expand/collapse on whichever row
  happened to have native Tab focus — no Up/Down row traversal, no Home/End, and every row was
  its own Tab stop despite advertising `role="treegrid"`. It now follows the same WAI-ARIA pattern
  `DxDataGrid`/`DxTreeView` already use: a single roving tab stop on the grid container,
  `aria-activedescendant` addressing the active row (so navigation still works when that row is
  scrolled out of the rendered window), ArrowUp/ArrowDown across the full flattened tree,
  ArrowRight expands-or-descends-to-first-child, ArrowLeft collapses-or-moves-to-parent, and
  Home/End jump to the first/last row. Clicking a row also makes it the active row. **Behavior
  change:** rows are no longer independently Tab-reachable — Tab now enters the grid once, and
  arrow keys move within it, matching `DxTreeView`'s model instead of a flat list of Tab stops.

### Fixed

- **0.5.0 and 0.6.0 could not be installed by any consumer on a stable .NET SDK.** `f984197`
  bumped `Microsoft.CodeAnalysis.CSharp` 4.8.0 → 5.9.0 as a Dependabot semver-major. An analyzer
  runs only on a compiler at least as new as the one it references, so that pin is a
  **compatibility floor**, not a dependency to keep current — raising it raised the minimum SDK
  for everyone consuming BlazorDX. Worse, 5.9.0 is built from `branch="release/insiders"` and its
  sibling was pinned to a prerelease string, while this repo's `global.json` sets
  `allowPrerelease: false`: it demanded a prerelease compiler and refused prerelease SDKs, so no
  stable SDK could satisfy it, and this repo would not build either (7 × CS9057).

  **Nothing used the newer APIs.** Reverted to 4.8.0: solution builds clean, 1,362 tests pass,
  `BlazorDX.Analyzers.Tests` 12/12.

  **The failure was disguised for consumers, and a setting is why.** This repo sets
  `TreatWarningsAsErrors`, so CS9057 stops its build and names the cause. A consumer without it
  gets CS9057 as a *warning* — the generator is silently skipped and the build fails with
  `CS0246` on missing generated types, pointing at their own files. That is how it was found:
  HolosThought moving 0.4.4 → 0.6.0 saw three `CS0246`s and no obvious cause. The producer's
  stricter setting is exactly why the producer never saw what it had shipped.

  `.github/dependabot.yml` now ignores both Roslyn packages, so the next major does not repeat it.

- **The manual screen-reader testing matrix was missing NVDA + Firefox.** Added alongside the
  existing NVDA + Chrome/Edge pairing — this library leans on `aria-live` regions in several
  places (`DxToastHost`, grid/scheduler announcements), and NVDA's live-region behavior has
  documented differences between Firefox and Chromium that a Chromium-only pass would miss.
  (#70)
- **`DxSkeleton` had no accessible busy signal when used standalone.** It renders
  `aria-hidden="true"` on its shimmer, which is correct — the bars are decorative — but that also
  means an `aria-busy`/`aria-live` attribute on the same element would never be conveyed, since
  the hidden subtree drops it regardless. Every real usage of the component (as opposed to
  `DxDataGrid`'s own internally-built loading row, which already sets `aria-busy` correctly) had
  no busy signal anywhere. Added an opt-in `Announce` parameter — one per loading region, not one
  per skeleton — that renders a visually-hidden `role="status"` text node alongside the shimmer,
  following the same `DxStrings`/localized-default pattern `DxSpinner` already uses. (#69)
- **`DxFileManager`'s keyboard move path stranded focus once a move was armed.** The folder tree
  renders before the contents pane in the DOM, so Tab from a row's "Move" button could never
  reach it — only Shift+Tab all the way back past every row, the toolbar, and the breadcrumb
  could. A keyboard-only user heard "choose a destination folder" with no forward path to one.
  Arming a move now sends focus straight to the top of the folder tree. (#73)
- **`DxHotkeys` could hijack a keystroke you were typing.** The global shortcut listener matched
  purely on key/modifiers, with no check of what actually had focus — so a bound combo (a plain
  letter is a common command-palette convention) ate that character everywhere a text input,
  textarea, or contenteditable region had focus, including a `DxDataGrid` cell editor, a
  `DxComboBox`/`DxCommandPalette` filter, or a `DxChat` message box. Added the same text-entry
  exemption `grid-dom.ts`'s own arrow-key suppression already uses. (#76)
- **Escape closed every open overlay at once instead of just the topmost one.** `DxDialog`,
  `DxSheet`, `DxCommandPalette`, and `DxContextMenu` each registered their own independent
  `document`-level Escape listener with no concept of stacking, so a context menu (or combobox
  dropdown, or command palette) opened from inside a dialog closed *both* on a single Escape
  press. Replaced the per-overlay listeners with one shared listener that dispatches Escape to
  only the topmost still-open overlay. (#77)
- **`DxCarousel` stole arrow keys from interactive slide content.** Its keydown listener lived on
  the carousel root, an ancestor of every slide's content — so a slide holding its own
  arrow-key-driven control (a chart with point selection, a grid, a tree) had its keystrokes
  bubble up and *also* advance the carousel, moving the slide out from under whatever the user
  was actually navigating. Moved the listener onto the previous/next buttons only, the same
  sibling-not-ancestor shape `DxTabs`' tablist and `DxSplitter`'s divider already use. (#78)
- **`DxDataGrid` lost keyboard focus after exiting cell-edit mode.** Committing (Enter) or
  cancelling (Escape) an edit unmounts the editor `<input>`, taking real DOM focus with it — the
  browser drops it to `<body>`, and the grid container never reclaimed it. Arrow-key cell
  navigation, which depends on the container itself holding focus, was dead until the user clicked
  or Tabbed back in. Added `IGridDomInterop.FocusElementAsync` (focuses an element directly, unlike
  the existing `FocusFirstAsync`, which would have landed on a header button instead of the grid
  body) and call it after both Commit and Cancel, when `KeyboardNavigation` is on.

## [0.6.0] — 2026-09-05

### Added

- **Localization and RTL, across the whole library.** The roadmap's largest remaining item before
  1.0, delivered in batches and recorded in
  [ADR 0021](docs/adr/0021-optional-localization-and-rollout-guardrails.md). Every user-facing
  string in **83 components** plus five further packages is now externalized, and **25 stylesheets**
  were converted from physical to logical properties, so RTL is a direction change rather than a
  mirrored rewrite.
  - **Localization is optional, with an English fallback.** `DxStrings<T>` resolves
    `IStringLocalizer<T>` lazily through `IServiceProvider` and falls back to the English text
    passed at the call site — also when a key has no resource entry (`ResourceNotFound`), which is
    what stops a broken lookup rendering a raw key in the UI. Consumers who never call
    `AddLocalization()` are unaffected; a hard `[Inject]` would have made registration mandatory for
    the entire library, documented nowhere.
  - **English lives at the call site as well as in `.resx`.** That duplication is inherent to having
    a code-level fallback at all, and it buys a reviewer seeing what a string says without opening a
    resource file.
  - **DX1003** bans hardcoded user-facing strings in `AddContent`, user-facing attributes
    (`aria-label`, `title`, `placeholder`, …) and defaulted `[Parameter]` strings. Its rollout
    ratchet is retired: it now fires on every non-test assembly.
  - **RTL is guarded statically.** A test scans shipped CSS for physical directional properties;
    files opt in with a `/* rtl-clean */` header and justify exceptions inline with
    `/* rtl-exempt: <reason> */` — as `DxSheet`'s deliberately physical `Side="left"/"right"` API
    does.
- **French and German translations**, with mechanical parity tests. `TranslationCompletenessTests`
  infers the shipped cultures from the files themselves and checks key parity, placeholder parity
  (including format specifiers like `:N0`), and edge whitespace. Each language additionally gets a
  rendering test, because `.resx` parity would still pass if the satellite assemblies were never
  built or never found — every string would simply render in English.
- **`GridAiTool<TRow>`: a grid's data source as a read-only AI tool.** An assistant can filter, sort
  and page the same `IGridDataSource<TRow>` the grid binds to. Schema, filters and output all come
  from the generated `IGridRowAccessor<TRow>`, so the tool reaches exactly the `[GridColumn]`
  properties and nothing else — narrowing what an assistant may read is the same edit as narrowing
  what the grid shows. Columns are a JSON-Schema `enum` (a model cannot invent one), `take` is
  clamped rather than rejected, and the reply always carries the unclamped `totalCount` so a page is
  never mistaken for the whole answer.
- **MCP over HTTP, with sessions and server-initiated streaming.** `McpHttpHost` adds `POST`
  (request/response), `GET` (a Server-Sent Events stream carrying server-initiated messages) and
  `DELETE` (end a session). Session ids come from `RandomNumberGenerator` rather than `Guid` — the
  id is the only thing separating one caller's session from another's, so it is a credential.
  Outbound queues are bounded and report what they drop; expiry runs off an injected `TimeProvider`.
  It speaks in strings and status codes rather than `HttpContext`, because `BlazorDX.Primitives` is
  browser-WASM safe and cannot take an ASP.NET Core framework dependency — a host writes ~30 lines
  to move bytes across, and the transport rules become unit-testable without a web server.
- **MCP resources and prompts.** `resources/list`, `resources/read`, `prompts/list` and
  `prompts/get`, each advertised in `initialize` only when something is actually registered.
  `FormAiPrompt<TModel>` makes one `[DxFormModel]` a third surface: a user-invoked template that
  states the task, lists the fields with the constraints read off the descriptor, and names the tool
  that submits. `IAiContentAuthorizer` gates resources and prompts, answering a disallowed item
  exactly as a non-existent one so the surface never reveals that a privileged resource exists.
  Sensitive fields are omitted from prompts exactly as they are from tool schemas. Sampling and
  roots are **declined, not deferred** — both are client responsibilities, and a component library
  has no business initiating model calls on its host's account.
- **`DxLineChart`/`DxAreaChart`: zoom/pan, opt in via `Zoomable`.** The roadmap's one remaining
  "Chart interactivity" item — point selection, hover, and legend toggling had already shipped
  for the discrete-mark charts, but `ChartSelectionPrimitive`'s own doc comment had always
  excluded line/area precisely because they're "better served by a future zoom/pan interaction."
  This is that interaction. Wheel to zoom (center-anchored), drag to pan, or use the keyboard
  (arrows pan, `+`/`-`/Ctrl+ArrowUp/Down zoom, Home/`0` reset) — a reset button appears in the
  chart's caption only while zoomed, and double-click also resets. Full design record in
  [ADR 0017](docs/adr/0017-chart-zoom-pan-strategy.md); the short version:
  - Both charts already set `preserveAspectRatio="none"` and `vector-effect="non-scaling-stroke"`
    on their SVG — unused before this, but exactly what a **viewBox crop** needs. Zoom crops the
    `viewBox`'s X extent to the visible domain window; the existing point-projection math
    (`BuildPoints()`/`BuildPaths()`) is completely unchanged, still computed against the full
    data domain. At full zoom-out the dynamic `viewBox` reduces exactly to the original static
    string.
  - Zoom never re-runs LTTB downsampling for the zoomed range — it re-projects the
    already-downsampled point set. Zooming in past the initial downsample resolution reveals no
    new real data points; re-downsampling mid-gesture would mean an async Rust/wasm round-trip
    with real debounce/race surface this codebase has no precedent for.
  - X-axis only — Y always covers the full dataset's range, matching how time-series zoom
    conventionally works and avoiding `DxAreaChart`'s baseline-closing math needing a filtered Y
    range.
  - Wheel-zoom is center-anchored, not cursor-anchored: cursor-anchoring would need an async JS
    interop call (the SVG's real rendered width — `dx-chart.css` makes it `width: 100%`, so the
    `Width` parameter doesn't reflect the actual on-screen size) on **every wheel tick**, which
    would be the first hot, continuous-input path in this codebase to do an async round-trip per
    event. Drag-pan does need that same width measurement (there's no way around it for a
    correct pan speed), but only once per gesture, at `onpointerdown` — cached and reused
    synchronously for the rest of the drag. A new `IChartZoomInterop`/`ChartZoomInterop`/
    `NullChartZoomInterop` pair carries just that one capability; if the measurement comes back 0
    (server/prerender, or the element isn't in the DOM yet), the pan gesture simply doesn't start
    for that attempt.
  - `Zoomable` defaults to `false` — the existing chart-family convention gates interactivity on
    "has the host wired a callback," which zoom/pan has no equivalent of (it's self-contained
    view state, not something a host necessarily reacts to). Defaulting it on would have silently
    hijacked the page's mouse-wheel scroll gesture on every existing line/area chart.
  - New Tier-1 primitive `ChartZoomPrimitive` (`src/BlazorDX.Primitives/Charts/`) mirrors
    `ChartSelectionPrimitive`'s shape: pure C# state, geometry-agnostic (real X units for the
    line chart, point-index units for the area chart, which lays out by index).
  - `DxGraph`'s `Line`/`Area` kinds needed explicit new `Zoomable`/`OnZoomChanged` plumbing —
    parameters forward via individually-named calls per kind there, not generically.

- **`DxScatterChart`/`DxBubbleChart`: rectangular (both-axes) zoom/pan.** Closes the "Chart
  interactivity" roadmap item's remaining "other continuous-domain chart kinds" line. Unlike
  `DxLineChart`/`DxAreaChart` (X-only — Y always covers the full dataset), scatter/bubble are
  genuinely two-continuous-axis charts, so this crops the viewBox on both axes. Full design record
  in [ADR 0020](docs/adr/0020-scatter-bubble-2d-zoom-strategy.md); the short version:
  - Wheel zooms both axes uniformly (center-anchored, same factor per axis); dragging draws a
    brush rectangle and zooms into it on release (the standard convention for an unordered XY
    point cloud, versus Line/Area's ordered-series plain-drag-to-pan); Shift+drag pans instead,
    since drag itself is taken by brush-zoom; double-click resets.
  - Keyboard forks on whether point selection is wired: `ChartSelectionPrimitive.MoveActive` is
    modifier-blind and already owns plain arrows/Home/End, so when a chart is both zoomable and
    interactive, plain arrows keep navigating points exactly as before and zoom/pan requires a
    modifier (Shift+Arrow pans, Ctrl+Arrow/+/-/Home zooms/resets) — the one deliberate deviation
    from the Line/Area keyboard scheme, and the highest-value new test coverage this pass adds.
  - New Tier-1 `ChartRectZoomPrimitive` composes two existing `ChartZoomPrimitive` instances (one
    per axis) rather than introducing new zoom math; `ChartZoomPrimitive` itself gains one
    additive method, `SetVisible`, for jumping directly to an arbitrary window (what brush-zoom
    needs that none of `ZoomAt`/`PanBy`/`Reset` provide).
  - Both charts gain explicit `width`/`height`/`preserveAspectRatio="none"` SVG attributes
    (previously viewBox-only) — this pins the intrinsic aspect ratio so a two-axis-cropped
    viewBox never jitters, and means the rendered height is always derivable from the one
    existing width measurement, so no interop height measurement was needed.
  - One new interop method, `IChartZoomInterop.MeasureOffsetAsync` (the element's viewport
    offset) — brush-zoom, unlike pan, must convert an absolute drag rectangle into data-space,
    not just a pixel delta. Called once per gesture, never per pointermove.
  - Bubble radius stays computed from the full, unfiltered point list always — zoom affects only
    which bubbles are visible and where their centers land, never their size.

- **Forms: conditional fields, via `[DxField(DependsOn = ...)]`.** The roadmap's "Forms depth"
  item — a field can now gate on another field's live value, e.g. an escalation-notes field that
  only applies (and is only required) when a priority field is `High`. Scoped deliberately to
  conditional fields only: array and nested-object fields both need a real redesign of
  `IFormModel<TModel>`'s scalar-only `GetString`/`SetString` contract, which this pass didn't
  touch. Full design record in [ADR 0018](docs/adr/0018-conditional-form-fields.md); the short
  version:
  - Attribute-driven and generator-compiled, not a runtime delegate or an expression string —
    the same shape `Required`/`Min`/`Max`/`Pattern` already use, and the only shape consistent
    with ADR 0002's zero-reflection identity. A single hand-written evaluator,
    `FormFieldActivity.IsActive`, is called by `DxForm`'s renderer, `DxFormField`, the generated
    `Validate`, and `FormTool.ApplyArguments` alike — one implementation of "is this field
    currently active," not one per consumer.
  - One condition governs visibility *and* requiredness together (an inactive field is hidden,
    and its constraints don't apply) — a decoupled always-visible-but-conditionally-required
    model was considered and deliberately deferred, not overlooked.
  - Flat, single-field dependencies only, enforced at **compile time**: four new source-generator
    diagnostics, `DX2001`–`DX2004` (this repo's first — no existing generator reported any until
    now, a deliberately separate ID range from `BlazorDX.Analyzers`' `DX10xx` block), catch a
    `DependsOn` that doesn't name a real field, names a `Sensitive`/`[AiHidden]` field (an AI
    could never legally satisfy a condition on a field it's never told exists), chains to another
    conditional field, or references itself — each a compile error, not a silent gap.
  - The AI/MCP tool path is kept in sync, not deferred, per this project's "one model, two faces"
    identity. `FormTool.BuildInputSchema` emits a conditionally-required field via JSON Schema's
    `allOf`/`if`/`then` (draft-07+) — since the schema declares no `$schema` draft today, adding
    it is not a version bump, and any consumer that only reads `properties`/`required` (today's
    whole shape) just ignores the new keyword, a graceful degrade for hosts that don't evaluate
    conditionals. A plain-English clause is also appended to the field's `description` regardless
    of required/optional, since many function-calling hosts (OpenAI/Anthropic) don't guarantee
    they evaluate `allOf`/`if`/`then` at all — `description` is the more reliable signal in
    practice. `FormTool.ApplyArguments` is the actual enforcement boundary, independent of what
    the schema says: it now applies in two passes (every unconditional field first, then each
    conditional field re-checked against the *now-updated* target), silently skipping a
    conditionally-inactive field — the AI supplying a value for it in the same call has that
    value ignored, the same posture the existing `Sensitive` gate already uses.
  - Testing note: this repo has no Roslyn `CSharpGeneratorDriver`-based generator-test harness
    (existing "generator tests" compile a real annotated fixture in the same test project and
    inspect the output at runtime — they can't assert on a diagnostic that would fail that same
    project's build). Rather than build new Roslyn test infrastructure for this pass, DX2001–2004
    were verified once manually (a deliberately-bad model failing to compile with the expected
    message) rather than covered by an automated test — a scoped, stated limitation.

- **Forms: array and nested-object fields, via `List<T>` and `[DxFormModel]`-typed properties.**
  Closes out the "Forms depth" roadmap item in full — array and nested-object fields were
  deliberately deferred out of ADR 0018 because both need a real redesign of
  `IFormModel<TModel>`'s scalar-only `GetString`/`SetString` contract. Both landed together, one
  pass, not phased. Full design record in
  [ADR 0019](docs/adr/0019-array-and-nested-form-fields.md); the short version:
  - The redesign is additive: `IFormModel<TModel>` now extends a new non-generic
    `IFormModelUntyped` (get/set over `object` instead of `TModel`, plus nested/array accessors
    with default no-op bodies) rather than breaking its existing typed members. A scalar-only
    model's generated output is unaffected byte-for-byte outside two new thin `object`-overload
    wrapper methods every model now carries. `IFormModelUntyped` is the one genuinely new idea —
    it's what lets `DxForm`'s nested rendering and `FormTool`'s schema/argument-application
    recurse into a nested type's own independently-generated descriptor without being generic
    over that type; the generated code stays fully typed internally and only boxes at the
    interface boundary (an ordinary upcast, not reflection).
  - **No new attributes.** A `[DxField]` property whose own type carries `[DxFormModel]` becomes
    an Object field; one typed exactly `List<T>` (not `T[]`/`IList<T>`/etc. — the narrow shape
    supports "replace the whole collection," this pass's chosen mutation semantic) becomes an
    Array field, `T` either `[DxFormModel]`-tagged (array-of-nested) or a recognized scalar
    (array-of-scalar).
  - The generator's cross-type reference (`Outer`'s emitted code referencing `Address`'s own
    generated `AddressFormModel`) works without any pipeline-ordering dependency between the two
    types' independent generator invocations: `Outer`'s analysis reads `Address`'s declared-type
    symbol from the original syntax tree (unaffected by generation order) and emits a reference on
    faith in the generator's own deterministic naming convention; the C# compiler's final emit
    pass — which runs only after every generator invocation has contributed its output — is what
    actually resolves it.
  - Five new generator diagnostics, `DX2005`/`DX2007`–`DX2009` (per-type, alongside the existing
    DX2001–2004) plus `DX2006` (a new whole-compilation pass, since cycle detection is the one
    check that can't be answered from a single type's own field list): an array field's `List<T>`
    element must be `[DxFormModel]`-tagged or a recognized scalar (else some other collection
    shape, `T[]`/`IList<T>`/etc., is also caught here); a nesting/array reference cycle between
    `[DxFormModel]` types is a compile error (`FormTool`'s schema builder recurses over the
    field-kind graph unconditionally, so an uncaught cycle would recurse forever regardless of
    data); `DependsOn` can no longer cross a nested/array field boundary in either direction
    (`FormFieldActivity`'s evaluator has no dotted-path traversal, and this pass doesn't add one);
    and a referenced nested/array-element type must have at least one discovered field and an
    accessible public parameterless constructor (needed to materialize `new T()` for a null
    Object field or a new Array row — never reflection).
  - Rendering needed a new split, not just composition of existing pieces: `DxForm<TModel>` is
    now a thin typed wrapper around a new internal, **non-generic** `DxFormBody` (works over
    `IFormModelUntyped`/`object` — the actual field-rendering/validation engine). An Object field
    opens `DxFormBody` directly for its nested instance, inside the existing `DxFormSection`. Two
    real problems drove this, both caught during implementation, not by CI: first, the initial
    approach opened a nested `DxForm<TNested>` via `Type.MakeGenericType` — which CI's
    warnings-as-errors build rejected outright (`Type.MakeGenericType` is incompatible with
    Native AOT, and this repo publishes and smoke-tests an AOT build). Second, that same nested
    `DxForm` was rendering its own `<form>` element — invalid HTML nested inside the outer
    `<form>`. `DxFormBody` fixes both at once: it's a compile-time-known, non-generic type (so
    opening one is an ordinary component instantiation, never `MakeGenericType`), and it renders
    no wrapping element at all, so a nested `<form>` is structurally impossible, not just
    avoided. A currently-null nested property is materialized and attached before its sub-form
    renders, so there's no write-back step — the sub-form edits the real instance by reference
    identity. The outer form's own submit/`Refresh()` propagates into nested sub-forms by calling
    `.Refresh()` directly on captured `DxFormBody` references — no marker interface needed, since
    the concrete type is the same non-generic `DxFormBody` everywhere.
  - Array fields get a new Tier-1 primitive, `CollectionEditPrimitive<T>` (generic add/remove on
    top of the existing `ListReorder.Move<T>`/`RovingTabIndex` — reorder/drag/keyboard already
    proven by `SortablePrimitive`, which stays untouched rather than being force-generalized) and
    a new Tier-2 `DxFieldList<TItem>`, whose row chrome mirrors `DxSortableList`'s and whose
    remove button matches `DxChip`'s dismiss convention. Array-of-nested rows are the Object
    field's own rendering path, repeated per element — no third mechanism.
  - `FormTool.BuildInputSchema` recurses for `"object"`/`"array"` JSON-Schema types (with a
    defensive max-depth guard, since DX2006 already guarantees the real graph is acyclic).
    `ApplyArguments` gains a third pass, order-independent from the existing two (DX2007
    guarantees Object/Array fields never participate in `DependsOn`): Object fields
    materialize-then-recurse; Array fields **replace the whole collection on every call** — the
    simplest correct semantic, since a JSON payload carries no natural per-element identity to
    merge against.
  - **Stated v1 scope cuts:** array-of-scalar elements get no per-item constraint validation
    (only the list-level `Required` check); `List<T>` only, no `[DxField(Nested = true)]` escape
    hatch for a different collection shape; DX2006 is verified manually, the same documented
    testability gap ADR 0018 already accepted for DX2001–2004.

### Changed

- **`DxStrings` is shared source rather than a thirteenth package.** It is `<Compile Include>`-linked
  from `src/Shared` into `BlazorDX.Components`, `.Primitives`, `.Documents`, `.Htmx`,
  `.Integrations.PowerBI` and `.Integrations.Reporting`. A published package was rejected because
  `BlazorDX.Integrations.PowerBI` deliberately references no BlazorDX project, and the type is
  `internal` in any case.
- **The MCP server negotiates its protocol revision** instead of answering a hard-coded one, and now
  speaks `2025-03-26` (the revision defining the HTTP + SSE transport) as well as `2024-11-05`. An
  unknown client revision is answered with the newest we speak rather than an error.
- **`tools.listChanged` is opt-in** (`NotifiesToolListChanged`, default off). Advertising it without
  delivering leaves a client waiting for a notice that never comes while it works from a stale tool
  list, with nothing anywhere to explain why.

### Fixed

- **The accessibility sweep covered 22 of 59 showcase routes; it now covers 58.** Extending it
  surfaced **26 axe violations, 25 of which are now fixed** — most were library defects that had
  shipped to consumers, not demo-page mistakes. The remaining one, a `:root` contrast violation on
  `/imageeditor`, is excluded with its reason recorded in the test rather than silently skipped.
- **Playwright leaked a browser context per page.** Every `NewPageAsync` created a context that was
  never released; at 58 routes this exhausted memory and got the WebKit runner killed — twice
  misdiagnosed as infrastructure flake before the leak was found.
- **A JSON-RPC batch took the MCP transport down.** A batch is a valid JSON array, and
  `TryGetProperty` on a non-object throws `InvalidOperationException` rather than `JsonException`,
  so it escaped the parse-error handler entirely. Batching left the protocol in `2025-06-18`; it is
  now refused as an Invalid Request.
- **Wrongly typed AI tool arguments threw instead of answering.** `GetString()` and `TryGetInt32()`
  both throw on a mismatched JSON value kind, so `{"column": 3}` or `{"take": "5"}` — both things
  models actually send — surfaced at the transport as a dead call rather than as an error the model
  could read and retry from.
- **`DxScheduler` formatted every user-visible date with `InvariantCulture`** and hardcoded its
  weekday abbreviations — a latent bug independent of localization, found while auditing its
  strings, and one its strings could not be localized around.

  Two similar cases found in the same audit are **not** fixed here: `DxFileManager` still renders
  a modified date as invariant `yyyy-MM-dd`, and `DxDatePicker` builds a day cell's `aria-label`
  from an invariant long date. Both remain on the date/format track.

## [0.5.0] — 2026-09-02

> **Note added 2026-09-05: this release raised the minimum .NET SDK for consumers, and the
> release notes did not say so.**
>
> `Microsoft.CodeAnalysis.CSharp` went from **4.8.0 to 5.9.0** in this version, and both
> `BlazorDX.SourceGen` and `BlazorDX.Analyzers` are built against it. A source generator only
> runs on a compiler at least as new as the one it references, so **from 0.5.0 onward a consumer
> needs an SDK whose Roslyn is ≥ 5.9.0.** SDK 10.0.204 carries 5.3.0 and is not enough.
>
> **The failure is much worse for consumers than for this repo, and the reason is a setting.**
> `Directory.Build.props` here sets `TreatWarningsAsErrors`, so CS9057 stops the build and names
> the cause outright. A consumer without that setting gets CS9057 as a *warning* — the generator
> is silently skipped and the build fails instead with `CS0246: the type or namespace name
> '<Model>FormModel' could not be found`, pointing at their own Razor pages. Found that way:
> HolosThought's upgrade from 0.4.4 produced three such errors and no obvious cause.
>
> CI is unaffected because `actions/setup-dotnet` requests `10.0.x` and gets the latest, so this
> gap only shows on a workstation that has not updated. **It also means this repository cannot be
> built on such a machine at all** — `dotnet build src/BlazorDX.Components` fails with the same
> CS9057 against `BlazorDX.Analyzers`.
>
> Nothing here is wrong except the omission: consumers should be told a version bump moved their
> toolchain floor.

### Removed

- **The Zero-Trust, Ephemeral AI Chat Conduit moved to its own repository, [AIEphemeral](https://github.com/logixrcorp/AIEphemeral).**
  `BlazorDX.Security.Rust`, `BlazorDX.Conduit`, `SecureEphemeralChat`/`EphemeralChatInterop`, the
  `/ai-chat` demo, and their test suites are gone from this repo — it was never general Blazor
  component-library infrastructure, and it can now version and release independently. This
  includes work that had only just landed in this same Unreleased section: `OnStateChanged` (a
  general-purpose `MountState` event stream), the `SimulateTamperRoute` dev-tool endpoint and its
  E2E coverage, the "Verifying the Ephemeral Chat Conduit" blog post, and the "Human Right to
  Forget" whitepaper — all ported over to AIEphemeral's own docs rather than lost. See that repo's
  `docs/adr/0001-zero-trust-ephemeral-chat-conduit.md` and `docs/whitepaper.md`.

### Added

- **`MarkdownRenderer`/`DxMarkdown`: GFM-lite table support.** The (now-moved) whitepaper's regulatory
  compliance-mapping tables were the first content in the repo to need Markdown tables, and the
  renderer had none — a `| a | b |` row rendered as a mangled run-on paragraph. Added a table
  parser (header row + `:---:`-style separator row + body rows) using the same encode-then-format
  security pattern as every other renderer path, plus `dx-markdown.css` table styling. Also fixed
  a real axe-core `scrollable-region-focusable` violation the same content surfaced: fenced code
  blocks are horizontally scrollable (`dx-markdown.css`'s `pre { overflow: auto }`) for long lines
  but had no way to reach that scroll via keyboard — added `tabindex="0"` to every rendered `<pre>`.

### Changed

- **Editorial system ("Architecture of Silence"): redesigned from a generic component-library
  look to a self-contained, bespoke magazine reading system.** The prior design reused the
  library's shared `dx-theme.css` tokens throughout (`--dx-accent`'s default `#2563eb`,
  `--dx-surface-alt`'s `#f8fafc`, `--dx-border`'s `#e2e8f0`) and Inter/Georgia for type — the same
  palette a Data Grid or a Dialog reads, which is exactly why the result read as generic SaaS
  chrome dressed up as "editorial" rather than something genuinely designed for long-form
  reading. Replaced with its own scoped token set (`--dx-ed-*`, defined on `.dx-editorial`) and a
  Fraunces (display) + Source Serif 4 (body) type pairing, loaded once in `App.razor`'s `<head>` —
  nothing else in the app references these font families, so this has zero effect outside
  Insights content. The color side of `--dx-ed-*` is deliberately NOT a competing palette: each
  token (`--dx-ed-paper`/`--dx-ed-ink`/`--dx-ed-rule`/`--dx-ed-accent`) is defined as `var(...)`
  over the corresponding shared `dx-theme.css` token (`--dx-surface`/`--dx-text`/`--dx-border`/
  `--dx-accent`) — an initial pass used a fully independent warm ink-on-paper/oxblood palette,
  which read as more distinctive in isolation but didn't match the rest of the site (the same
  blue/slate every nav bar, button, and other component uses); this indirection makes the
  editorial section look like part of the same product, and it also means dark mode now follows
  automatically through the same tokens rather than needing its own duplicate override block.
  The recurring "grey-bordered, rounded-corner, drop-shadowed card" used for the table of
  contents, technical sidebars, scrollytelling stages, and footer/related/index cards is gone,
  replaced with devices that actually read as print: a left-rule inset note for sidebars (echoing
  the pull-quote's own left rule), a rule-bounded numbered contents box for the TOC, sharp-edged
  panels for scrollytelling stages, and hairline-divider card grids for the footer/related/index
  listings. `.dx-editorial` itself now breaks out to full viewport width (the same
  `left:50%/-50vw` technique the hero and full-bleed figures already used), so the paper
  background runs edge-to-edge under the site's nav instead of sitting as a tinted rectangle
  inside the page shell's ~1000px cap.
  Two real, previously-uncaught accessibility bugs surfaced by this pass (found by adding the
  flagship article to the axe-core E2E sweep for the first time — see below): `.dx-avatar`'s
  default initials color (`--dx-accent` at full saturation over an 18%-tinted background)
  computed to ~4:1, just under WCAG AA's 4.5:1 for text — a pre-existing bug in the shared
  `DxAvatar` component, unrelated to this redesign specifically, just never exercised by an
  a11y-tested route before. Fixed by darkening the initials color toward `--dx-text` instead of
  further lightening an already-near-white background — this is a global fix, verified against
  the full 24-route axe-core sweep to confirm no other page regressed. Separately,
  `.dx-editorial-footnote-back`'s "↩" link relied on color alone to distinguish it from
  surrounding text (`link-in-text-block`) — fixed with an underline.
  Verified visually end to end (every section of the flagship article, the Insights hub/index
  grid) via real local browser rendering, not just "it compiles" — including one real layout bug
  the pass introduced and fixed before shipping: `.dx-insights-grid`/`.dx-editorial-related-grid`
  used `auto-fill`, which reserves empty grid tracks even with fewer cards than columns; once the
  container itself carried a background (for the hairline-divider look), an empty track rendered
  as a visible, ugly filled rectangle. Switched to `auto-fit`, which collapses empty tracks to
  zero width.
  Also added `/insights/articles/zero-trust-ephemeral-chat-conduit` to the axe-core accessibility
  E2E sweep (`AccessibilityE2ETests.cs`) — previously untested; this pass is what found both real
  violations above.

### Fixed

- **Production (`blazordx.com/ai-chat`), the actual final layer of the "could not be verified"
  saga: every real handshake still failed even after the DataProtection, `dx_security.wasm`, and
  `build-essential` fixes above all landed and were confirmed working.** Root-caused by adding
  temporary diagnostic logging across the full client-side handshake path (`ephemeral-chat.ts`,
  `SecureEphemeralChat.razor`, and a matching SHA-256-of-AES-key log on the server broker) and
  driving the live production site directly with browser automation until a real stack trace
  surfaced: `System.NotSupportedException: DeserializeNoConstructor` inside
  `AiChat.razor`'s `HandleEstablishAsync`, deserializing the broker's handshake response into
  `EphemeralHandshakeResult` — a positional record — via
  `JsonSerializer.Deserialize<EphemeralHandshakeResult>`'s reflection-based overload. Blazor
  WASM's default trimmer strips the constructor metadata that overload's reflection needs on a
  real `dotnet publish` (what every production image ships), but never on `dotnet build`/`dotnet
  run` (what every local dev loop uses) — which is exactly why this shipped untested against the
  one failure mode it actually hit, and why it took a real trimmed-publish reproduction, not just
  another local run, to catch. The exception was swallowed by `SecureEphemeralChat`'s outer catch
  and surfaced as an ordinary decrypt failure, indistinguishable from a real one without the
  exception text. Fixed by adding a source-generated `JsonSerializerContext`
  (`AiChatJsonContext`, following the existing `BlazorDX.Conduit/ConduitJson.cs` convention) and
  switching `HandleEstablishAsync` to the source-generated `Deserialize` overload — trim-safe by
  construction, no reflection involved. Verified for real: ran the exact `dotnet publish -c
  Release -p:UseAppHost=false` the Dockerfile uses, served the trimmed output locally, and drove a
  live saved-prompt handshake through a real browser — the assistant reply mounted and rendered
  "ASSISTANT · ENCRYPTED" with no exception, where the same steps against the unfixed trimmed
  build threw `DeserializeNoConstructor` every time. All temporary diagnostic logging added during
  the investigation (`session.rs`'s `debug_aes_key_sha256`, its `lib.rs` FFI export and
  `rust-loader.ts` binding, and the console/log instrumentation in `ephemeral-chat.ts`,
  `SecureEphemeralChat.razor`, and `DemoAiChatBroker.cs`) has been removed now that the root
  cause is fixed.

- **`docker build` failed the moment the previous fix tried to actually build `dx_security.wasm`:
  `error: linker \`cc\` not found`.** The Dockerfile's build stage never installed a C
  toolchain — `BlazorDX.Compute.Rust`'s dependency tree has no crates with a `build.rs`, so it
  never needed one. `BlazorDX.Security.Rust`'s crypto dependency chain
  (`aes-gcm`/`p256`/`sha2` → `generic-array`) does have one, and compiling *any* Rust build
  script — even for a `wasm32-unknown-unknown` target — links a small host-triple binary first,
  which needs a linker. GitHub Actions' `ubuntu-latest` runner ships `gcc` preinstalled, which is
  exactly why CI never caught this — only a `docker build` from the minimal
  `mcr.microsoft.com/dotnet/sdk:10.0` base image did. Added `build-essential` to the image's
  `apt-get install` line.

- **Production (`blazordx.com/ai-chat`): `dx_security.wasm` 404'd, so every assistant reply
  failed verification and rendered "This message could not be verified and was not shown."**
  Reported directly from the browser console on the live site. Root cause: the Dockerfile's
  explicit Rust build step (added specifically because the in-build MSBuild targets only
  *warn*, not fail, when cargo doesn't run — silently shipping an image missing the wasm the
  components import at runtime) only ever built `BlazorDX.Compute.Rust` → `dx_grid.wasm`. It
  predates `BlazorDX.Security.Rust` → `dx_security.wasm` — the ephemeral chat conduit's
  ECDH/AES-GCM crypto core, added later for the Zero-Trust Ephemeral Chat Conduit feature — and
  was never updated to build it too. The image build's own asset gate only checked for
  `dx_grid.wasm`, so a missing `dx_security.wasm` shipped silently instead of failing loudly,
  exactly the failure mode the gate exists to prevent.
  Fixed by building both wasm32 crates and gating on both artifacts in the publish output.
  Verified for real, not just "the file exists": ran the exact `cargo build`/`cp` sequence from
  the Dockerfile locally, confirmed `dx_security.wasm` serves 200 at the exact production path,
  then drove a real ephemeral-chat handshake end-to-end in a browser — the assistant reply now
  renders "ASSISTANT · ENCRYPTED" instead of the verification-failed state, reproducing and
  fixing the exact symptom from the live site.

- **Production (`blazordx.com`): every redeploy invalidated all outstanding sessions'
  antiforgery tokens, breaking in-flight form submissions with `AntiforgeryValidationException`.**
  Reported directly from the live site's container logs. Root cause: ASP.NET Core's
  DataProtection key ring was never configured to persist anywhere, so a fresh one is generated on
  every container start — any browser holding a cookie encrypted under the previous keys fails to
  decrypt it on its next request after a redeploy. Fixed in three parts: `Program.cs` now calls
  `AddDataProtection().SetApplicationName("BlazorDX.Demo").PersistKeysToFileSystem(...)` (the
  explicit application name matters too — without it, DataProtection derives its key-ring
  discriminator from the content root path, which can itself change between image builds and
  silently orphan a persisted ring); the `Dockerfile` points that path at `/keys` and declares it
  as a `VOLUME` with a comment explaining why; `deploy/docker-compose.yml` mounts an actual named
  volume there, since a bare `VOLUME` declaration alone still gets a fresh anonymous volume every
  time `docker compose up -d --build` recreates the container — which is exactly what the deploy
  README's own "Updating after a `git pull`" instructions do on every release.
  Verified locally: built and ran the Release server, confirmed the key file is written on first
  start, stopped and restarted it, confirmed the *same* key file (same GUID) is reused rather than
  a new one being generated — the actual failure mode this fixes.

- **WebKit-only ARIA violations in `DxBarChart`, `DxTreemap`, `DxSunburst`, and `DxNetworkGraph`,
  surfaced by CI's WebKit E2E job once the build gate (below) let it actually run.** Two related
  bugs, both from the same root pattern (interactive marks gaining `aria-label` with no explicit
  `role`) across every chart shape that supports per-mark selection:
  - `aria-prohibited-attr`: an SVG `<rect>`/`<circle>` mark with `aria-label` but no `role` has no
    ARIA name-permitting role under WebKit's implicit-role computation, so the label is rejected.
    Chromium/Firefox didn't flag it — only WebKit's stricter SVG-AAM mapping did. Fixed by adding
    `role="button"` to each interactive mark in `DxBarChart`, `DxTreemap`, `DxSunburst`, and
    `DxNetworkGraph` — the correct semantic (click/Enter/Space activates = selects the mark).
  - `nested-interactive`: fixing the above then exposed a second bug in `DxTreemap` — its SVG root
    kept `role="img"` unconditionally, even when its cells became `role="button"`, and ARIA
    forbids interactive descendants of an "img"-rolled element. `DxBarChart` already switched its
    root to `role="application"` when interactive; `DxTreemap`, `DxSunburst`, and `DxNetworkGraph`
    did not — all three now do the same, closing the same latent bug in `DxSunburst` before any
    demo happened to expose it.
  Verified for real against the actual WebKit engine (not just Chromium): full local `dotnet test`
  run against a live server with `BLAZORDX_BROWSER=webkit`, 23/23 axe-core checks passing including
  `/charts`. Also confirmed via CI's own WebKit job re-run that `FileManagerE2ETests`'s native-DnD
  failure in the same run was pre-existing WebKit/Playwright flakiness (passed on rerun, unrelated
  to any of this session's changes) rather than a regression — not fixed, just correctly ruled out.

- **Every route logged a console error: "An import map is added after module script load was
  triggered."** Fixing the CI build gate (below) let the E2E suite actually run for the first
  time in days, and it immediately caught this — the scrollytelling `<script type="module">` tag
  sat in `<head>` *above* `<ImportMap />` in `App.razor`. Per spec, the browser locks out further
  import maps once a module script starts loading, so any module script placed before `<ImportMap
  />` breaks it for the whole page, not just the one route that uses it. Moved the scrollytelling
  script tag below `<ImportMap />`. Verified live (console clean on `/keyboard`, `/powerbi`, and
  the Insights article that actually uses the script) and via the full local E2E suite (48/48
  passing, all three browsers covered by CI).

- **CI was red on every push since the "classic-meets-modern" editorial CSS pass (2026-07-18) —
  `dotnet build BlazorDX.slnx -c Release` failing on `NU1902`.** A fresh restore (CI always does
  one; a long-lived local checkout with cached `obj/` state doesn't re-audit) surfaced a moderate
  advisory on AngleSharp 1.1.2 (GHSA-pgww-w46g-26qg / CVE-2026-54570, an mXSS sanitizer-bypass),
  reached only transitively via bunit 1.31.3's test-time DOM parser — no shipping library or app
  code references AngleSharp. Every push in the interim built locally with `-p:NuGetAudit=false`
  as an undocumented local workaround; this closes that gap for real.
  Tried the obvious fix first — a central transitive pin to AngleSharp 1.5.0+ (the patched
  version) — and it's a binary break, not a drop-in: bunit 1.31.3's compiled
  `Bunit.RefreshableElementCollection` calls `AngleSharp.Dom.IHtmlCollection<T>.get_Item(int)` in
  a shape 1.5.x removed, so pinning past 1.5.0 threw `MissingMethodException` across 136 bUnit
  tests. bunit's own 2.x line depends on a patched AngleSharp, but upgrading a test framework two
  major versions across 1000+ tests is a separately-scoped, separately-regression-tested decision,
  not something to bundle into an unrelated fix.
  Suppressed the specific advisory instead, via `NuGetAuditSuppress` in `Directory.Build.props`,
  with the full reasoning recorded there — a targeted, standard NuGet mechanism for "this advisory
  doesn't apply to how we use this package," not a blanket audit bypass. Verified for real: clean
  `dotnet restore`/`dotnet build BlazorDX.slnx -c Release` with no bypass flag, then all 6 CI unit
  test steps run exactly as the workflow does (1172 tests total, 0 failures).

- **`.dx-chart-caption` failed WCAG AA color contrast on the demo shell's page background.**
  Adding `/charts` to the axe-core E2E accessibility sweep (see below) immediately caught a real
  violation: the shared caption style used `--dx-text-muted` (`#64748b`, Tailwind slate-500),
  correct against the component library's own white `--dx-surface` cards, but every chart on the
  `/charts` demo page renders directly on the demo shell's `body { background: #f1f5f9 }` — against
  that background `#64748b` only reaches ~4.34:1, just under the 4.5:1 AA threshold for normal
  text. Changed to `#475569` (slate-600), the same darker pairing the demo app's own CSS already
  uses everywhere else text sits on that `#f1f5f9` background (`.td-pri-low`, `.mail-label`,
  `.hr-leave-row`, etc.) — ~6.9:1 against the demo shell, ~7.6:1 against a plain white card, so the
  fix is safe in every context `.dx-chart-caption` renders in, not just this one page.

### Added

- **`/charts` now covered by the axe-core accessibility E2E sweep.** `AccessibilityE2ETests.cs`
  ran a real-browser axe-core check against ~20 routes (grid, calendar, scheduler, docs, etc.) but
  never the chart showcase — so the entire 25-chart-type family had zero automated real-browser
  accessibility verification, only bUnit's DOM-shape assertions. Added `/charts` to the route list.
  It immediately found the `color-contrast` violation fixed above — direct validation that the gap
  was real, not just theoretical. All 23 routes pass now, `/charts` included.

### Changed

- **`DxNetworkGraph`'s demo now shows its own selection feature.** `Charts.razor` rendered the
  network graph without wiring `OnNodeSelected`, unlike `DxBarChart` and `DxTreemap` right above
  it on the same page, which both demo their selection callback with live "Selected: X" feedback
  text. The component already supported click and Tab+Enter/Space node selection (each node is
  independently focusable, natural tab order rather than `ChartSelectionPrimitive`'s roving
  tabindex, since a 2D force layout doesn't reduce to one linear index — the same reasoning
  `DxTreemap` documents for its own cells) — it just wasn't visible to anyone browsing the demo.
  Now wired the same way as its siblings, with the same "Selected: X" caption pattern. Verified
  live: clicking a node updates the caption immediately, no console errors.

### Added

- **Three new `DxEditorial*` components (Phase 4, closing the reading-experience roadmap)**:
  `DxEditorialShareBar` (real share-intent links to X, LinkedIn, and email — deliberately no
  clipboard "copy link" button, since that needs JS interop this component family avoids; the
  family's one deliberate exception, `DxEditorialScrollytelling`'s reveal, is an explicit opt-in
  static asset, not per-component interop), `DxEditorialNewsletterSignup` (an inline email-capture
  form composing the library's own `DxTextBox` and `DxButton`; ships no backend of its own —
  `OnSubscribe` hands the host application a raw email string to do something real with), and
  `DxEditorialListen` (an "listen to this article" control wrapping a real narration file in a
  native `<audio controls>` element rather than a custom-styled player — BlazorDX ships no
  text-to-speech engine, and native controls are already fully accessible without JS interop).
  `DxEditorialShareBar` is wired into the flagship article using `NavigationManager.Uri` for a
  genuinely live URL (the same pattern `App.razor` already uses for its canonical/`og:url` tags).
  `DxEditorialNewsletterSignup` and `DxEditorialListen` ship tested and documented but
  deliberately unwired: there is no real newsletter service to hand a submitted email to, and no
  recorded narration asset exists for this piece — wiring either would mislead a reader who
  interacts with it, which is worse than the honest empty/unwired states this project already uses
  for content it doesn't have yet.
  6 new bUnit tests (1056 total passing, zero regressions). Documented in `docs/COMPONENTS.md`,
  `ComponentCatalog.cs`, and `blazordx-llms.md`.

- **Five new `DxEditorial*` components (Phase 3 of the reading-experience roadmap)**:
  `DxEditorialInsetFigure` (a small floated image with text wrapping via CSS `shape-outside` — a
  third image treatment alongside the full-bleed `DxEditorialFigure` and two-column
  `DxEditorialSpread`), `DxEditorialStatRow` (oversized numeric callouts, the data-journalism
  "big number" device), `DxEditorialFootnoteRef`/`DxEditorialFootnotes` (a superscript marker and
  its back-linked footnote list — the web analogue of a print footnote), and
  `DxEditorialGlossaryTerm` (an inline hover/focus definition composing the library's own
  `DxTooltip` rather than inventing a new interaction pattern).
  This pass also split `dx-editorial.css`: the 1000-line file cap (DX1000) finally caught up with
  three phases of additions, so the reading-experience/discovery rules (drop cap, table of
  contents, reading progress, author bio, tags, related, series nav, and everything in this
  entry) moved to a new `dx-editorial-extras.css` — load both stylesheets; `--measure` and the
  rest of the token set still resolve correctly across the file boundary since every selector in
  the new file is rendered as a descendant of `.dx-editorial`.
  Unlike `DxEditorialInsetFigure` (not wired into the flagship article — no spare image asset
  exists to demo it honestly; all 5 real photos are already placed), the other four ship with
  real usage: a footnote on "MCP" (linking to this repo's own `docs/ai-integration.md`, since MCP
  is a real term this project already uses, not a fabricated one), glossary terms on "ECDH" and
  "AES-256-GCM" in the crypto-handshake stage, and a 3-stat row (P-256, 256-bit AES key, 0
  plaintext copies stored) closing the piece. Verified live: the glossary tooltip renders the
  real definition text with `role="tooltip"` on focus, not just present in markup.
  6 new bUnit tests (1051 total passing, zero regressions). Documented in `docs/COMPONENTS.md`,
  `ComponentCatalog.cs`, and `blazordx-llms.md`.

- **Three new `DxEditorial*` components (Phase 2 of the reading-experience roadmap)**:
  `DxEditorialTagList` (topic pills, each a real `<a>` — not `DxChip`, which has no href),
  `DxEditorialRelated` (a "more like this" card row; renders nothing when `Entries` is empty,
  so it's always safe to include), and `DxEditorialSeriesNav` (previous/next navigation for a
  multi-part piece — the web analogue of a print jump line; either side may be omitted, and it
  renders nothing if both are).
  Unlike Phase 1, these aren't wired into the flagship article: `DxEditorialLayout` only has one
  real published piece to relate/tag/series-navigate, and per this project's standing "no seeded
  placeholder content" rule, faking a second piece or a topic archive just to demo the wiring
  would be dishonest. They ship with full test coverage (6 new bUnit tests, 1046 total passing)
  and curated usage examples in the docs catalog instead — the `/docs` pages for all three are
  honest that there's no live demo route yet, pointing to `/insights` rather than falsely
  implying they're rendered in the article.

- **Four new `DxEditorial*` components (Phase 1 of the reading-experience roadmap)**:
  `DxEditorialTableOfContents` (plain jump links to caller-supplied section IDs — the web
  descendant of a print magazine's contents page; no scrollspy in this version, a deliberate
  scope cut), `DxEditorialReadingProgress` (a fixed top bar filled via
  `animation-timeline: scroll(root)` — scroll-driven CSS, not a scroll-position listener, and
  since the fill is tied 1:1 to the reader's own scroll rather than auto-playing, it's exempt
  from `prefers-reduced-motion` the way the hero's Ken Burns zoom isn't), `DxEditorialDropCap`
  (a `::first-letter` wrapper — the oldest device in the magazine glossary, dating to scribes
  marking new sections as early as the 15th century), and `DxEditorialAuthorBio` (composes the
  library's own `DxAvatar`; `Initials` auto-derives from `Name` when omitted).
  Wired into the flagship article as real usage: a 7-entry table of contents linking to real
  `id`s added on the article's own section wrappers, the opening paragraph as a drop cap, and an
  author bio before the footer. 5 new bUnit tests (1040 total passing). Documented in
  `docs/COMPONENTS.md`, `ComponentCatalog.cs`, `blazordx-llms.md`, and three new checklist items
  under Editorial's existing pending-manual-pass accessibility section.
  This was scoped from a roadmap built by cross-referencing the current `DxEditorial*` family
  against both modern digital-editorial patterns and classic print-magazine anatomy (masthead,
  drop cap, kicker, deck, pull-quote, jump line, folio, callout, cutline, etc.) — see the roadmap
  for Phases 2–4 (tags/related-articles/series-nav, an inset `shape-outside` figure variant,
  stat rows, footnotes, a `DxTooltip`-based glossary term, share bar, newsletter block, audio
  narration control shell).

- **Promoted the Editorial family into the public library** as `DxEditorialLayout`,
  `DxEditorialFigure`, `DxEditorialSpread`, `DxEditorialPullQuote`, `DxEditorialSidebar`,
  `DxEditorialScrollytelling`/`DxEditorialScrollyStage`, `DxEditorialDissipation`, and
  `DxEditorialFooter` — previously demo-app-only `.razor` files, now hand-authored
  `RenderTreeBuilder` classes in `BlazorDX.Components` matching the rest of the library's
  zero-reflection convention (every other component but one is written this way; `.razor` is the
  exception, not the rule). Each has bUnit coverage, XML doc comments (surfaced on their new
  `/docs` pages via reflection, same as every other component), and an entry in the new
  "Editorial & long-form" category across `docs/COMPONENTS.md`, `ComponentCatalog.cs`, and
  `blazordx-llms.md`.
  `DxEditorialScrollytelling`'s reveal script moved from a co-located `.razor.js` (which required
  a matching `.razor` file) to a plain static asset, `dx-editorial-scrollytelling.js` — add it via
  one `<script type="module">` tag alongside the `dx-editorial.css` `<link>`, the same opt-in
  pattern as every other stylesheet in the library. A new `(scripting: none)` CSS guard keeps
  scrollytelling stages visible if scripting is genuinely disabled (the original had no such
  fallback); if scripting is enabled but the script tag is simply omitted, stages still won't
  reveal — the script is required, not optional, and is now documented as such everywhere the
  component is described. Added an "Editorial" section to the accessibility checklist
  (pending manual pass, like Excel/Word/HTMX docviewer already listed there).
  No consumer besides the demo app existed before this, so there's no breaking change — this is
  the family's first appearance in the installable package.

- **`EditorialSpread` — a two-column "classic meets modern" magazine layout** for Insights
  pieces: an elevated, drop-shadowed photo collaged against body copy, with a small labeled
  spec card overlapping its corner (the fashion-editorial "swatch card" device, adapted to show
  a real fact — a test name, a cipher suite — instead of a color chip), and a serif-italic
  kicker over a bold sans title (explicitly mixing "classic" serif with the "modern" sans used
  throughout). Modeled on real print-magazine spread conventions, translated onto BlazorDX's own
  `dx-theme.css` tokens rather than importing new brand colors. Used once in the flagship article
  in place of a full-bleed figure, for rhythm — real magazines vary photo treatment across a
  feature rather than repeating one pattern throughout.

- **An Articles/Blog/Whitepapers "Insights" content area** (`/insights`), with the demo's own
  editorial design system — hero, pull-quotes, technical sidebars, a scroll-revealed narrative
  section, a three-card footer — built entirely on the existing `dx-theme.css` tokens (no
  Tailwind, no new build tooling). `InsightsCatalog` is the single source of truth for what's
  published; Articles/Whitepapers are hand-built Razor pages using the shared `EditorialLayout`,
  Blog posts are Markdown files rendered through `DxMarkdown` via a dynamic
  `/insights/blog/{slug}` route. The scroll reveal is `IntersectionObserver`-only (never a
  scroll-position listener, so nothing runs per scroll pixel) via a component-co-located
  `EditorialScrollytelling.razor.js`, with a `MutationObserver` fallback for Blazor Web App's
  prerender-then-hydrate timing (the initial module-load pass can end up watching DOM nodes the
  WASM runtime later replaces).
  Ships with one real piece — **"The Architecture of Silence"** (`/insights/articles/zero-trust-ephemeral-chat-conduit`),
  a deep-dive on the Ephemeral Chat Conduit's actual architecture (blind-router relay, the
  browser-sandboxed `dx_security` wasm crypto core, closed-shadow-DOM isolation) — written to
  match what the feature actually guarantees, including its real limits (no authorization by
  default, best-effort SSE delivery, best-effort rather than provable erasure). Blog and
  Whitepapers ship as working, empty sections rather than seeded placeholder content.
  The flagship article uses a hero image plus four `EditorialFigure` narrative-break images
  (provider-to-browser routing, the closed-shadow-root boundary, session-end erasure, and a
  closing image), all resized/recompressed to 2000px-wide JPEGs (~150KB each, down from
  1.2–12MB source files) to keep the page's load weight in line with the rest of the site.
  `EditorialLayout` gained an optional `HeroImageSrc`/`HeroImageAlt` pair (eager-loaded, since
  it's the page's LCP element); the four in-body figures use `loading="lazy"`.
  The flagship article's presentation got a Runway/Vogue-style pass: the hero and all four
  figures break out to full viewport width regardless of the page shell's 1000px `<main>` cap,
  via a pure `margin-left/right: calc(50% - 50vw)` breakout (guarded by `overflow-x: hidden` on
  `.dx-editorial` against the vw-includes-scrollbar sub-pixel overflow it introduces); the hero
  runs full-viewport-height with the title/subtitle overlaid on a full-image ambient tint plus a
  stronger bottom gradient (needed for reliable contrast against an arbitrary photo, not just its
  darkest corner) and a one-shot Ken Burns zoom; figures crop to a cinematic 2:1 (4:5 on narrow
  viewports) and get a scroll-linked reveal via CSS `animation-timeline: view()` —
  GPU-composited and declarative, so it costs nothing per scroll frame and isn't a
  scroll-position listener — behind `@supports`, degrading to a static image elsewhere. The
  pull-quote gained an oversized ghost quotation mark and the scrollytelling stages a giant ghost
  numeral watermark (via a `data-index` attribute + `content: attr()`), both classic
  magazine-spread devices. All motion respects `prefers-reduced-motion`.

  An earlier version of this breakout used `position: relative; left: 50%; margin-left: -50vw`,
  which visibly clipped the leading character of the hero's overlaid text in a real browser
  (first misread during review as a screenshot-tool-only artifact — it wasn't; direct DOM
  inspection showed complete/correctly-positioned text because the bug was in paint, not layout,
  so geometry queries didn't catch it). Switching to the plain `margin: calc(50% - 50vw)` form
  above resolved it outright.

- **`DxGraph` — a single dynamic entry point over 18 chart kinds, switchable at runtime via a
  `Kind` (`GraphKind`) parameter.** A facade, not a rewrite: every `Kind` case opens the real
  underlying `Dx*Chart` component (`OpenComponent<TComponent>`) and forwards typed parameters —
  zero reflection, zero boxing, and the compiler still catches a typo'd parameter name at the call
  site inside `DxGraph.cs` exactly as it would in hand-written markup. Rebinding `Kind` alone (e.g.
  a toolbar toggling the same series between Bar/Line/Area) re-renders through the matching chart
  with no markup change and no re-binding `Points`.
  Covers exactly the 18 kinds whose data reduces to one of three already-shared, strongly-typed
  shapes: `ChartPoint` (13 kinds: Bar, Area, Line, Pie, Scatter, StackedBar, Radar, Funnel,
  Candlestick, Waterfall, Bubble, Heatmap, Sparkline), a `ChartTreeNode` root (Treemap, Sunburst),
  or a bare scalar/raw-sample list needing no new type at all (the two gauges, Histogram). The
  other 7 chart types (`DxBulletChart`, `DxBoxPlot`, `DxSankeyChart`, `DxNetworkGraph`,
  `DxParallelCoordinates`, `DxWordCloud`, `DxChordDiagram`) each need their own dedicated data
  record that no other kind reuses — folding one into `DxGraph` would cost one new parameter (or
  pair) for exactly one kind, no consolidation benefit, just a wider surface on the shared facade.
  Those 7 stay as their own named components, used directly. `DxGraph` is additive — every
  existing `Dx*Chart` component is unchanged and remains the primary documented API for a known,
  fixed chart type; `DxGraph` is for the dynamic-kind case. Demoed live in `Charts.razor` with a
  Kind-toggle UI, verified in a real browser (including exercising the Rust/wasm compute backend
  through the facade for Line/Area, not just the bUnit managed fallback).

### Changed

- **Unified chart data model — `ChartPoint`, replacing per-chart bespoke shapes (breaking).**
  Every chart that plots a series (`DxBarChart`, `DxPieChart`, `DxFunnelChart`, `DxSparkline`,
  `DxLineChart`, `DxAreaChart`, `DxScatterChart`, `DxStackedBarChart`, `DxRadarChart`,
  `DxCandlestickChart`) now takes one `Points: IReadOnlyList<ChartPoint>` parameter instead of a
  bespoke type per chart (`ChartBar`, parallel `X`/`Y` lists, a bare `Values` list, `ChartSeries`,
  `Candle`). `ChartPoint(X, Y, Category, Y2, Y3, Y4, Series, Color)` is a superset shape — a
  bar/pie/funnel/sparkline chart reads `Category` + `Y`; a line/area/scatter chart reads `X` + `Y`;
  a stacked-bar/radar chart also reads `Series` to group points onto the existing `Categories`/`Axes`
  axis list; a candlestick reads `Y`..`Y4` as Open/High/Low/Close. Unused fields are ignored per
  chart type — a plain record struct, no reflection. `DxHistogram` (raw, unbinned samples) and the
  two gauges (a single scalar `Value`) are unchanged by design — they aren't a plotted point series.
  This is the first step (`ChartPoint` itself) of a planned `[ChartRow]`/`[ChartSeries]` source
  generator for binding an existing domain type onto this shape with zero reflection.

### Added

- **Chart visual language upgrade + four new chart types (the July "Graphs" pass, part 1 of 3).**
  Every chart now draws itself in instead of just appearing: discrete marks (bar/slice/dot/stage/
  candle/vertex) fade-and-rise in with a per-mark stagger, continuous paths (line/area) wipe in
  left-to-right — both a `prefers-reduced-motion`-respecting CSS animation, no new dependency. The
  keyboard-focused mark now gets a soft glow (`drop-shadow`) alongside its existing outline. A new
  opt-in `Gradient` bool (currently on `DxBarChart`/`DxWaterfallChart`) fills a mark with a
  top-to-bottom fade of its own color via a shared `ChartGradients` SVG `<defs>` helper — works
  with any color, no hardcoded shade math, so it stays theme-safe.
  Four new chart types, all following the same progressive-enhancement selection contract as the
  original 10: **`DxWaterfallChart`** (bars float from a running total; a point with `Y2` set is an
  absolute "total" that resets it, with dashed connectors tracing the total across bars);
  **`DxBubbleChart`** (scatter + a third dimension via `Y2`, linearly scaled to a radius range);
  **`DxHeatmap`** (a `Series`×`Category` grid, intensity drawn as `fill-opacity` on the accent
  color — not a hand-rolled color scale, and never the only signal); and **`DxBulletChart`**
  (Stephen Few's KPI-vs-target design, on a new dedicated `BulletPoint`/`BulletPointEventArgs`
  pair — a bullet row's own scale and range bands don't fit the flat `ChartPoint` shape). Demoed
  live in `Charts.razor`.

- **Four hierarchical/statistical/flow chart types (the July "Graphs" pass, part 2 of 3):
  `DxTreemap`, `DxSunburst`, `DxBoxPlot`, `DxSankeyChart`.** These don't fit the flat `ChartPoint`
  shape, so each brings its own data type and a matching headless layout primitive in
  `BlazorDX.Primitives.Charts` (unit-tested independently of any rendering):
  - **`ChartTreeNode`** (a recursive `Label`/`Value`/`Color`/`Children` record) feeds both
    **`DxTreemap`** (squarified layout — `TreemapLayout`, the Bruls/Huizing/van Wijk algorithm, so
    cells stay close to square instead of degenerating into slivers) and **`DxSunburst`** (radial
    partition — `SunburstLayout` — every node draws as its own ring segment, not just leaves).
  - **`BoxPlotGroup`** (a label + raw sample list) feeds **`DxBoxPlot`**: Q1/median/Q3 box,
    whiskers, and outliers beyond 1.5x IQR (`BoxPlotStatistics`, Tukey's convention, pure math over
    an already-sorted sample — sorting itself is offloaded to the existing `IGridCompute.SortAsync`,
    nothing new to duplicate there). A `Violin` bool also draws a density silhouette behind each
    box, binned via the same compute backend as `DxHistogram` over a shared value axis so every
    group's silhouette aligns.
  - **`SankeyNode`/`SankeyLink`** feed **`DxSankeyChart`**: a layered ("Sugiyama-style") layout
    (`SankeyLayout`) — each node's layer is its longest path from a source, nodes stack vertically
    within their layer proportional to total flow, links draw as thickness-scaled bezier ribbons.
    Not full crossing-minimization (that's d3-sankey's iterative relaxation) — a deliberate
    simplification for the node/link counts a Sankey diagram realistically shows.
  Selection on all four is opt-in like the rest of the family, but independently-focusable
  (natural tab order) rather than the flat charts' roving-index pattern — a nested hierarchy or a
  node/link graph doesn't reduce to one linear index the way a bar or slice list does. Demoed live
  in `Charts.razor`.

- **Four more chart types close out the July "Graphs" pass (part 3 of 3):
  `DxNetworkGraph`, `DxParallelCoordinates`, `DxWordCloud`, `DxChordDiagram`.** Every planned chart
  type from the roadmap note is now shipped — 21 chart/gauge/sparkline types total.
  - **`GraphNode`/`GraphEdge`** feed **`DxNetworkGraph`**: a force-directed ("spring embedder",
    Fruchterman-Reingold-style) layout (`ForceDirectedLayout`) — connected nodes cluster, unconnected
    ones drift apart. Deliberately plain C#, not a Rust/wasm kernel: realistic network diagrams run
    to tens or low hundreds of nodes, well within budget even at the algorithm's O(n²)-per-step cost
    — the same "does this need Rust" call this library already makes for the Scheduler's date math
    and the other Tier-2 layouts.
  - **`ParallelCoordinateRow`** feeds **`DxParallelCoordinates`**: one vertical axis per dimension
    (independently min/max-normalized), each row a polyline crossing every axis at its own value —
    the one chart in the family built for spotting clusters/correlations across many dimensions at
    once, something no 2-D chart here shows.
  - **`WordCloudEntry`** feeds **`DxWordCloud`**: spiral-packing layout (`WordCloudLayout`, the
    classic Wordle/d3-cloud approach) — words placed largest-first, spiraling outward until a
    non-overlapping spot is found (an axis-aligned-box approximation of each word's extent, since
    exact glyph metrics aren't available without a font-measurement pass). A word that can't fit is
    dropped, not thrown.
  - **`ChordNode`/`ChordLink`** feed **`DxChordDiagram`**: `ChordLayout` sizes each node's arc by its
    total involvement and slices it proportionally per connection (the same value-to-angle scale
    drives both, so a node's slices always exactly fill its own arc); each link draws as a ribbon —
    two inner-edge arcs joined by quadratic curves through the circle's center.
  Selection follows the same independently-focusable pattern as Tier 2's four. Demoed live in
  `Charts.razor`.

- **`[ChartRow]`/`[ChartValue]` source generator** — bind an existing domain type straight to a
  chart with `rows.ToChartPoints()`, no manual `ChartPoint` construction, no reflection. Tag a class
  or struct `[ChartRow]` and its properties `[ChartValue(ChartField.Category)]` /
  `.X` / `.Y` / `.Y2` / `.Y3` / `.Y4` / `.Series` / `.Color`; `BlazorDX.SourceGen` emits a
  `{Type}ChartExtensions.ToChartPoints()` extension at build time. `Category`/`Series`/`Color`
  accept a property of any type (stringified via `Convert.ToString`, so an `int` or `enum` category
  works as-is); the numeric fields require a numeric-convertible property — tagging a non-numeric
  one is silently not mapped (degrades gracefully, mirroring `[GridColumn]`'s policy) rather than a
  compile error. Mirrors `[GridRow]`/`[GridColumn]`'s zero-reflection story for the DataGrid; this
  closes out the "Data" unification alongside `ChartPoint` above. `Charts.razor` demos it live via a
  `SalesRecord` row type feeding a `DxBarChart`.

- **Chart point selection, hover, and legend-toggle events** — a progressive-enhancement layer on
  the 7 discrete-mark charts (`DxBarChart`, `DxPieChart`, `DxFunnelChart`, `DxScatterChart`,
  `DxStackedBarChart`, `DxRadarChart`, `DxCandlestickChart`). Wiring `OnPointSelected` and/or
  `OnPointHovered` turns a chart into a keyboard-navigable widget — `role="application"`, roving
  `aria-activedescendant`, arrow-key navigation (Home/End, no wrap), Enter/Space to select — the
  same active-cell pattern already used by the DataGrid, Scheduler, and Calendar, generalized to a
  geometry-agnostic roving index (`ChartSelectionPrimitive`, new, in `BlazorDX.Primitives.Charts`).
  With neither event wired, a chart renders exactly as it always has (`role="img"`, no tabindex) —
  fully backward compatible. `DxPieChart`/`DxStackedBarChart`/`DxRadarChart`'s legends are always
  click/keyboard-operable buttons that hide/restore a slice or series and raise `OnLegendToggled`,
  independent of point-level interactivity. `DxLineChart`/`DxAreaChart` (continuous, LTTB-downsampled
  to hundreds/thousands of points) and `DxSparkline` (explicitly decorative) are deliberately out of
  scope for point-level selection — zoom/pan is the right future interaction there, not per-point
  keyboard nav. `Charts.razor` demos both new events live (an interactive bar chart, a toggleable
  pie legend).

- **PeopleHub HRIS example app** (`/hr`) — a six-module HR platform on a Scoped store: a
  **dashboard** (headcount/type/hiring charts + an average-tenure gauge), an employee **directory**
  (`DxDataGrid`), an employee **profile** with a source-generated `DxForm` and tabs, an **org chart**
  (`DxTreeGrid` reporting hierarchy), **time off** (`DxCalendar` with leave markers + an approve/deny
  request queue), and **onboarding** (`DxKanban` of new hires by stage). Showcases DataGrid,
  TreeGrid, Form, Charts, Calendar, and Kanban composed in one app.
- **Two new example apps in the demo.** Joining TicketDesk: **ContentVault** (`/ecm`), an enterprise
  content-management workspace — folder tree, document DataGrid (sort/filter/export), and a detail
  dialog with a source-generated metadata `DxForm`, version history, classification/status badges,
  and check-out/check-in + review/approve/publish lifecycle; and **Mailbox** (`/mail`), a three-pane
  email client — folders with unread badges, message list with search/star/read state, a reading
  pane that renders message bodies through an injected sanitizer, and compose (`DxRichTextEditor` in
  a `DxSheet`). Both use Scoped in-memory stores.

- **`DxCalendar` — inline month calendar.** A standalone, always-visible calendar (distinct from the
  `DxDatePicker` popup) built on a new `CalendarPrimitive`: single or range selection
  (`SelectionMode`, with a range hover preview), `Min`/`Max` bounds, an `IsDateDisabled` predicate,
  a `MarkedDates` dot layer, and a per-day `DayTemplate`. The week starts on the culture's first day;
  it is a real ARIA `grid` with 2-D arrow / Home/End / PageUp/Down (Shift = year) keyboard navigation
  and a polite month live region.
- **Scheduler recurrence (`DxScheduler` / `SchedulerPrimitive`).** `SchedulerEvent` gains an
  optional RRULE-style `Recurrence` rule — `Daily` / `Weekly` / `Monthly` with `Interval`,
  `Count`, `Until`, and weekly `ByWeekday`. Seeds are expanded into concrete occurrences for the
  visible window only (never an unbounded series); `Count` is measured from the seed, so paging
  the view never shifts the dates a rule produces. Pure C#, AOT/trim-safe, bounded by a safety cap.
- **Scheduler drag-to-move / drag-to-create** on the Week/Day time grid. A thin TypeScript pointer
  bridge (`scheduler.ts` via the new `ISchedulerInterop`) snaps the gesture to the day column and
  half-hour, shows a move ghost / create preview, and auto-scrolls near the grid edges; all date
  math, index re-validation, and clamping stay in C# (`ApplyMoveAsync` / `ApplyCreateAsync` raising
  `OnEventMoved` / `OnRangeCreated`). Recurrence occurrences are not directly draggable. Drag is a
  progressive enhancement — keyboard navigation and click-to-select are unchanged, and the server
  uses a no-op bridge.
- **File-upload integrity verification (`DxFileManager`).** Opt-in `VerifyIntegrity` hashes each
  uploaded file in the browser with Web Crypto, then re-hashes the received `IBrowserFile` stream
  and compares, raising a per-file `FileIntegrityResult` via `OnUploadVerified` so corruption in
  transit is caught before the host writes anything. The receiving-side verifier (`FileHasher`) is
  streaming (`IncrementalHash`, never fully buffers) and constant-time; **SHA-256 by default**
  (SHA-1 is supported but never the default — a broken primitive). New client bridge
  `IFileHashInterop` / `file-hash.ts`.

### Security

- **Document-parser hardening (untrusted `.docx`/`.xlsx`).** A review of the document components
  produced fixes for resource-exhaustion (DoS) vectors in the OOXML readers — no XSS/code-exec was
  found (the existing XXE defenses and fail-closed URL allow-lists held):
  - **Spreadsheet column-index amplification (high):** `XlsxReader` now clamps a cell's column to
    Excel's maximum (16384) using overflow-safe math, so a few-byte crafted reference like
    `r="AAAAAA1"` can no longer drive an enormous dense-row pre-pad. Added a per-sheet cell budget.
  - **"Lying" zip-bomb (medium):** part reads are now wrapped in a length-limiting stream that caps
    the bytes *actually* decompressed (not just the declared `ZipArchiveEntry.Length`), closing the
    gap for binary image parts read via `CopyTo`. Added an aggregate image-bytes budget.
  - **Hardening (low):** markdown rejects scheme-relative `//host` links; `data:` image content
    types from untrusted documents are constrained to `image/*`.
  - **CSV/Formula injection on export (CWE-1236):** `DxDataGrid` CSV/TSV export now neutralizes
    cells beginning with `= + - @`, tab, or a line break by prefixing a single quote, so an exported
    file can't execute a formula/command when opened in a spreadsheet. A leading `+`/`-` on a genuine
    number is preserved. New `SanitizeExportFormulas` parameter (default true) opts out for
    non-spreadsheet consumers. (XLSX export was already safe — it writes typed string cells.)

### Fixed

- **Demo:** the Power BI playground sample embed (`/powerbi` in production) returned 502 — the
  upstream playground backend host was retired. Repointed at the playground's current
  `GenerateToken` endpoint and fixed the (now lowercase) JSON key parsing.

### Added

- **Localization & RTL, Phase 0.** The completion audit's largest remaining item: BlazorDX had
  zero localization infrastructure (no `IStringLocalizer`, no `.resx`) and 100% physical
  directional CSS. This phase proves the mechanism end to end on a real pilot slice rather than
  assuming one, and leaves the other ~130 components as a separate, later effort — see
  [ADR 0016](docs/adr/0016-localization-rtl-strategy.md) for the full decision record.
  `IStringLocalizer<T>` + root-level `.resx` was validated empirically against this repo's actual
  AOT-publish CI gate before committing to it (clean, zero trim/AOT warnings) rather than assumed
  safe. Piloted on `DxAlert` (a single-literal leaf case) and `DxDataGrid` (~20 literals; generic
  components need a non-generic marker type — `DxDataGridResources` — since
  `IStringLocalizer<DxDataGrid<TRow>>` would otherwise vary its resource name per closed `TRow`).
  A real resource-manifest-naming bug was caught and fixed during the pilot (root-level `.resx`
  instead of a `ResourcesPath` subfolder) before it could propagate across the other 130
  components — see the ADR for the root cause. New tests follow a sentinel + real-fallback pattern
  (`DxAlertTests.cs`, plus additions to `DxDataGridTests.cs`) that specifically catches this class
  of bug, since a naive "does the English string render" test can pass even when localization is
  silently broken. `dx-overlay.css` (backing `DxDialog`) converted from physical to logical CSS
  properties (`margin-inline-start`, `text-align: start`, etc.) as the RTL pilot — the standard
  browser-native fix that needs no `[dir="rtl"]` override for the common case — and the demo app
  gained a working `?dir=rtl` toggle (`App.razor`). A live in-browser culture-switch demo was
  attempted and deliberately not shipped; see the ADR's Consequences section for why, and what a
  future attempt should try instead.

### Fixed

- **Docker builds failed at the wasm-compile step** (`error: manifest path
  'src/BlazorDX.Security.Rust/Cargo.toml' does not exist`) since the Zero-Trust Ephemeral Chat
  Conduit's extraction to its own repo (AIEphemeral, see above): every reference to
  `BlazorDX.Security.Rust` in the C#/TS build chain was cleaned up at the time, but the root
  `Dockerfile` lives outside that file list and was missed. Dropped the dead `cargo build`/`cp`
  step and the `dx_security.wasm` publish-output gate; nothing downstream expects that file
  anymore.
- **CI silently ran on an unsupported Node version.** jsdom 30 (a `devDependency` of the TS
  interop bridge's test suite) requires Node `^22.22.2 || ^24.15.0 || >=26.0.0`; CI and the
  Dockerfile were still pinned to Node 20. This never surfaced as a build failure — `npm ci` only
  emits non-fatal `EBADENGINE` warnings for jsdom and three of its transitive deps rather than
  refusing to install — but it was never a supported combination. Bumped Node 20 → 22 across
  `ci.yml` (all 3 jobs), `release.yml`, and the Dockerfile's NodeSource setup script.

## [0.4.4] — 2026-06-28

### Added

- **Horizontal table cell merge** (merge right / split) in the Word editor.

## [0.4.3] — 2026-06-28

### Added

- **Table cell shading** in the Word editor.

## [0.4.2] — 2026-06-27

### Added

- **Paragraph line spacing + indentation** in the Word editor.

## [0.4.1] — 2026-06-27

### Added

- **Paragraph style dropdown** (Normal / Heading 1–3) in the Word editor.

## [0.4.0] — 2026-06-27

### Added

- **Word editor typography**: font family, font size, superscript/subscript.

## [0.3.19] — 2026-06-27

### Changed

- **Breaking: the Word editor now defaults to the model-driven core** ([ADR 0015](docs/adr/0015-model-driven-editing-core.md) Phase D) — `execCommand` parity is complete; the legacy `execCommand`-based path is no longer the default.

### Added

- **Insert images** into the Word editor (model-driven default + image insertion, flushing out the Phase D work).

## [0.3.18] — 2026-06-27

### Added

- **Word editor keyboard shortcuts**: Ctrl/Cmd+B/I/U/K, undo/redo.

## [0.3.17] — 2026-06-27

### Performance

- **2-D column virtualization** (column windowing) in the spreadsheet editor.

## [0.3.16] — 2026-06-27

### Performance

- **Incremental recalculation** in the spreadsheet editor, built on the 0.3.15 engine.

## [0.3.15] — 2026-06-27

### Added

- **Incremental recalc engine**: AST cache + dirty propagation for formula recalculation.

## [0.3.14] — 2026-06-27

### Added

- **Model-driven links** in the Word editor — [ADR 0015](docs/adr/0015-model-driven-editing-core.md) Phase D, completing `execCommand` parity for links.

## [0.3.13] — 2026-06-27

### Added

- **Model-driven lists** in the Word editor — [ADR 0015](docs/adr/0015-model-driven-editing-core.md) Phase D.

## [0.3.12] — 2026-06-27

### Added

- **Model-driven headings + color** in the Word editor — [ADR 0015](docs/adr/0015-model-driven-editing-core.md) Phase D parity.

## [0.3.11] — 2026-06-27

### Added

- **Model-driven alignment + clear-formatting** in the Word editor — [ADR 0015](docs/adr/0015-model-driven-editing-core.md) Phase D groundwork.

## [0.3.10] — 2026-06-27

### Added

- **Model-state undo/redo** in the Word editor, without a re-mount — [ADR 0015](docs/adr/0015-model-driven-editing-core.md) Phase C.

## [0.3.9] — 2026-06-27

### Added

- **Model-driven inline formatting** in the Word editor — [ADR 0015](docs/adr/0015-model-driven-editing-core.md) Phase B.

## [0.3.8] — 2026-06-27

### Added

- **Table editing UI** in the Word editor — the final of six documented feature gaps, all now closed.

### Fixed

- **E2E:** retried a transient Mono-WASM runtime-load flake in the smoke test.

## [0.3.7] — 2026-06-26

### Added

- **Undo / redo** in the Word editor (toolbar buttons) — gap fix 6 complete. A
  model-snapshot history captures each edit and each find/replace, so a replace is now
  undoable (fixing the prior history loss). Per-change-event granularity, capped at 200.

## [0.3.6] — 2026-06-26

### Added

- **Find-next navigation** in the Word editor's find bar (‹ ›): selects and scrolls to each
  match in the editor, showing "N of total".
- **Owned-selection primitive** (`richtext.ts` `findInEditor` + `DxRichTextEditor.FindNextAsync`)
  — the first step of [ADR 0015](docs/adr/0015-model-driven-editing-core.md)'s model-driven
  core: the editor selects via the bridge over its live text nodes, no `execCommand`, no
  model↔DOM coordinate mapping. The foundation that unblocks table-editing and full undo/redo.

## [0.3.5] — 2026-06-26

### Added

- **Embedded images** round-trip (gap fix 5): a new `WordImage` block (bytes + content
  type + alt + pixel size). It survives `WordHtml` (base64 `data:` URL `<img>`),
  `DocxWriter`/`DocxReader` (a `word/media` part + image relationship + `<w:drawing>`/
  `pic:pic`), and `DxWordViewer` (`<img>` with an always-present `alt`, WCAG 1.1.1).
  Only base64 `data:` URLs are accepted on parse (no remote `src`). The in-editor
  insert-image affordance (file picker) and images inside tables/lists are deferred.

## [0.3.4] — 2026-06-26

### Added

- **Nested lists** round-trip (gap fix 3): `WordList` gains an optional per-item `Levels`
  array. Nesting survives `WordHtml` (nested `<ul>`/`<ol>` ↔ depth parse), `DocxWriter`/
  `DocxReader` (`<w:ilvl>`, with 4 indented levels declared in numbering.xml so Word
  renders them), and `DxWordViewer` (real nested `<ul>` tree). Existing flat-list callers
  are unaffected (`Levels` null = flat). Per-level ordered/bulleted kind is not modeled.

## [0.3.3] — 2026-06-26

### Added

- **In-editor text color + highlight** swatches on the rich-text toolbar. The bridge
  remembers the last in-editor selection and restores it before applying, so the native
  color picker (which steals the contentEditable selection) still colors the intended
  text. Completes the color gap (round-trip shipped in 0.3.2).

### Docs

- **ADR 0015 — model-driven editing core** (*Proposed*): the decision to invert the editor
  so `WordDocument` is the source of truth and `contentEditable` is an I/O surface (the
  ProseMirror/Lexical pattern), reusing the model + round-trip we already own — no
  `execCommand`, no third-party JS editor. Phased, flag-gated. It unblocks undo/redo,
  table-editing, find-highlight, comments, track changes, and collaboration.

## [0.3.2] — 2026-06-26

### Added — Word editor expansion

- **`DxWordEditor`:** built-in **Download .docx** button, a live **document stats** line
  (word / character / paragraph count), and a model-based **find & replace** bar (match
  count, case toggle, Replace / Replace all).
- **Formatting that now round-trips** to `.docx`: **underline**, **strikethrough**,
  **hyperlinks** (with http/https/mailto URL sanitization and a `.docx` relationship part),
  **paragraph alignment** (`<w:jc>`), and **text color + highlight** (`<w:color>`/`<w:shd>`).
  The rich-text toolbar gains Strikethrough, Insert link, and Align left/center/right/justify.

### Fixed

- **`DxWordViewer` rendered only bold/italic** — it now renders underline, strike,
  hyperlinks, and color/highlight too.
- **Security:** the viewer **scheme-guards `.docx` hyperlink hrefs** (a `.docx` is
  untrusted and the viewer has no sanitizer, so a `javascript:` link from a malicious file
  is dropped rather than rendered clickable).

### Known gaps (tracked)

- In-editor color **apply** UI (round-trip done; the toolbar affordance needs selection
  save/restore). Nested lists, table-editing UI, inline images, undo/redo, and a
  model-driven editing core remain.

## [0.3.1] — 2026-06-26

### Fixed

- **Editable spreadsheet crash:** moving the active cell threw
  `Unexpected frame type during RemoveOldFrame: ElementReferenceCapture` (cascading into
  null-reference / missing-event-handler errors that broke the `excel-edit` page). The
  cell's reference capture is now emitted unconditionally.
- **Spreadsheet footer overlap:** the worksheet tab panel reused the `dx-sheet-panel`
  class owned by the `DxSheet` offcanvas overlay (`position: fixed`), pulling the grid out
  of flow and dropping it on the page footer. Renamed to `dx-sheet-tabpanel`.
- **Blank columns/rows on real `.xlsx`:** `XlsxReader` now trims trailing empty
  rows/columns to the true used range (interior blanks preserved).

### Added

- **Editable spreadsheet, fleshed out:** a **formula bar** (active cell's A1 address +
  raw-content input), a **toolbar** (insert/delete row & column, Download `.xlsx`), and
  Excel-style keyboard entry (type-to-replace, `Delete`/`Backspace` to clear). Structural
  insert/delete does not yet rewrite formula references (documented).

## [0.3.0] — 2026-06-26

### Added — Extended Document Handling track

- **`BlazorDX.Documents`** — `DxSpreadsheetViewer` (Excel `.xlsx` viewer **and**
  editor with a live formula recalculation graph) and `DxWordViewer` / `DxWordEditor`
  (Word `.docx` over a sanitized OOXML↔HTML round-trip). Heavy parsers, quarantined
  in an opt-in package.
- **`BlazorDX.Documents.Parsing`** — UI-free OOXML readers/writers (`XlsxReader`/
  `XlsxWorkbookWriter`, `DocxReader`/`DocxWriter`) and the spreadsheet formula engine
  (tokenizer, parser, evaluator, function library, dependency-graph recalc). Hand-rolled
  on `System.IO.Compression` + `System.Xml` — **no external NuGet dependencies**.
- **`DxDocumentViewer`** (core) — native-embed viewer for PDF and other
  browser-renderable documents; a toolbar + iframe shell, no parser.
- **`BlazorDX.Integrations.Reporting`** — `DxReportViewer`: server-side **SSRS**
  rendering through Microsoft's own URL-access engine, delivered over HTMX (parameter
  forms + fragment swaps, no WASM payload).
- **`BlazorDX.Integrations.PowerBI`** — `DxPowerBiReport`: a thin, lazy-loaded wrapper
  over Microsoft's `powerbi-client` SDK. The embed token is minted server-side and
  fetched from your endpoint, so AAD credentials never reach the browser.
- **`BlazorDX.Htmx`** — `DxHtmxDocumentViewer`: a static-SSR, read-only PDF/Excel/Word
  viewer with a no-JS `href` fallback (zero circuit, zero WASM).
- **`samples/BlazorDX.MockReportServer`** — emulates the documented SSRS URL-access +
  REST and Power BI REST (`GenerateToken`) contracts, so the integrations are verified
  end-to-end against the protocol without live infrastructure.
- Demo pages and accessibility (axe) E2E coverage for every new route; docs:
  `roadmap-documents-and-reporting.md`, ADRs 0010–0014, reporting/Power BI a11y
  statements, and `learn/` entries.

### Changed

- **WCAG 2.2:** every new route is gated by the axe-core E2E suite; reporting/Power BI
  accessibility responsibilities documented (wrapper vs. renderer).
- **CI:** the unit step now also runs the Reporting, Power BI, and MockReportServer
  suites; the AOT publish + smoke job runs on PRs (not only `main`) so a WASM-AOT/trim
  break is caught before merge, not after.
- **Release:** the `Release` workflow no longer publishes to nuget.org with a stored
  API key — it packs and uploads artifacts for **manual** publishing; no release
  credential lives on CI.

### Decided

- **RDLC viewer declined** — we will not ship an unmanaged, vendor-bound renderer; the
  SSRS server-render path covers the reporting need (recorded in ADR-0010).

## [0.2.0] — 2026-06-24

### Added

- WCAG 2.2 **Level A** gap closure across the catalog.
- Versioned release tooling (`Build-Release.ps1`): per-version NuGet packages +
  symbols, a source-snapshot zip, and a SHA-256 manifest.

### Changed

- WCAG 2.2 **AA** hardening: single-pointer + keyboard alternatives for drag
  (2.5.7), 24×24 target sizes (2.5.8), and related fixes extended to sortable/tiles.

## [0.1.0] — 2026-06-21

- Initial beta: the headless two-tier engine; the DataGrid family (flat / tree /
  pivot, server-side data, grouping); data visualization; scheduling; editors; file
  management; forms (one model that doubles as an AI/MCP tool); AI chat; and
  standards-verified barcodes/QR — built to publish trim-clean, zero runtime reflection.

[0.3.0]: https://github.com/logixrcorp/BlazorDX/releases/tag/v0.3.0
[0.2.0]: https://github.com/logixrcorp/BlazorDX/releases/tag/v0.2.0
[0.1.0]: https://github.com/logixrcorp/BlazorDX/releases/tag/v0.1.0
