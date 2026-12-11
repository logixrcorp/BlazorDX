# Scheduler — Concept → Code → Why

**Demo:** `/scheduler` · **Source:** [`DxScheduler.cs`](../../src/BlazorDX.Components/DxScheduler.cs),
[`SchedulerPrimitive.cs`](../../src/BlazorDX.Primitives/Scheduling/SchedulerPrimitive.cs)

## Concept

A calendar scheduler with Week / Month / Day views. Week and Day render a time grid
with absolutely positioned event blocks; Month renders a date grid with per-day
event buttons. All views are keyboard-navigable in 2-D and announce view/date
changes. Recurring events (RRULE-style) are expanded in C#, and the time grid
supports pointer drag-to-move / drag-to-create through a thin TypeScript bridge with
edge auto-scroll — both layered on without disturbing the keyboard model.

## Code

- **Tier split (ADR 0001).** Date math, view state, the active-cell model and the
  overlap-lane layout live in the headless
  [`SchedulerPrimitive.cs:131`](../../src/BlazorDX.Primitives/Scheduling/SchedulerPrimitive.cs).
  DOM + styling live in [`DxScheduler.cs:27`](../../src/BlazorDX.Components/DxScheduler.cs).
- **View switch** is a WAI-ARIA tablist with roving tabindex + arrow keys:
  [`DxScheduler.cs:122`](../../src/BlazorDX.Components/DxScheduler.cs) (`BuildViewSwitch`)
  and [`:157`](../../src/BlazorDX.Components/DxScheduler.cs) (`OnViewSwitchKeyDownAsync`).
- **2-D keyboard navigation** (arrows / Home / End / PageUp / PageDown) is one model
  shared by both grids: [`SchedulerPrimitive.cs:681`](../../src/BlazorDX.Primitives/Scheduling/SchedulerPrimitive.cs)
  (`MoveActiveCell`), dispatched from
  [`DxScheduler.cs:506`](../../src/BlazorDX.Components/DxScheduler.cs) (`OnGridKeyDownAsync`).
- **Overlap layout**: events that overlap in time sit side by side in lanes, assigned per
  day in pure C# by `Blocks()` in `SchedulerPrimitive.cs` (the Rust lane kernel is deferred);
  events are positioned in [`DxScheduler.cs:310`](../../src/BlazorDX.Components/DxScheduler.cs)
  (`BuildEvent`).
- **Recurrence** is expanded for the visible window only (bounded, no unbounded
  series) in [`SchedulerPrimitive.cs`](../../src/BlazorDX.Primitives/Scheduling/SchedulerPrimitive.cs)
  (`ExpandOccurrences` / `OccurrenceStarts`); `Count` is measured from the seed so paging
  the view never shifts the dates a rule produces.
- **Drag-to-move / drag-to-create** is a thin pointer bridge
  ([`scheduler.ts`](../../src/BlazorDX.Interop.Ts/src/scheduler.ts) via
  [`ISchedulerInterop`](../../src/BlazorDX.Interop/ISchedulerInterop.cs)): JS only snaps the
  gesture to the day/half-hour and auto-scrolls at the edges, then reports one result; the
  move/create math and validation stay in C# (`ApplyMoveAsync` / `ApplyCreateAsync`). Only
  concrete events are draggable — recurrence occurrences carry no row key.

## Why (accessibility + non-negotiables)

- **ARIA role choice is deliberate, per view.** The Week/Day time grid uses
  `role="application"` because absolutely positioned event blocks do not map cleanly
  to `grid > row > gridcell`; the rationale is documented inline at
  [`DxScheduler.cs:238`](../../src/BlazorDX.Components/DxScheduler.cs). The Month view
  *does* fit, so it uses a real `role="grid"` with `role="row"`/`role="gridcell"` and
  `aria-colcount`/`aria-rowcount` — [`DxScheduler.cs:389`](../../src/BlazorDX.Components/DxScheduler.cs)
  and the per-week row wrapper at [`:415`](../../src/BlazorDX.Components/DxScheduler.cs).
  Both keep axe clean while preserving one keyboard model (ADR 0012).
- **2.1.2 — no keyboard trap.** The view switch's tabs and both grids carry `data-dx-nav-keys`
  instead of `@onkeydown:preventDefault`, which cancelled Tab too: the library's JS initializer
  cancels only the arrows, Home, End, PageUp, PageDown, Enter and Space on them, so Tab and
  Shift+Tab leave and those keys make no scroll of their own. The initializer then scrolls the page
  and the grid the least it can to keep the time grid's active slot in view. An event button
  inside a grid stops its `keydown` there (`@onkeydown:stopPropagation`): its keys act as on any
  button and never move the grid's active cell out of sight.
- **1.4.1 — never colour alone.** Event category is rendered as icon **+ text**, not
  colour: [`DxScheduler.cs:341`](../../src/BlazorDX.Components/DxScheduler.cs) (time grid)
  and [`:489`](../../src/BlazorDX.Components/DxScheduler.cs) (month).
- **1.4.3 contrast.** No fixed darkening keeps white text at 4.5:1 over any colour a consumer
  passes, so an event has a neutral body with dark text and shows its colour as an accent stripe
  (and the month view's dot) through a CSS variable:
  [`DxScheduler.cs:583`](../../src/BlazorDX.Components/DxScheduler.cs) (`EventAccent`).
- **4.1.3 announcements.** A polite `role=status` region announces the current view
  and range: [`DxScheduler.cs:193`](../../src/BlazorDX.Components/DxScheduler.cs).
- **Render mode (ADR 0013): InteractiveWebAssembly.** The scheduler is fine-grained
  and compute-heavy (per-keystroke navigation, overlap layout) — a server round-trip
  per interaction would regress it. ADR 0013 lists the scheduler explicitly under
  the interactive-WASM tier; ADR 0011 governs the future Rust layout kernel's profile.

### Verified by

bUnit unit tests cover view switching, multi-day/midnight events, the keyboard
navigation model, and the month grid's ARIA dimensions; axe checks the route
([`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs)).
