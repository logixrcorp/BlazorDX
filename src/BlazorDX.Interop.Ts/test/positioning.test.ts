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

  // A chart's tooltip opened from the keyboard stays open while the page scrolls: once its mark has left the viewport,
  // or a zoom has panned it out of its svg, it hides rather than wait at the viewport's edge over other content.
  it("hides a chart's tooltip while its mark is out of sight, and only a chart's", async () => {
    const { attach, detach } = await import("../src/positioning");
    document.body.innerHTML =
      '<svg id="chart"><rect id="mark"></rect></svg><div id="tip" data-dx-hide-away></div><div id="pop"></div>';
    const chart = document.getElementById("chart") as unknown as HTMLElement;
    const mark = document.getElementById("mark") as unknown as HTMLElement;
    const tip = document.getElementById("tip") as HTMLElement;
    const pop = document.getElementById("pop") as HTMLElement;
    box(chart, 100, 300);
    box(tip, 0, 30);
    box(pop, 0, 30);
    const at = (top: number) => {
      box(mark, top, 20);
      window.dispatchEvent(new Event("scroll"));
    };

    box(mark, 200, 20);
    attach("tip", "mark", "top", "center", 8);
    attach("pop", "mark", "top", "center", 8);
    expect(tip.style.visibility).toBe("");

    box(chart, -900, 300);
    at(-800); // scrolled above the viewport
    expect(tip.style.visibility).toBe("hidden");
    expect(pop.style.visibility).toBe("");

    box(chart, 100, 300);
    at(450); // inside the viewport, but panned below its svg
    expect(tip.style.visibility).toBe("hidden");

    at(380); // back in view
    expect(tip.style.visibility).toBe("");
    // The tooltip names its mark, for the keyboard's Ctrl+H on a mark scrolled away (BlazorDX.Components.lib.module.js).
    expect(tip.dataset.dxAnchor).toBe("mark");
    expect(pop.dataset.dxAnchor).toBeUndefined();
    detach("tip");
    detach("pop");
  });

  // New data redraws a chart's marks under its open tooltip (a cross-filter changes a bar's height): the tooltip
  // follows its mark, where it stayed where it was placed, until detached.
  it("re-places a tooltip when its mark's svg changes", async () => {
    const { attach, detach } = await import("../src/positioning");
    document.body.innerHTML = '<svg id="chart"><rect id="mark"></rect></svg><div id="tip" data-dx-hide-away></div>';
    const mark = document.getElementById("mark") as unknown as HTMLElement;
    const tip = document.getElementById("tip") as HTMLElement;
    box(document.getElementById("chart") as unknown as HTMLElement, 100, 600);
    box(tip, 0, 30);
    box(mark, 500, 40);
    attach("tip", "mark", "top", "center", 8);
    expect(tip.style.top).toBe("462px");

    box(mark, 300, 240);
    mark.setAttribute("height", "240");
    await Promise.resolve();
    expect(tip.style.top).toBe("262px");

    detach("tip");
    box(mark, 200, 340);
    mark.setAttribute("height", "340");
    await Promise.resolve();
    expect(tip.style.top).toBe("262px");
  });

  // A zoom draws a map's region larger than the map: the tooltip goes over the part of the region the svg shows, not
  // over the middle of its whole box, which the svg cuts off and the viewport's edge would clamp. A popover keeps the box.
  it("places a chart's tooltip by the part of its mark that shows", async () => {
    const { attach, detach } = await import("../src/positioning");
    document.body.innerHTML =
      '<svg id="chart"><path id="mark"></path></svg><div id="tip" data-dx-hide-away></div><div id="pop"></div>';
    (document.getElementById("chart") as unknown as HTMLElement).getBoundingClientRect = () => new DOMRect(100, 300, 300, 300);
    (document.getElementById("mark") as unknown as HTMLElement).getBoundingClientRect = () => new DOMRect(200, -400, 1000, 800);
    const tip = document.getElementById("tip") as HTMLElement;
    const pop = document.getElementById("pop") as HTMLElement;
    box(tip, 0, 30);
    box(pop, 0, 30);

    attach("tip", "mark", "top", "center", 8);
    attach("pop", "mark", "top", "center", 8);
    // The shown part is 200..400 across and 300..400 down: the tooltip above it, centred on it.
    expect([tip.style.left, tip.style.top, tip.style.visibility]).toEqual(["260px", "262px", ""]);
    expect(pop.style.top).toBe("408px"); // no room above the whole box: below it
    detach("tip");
    detach("pop");
  });

  // A hidden series renumbers a chart's marks: the open tooltip's id now names another element, and the one it was
  // placed against is gone. The tooltip follows the id, where it was placed against the removed element, at the
  // viewport's corner; and it hides while no element has the id.
  it("follows its anchor's id to the element that has it now", async () => {
    const { attach, detach } = await import("../src/positioning");
    document.body.innerHTML = '<svg id="chart"><rect id="mark"></rect></svg><div id="tip" data-dx-hide-away></div>';
    box(document.getElementById("chart") as unknown as HTMLElement, 100, 600);
    const tip = document.getElementById("tip") as HTMLElement;
    box(tip, 0, 30);
    box(document.getElementById("mark") as unknown as HTMLElement, 500, 40);
    attach("tip", "mark", "top", "center", 8);
    expect(tip.style.top).toBe("462px");

    document.getElementById("mark")?.remove();
    const circle = document.createElementNS("http://www.w3.org/2000/svg", "circle");
    circle.id = "mark";
    box(circle as unknown as HTMLElement, 300, 10);
    document.getElementById("chart")?.append(circle);
    window.dispatchEvent(new Event("scroll"));
    expect([tip.style.top, tip.style.visibility]).toEqual(["262px", ""]);

    circle.remove();
    window.dispatchEvent(new Event("scroll"));
    expect(tip.style.visibility).toBe("hidden");
    detach("tip");
  });
});

// A chart in a region that scrolls sideways (the sales report's, on a phone): the region clips a mark the viewport and
// the svg would still show, and its tooltip hides until the region scrolls the mark back.
describe("a chart's tooltip in a scrolling region", () => {
  it("hides while the region clips its mark", async () => {
    const { attach, detach } = await import("../src/positioning");
    document.body.innerHTML =
      '<div id="region" style="overflow-x: auto"><svg id="chart"><rect id="mark"></rect></svg></div>'
      + '<div id="tip" data-dx-hide-away></div>';
    const at = (id: string, left: number, width: number) => {
      (document.getElementById(id) as HTMLElement).getBoundingClientRect = () => new DOMRect(left, 100, width, 300);
    };
    at("region", 40, 240);
    at("chart", 40, 450);
    at("tip", 0, 30);
    const tip = document.getElementById("tip") as HTMLElement;

    at("mark", 300, 60); // in the viewport and the svg, right of the region
    attach("tip", "mark", "top", "center", 8);
    expect(tip.style.visibility).toBe("hidden");

    at("chart", -60, 450);
    at("mark", 200, 60); // the region scrolled it back
    window.dispatchEvent(new Event("scroll"));
    expect(tip.style.visibility).toBe("");
    detach("tip");
  });
});
