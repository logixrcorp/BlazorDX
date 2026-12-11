// BlazorDX.Components' JS initializer: Blazor imports it once at startup in every app that
// references this library, so it needs no <script> tag.
//
// The charts, the calendar and the roving widgets (tabs, listbox, select, menus, date picker) move
// an active item with the keys below. Blazor's @onkeydown:preventDefault cannot pick keys: it
// cancelled Tab too and trapped focus in them (WCAG 2.1.2). The element that holds focus carries
// data-dx-nav-keys instead, and this listener cancels only these keys, which would otherwise scroll
// the page (or click a focused button a second time). Tab and typeahead letters are never cancelled.
// Without it the keys still work; the page scrolls too.
// A chart (ChartTip.Target, docs/adr/0022-chart-keyboard-tooltips.md) names the keys it uses, and only those are
// cancelled: "chart" the arrows, Home and End; "select" Enter and Space, with or without Ctrl (multi-select), where they
// select the active mark; "tip" Ctrl+H, which shows or hides the tooltip as in Power BI and would otherwise open the
// browser's history. PageUp, PageDown and the rest scroll the page from a chart as from anywhere.
const navKeys = new Set(["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Home", "End", "PageUp", "PageDown", "Enter", " "]);
const chartKeys = new Set(["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Home", "End"]);
const tipKey = (e) => e.ctrlKey && !e.altKey && !e.metaKey && !e.shiftKey && e.key.toLowerCase() === "h";
const cancels = (keys, e) => {
    const uses = keys.split(" ");
    return !uses.includes("chart")
        ? navKeys.has(e.key)
        : chartKeys.has(e.key) || (uses.includes("select") && (e.key === "Enter" || e.key === " ")) || (uses.includes("tip") && tipKey(e));
};

document.addEventListener("keydown", (e) => {
    const keys = e.target instanceof Element ? e.target.getAttribute("data-dx-nav-keys") : null;
    if (keys !== null && cancels(keys, e)) {
        e.preventDefault();
        // The key may leave the active mark where it is (End on the last mark, Ctrl+H, Enter), which the observer below
        // does not see: that mark scrolls into view too. Not on Shift+arrows, which pan a zoomed chart or map: the page
        // stays where it is while the view moves.
        if (!(e.shiftKey && e.key.startsWith("Arrow"))) {
            requestAnimationFrame(() => reveal(e.target));
        }
    }
});

// Under RTL the combo chart's plot is mirrored (dx-chart.css), so its first category is at the right. There ArrowLeft and
// ArrowRight swap, as in a right-to-left tab list, so each moves the active mark the way it points: the key goes on to the
// chart's handler as the other one.
document.addEventListener("keydown", (e) => {
    const plot = e.isTrusted && (e.key === "ArrowLeft" || e.key === "ArrowRight") && e.target instanceof Element
        && e.target.matches(".dx-combo-plot[data-dx-nav-keys]") ? e.target : null;
    const svg = plot?.querySelector(".dx-combo-svg");
    if (svg && getComputedStyle(svg).transform.startsWith("matrix(-1")) {
        e.stopImmediatePropagation();
        e.preventDefault();
        plot.dispatchEvent(new KeyboardEvent("keydown", {
            key: e.key === "ArrowLeft" ? "ArrowRight" : "ArrowLeft", code: e.code, repeat: e.repeat, bubbles: true, cancelable: true,
            ctrlKey: e.ctrlKey, shiftKey: e.shiftKey, altKey: e.altKey, metaKey: e.metaKey,
        }));
    }
}, true);

// A mouse click on a chart, a map or a tree table shows no focus ring, and Firefox's :focus-visible shows none at the key
// after it either, so the active mark or row would move unseen (WCAG 2.4.7). The widget says a key was used until focus
// leaves it. Ctrl alone is no such key (Ctrl+click), nor is anything with Alt or Meta held, but a key with Ctrl is: Ctrl+H
// and Ctrl+End move a chart's active mark, where Chromium's and Firefox's :focus-visible stay off.
document.addEventListener("keydown", (e) => {
    if (e.key !== "Control" && !e.altKey && !e.metaKey) {
        e.target.closest?.("[data-dx-nav-keys], [role=treegrid]")?.setAttribute("data-dx-keys", "");
    }
});
document.addEventListener("focusout", (e) => e.target.closest?.("[data-dx-keys]")?.removeAttribute("data-dx-keys"));

// A chart, a map or the scheduler's time grid keeps focus and moves aria-activedescendant, so the browser does not scroll
// the active mark or slot into view as it scrolls a focused element. When a key makes one active (an arrow, Home, End, a
// letter, or Ctrl+H with none active), or is pressed on it, this scrolls the page and any scrolling region around it
// until the mark shows, the least it can, as an aria-activedescendant list box does. A click before any key makes no
// scroll: the mark is under the pointer. It looks on the next frame, once the keydown listener above has marked the
// widget, and works with tooltips on or off. A mark a zoom has panned out of its svg is left to the chart, which pans
// to it (ChartTip.Reveal, MapFrame): scrolled to where it lies, it would show nothing. A zoom can draw a map's region
// larger than the map, and its box then takes in parts the svg cuts off: while the part the svg shows is in the viewport,
// nothing scrolls. ponytail: past that it scrolls the whole box, which can overshoot; scroll by the shown part if it matters.
const shown = (mark) => {
    const [m, svg] = [mark.getBoundingClientRect(), mark.closest("svg")?.getBoundingClientRect()];
    return !svg || (m.right >= svg.left && m.left <= svg.right && m.bottom >= svg.top && m.top <= svg.bottom);
};
const bring = (mark) => {
    const [m, svg] = [mark.getBoundingClientRect(), mark.closest("svg")?.getBoundingClientRect()];
    const cut = svg && (m.left < svg.left || m.right > svg.right || m.top < svg.top || m.bottom > svg.bottom);
    if (!cut || Math.max(m.left, svg.left) < 0 || Math.min(m.right, svg.right) > innerWidth
        || Math.max(m.top, svg.top) < 0 || Math.min(m.bottom, svg.bottom) > innerHeight) {
        mark.scrollIntoView({ block: "nearest", inline: "nearest" });
    }
};
const reveal = (target) => {
    const mark = target === document.activeElement && target.matches("[role=application][data-dx-keys]")
        ? document.getElementById(target.getAttribute("aria-activedescendant") ?? "") : null;
    if (mark && shown(mark)) {
        bring(mark);
    }
};
new MutationObserver((records) => {
    for (const { target } of records) {
        requestAnimationFrame(() => reveal(target));
    }
}).observe(document, { subtree: true, attributeFilter: ["aria-activedescendant"] });
// Tab back onto a chart whose active mark is scrolled away reopens its tooltip (ChartTip.Focus) and scrolls the mark
// back, as the browser scrolled to a mark that took focus on main. Tab's keydown was on the element before, so the
// chart is marked here. Not on a click, where :focus-visible is off.
document.addEventListener("focusin", (e) => {
    if (e.target.matches?.("[role=application][data-dx-nav-keys~=chart]:focus-visible")) {
        e.target.setAttribute("data-dx-keys", "");
        requestAnimationFrame(() => reveal(e.target));
    }
});

// Ctrl+H on an active mark that the page or a scrolling region has scrolled away: its open tooltip is only hidden there
// (positioning.ts), and the chart's Ctrl+H would close a tooltip nobody can see. So the chart does not get the key, and
// the mark scrolls back with its tooltip showing, as a pan brings one back on a zoomed chart (ChartTip.Reveal). A closed
// tooltip opens as usual, and the keydown listener above scrolls its mark back.
document.addEventListener("keydown", (e) => {
    const chart = tipKey(e) && e.target instanceof Element && e.target.matches("[role=application][data-dx-nav-keys~=tip]") ? e.target : null;
    const mark = chart && document.getElementById(chart.getAttribute("aria-activedescendant") ?? "");
    const tip = mark && document.querySelector(`.dx-chart-tip[data-dx-anchor="${CSS.escape(mark.id)}"]`);
    if (tip?.style.visibility === "hidden" && shown(mark)) {
        e.stopImmediatePropagation();
        e.preventDefault();
        chart.setAttribute("data-dx-keys", "");
        bring(mark);
    }
}, true);

// A chart's tooltip keeps the pointer that rests on it (WCAG 1.4.13), and it lies over other marks: a click there, with its
// focus, goes to the mark behind, or to the breadcrumb that climbs a drill-down. A template's own controls keep their
// clicks: a native control, or anything with a tabindex or a widget role (a bare div with a click handler looks like text).
// A press anywhere else on the panel (a chart's legend in it takes none, dx-chart.css) moves no focus, as blur closes a
// tooltip that a key or focus opened.
const ownClick = "a, button, input, select, textarea, label, summary, [tabindex], [contenteditable], [role=button], [role=checkbox], "
    + "[role=radio], [role=switch], [role=link], [role=tab], [role=option], [role=menuitem], .dx-chart-tip";
const markBehindTip = (e) => {
    if (!e.target.closest?.(ownClick)?.matches(".dx-chart-tip")) {
        return null;
    }
    const tip = e.target.closest(".dx-chart-tip"); // the inner one, for a chart in a tooltip
    const behind = document.elementsFromPoint(e.clientX, e.clientY).find((el) => !tip.contains(el));
    const outer = tip.parentElement?.closest(".dx-chart-tip"); // a click on it never reaches past the outer tooltip
    return behind?.closest("svg[role=application], .dx-combo-plot, .dx-breadcrumb-link") && (!outer || outer.contains(behind)) ? behind : null;
};
document.addEventListener("mousedown", (e) => e.target.closest?.(ownClick)?.matches(".dx-chart-tip") && e.preventDefault());
// Those controls keep their clicks but take no tab stop: a tooltip is not interactive from the keyboard, as in Power BI.
// Tab from a chart would land in the panel after it, which blur then closes, and focus would drop to the body (WCAG 2.4.3).
document.addEventListener("keydown", (e) => {
    if (e.key === "Tab") {
        for (const el of document.querySelectorAll(".dx-chart-tip :is(a[href], button, input, select, textarea, summary, [tabindex]):not([tabindex='-1'])")) {
            el.tabIndex = -1;
        }
    }
}, true);
document.addEventListener("click", (e) => {
    const mark = markBehindTip(e);
    if (mark) {
        e.stopPropagation();
        mark.closest("[tabindex], .dx-breadcrumb-link")?.focus({ preventScroll: true, focusVisible: false });
        mark.dispatchEvent(new MouseEvent("click", e));
    }
}, true);
// Escape on a tooltip uncovers the mark behind it, whose own tooltip would open at once: the browser's word that the
// pointer is there now is dropped, so it opens when the pointer next comes to it.
document.addEventListener("keydown", (e) => {
    if (e.key === "Escape" && document.querySelector(".dx-chart-tip:hover")) {
        document.addEventListener("mouseover", (over) => over.stopPropagation(), { capture: true, once: true });
    }
}, true);

// DxSpreadsheetViewer's editable cells type to edit: their handler opens the cell editor seeded with
// the typed character and moves focus into it. Under WebAssembly that happens inside this keydown,
// so the browser then typed the character a second time, into the editor ("aa"). Cancel exactly the
// keys the handler takes: one character, no Ctrl, Alt or Meta. The editor's own input is unmarked.
document.addEventListener("keydown", (e) => {
    if (e.key.length === 1 && !e.ctrlKey && !e.altKey && !e.metaKey
        && e.target instanceof Element && e.target.hasAttribute("data-dx-type-to-edit")) {
        e.preventDefault();
    }
});
