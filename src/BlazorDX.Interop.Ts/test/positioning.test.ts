// A floating element whose content renders after it opened (a chart inside a chart's tooltip, DX-20)
// grows; placed above its anchor, it grew down over it. attach() re-places it when its size changes.

import { afterEach, describe, expect, it, vi } from "vitest";

describe("anchored positioning", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    document.body.innerHTML = "";
  });

  function box(el: HTMLElement, top: number, height: number): void {
    el.getBoundingClientRect = () => new DOMRect(100, top, 80, height);
  }

  it("re-places a floating element above its anchor when it grows, until detached", async () => {
    let resized: () => void = () => {};
    const disconnect = vi.fn();
    vi.stubGlobal(
      "ResizeObserver",
      class {
        constructor(callback: () => void) {
          resized = callback;
        }
        observe(): void {}
        disconnect = disconnect;
      },
    );
    const { attach, detach } = await import("../src/positioning");
    document.body.innerHTML = '<div id="anchor"></div><div id="tip"></div>';
    const anchor = document.getElementById("anchor") as HTMLElement;
    const tip = document.getElementById("tip") as HTMLElement;
    box(anchor, 500, 40);
    box(tip, 0, 30);

    attach("tip", "anchor", "top", "center", 8);
    expect(tip.style.top).toBe("462px");

    box(tip, 0, 200);
    resized();
    expect(tip.style.top).toBe("292px");

    detach("tip");
    expect(disconnect).toHaveBeenCalledTimes(1);
  });
});
