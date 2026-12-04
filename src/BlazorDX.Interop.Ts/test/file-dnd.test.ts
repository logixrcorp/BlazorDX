// Regression coverage for a real bug: wiring was kept in one map keyed by element id, so a
// folder row, registered as a drag source and then as a drop target under the same id, lost
// its drag wiring to the second call. Folders could be dropped on but never dragged.

import { beforeEach, describe, expect, it, vi } from "vitest";

describe("file-dnd roles", () => {
  beforeEach(() => {
    vi.resetModules();
    document.body.innerHTML = "";
  });

  function addRow(id: string): HTMLElement {
    const el = document.createElement("div");
    el.id = id;
    document.body.appendChild(el);
    return el;
  }

  // jsdom has no DragEvent or DataTransfer; a plain event carrying a minimal store stands in.
  function drag(type: string, el: HTMLElement, store: Map<string, string>): void {
    const event = new Event(type, { bubbles: true, cancelable: true });
    Object.defineProperty(event, "dataTransfer", {
      value: {
        types: [...store.keys()],
        files: [],
        setData: (k: string, v: string) => store.set(k, v),
        getData: (k: string) => store.get(k) ?? "",
      },
    });
    el.dispatchEvent(event);
  }

  it("a folder row is both a drag source and a drop target", async () => {
    const dnd = await import("../src/file-dnd");
    const folder = addRow("row-0");
    const other = addRow("row-1");
    const onMove = vi.fn();

    dnd.registerDraggable("row-0");
    dnd.registerDropTarget("row-0", onMove, () => {});
    dnd.registerDraggable("row-1");
    dnd.registerDropTarget("row-1", onMove, () => {});
    expect(folder.getAttribute("draggable")).toBe("true");

    const store = new Map<string, string>();
    drag("dragstart", folder, store);
    drag("drop", other, store);
    expect(onMove).toHaveBeenCalledExactlyOnceWith("row-0", "row-1");

    // Registering a role again replaces only that role, and keeps a single listener.
    dnd.registerDraggable("row-0");
    dnd.registerDropTarget("row-1", onMove, () => {});
    drag("drop", other, store);
    expect(onMove).toHaveBeenCalledTimes(2);

    dnd.unregister("row-0");
    expect(folder.hasAttribute("draggable")).toBe(false);
  });

  it("unregistering a stale id leaves the row that moved to a new id wired", async () => {
    const dnd = await import("../src/file-dnd");
    const row = addRow("row-2");
    dnd.registerDraggable("row-2");

    // The row above it went away: this row is now row-1, and row-2 is stale.
    row.id = "row-1";
    dnd.registerDraggable("row-1");
    dnd.unregister("row-2");

    expect(row.getAttribute("draggable")).toBe("true");
  });
});
