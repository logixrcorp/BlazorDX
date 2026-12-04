# Multi-select — Concept → Code → Why

**Demo:** `/select` (the "Multi-select" section) · **Source:** [`DxMultiSelect.cs`](../../src/BlazorDX.Components/DxMultiSelect.cs),
[`MultiSelectPrimitive.cs`](../../src/BlazorDX.Primitives/Overlays/MultiSelectPrimitive.cs)

## Concept

The dropdown every filter bar needs: pick several values from a list, see them as chips, take one out
again. The chosen values show as dismissible [`DxChip`](../../src/BlazorDX.Components/DxChip.cs)s, and
past `MaxVisibleChips` (default 3) the rest collapse into "+N". Typing filters the options; "Select all"
toggles every visible, enabled option, so "Select all" after typing "north" picks just the matches; Clear
empties the selection. `@bind-Values` carries an `IReadOnlyCollection<TValue>` in the order the values were
chosen, the same binding type as `DxListbox`'s multiple mode.

## Code

- **Tier split (ADR 0001).** Filter, active option, selection order, keyboard and overlay wiring live in
  the headless [`MultiSelectPrimitive.cs`](../../src/BlazorDX.Primitives/Overlays/MultiSelectPrimitive.cs);
  chips, the input, the status region and the panel live in
  [`DxMultiSelect.cs`](../../src/BlazorDX.Components/DxMultiSelect.cs). The panel reuses `DxSelect`'s
  `dx-select-panel` / `dx-select-option` styles; `dx-multiselect.css` styles only the field.
- **One index space.** Option 0 is "Select all" and option `i + 1` is `Items[i]`, so one
  `RovingTabIndex` walks both; options the filter hides are reported as disabled to it and are skipped.
- **Keys** (`OnKeyDownAsync`): Down/Up open or move, Enter toggles, Backspace in an empty filter removes
  the last chosen value, Esc and Tab close (Tab is never prevented, so it moves focus on as usual; the
  panel is `tabindex="-1"`, since Chromium would otherwise make the scrolling list a Tab stop).
- **Space.** In an editable combobox Space is also a character. It toggles while the filter is empty or
  after an arrow key moved the active option; once you are typing a filter it types a space. When it
  toggles, `OnInput` drops the input event the space raises, and `DxMultiSelect` marks `oninput` with
  `SetUpdatesAttributeName("value")` (what `@bind` emits) so the render writes the filter back over the
  browser's text. `MultiSelectE2ETests` checks that in Chromium, since bUnit's markup cannot show it.

## Why (accessibility + non-negotiables)

- **The WAI-ARIA combobox pattern (ADR 0012).** The input is `role="combobox"` with `aria-expanded`,
  `aria-controls` and `aria-activedescendant` (the last two only while the listbox exists, as in
  `DxComboBox`); the listbox is `aria-multiselectable` and each option carries `aria-selected`. Focus stays
  in the input; a press on an option is `preventDefault`ed on mousedown and toggles on click (WCAG 2.5.2).
- **Changes a screen reader would miss.** Removing a chip, Backspace and Select all change the selection
  without moving focus, so a polite `role="status"` says "Denver removed, 1 selected" or "3 selected";
  the input is described by it. A chip's remove button is named for its value ("Remove Denver"), and after
  a chip or Clear is used focus returns to the input instead of falling to the page.
- **Not colour alone.** Chosen options carry a check mark and the active one a ring as well as the
  accent fill, which survives forced-colors mode. Chip remove and Clear buttons are at least 24×24 px.
- **Verified by** [`DxMultiSelectTests.cs`](../../tests/BlazorDX.Components.Tests/DxMultiSelectTests.cs)
  (chips and "+N", ARIA wiring, filtering, Space, Enter, Backspace, Select all, Clear, Escape),
  [`MultiSelectE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/MultiSelectE2ETests.cs), and the axe gate on
  `/select` in [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
- **Known limit.** Enter in the input is not `preventDefault`ed, so inside a `<form>` with a submit
  button it also submits the form, as `DxComboBox` does today.
