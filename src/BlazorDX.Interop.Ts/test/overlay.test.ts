// Regression coverage for a real bug: every overlay (Dialog, Sheet, CommandPalette,
// ContextMenu) used to register its own independent `document`-level Escape listener with no
// stacking concept, so nesting one overlay inside another (e.g. a context menu opened from a
// dialog) closed both on a single Escape press. Only the topmost (most-recently-opened,
// still-open) overlay should react.

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

describe("overlay Escape stacking", () => {
  beforeEach(() => {
    vi.resetModules();
    document.body.innerHTML = "";
  });

  afterEach(() => {
    document.body.innerHTML = "";
  });

  function addPanel(id: string): HTMLElement {
    const el = document.createElement("div");
    el.id = id;
    document.body.appendChild(el);
    return el;
  }

  it("Escape dismisses only the topmost of two nested overlays", async () => {
    const overlay = await import("../src/overlay");
    addPanel("outer");
    addPanel("inner");

    const outerDismiss = vi.fn();
    const innerDismiss = vi.fn();

    overlay.open("outer", "", false, false, true, false, outerDismiss);
    overlay.open("inner", "", false, false, true, false, innerDismiss);

    document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape" }));

    expect(innerDismiss).toHaveBeenCalledTimes(1);
    expect(outerDismiss).not.toHaveBeenCalled();
  });

  it("closing the topmost overlay lets Escape reach the next one down", async () => {
    const overlay = await import("../src/overlay");
    addPanel("outer");
    addPanel("inner");

    const outerDismiss = vi.fn();
    const innerDismiss = vi.fn();

    overlay.open("outer", "", false, false, true, false, outerDismiss);
    overlay.open("inner", "", false, false, true, false, innerDismiss);
    overlay.close("inner");

    document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape" }));

    expect(outerDismiss).toHaveBeenCalledTimes(1);
  });

  it("a topmost overlay opened with closeOnEsc:false swallows Escape instead of falling through", async () => {
    const overlay = await import("../src/overlay");
    addPanel("outer");
    addPanel("inner");

    const outerDismiss = vi.fn();
    const innerDismiss = vi.fn();

    overlay.open("outer", "", false, false, true, false, outerDismiss);
    overlay.open("inner", "", false, false, false, false, innerDismiss); // closeOnEsc: false

    document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape" }));

    expect(innerDismiss).not.toHaveBeenCalled();
    expect(outerDismiss).not.toHaveBeenCalled();
  });

  it("a single overlay still closes on Escape (no regression for the common case)", async () => {
    const overlay = await import("../src/overlay");
    addPanel("solo");

    const dismiss = vi.fn();
    overlay.open("solo", "", false, false, true, false, dismiss);

    document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape" }));

    expect(dismiss).toHaveBeenCalledTimes(1);
  });
});

// DX-17: closing removed the panel with focus in it, so focus fell to the page body (WCAG 2.4.3).
describe("overlay focus return", () => {
  beforeEach(() => {
    vi.resetModules();
    document.body.innerHTML = '<button id="opener">Open</button><button id="other">Other</button><div id="panel"><button id="item">Item</button></div>';
  });

  const tick = () => new Promise((resolve) => setTimeout(resolve, 0));
  const byId = (id: string) => document.getElementById(id) as HTMLElement;

  it("gives focus back to what had it when the overlay opened, once focus is in the closing panel or lost", async () => {
    const overlay = await import("../src/overlay");
    byId("opener").focus();
    overlay.open("panel", "", false, false, true, false, vi.fn());
    byId("item").focus();
    overlay.close("panel");
    await tick();
    expect(document.activeElement).toBe(byId("opener"));

    overlay.open("panel", "", false, false, true, false, vi.fn());
    byId("panel").remove(); // focus falls to the body with the panel
    overlay.close("panel");
    await tick();
    expect(document.activeElement).toBe(byId("opener"));
  });

  it("falls back to the trigger when a click did not focus it, and leaves focus that Tab moved on", async () => {
    const overlay = await import("../src/overlay");
    overlay.open("panel", "opener", false, false, true, false, vi.fn()); // nothing focused (WebKit's click)
    byId("item").focus();
    overlay.close("panel");
    byId("other").focus(); // Tab's own move lands after the keydown that closed it
    await tick();
    expect(document.activeElement).toBe(byId("other"));

    byId("other").blur();
    overlay.open("panel", "opener", false, false, true, false, vi.fn());
    byId("item").focus();
    overlay.close("panel");
    await tick();
    expect(document.activeElement).toBe(byId("opener"));
  });

  it("with no trigger, takes the element the opening press or key came from when focus is not on it", async () => {
    const overlay = await import("../src/overlay");
    byId("opener").dispatchEvent(new Event("pointerdown", { bubbles: true })); // WebKit's click focuses no button
    expect(document.activeElement).toBe(document.body);
    overlay.open("panel", "", false, false, true, false, vi.fn());
    byId("item").focus();
    overlay.close("panel");
    await tick();
    expect(document.activeElement).toBe(byId("opener"));

    byId("opener").dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", bubbles: true }));
    byId("item").focus(); // an autofocus control can take focus into the panel before it opens
    overlay.open("panel", "", false, false, true, false, vi.fn());
    overlay.close("panel");
    await tick();
    expect(document.activeElement).toBe(byId("opener"));
  });

  it("takes the trigger when a click focused an ancestor of it, and refocuses it from an ancestor of the panel", async () => {
    const overlay = await import("../src/overlay");
    document.body.innerHTML = '<main id="main" tabindex="-1"><button id="opener">Open</button><div id="panel"><p id="text">Text</p></div></main>';
    byId("main").focus(); // Safari and Firefox on macOS focus <main tabindex="-1">, not the clicked button
    overlay.open("panel", "opener", false, false, true, false, vi.fn());
    byId("main").focus(); // a click on the panel's text focuses its nearest focusable ancestor
    overlay.close("panel");
    await tick();
    expect(document.activeElement).toBe(byId("opener"));
  });

  // Firefox in BlazorDX #35's CI: DxDatePicker opened from the keyboard, a click on its month heading focused
  // <main tabindex="-1">, and Escape closed it, but the panel's exit timer fired before this check, so the
  // detached panel had no ancestor and focus stayed on <main>. With no exit animation it is gone first too.
  it("refocuses the trigger from the ancestor a click on the panel's text focused, though the panel is gone by then", async () => {
    const overlay = await import("../src/overlay");
    document.body.innerHTML =
      '<main id="main" tabindex="-1"><button id="opener">Open</button><div id="panel"><span id="text">December 2026</span><div id="grid" tabindex="0"></div></div></main>';
    byId("opener").focus();
    overlay.open("panel", "opener", false, false, true, true, vi.fn());
    byId("grid").focus();
    await tick(); // the outside-click listener is armed
    byId("text").dispatchEvent(new MouseEvent("mousedown", { bubbles: true }));
    byId("main").focus(); // the mousedown's own focus move, to the text's nearest focusable ancestor
    overlay.close("panel"); // Escape
    byId("panel").remove();
    await tick();
    expect(document.activeElement).toBe(byId("opener"));
  });

  it("leaves focus on the body after a click on the page closed it", async () => {
    const overlay = await import("../src/overlay");
    byId("opener").focus();
    overlay.open("panel", "", false, false, true, true, () => overlay.close("panel"));
    await tick(); // the outside-click listener is armed a tick after opening
    byId("opener").blur(); // the click's mousedown on the background takes focus
    document.body.dispatchEvent(new MouseEvent("mousedown", { bubbles: true }));
    await tick();
    expect(document.activeElement).toBe(document.body);
  });

  // DX-20: a chart's tooltip opens on hover while a control has focus; a click on the page then puts
  // focus on the body, and the tooltip's close must not take it back to that control.
  it("with returnFocus false, closing leaves focus where it is", async () => {
    const overlay = await import("../src/overlay");
    byId("opener").focus();
    overlay.open("panel", "", false, false, true, false, vi.fn(), false);
    byId("opener").blur(); // a click on the page's background
    overlay.close("panel");
    await tick();
    expect(document.activeElement).toBe(document.body);
  });
});

// DX-37: a dialog's "Check out" button gives way to "Check in", and focus fell to the page behind the modal.
describe("overlay focus trap", () => {
  const byId = (id: string) => document.getElementById(id) as HTMLElement;
  let overlay: typeof import("../src/overlay");

  beforeEach(async () => {
    vi.resetModules();
    overlay = await import("../src/overlay");
    vi.spyOn(HTMLElement.prototype, "offsetParent", "get").mockReturnValue(document.body); // jsdom has none
    document.body.innerHTML =
      '<div id="panel"><button id="first">Close</button><p id="actions"><button id="out">Check out</button></p><button id="last">Help</button></div>';
    overlay.open("panel", "", true, false, true, false, vi.fn());
    byId("out").focus();
  });

  afterEach(() => {
    overlay.close("panel");
    vi.restoreAllMocks();
  });

  it("keeps focus on the panel when the focused control goes away, and Tab goes on from where that was", async () => {
    for (const [shiftKey, next] of [[false, "in"], [true, "first"]] as const) {
      byId("actions").innerHTML = '<button id="in">Check in</button>';
      await vi.waitFor(() => expect(document.activeElement).toBe(byId("panel")));

      byId("panel").dispatchEvent(new KeyboardEvent("keydown", { key: "Tab", shiftKey, cancelable: true }));
      expect(document.activeElement).toBe(byId(next));
      byId("in").focus();
    }
  });

  it("leaves focus to a popup in the panel that returns it to its trigger", async () => {
    byId("actions").insertAdjacentHTML("beforeend", '<div id="popup"><button id="item">Item</button></div>');
    overlay.open("popup", "out", false, false, true, false, vi.fn());
    byId("item").focus();
    overlay.close("popup");
    byId("popup").remove();
    await vi.waitFor(() => expect(document.activeElement).toBe(byId("out")));
  });
});
