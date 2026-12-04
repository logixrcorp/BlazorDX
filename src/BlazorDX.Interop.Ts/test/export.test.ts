// export.ts under jsdom: the PNG's fonts (an SVG drawn as an image cannot load the page's fonts,
// so the export embeds them) and the print marks dx-export.css hides the rest of the page by.
// The real downloads, the PNG and the print CSS run in a browser in ExportE2ETests.

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

const FONT = new Uint8Array([0x77, 0x4f, 0x46, 0x32, 1, 2, 3]);   // "wOF2" and a few bytes

async function exported(): Promise<string> {
  let saved: Blob | undefined;
  URL.createObjectURL = vi.fn((blob: Blob) => {
    saved = blob;
    return "blob:export";
  });
  URL.revokeObjectURL = vi.fn();
  const { exportSvg } = await import("../src/export");
  expect(await exportSvg("chart", "chart.svg")).toBe(true);
  return (saved as Blob).text();
}

describe("export fonts", () => {
  beforeEach(() => {
    vi.resetModules();
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    document.head.innerHTML = `<style>
      @font-face { font-family: "Brand Sans"; src: url("/fonts/brand.woff2") format("woff2"); font-weight: 400; }
      @font-face { font-family: "Unused"; src: url("/fonts/unused.woff2"); }
    </style>`;
    document.body.innerHTML = `<div id="chart"><svg viewBox="0 0 100 50">
      <text x="10" y="20" style="font-family: 'Brand Sans', sans-serif">Mon</text></svg></div>`;
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    document.head.innerHTML = "";
    document.body.innerHTML = "";
  });

  it("embeds the same-origin font the chart's text uses, and only that one", async () => {
    const fetch = vi.fn(async () => ({ ok: true, blob: async () => new Blob([FONT], { type: "font/woff2" }) }));
    vi.stubGlobal("fetch", fetch);

    const svg = await exported();

    expect(fetch).toHaveBeenCalledTimes(1);
    expect(fetch).toHaveBeenCalledWith(new URL("/fonts/brand.woff2", document.baseURI).href);
    // jsdom's XMLSerializer repeats the root's xmlns, so the markup is matched rather than parsed.
    const style = /<style>(.*)<\/style><\/svg>$/s.exec(svg)?.[1] ?? "";
    expect(style).toContain("@font-face");
    expect(style).toContain("Brand Sans");
    expect(style).toContain(`url("data:font/woff2;base64,${btoa(String.fromCharCode(...FONT))}")`);
    expect(style).not.toContain("/fonts/brand.woff2");
  });

  it("finds a font declared inside @media, @supports or @layer", async () => {
    const fetch = vi.fn(async () => ({ ok: true, blob: async () => new Blob([FONT], { type: "font/woff2" }) }));
    vi.stubGlobal("fetch", fetch);
    for (const block of ["@media screen", "@supports (display: grid)", "@layer base"]) {
      vi.resetModules();
      fetch.mockClear();
      document.head.innerHTML = `<style>${block} {
        @font-face { font-family: "Brand Sans"; src: url("/fonts/brand.woff2"); } }</style>`;

      const svg = await exported();

      expect(fetch, block).toHaveBeenCalledWith(new URL("/fonts/brand.woff2", document.baseURI).href);
      expect(svg, block).toContain("data:font/woff2;base64,");
    }
  });

  it("finds a font in an @import-ed sheet, its url relative to that sheet", async () => {
    const fetch = vi.fn(async () => ({ ok: true, blob: async () => new Blob([FONT], { type: "font/woff2" }) }));
    vi.stubGlobal("fetch", fetch);
    document.head.innerHTML = `<style>@import url("/fonts/brand.css");</style>`;
    // jsdom does not load an @import, so its sheet is filled in by hand.
    const imported = (document.styleSheets[0].cssRules[0] as CSSImportRule).styleSheet as CSSStyleSheet;
    imported.insertRule(`@font-face { font-family: "Brand Sans"; src: url("brand.woff2"); }`);

    const svg = await exported();

    expect(fetch).toHaveBeenCalledWith(new URL("/fonts/brand.woff2", document.baseURI).href);
    expect(svg).toContain("data:font/woff2;base64,");
  });

  it("falls back to the system font when the fetch is blocked or fails", async () => {
    vi.stubGlobal("fetch", vi.fn(async () => {
      throw new TypeError("Refused to connect: Content Security Policy connect-src");
    }));
    expect(await exported()).not.toContain("<style");

    vi.resetModules();
    vi.stubGlobal("fetch", vi.fn(async () => ({ ok: false, blob: async () => new Blob([]) })));
    expect(await exported()).not.toContain("<style");
  });
});

describe("export transform", () => {
  beforeEach(() => {
    vi.resetModules();
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    document.body.innerHTML = `<div id="chart"><svg viewBox="0 0 100 50"><rect width="10" height="10"/></svg></div>`;
  });

  afterEach(() => {
    vi.restoreAllMocks();
    document.body.innerHTML = "";
  });

  // The clone already has the svg's on-screen (transformed) size, so applying a scale again
  // would shrink the chart into a corner of its own canvas.
  it("does not apply the svg's CSS scale a second time", async () => {
    (document.querySelector("svg") as SVGSVGElement).style.transform = "matrix(0.5, 0, 0, 0.5, 0, 0)";
    expect(await exported()).not.toContain("matrix(");
  });

  it("flips the marks inside the svg's box when the svg is mirrored (a combo chart under RTL)", async () => {
    (document.querySelector("svg") as SVGSVGElement).style.transform = "matrix(-1, 0, 0, 1, 0, 0)";
    expect(await exported()).toContain('<g transform="translate(100 0) scale(-1 1)">');
  });

  // Under RTL dx-chart.css anchors DxBarChart's horizontal category labels "start", their right edge
  // there; an image without the direction drew them LTR, from their anchor over the bars.
  it("keeps each text's direction, which decides the edge its text-anchor names", async () => {
    document.body.innerHTML = `<div id="chart"><svg viewBox="0 0 100 50">
      <text x="90" y="20" style="direction: rtl; text-anchor: start">Jan</text></svg></div>`;
    expect(await exported()).toMatch(/<text x="90" y="20" style="[^"]*direction:rtl;text-anchor:start/);
  });
});

// A pie's slice and a line series' key, as ChartSeries.RenderLegend draws them, under a 100-wide chart.
describe("export legend", () => {
  beforeEach(() => {
    vi.resetModules();
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
  });

  afterEach(() => {
    vi.restoreAllMocks();
    document.body.innerHTML = "";
  });

  async function legend(dir: string): Promise<string[]> {
    // jsdom has no dir="rtl" user-agent rule, so the direction is set as a style too.
    document.body.innerHTML = `<div id="chart" dir="${dir}" style="direction:${dir}"><svg viewBox="0 0 100 50"></svg>
      <ul class="dx-pie-legend"><li class="dx-pie-legend-item"><button><span class="dx-pie-swatch"></span>Email</button></li>
      <li class="dx-pie-legend-item"><button><svg class="dx-series-swatch-line"><line x1="1" x2="23"/></svg>Chat</button></li></ul></div>`;
    const svg = await exported();
    const square = /<rect x="([\d.]+)" y="[\d.]+" width="12"/.exec(svg)?.[1];
    const line = /<line x1="([\d.]+)" y1="[\d.]+" x2="([\d.]+)"/.exec(svg)?.slice(1) ?? [];
    const texts = [...svg.matchAll(/<text x="([\d.]+)"[^>]*style="([^"]*)"[^>]*>(\w+)</g)]
      .map((m) => `${m[3]} ${m[1]}${m[2].includes("direction:rtl") ? " rtl" : ""}`);
    return [`square ${square}`, `line ${line.join("-")}`, ...texts];
  }

  it("draws each key at the inline start and its text after it, in LTR", async () => {
    expect(await legend("ltr")).toEqual(["square 8", "line 8-32", "Email 28", "Chat 40"]);
  });

  // The page's RTL legend sits at the right, each key right of its text: an LTR image did not match it.
  it("mirrors the legend under RTL: keys at the right, each text ending beside its key", async () => {
    expect(await legend("rtl")).toEqual(["square 80", "line 92-68", "Email 72 rtl", "Chat 60 rtl"]);
  });
});

describe("print marks", () => {
  let printRegion: (id: string) => void;

  beforeEach(async () => {
    vi.resetModules();
    vi.spyOn(window, "print").mockImplementation(() => {});
    document.body.innerHTML = `<nav>menu</nav><main><p>intro</p>
      <section id="a"><h2>A</h2></section><div><section id="b"><h2>B</h2></section></div></main>`;
    ({ printRegion } = await import("../src/export"));
  });

  afterEach(() => {
    window.dispatchEvent(new Event("afterprint"));
    vi.restoreAllMocks();
    document.body.innerHTML = "";
  });

  const target = () => [...document.querySelectorAll("[data-dx-print-target]")].map((e) => e.id);
  const path = () => [...document.querySelectorAll("[data-dx-print-path]")].map((e) => e.tagName);

  it("marks the region and each of its ancestors, nothing else, and afterprint clears them", () => {
    printRegion("b");

    expect(window.print).toHaveBeenCalledTimes(1);
    expect(target()).toEqual(["b"]);
    expect(path()).toEqual(["HTML", "BODY", "MAIN", "DIV"]);

    window.dispatchEvent(new Event("afterprint"));
    expect(target()).toEqual([]);
    expect(path()).toEqual([]);
  });

  it("clears an earlier print's marks when afterprint never came", () => {
    printRegion("b");
    printRegion("a");

    expect(target()).toEqual(["a"]);
    expect(path()).toEqual(["HTML", "BODY", "MAIN"]);
  });

  it("marks the region's path again on beforeprint", () => {
    printRegion("a");
    const wrapper = document.createElement("article");
    (document.querySelector("nav") as HTMLElement).append(wrapper);
    wrapper.append(document.getElementById("a") as HTMLElement);

    window.dispatchEvent(new Event("beforeprint"));

    expect(target()).toEqual(["a"]);
    expect(path()).toEqual(["HTML", "BODY", "NAV", "ARTICLE"]);
  });

  it("does nothing for a region that is not on the page", () => {
    printRegion("missing");

    expect(window.print).not.toHaveBeenCalled();
    expect(path()).toEqual([]);
  });
});
