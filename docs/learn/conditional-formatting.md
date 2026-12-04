# Conditional formatting — Concept → Code → Why

**Demo:** `/formatting` (grid) and `/pivot` · **Source:**
[`ConditionalFormat.cs`](../../src/BlazorDX.Components/ConditionalFormat.cs),
[`dx-conditional-format.css`](../../src/BlazorDX.Components/wwwroot/dx-conditional-format.css)

## Concept

What people coming from Excel or Power BI expect of a table: cells that show their value's place
at a glance. One `ConditionalFormat` describes the rules for one `DxDataGrid` column
(`ConditionalFormats`, a dictionary keyed by column index) or for the `DxPivotGrid` measure
(`ConditionalFormat`). Its four rules combine freely:

- **`DataBar`** draws a bar along the cell's foot, its length the value's place between zero (or
  `Min`) and the highest value. The value stays as text above it.
- **`ColorScale`** takes two or three `#rrggbb` colours, low to high; the cell's background is
  interpolated between them (the middle colour of three sits at the middle of the range).
- **`IconSet`** shows ▲, ● or ▼ for the top, middle and bottom third of the range.
- **`Thresholds`** are `CellThreshold` rules (`GreaterThan`, `LessThan`, `Between`, both bounds
  included); a matching cell takes the rule's `CssClass` and `Color`, and the last matching colour
  wins over the scale.

The range is the column's lowest and highest value over `Items`. `Min` and `Max` fix it, which a
remote grid needs (it has no `Items` to scan) and a percentage column may want (0 to 100).

## Code

- **One evaluator, two grids.** `ConditionalFormatter.Look` turns a value and its range into a
  `CellLook` (classes, inline colours, bar length, icon, spoken text), and
  `ConditionalFormatter.Content` renders it. `DxDataGrid.BuildDataRow` and `DxPivotGrid.ValueCell`
  are the only two callers; a cell no rule touches renders exactly as before.
- **Contrast is computed, not hoped for.** `TextOn` takes the background's WCAG relative luminance
  and picks black or white text, whichever contrasts more. The larger of the two ratios is never
  below 4.58:1 (the point where they cross), so every coloured cell meets AA whatever colours you
  choose and whichever theme is on: the background and text are both inline, so
  `data-dx-theme="dark"` does not change them.
- **Colours are parsed, never echoed.** A colour is read as `#rgb` or `#rrggbb` and written back as
  `#rrggbb`; anything else throws, so a colour string cannot carry other CSS into the `style`
  attribute.
- **Pivot subtotals stay plain.** Only the body cells of the innermost row and column levels are
  formatted, and the range is taken over them alone (`PivotGridPrimitive.LeafCells`), whether their
  parents are expanded or collapsed. Subtotal rows, subtotal columns (and a collapsed column, which
  shows its subtotal), the Total column, the totals row and the grand total are not formatted: a Sum subtotal is the sum of its children, so it would sit at the top of every scale
  and push the cells under it to the bottom. The grid's group and footer aggregates are not
  formatted either.

## Why (accessibility + non-negotiables)

- **Never colour alone (WCAG 1.4.1).** The value is always the cell's text; icons differ by shape
  as well as being named ("High", "Medium", "Low") in visually hidden text read after the value; a
  matched threshold is bold as well as coloured and is read after the value as its `Label` or
  "above 6", "below 2", "between 2 and 4".
- **Text contrast (1.4.3)** is guaranteed as above; icons take the text colour, so they keep its
  contrast on any background.
- **RTL.** The bar is placed with `inset-inline-start`, so it grows from the right under
  `dir="rtl"`; the stylesheet uses logical properties only.
- **Localization.** The icon names and the default threshold labels are in
  `DxConditionalFormatResources.resx` with German and French; the numbers in them follow the
  current culture ("über 25,5").
- **Known limits.** A negative value draws a short bar rather than a bar to the other side of a
  zero axis, the three-colour scale's middle is the middle of the range rather than the median, and
  the grid rescans a formatted column on every render (`ponytail:` notes in the source).
- **Verified by** [`ConditionalFormatTests.cs`](../../tests/BlazorDX.Components.Tests/ConditionalFormatTests.cs),
  which checks every coloured cell with its own contrast formula, and the axe gate on `/formatting`
  and `/formatting?dir=rtl` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
