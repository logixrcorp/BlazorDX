# Chart export and region print — Concept → Code → Why

**Demo:** `/export` · **Source:** [`DxChartExport.cs`](../../src/BlazorDX.Components/DxChartExport.cs),
[`DxPrintRegion.cs`](../../src/BlazorDX.Components/DxPrintRegion.cs),
[`export.ts`](../../src/BlazorDX.Interop.Ts/src/export.ts), [`dx-export.css`](../../src/BlazorDX.Components/wwwroot/dx-export.css)

## Concept

"Put it in my slide deck." `DxChartExport` wraps any chart and adds Download SVG and Download PNG
buttons; `FileName` names the file (the extension is added). Give it the chart's `Points` and it
offers Power BI's "More options" instead: the data as CSV or Excel, the data as a table, the image. `DxPrintRegion` wraps a dashboard
region and adds a "Print or save as PDF" button that prints only that region: the browser's print
dialog makes the PDF, so there is no PDF library.

```razor
<DxPrintRegion>
    <DxChartExport FileName="tickets-per-day">
        <DxBarChart Points="tickets" />
    </DxChartExport>
</DxPrintRegion>
```

## Code

- **SVG that renders on its own.** Charts are styled by `dx-chart.css`, which a downloaded file does
  not carry. `serialize` in [`export.ts`](../../src/BlazorDX.Interop.Ts/src/export.ts) clones the
  wrapper's first `svg` and copies each element's computed paint and text properties (fill, stroke,
  opacity, font family/size/weight, text-anchor and the direction that decides which edge it names,
  ...) into the clone's inline style, sets its rendered width and height, and paints the page
  background behind it so a dark theme's light text stays readable. Pie, stacked bar, radar, multi-series bar and line, and combo charts name
  their slices or series only in an HTML legend beside the `svg`, so `withLegend` draws each shown
  entry under the chart as its key and its text: a square in the swatch's colour, or for a line
  series a short stroke in its colour and dash pattern, so the image still tells the lines apart.
  A slice or series hidden from the legend is left out, as it is from the chart. Under `dir="rtl"`
  the legend is mirrored as the page's is: the entries sit at the right, each key right of its
  text, and the text keeps its right-to-left direction.
- **HTML text inside the chart's image.** A combo chart draws its value axes and category labels as
  HTML around its `svg`, inside the `role="img"` element that holds it. `withHtmlText` draws each
  such text as an SVG `<text>` centred where it sits on screen relative to the chart, widens the
  canvas to hold it, and keeps the `svg`'s own CSS mirror (a combo chart's marks under
  `dir="rtl"`), so the image matches the page in both directions. Only a mirror: the export already
  has the `svg`'s on-screen size, so an app's CSS scale on it is not applied a second time.
- **Web fonts.** An SVG drawn as an image cannot load the page's fonts. `fontFaces` finds the
  `@font-face` rules of the families the export's text uses (in `@import`-ed sheets and `@media`,
  `@supports` and `@layer` blocks too), fetches each font and embeds it as a
  `data:` URL in a `<style>` inside the SVG, so the SVG and the PNG both carry it. Self-hosted fonts
  embed. Two cases fall back to a system font, as before: font CSS from another origin (Google
  Fonts' stylesheet, say), whose rules the page cannot read, and a CSP `connect-src` that blocks the
  font's host, since the export fetches the font.
- **PNG at the device pixel ratio.** `exportPng` draws that SVG through a blob-URL image on a canvas
  sized `width × devicePixelRatio`, then `canvas.toBlob`.
- **Downloads and CSP.** Both go through a blob URL and an `a[download]`, with no inline script. A
  CSP needs `img-src blob:` for the PNG ([docs/csp.md](../csp.md)).
- **Print only the region.** `printRegion` marks the region `data-dx-print-target` and each of its
  ancestors `data-dx-print-path`, then calls `window.print()`; the `@media print` rules in
  [`dx-export.css`](../../src/BlazorDX.Components/wwwroot/dx-export.css) hide every other child of
  an ancestor, so only the region and what sits inside it print, and drop the ancestors' layout and
  scroll clipping so the region fills the page. They are attribute selectors only, with no `:has()`,
  so Firefox before 121 and Safari before 15.4 print the region alone too. `beforeprint` marks the
  path again, `afterprint` clears the marks, and the next print clears any an earlier one left
  (headless Chromium fires no `afterprint`). The buttons never print.
- **Server rendering.** The browser work sits behind `IExportInterop`; off WebAssembly the
  `NullExportInterop` reports the export as failed and printing does nothing.
- **The data too: "More options" (DX-21).** Given the chart's `Points`, the two buttons become one
  `DxMenu`, in Power BI's order: Download CSV, Download Excel, Show as table, Download SVG,
  Download PNG. The data downloads reuse DxDataGrid's writers, `CsvWriter` and `XlsxWriter`
  (`BlazorDX.Primitives.Grid`): numbers go as invariant text, which the workbook stores as numbers,
  and a text cell starting `=`, `+`, `-` or `@` is prefixed `'` in the CSV. A column appears for each
  field any point sets (Series; Category; X when no point has a category or any X is not 0, as a
  labelled scatter's; Value; Y2..Y4), headed by
  `ColumnLabels` or a default. Show as table renders a `table` under the chart with a `caption`
  (`Caption`, default "Chart data"), `th scope="col"` headings, the series and category as
  `th scope="row"`, and values in the current culture (`#,0.##`, DxMap's table format). A menu
  action is synchronous, so a download runs on after the menu closes and renders its status when
  done.

## Why (accessibility + non-negotiables)

- **Buttons named by their text** (WCAG 2.5.3), in a labelled `group`, at least 24 by 24 px
  (`.dx-btn`), with the theme's visible focus.
- **A download gives a screen reader no cue,** so a polite live region says "Downloaded
  tickets-per-day.png" or "Could not export ...".
- **The table is the chart for a screen reader or a keyboard,** reached from a menu that keeps
  focus on its items and gives it back to "More options" when it closes; "Table shown below the
  chart" is announced. A number cell is `dir="ltr"`, so under `dir="rtl"` "-4" does not read "4-".
- **Logical properties only** in `dx-export.css` (`margin-block-end`, `justify-content: flex-end`),
  so the buttons sit at the end of the line under `dir="rtl"` too.
- **Limits.** The export takes the wrapper's first `svg` and its `.dx-pie-legend`, one legend entry
  per row whatever the page's legend layout; an HTML label the page wraps onto two lines exports on
  one; fonts from another origin's CSS, or from a host the CSP's `connect-src` blocks, stay a system
  font in the image.
- **Verified by** [`DxChartExportTests.cs`](../../tests/BlazorDX.Components.Tests/DxChartExportTests.cs),
  [`ExportE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/ExportE2ETests.cs) (the real SVG and PNG
  downloads, a legend and a combo chart's axes in LTR and RTL, the RTL-anchored labels it copies
  inside their chart, and the print CSS in Chromium),
  [`export.test.ts`](../../src/BlazorDX.Interop.Ts/test/export.test.ts) (font embedding with a
  stubbed fetch, the legend's layout in LTR and RTL, and the print marks) and the axe gate on
  `/export` in [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
  [`ChartDataE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/ChartDataE2ETests.cs) downloads the CSV and
  workbook, opens the table from the keyboard (focus back on the menu button, axe clean with it shown)
  and reads a negative value's characters in LTR and RTL.
