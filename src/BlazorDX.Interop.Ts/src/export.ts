// Chart export (SVG, PNG) for DxChartExport and region printing for DxPrintRegion.
// Charts are styled by dx-chart.css, which a downloaded SVG does not carry, so the export
// copies each element's computed paint and text properties into the clone's inline style.

const SVG_NS = "http://www.w3.org/2000/svg";

// direction goes with text-anchor: under RTL "start" is a text's right edge, as on the page.
const INLINED = [
  "fill", "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-opacity", "stroke-dasharray",
  "stroke-linecap", "stroke-linejoin", "paint-order", "opacity", "visibility", "display", "font-family", "font-size",
  "font-weight", "font-style", "direction", "text-anchor", "dominant-baseline", "stop-color",
  "stop-opacity",
];

function save(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = fileName;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  URL.revokeObjectURL(url);
}

// The first non-transparent background behind the element, so the export looks as it does on
// the page (light text on a dark theme stays readable). White when nothing paints one.
function background(element: Element): string {
  for (let e: Element | null = element; e !== null; e = e.parentElement) {
    const color = getComputedStyle(e).backgroundColor;
    if (color !== "transparent" && color !== "rgba(0, 0, 0, 0)") {
      return color;
    }
  }
  return "#ffffff";
}

interface Serialized {
  markup: string;
  width: number;
  height: number;
  background: string;
}

function node(name: string, attributes: Record<string, string | number>): SVGElement {
  const e = document.createElementNS(SVG_NS, name);
  for (const [key, value] of Object.entries(attributes)) {
    e.setAttribute(key, String(value));
  }
  return e;
}

// Pie, stacked bar, radar, multi-series bar and line, and combo charts name their slices or
// series only in an HTML .dx-pie-legend beside the svg, so each shown entry is drawn under the
// chart as its key and its text: a square in the swatch's colour, or for a line series a short
// stroke in its colour and dash pattern. A hidden entry's slice or series is not drawn, so
// neither is the entry. Under RTL the page's legend sits at the right, each key right of its text,
// so the image's is mirrored to match.
// ponytail: one entry per row under the chart whatever the page's legend layout; columns if long legends matter.
function withLegend(container: Element, chart: SVGElement, width: number, height: number, fill: string) {
  const entries = [...container.querySelectorAll(".dx-pie-legend-item:not(.dx-pie-legend-hidden)")];
  if (entries.length === 0) {
    return { root: chart, width, height };
  }
  const row = 22;
  const pad = 8;
  const widest = Math.max(...entries.map((e) => (e.querySelector("button") ?? e).getBoundingClientRect().width));
  const fullWidth = Math.max(width, widest + 2 * pad);
  const fullHeight = height + pad + entries.length * row;
  const root = node("svg", { xmlns: SVG_NS, width: fullWidth, height: fullHeight, viewBox: `0 0 ${fullWidth} ${fullHeight}` });
  root.append(node("rect", { width: "100%", height: "100%", fill }), chart);
  entries.forEach((entry, i) => {
    const middle = height + pad + i * row + row / 2;
    const line = entry.querySelector(".dx-series-swatch-line line");
    const stroke = line ? getComputedStyle(line) : null;
    const swatch = entry.querySelector(".dx-pie-swatch, .dx-pie-legend-swatch");
    const font = getComputedStyle(entry);
    const rtl = font.direction === "rtl";
    // An x measured from the canvas's inline start, and the left of a box that wide.
    const at = (x: number, wide = 0) => (rtl ? fullWidth - x - wide : x);
    // RTL text starts at its right edge, so either way the label starts beside its key.
    const label = node("text", {
      x: at(pad + (stroke ? 32 : 20)),
      y: middle,
      style: `fill:${font.color};font-family:${font.fontFamily};font-size:${font.fontSize};${rtl ? "direction:rtl;" : ""}dominant-baseline:central`,
    });
    label.textContent = entry.textContent?.trim() ?? "";
    const key = stroke
      ? node("line", {
        x1: at(pad), y1: middle, x2: at(pad + 24), y2: middle,
        stroke: stroke.stroke, "stroke-width": stroke.strokeWidth, "stroke-dasharray": stroke.strokeDasharray,
      })
      : node("rect", {
        x: at(pad, 12), y: middle - 6, width: 12, height: 12, rx: 3,
        fill: swatch ? getComputedStyle(swatch).backgroundColor : "none",
      });
    root.append(key, label);
  });
  return { root, width: fullWidth, height: fullHeight };
}

// A chart may draw text as HTML inside its image (the role="img" or "application" element holding
// the svg): a combo chart's value axes and category labels. Each such text is drawn as an svg
// <text> centred where it sits on screen, the canvas widened to hold it, and the svg's own CSS
// mirror (a combo chart's marks under dir="rtl") is kept, so the image matches the page in LTR and
// RTL. Only a mirror: the clone already has the svg's on-screen size, so a scale would apply twice.
// ponytail: a label the page wraps onto two lines exports on one; split it per line box if long labels matter.
function withHtmlText(container: Element, svg: SVGSVGElement, clone: SVGSVGElement, width: number, height: number, fill: string) {
  const box = svg.getBoundingClientRect();
  const image = svg.closest('[role="img"], [role="application"]');
  const texts: { text: string; rect: DOMRect; font: CSSStyleDeclaration }[] = [];
  if (image !== null && image !== svg && container.contains(image)) {
    const walker = document.createTreeWalker(image, NodeFilter.SHOW_TEXT);
    for (let n = walker.nextNode(); n !== null; n = walker.nextNode()) {
      const text = n.textContent?.trim() ?? "";
      if (text === "" || n.parentElement === null || n.parentElement.closest("svg") !== null) {
        continue;
      }
      const range = document.createRange();
      range.selectNodeContents(n);
      const rect = range.getBoundingClientRect();
      if (rect.width > 0) {
        texts.push({ text, rect, font: getComputedStyle(n.parentElement) });
      }
    }
  }
  const mirrored = getComputedStyle(svg).transform.startsWith("matrix(-1, 0, 0, 1,");
  if (texts.length === 0 && !mirrored) {
    return { root: clone, width, height };
  }

  const left = Math.min(0, ...texts.map((t) => t.rect.left - box.left));
  const top = Math.min(0, ...texts.map((t) => t.rect.top - box.top));
  const fullWidth = Math.max(width, ...texts.map((t) => t.rect.right - box.left)) - left;
  const fullHeight = Math.max(height, ...texts.map((t) => t.rect.bottom - box.top)) - top;
  // A mirror flips the marks within the svg's box, wherever its transform-origin is.
  const marks = node("g", { transform: mirrored ? `translate(${width - left} ${-top}) scale(-1 1)` : `translate(${-left} ${-top})` });
  marks.append(clone);
  const root = node("svg", { xmlns: SVG_NS, width: fullWidth, height: fullHeight, viewBox: `0 0 ${fullWidth} ${fullHeight}` });
  root.append(node("rect", { width: "100%", height: "100%", fill }), marks);
  texts.forEach(({ text, rect, font }) => {
    const label = node("text", {
      x: rect.left + rect.width / 2 - box.left - left,
      y: rect.top + rect.height / 2 - box.top - top,
      style: `fill:${font.color};font-family:${font.fontFamily};font-size:${font.fontSize};font-weight:${font.fontWeight};text-anchor:middle;dominant-baseline:central`,
    });
    label.textContent = text;
    root.append(label);
  });
  return { root, width: fullWidth, height: fullHeight };
}

// An SVG drawn as an image cannot load fonts from the page, so the @font-face rules of the
// families the export's text uses go inside it, each font fetched and embedded as a data URL.
// A rule the page cannot read (a cross-origin stylesheet, such as Google Fonts') or a font the
// fetch cannot reach (a CSP connect-src without the font's host) is skipped, and that text falls
// back to a system font, as it did before. Self-hosted fonts embed.
// ponytail: every face of a used family embeds (all weights and subsets); only the weights used if file size matters.
async function fontFaces(root: SVGElement): Promise<string> {
  const family = (name: string) => name.trim().replace(/^["']|["']$/g, "").toLowerCase();
  const families = new Set<string>();
  for (const t of root.querySelectorAll("text")) {
    for (const f of t.style.fontFamily.split(",")) {
      families.add(family(f));
    }
  }
  const faces: Promise<string>[] = [];
  // Into @import-ed sheets and @media, @supports and @layer blocks too; reading a cross-origin
  // sheet's rules throws, and that sheet is skipped.
  const walk = (sheet: CSSStyleSheet, rules: CSSRuleList): void => {
    for (const rule of rules) {
      if (rule instanceof CSSImportRule) {
        try {
          const imported = rule.styleSheet;
          if (imported !== null) {
            walk(imported, imported.cssRules);
          }
        } catch {
          // Cross-origin, or failed to load.
        }
      } else if ("cssRules" in rule) {
        walk(sheet, (rule as CSSGroupingRule).cssRules);
      }
      if (!(rule instanceof CSSFontFaceRule) || !families.has(family(rule.style.getPropertyValue("font-family")))) {
        continue;
      }
      const src = rule.style.getPropertyValue("src");
      const urls = [...src.matchAll(/url\(\s*(["']?)(.*?)\1\s*\)/g)].map((m) => new URL(m[2], sheet.href ?? document.baseURI).href);
      faces.push((async () => {
        for (const url of urls) {
          try {
            const response = await fetch(url);
            if (response.ok) {
              const data = await dataUrl(await response.blob());
              return rule.cssText.replace(src, () => `url("${data}")`);
            }
          } catch {
            // Blocked by the CSP or unreachable: try the rule's next source.
          }
        }
        return "";
      })());
    }
  };
  for (const sheet of document.styleSheets) {
    try {
      walk(sheet, sheet.cssRules);
    } catch {
      // A cross-origin sheet (Google Fonts' CSS, say): its rules cannot be read.
    }
  }
  return (await Promise.all(faces)).join("");
}

function dataUrl(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result as string);
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(blob);
  });
}

async function serialize(containerId: string): Promise<Serialized | null> {
  const container = document.getElementById(containerId);
  const svg = container?.querySelector("svg");
  if (!container || !svg) {
    return null;
  }

  const box = svg.getBoundingClientRect();
  const view = svg.viewBox.baseVal;
  // Unrounded, so the size keeps the viewBox's aspect ratio and nothing is letterboxed.
  const width = box.width || view?.width || 300;
  const height = box.height || view?.height || 150;

  const clone = svg.cloneNode(true) as SVGSVGElement;
  const source = [svg, ...svg.querySelectorAll("*")];
  const target = [clone, ...clone.querySelectorAll("*")];
  source.forEach((element, i) => {
    const computed = getComputedStyle(element);
    const style = INLINED
      .map((name) => [name, computed.getPropertyValue(name)])
      // A gradient's url() is left to the element's own fill="url(#id)" attribute, which
      // resolves inside the clone; a computed url() may name the page's address instead.
      .filter(([, value]) => value !== "" && !value.includes("url("))
      .map(([name, value]) => `${name}:${value}`)
      .join(";");
    target[i].setAttribute("style", style);
  });

  clone.setAttribute("xmlns", SVG_NS);
  clone.setAttribute("width", String(width));
  clone.setAttribute("height", String(height));
  const fill = background(svg);
  const area = view?.width ? [view.x, view.y, view.width, view.height] : [0, 0, "100%", "100%"];
  clone.insertBefore(node("rect", { x: area[0], y: area[1], width: area[2], height: area[3], fill }), clone.firstChild);

  const labelled = withHtmlText(container, svg, clone, width, height, fill);
  const drawn = withLegend(container, labelled.root, labelled.width, labelled.height, fill);
  const faces = await fontFaces(drawn.root);
  if (faces !== "") {
    const style = node("style", {});
    style.textContent = faces;
    drawn.root.append(style);
  }
  return { markup: new XMLSerializer().serializeToString(drawn.root), width: drawn.width, height: drawn.height, background: fill };
}

// Downloads the container's chart as a standalone SVG. False when the container holds no svg.
export async function exportSvg(containerId: string, fileName: string): Promise<boolean> {
  const svg = await serialize(containerId);
  if (svg === null) {
    return false;
  }
  save(new Blob([svg.markup], { type: "image/svg+xml" }), fileName);
  return true;
}

// Downloads the container's chart as a PNG at the device pixel ratio, so it is sharp on the
// screen it was exported from. The SVG is drawn on a canvas through a blob URL (CSP img-src blob:),
// with the fonts its text uses embedded (fontFaces).
export async function exportPng(containerId: string, fileName: string): Promise<boolean> {
  const svg = await serialize(containerId);
  if (svg === null) {
    return false;
  }

  const url = URL.createObjectURL(new Blob([svg.markup], { type: "image/svg+xml" }));
  return new Promise((resolve) => {
    const image = new Image();
    image.onload = () => {
      URL.revokeObjectURL(url);
      const scale = window.devicePixelRatio || 1;
      const canvas = document.createElement("canvas");
      canvas.width = Math.round(svg.width * scale);
      canvas.height = Math.round(svg.height * scale);
      try {
        const context = canvas.getContext("2d");
        if (context !== null) {
          // Painted first too: the rounded canvas edge can fall outside the drawn SVG.
          context.fillStyle = svg.background;
          context.fillRect(0, 0, canvas.width, canvas.height);
          context.drawImage(image, 0, 0, canvas.width, canvas.height);
        }
        canvas.toBlob((png) => {
          if (png !== null) {
            save(png, fileName);
          }
          resolve(png !== null);
        }, "image/png");
      } catch {
        // A tainted canvas refuses toBlob; report failure rather than leave the caller waiting.
        resolve(false);
      }
    };
    image.onerror = () => {
      URL.revokeObjectURL(url);
      resolve(false);
    };
    image.src = url;
  });
}

// Prints only the region. dx-export.css hides, in print, every element that is not the region
// (data-dx-print-target), not inside it and not one of its ancestors (data-dx-print-path): attribute
// selectors only, so browsers without :has() (Firefox before 121, Safari before 15.4) print the
// region alone too. The browser's dialog offers "Save as PDF".
function clearMarks(): void {
  document.querySelectorAll("[data-dx-print-target], [data-dx-print-path]").forEach((e) => {
    e.removeAttribute("data-dx-print-target");
    e.removeAttribute("data-dx-print-path");
  });
}

// Clears any earlier print's marks first: a browser may skip afterprint (headless Chromium does).
function mark(region: Element): void {
  clearMarks();
  region.setAttribute("data-dx-print-target", "");
  for (let e = region.parentElement; e !== null; e = e.parentElement) {
    e.setAttribute("data-dx-print-path", "");
  }
}

// beforeprint marks the region's path again, in case a render moved it since the click.
window.addEventListener("beforeprint", () => {
  const region = document.querySelector("[data-dx-print-target]");
  if (region !== null) {
    mark(region);
  }
});
window.addEventListener("afterprint", clearMarks);

export function printRegion(regionId: string): void {
  const region = document.getElementById(regionId);
  if (region === null) {
    return;
  }
  mark(region);
  window.print();
}
