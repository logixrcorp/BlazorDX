// Anchored positioning for floating elements (Popover, Tooltip, Dropdown, ...).
// Positions a floating element relative to an anchor with collision handling:
// it flips to the opposite side when the preferred side lacks room, and shifts
// along the cross axis to stay within the viewport. Both elements are addressed
// by id. Dismissal (Escape / click-outside) is handled separately by overlay.ts.

type Side = "top" | "bottom" | "left" | "right";
type Align = "start" | "center" | "end";

const VIEWPORT_PADDING = 8;
const OPPOSITE: Record<Side, Side> = {
  top: "bottom",
  bottom: "top",
  left: "right",
  right: "left",
};

const trackers = new Map<string, () => void>();

function clamp(value: number, min: number, max: number): number {
  return Math.max(min, Math.min(value, max));
}

function chooseSide(anchor: DOMRect, floating: DOMRect, side: Side, offset: number): Side {
  const room = {
    top: anchor.top,
    bottom: window.innerHeight - anchor.bottom,
    left: anchor.left,
    right: window.innerWidth - anchor.right,
  };
  const needed = side === "top" || side === "bottom"
    ? floating.height + offset
    : floating.width + offset;
  // Flip only if the preferred side is too tight and the opposite has more room.
  if (room[side] < needed && room[OPPOSITE[side]] > room[side]) {
    return OPPOSITE[side];
  }
  return side;
}

function place(
  anchor: HTMLElement,
  floating: HTMLElement,
  preferred: Side,
  align: Align,
  offset: number,
): void {
  // A chart's tooltip (data-dx-hide-away) is placed by the part of its mark that shows: a zoom can draw a map's region
  // larger than the map, and its whole box would put the tooltip over another country. It hides while no part shows,
  // scrolled out of the viewport or panned out of its chart's svg, rather than wait clamped to the viewport's edge
  // beside other content, and shows again over the mark when the mark comes back.
  // ponytail: the box of that part, not its shape: a sprawling region's tooltip can sit a way off its nearest drawn pixel
  // (the US box takes in Alaska and Hawaii, so its tooltip sits over Canada); sample the outline if that matters.
  const box = anchor.getBoundingClientRect();
  const hideAway = floating.dataset.dxHideAway !== undefined;
  const shown = hideAway ? inSight(box, anchor) : box;
  const a = shown ?? box;
  const f = floating.getBoundingClientRect();
  const side = chooseSide(a, f, preferred, offset);

  let top = 0;
  let left = 0;
  const vertical = side === "top" || side === "bottom";

  if (side === "bottom") top = a.bottom + offset;
  else if (side === "top") top = a.top - f.height - offset;
  else if (side === "right") left = a.right + offset;
  else left = a.left - f.width - offset;

  // Cross-axis alignment.
  if (vertical) {
    if (align === "start") left = a.left;
    else if (align === "end") left = a.right - f.width;
    else left = a.left + (a.width - f.width) / 2;
  } else {
    if (align === "start") top = a.top;
    else if (align === "end") top = a.bottom - f.height;
    else top = a.top + (a.height - f.height) / 2;
  }

  // Shift to keep the element on screen.
  left = clamp(left, VIEWPORT_PADDING, window.innerWidth - f.width - VIEWPORT_PADDING);
  top = clamp(top, VIEWPORT_PADDING, window.innerHeight - f.height - VIEWPORT_PADDING);

  floating.style.position = "fixed";
  floating.style.left = `${Math.round(left)}px`;
  floating.style.top = `${Math.round(top)}px`;
  floating.dataset.dxSide = side; // exposes the resolved side for arrow/styling
  if (hideAway) {
    floating.style.visibility = shown === null ? "hidden" : "";
  }
}

const CLIPS = ["hidden", "clip", "scroll", "auto"];

// The part of the anchor's box that shows, or null when none does: the viewport, cut to the svg it is drawn in and to
// each element around it that clips what overflows it, such as a region that scrolls sideways.
function inSight(a: DOMRect, anchor: Element): DOMRect | null {
  let [top, right, bottom, left] = [0, window.innerWidth, window.innerHeight, 0];
  const svg = anchor.closest("svg");
  // The body's and the root's overflow is the viewport's, counted already.
  for (let el: Element | null = anchor.parentElement; el !== null && el !== document.body; el = el.parentElement) {
    const style = getComputedStyle(el);
    const r = el.getBoundingClientRect();
    if (el === svg || CLIPS.includes(style.overflowY)) {
      [top, bottom] = [Math.max(top, r.top), Math.min(bottom, r.bottom)];
    }
    if (el === svg || CLIPS.includes(style.overflowX)) {
      [left, right] = [Math.max(left, r.left), Math.min(right, r.right)];
    }
  }
  if (a.bottom < top || a.top > bottom || a.right < left || a.left > right) {
    return null;
  }
  [top, right, bottom, left] = [Math.max(top, a.top), Math.min(right, a.right), Math.min(bottom, a.bottom), Math.max(left, a.left)];
  return new DOMRect(left, top, right - left, bottom - top);
}

export function attach(
  floatingId: string,
  anchorId: string,
  side: Side,
  align: Align,
  offset: number,
): void {
  const floating = document.getElementById(floatingId);
  const anchor = document.getElementById(anchorId);
  if (floating === null || anchor === null) {
    return;
  }

  detach(floatingId);
  // New data can give the anchor's id to another element and drop this one (a chart numbers its marks in drawing order,
  // and a hidden series renumbers them): the panel follows the id, and a chart's tooltip hides while no element has it.
  const update = () => {
    const at = document.getElementById(anchorId);
    if (at !== null) {
      place(at, floating, side, align, offset);
    } else if (floating.dataset.dxHideAway !== undefined) {
      floating.style.visibility = "hidden";
    }
  };
  update();
  // A chart's tooltip names its mark, so the keyboard can find the tooltip that a scroll hid (BlazorDX.Components.lib.module.js).
  if (floating.dataset.dxHideAway !== undefined) {
    floating.dataset.dxAnchor = anchorId;
  }

  // Reposition while scrolling (capture: catch scrolls in any container), on resize, when the
  // floating element's own size changes (content that renders after it opened, e.g. a chart inside
  // a chart's tooltip, which would otherwise grow over its anchor), and when anything in the svg an
  // anchor is drawn in changes (new data or a zoom moves a chart's marks under its open tooltip).
  window.addEventListener("scroll", update, true);
  window.addEventListener("resize", update);
  const resized = typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(update);
  resized?.observe(floating);
  const moved = new MutationObserver(update);
  const svg = anchor.closest("svg");
  if (svg !== null) {
    moved.observe(svg, { attributes: true, subtree: true });
  }
  trackers.set(floatingId, () => {
    window.removeEventListener("scroll", update, true);
    window.removeEventListener("resize", update);
    resized?.disconnect();
    moved.disconnect();
  });
}

export function detach(floatingId: string): void {
  const stop = trackers.get(floatingId);
  if (stop !== undefined) {
    stop();
    trackers.delete(floatingId);
  }
}
