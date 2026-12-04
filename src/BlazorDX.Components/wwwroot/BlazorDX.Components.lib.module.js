// BlazorDX.Components' JS initializer: Blazor imports it once at startup in every app that
// references this library, so it needs no <script> tag.
//
// The charts, the calendar and the roving widgets (tabs, listbox, select, menus, date picker) move
// an active item with the keys below. Blazor's @onkeydown:preventDefault cannot pick keys: it
// cancelled Tab too and trapped focus in them (WCAG 2.1.2). The element that holds focus carries
// data-dx-nav-keys instead, and this listener cancels only these keys, which would otherwise scroll
// the page (or click a focused button a second time). Tab and typeahead letters are never cancelled.
// Without it the keys still work; the page scrolls too.
const navKeys = new Set(["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Home", "End", "PageUp", "PageDown", "Enter", " "]);

document.addEventListener("keydown", (e) => {
    if (navKeys.has(e.key) && e.target instanceof Element && e.target.hasAttribute("data-dx-nav-keys")) {
        e.preventDefault();
    }
});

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
