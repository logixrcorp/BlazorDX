// Regression coverage for IN-01 (scheduler drag). jsdom has no layout, so each element's box is stubbed. Bugs pinned:
// a re-render re-registered the grid and dropped a drag in progress; pointercancel (a touch pan) committed a move;
// edge auto-scroll measured the whole document, not the viewport, and never tried the grid's own scroll pane;
// in RTL the day columns were read left to right.

import { beforeEach, describe, expect, it, vi } from "vitest";

type Box = { left: number; top: number; right: number; bottom: number };

function boxed<T extends HTMLElement>(el: T, box: Box): T {
  el.getBoundingClientRect = () => ({ ...box, x: box.left, y: box.top, width: box.right - box.left, height: box.bottom - box.top, toJSON: () => box });
  return el;
}

function pointer(type: string, el: Element, clientX: number, clientY: number): void {
  el.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, button: 0, pointerId: 1, clientX, clientY }));
}

describe("scheduler drag", () => {
  let frames: FrameRequestCallback[];

  beforeEach(() => {
    vi.resetModules();
    document.body.innerHTML = "";
    document.dir = "";
    Reflect.deleteProperty(document.documentElement, "getBoundingClientRect");
    frames = [];
    vi.stubGlobal("requestAnimationFrame", (cb: FrameRequestCallback) => frames.push(cb));
    vi.stubGlobal("cancelAnimationFrame", () => {});
  });

  // A grid with two 100 px day columns from 08:00 at 40 px an hour, and an event block (row 3) at 09:00 in the first.
  function grid(rtl = false): { grid: HTMLElement; block: HTMLElement } {
    const root = boxed(document.createElement("div"), { left: 0, top: 0, right: 200, bottom: 400 });
    root.id = "g";
    const cols = [0, 1].map((i) => {
      const left = rtl ? 100 - i * 100 : i * 100;
      const col = boxed(document.createElement("div"), { left, top: 0, right: left + 100, bottom: 400 });
      col.className = "dx-sched-col";
      root.appendChild(col);
      return col;
    });
    const left = rtl ? 100 : 0;
    const block = boxed(document.createElement("button"), { left, top: 40, right: left + 100, bottom: 80 });
    block.className = "dx-sched-event";
    block.dataset.dxKey = "3";
    cols[0].appendChild(block);
    document.body.appendChild(root);
    return { grid: root, block };
  }

  it("a re-render mid-drag keeps the gesture, and later geometry applies", async () => {
    const sched = await import("../src/scheduler");
    const { block } = grid();
    const onDrag = vi.fn();
    sched.registerTimeGrid("g", 2, 8, 18, 40, onDrag);

    pointer("pointerdown", block, 50, 50);
    pointer("pointermove", block, 150, 90);
    sched.registerTimeGrid("g", 2, 8, 18, 40, onDrag);   // a parent re-render during the drag
    pointer("pointerup", block, 150, 90);

    expect(onDrag).toHaveBeenCalledOnce();
    expect(JSON.parse(onDrag.mock.calls[0][0])).toMatchObject({ kind: "move", sourceIndex: 3, dayIndex: 1, startHour: 10 });
    expect(block.style.transform).toBe("");

    sched.registerTimeGrid("g", 2, 8, 18, 80, onDrag);   // HourHeight changed
    pointer("pointerdown", block, 50, 50);
    pointer("pointermove", block, 50, 90);
    pointer("pointerup", block, 50, 90);
    expect(JSON.parse(onDrag.mock.calls[1][0])).toMatchObject({ dayIndex: 0, startHour: 9 });
  });

  it("pointercancel aborts the drag instead of committing it", async () => {
    const sched = await import("../src/scheduler");
    const { block } = grid();
    const onDrag = vi.fn();
    sched.registerTimeGrid("g", 2, 8, 18, 40, onDrag);

    pointer("pointerdown", block, 50, 50);
    pointer("pointermove", block, 50, 70);
    pointer("pointercancel", block, 0, 0);   // the browser took the touch for a pan

    expect(onDrag).not.toHaveBeenCalled();
    expect(block.style.transform).toBe("");
    expect(block.classList.contains("dx-sched-event-dragging")).toBe(false);
  });

  it("edge auto-scroll scrolls the page at the viewport's bottom edge", async () => {
    const sched = await import("../src/scheduler");
    const { block } = grid();
    boxed(document.documentElement, { left: 0, top: 0, right: 200, bottom: 3000 });   // a page taller than the window
    document.documentElement.scrollTop = 0;
    sched.registerTimeGrid("g", 2, 8, 18, 40, vi.fn());

    pointer("pointerdown", block, 50, 50);
    pointer("pointermove", block, 50, window.innerHeight - 10);
    frames.shift()?.(0);

    expect(document.documentElement.scrollTop).toBeGreaterThan(0);
  });

  it("edge auto-scroll scrolls the grid when the grid is its own scroll pane", async () => {
    const sched = await import("../src/scheduler");
    const { grid: pane, block } = grid();
    pane.style.overflowY = "auto";
    Object.defineProperty(pane, "scrollHeight", { value: 1000 });
    Object.defineProperty(pane, "clientHeight", { value: 400 });
    sched.registerTimeGrid("g", 2, 8, 18, 40, vi.fn());

    pointer("pointerdown", block, 50, 50);
    pointer("pointermove", block, 50, 390);
    frames.shift()?.(0);

    expect(pane.scrollTop).toBeGreaterThan(0);
  });

  it("in RTL a drop lands on the day column under the pointer", async () => {
    const sched = await import("../src/scheduler");
    document.dir = "rtl";
    const { block } = grid(true);   // day 0 is the right-hand column
    const onDrag = vi.fn();
    sched.registerTimeGrid("g", 2, 8, 18, 40, onDrag);

    pointer("pointerdown", block, 150, 50);
    pointer("pointermove", block, 50, 50);
    pointer("pointerup", block, 50, 50);

    expect(JSON.parse(onDrag.mock.calls[0][0])).toMatchObject({ dayIndex: 1 });
  });
});
