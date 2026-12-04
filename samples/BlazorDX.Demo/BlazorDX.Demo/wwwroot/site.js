// Copy-to-clipboard for showcase code blocks. Delegated so it survives
// Blazor enhanced navigation without re-wiring.
document.addEventListener('click', (e) => {
    var btn = e.target.closest('.dx-copy');
    if (!btn) return;
    var code = btn.closest('.dx-code')?.querySelector('code')?.textContent ?? '';
    navigator.clipboard?.writeText(code).then(() => {
        var original = btn.textContent;
        btn.textContent = 'Copied!';
        setTimeout(() => { btn.textContent = original; }, 1200);
    });
});

// The header's menus are native popovers and work without this. Enhanced navigation keeps the document, and with
// it an open menu, so following a link in a menu closes it. That has to happen on the click: a new page can block
// the main thread for seconds while WebAssembly starts. A menu also closes when focus moves out of it.
function closeMenu(e) {
    var menu = document.querySelector('.dx-nav-menu:popover-open');
    if (!menu) return;
    var leaving = e.type === 'click'
        ? e.target.closest('.dx-nav-menu a') && !(e.ctrlKey || e.metaKey || e.shiftKey)   // those open a new tab
        : !menu.contains(e.target) && e.target.popoverTargetElement !== menu;
    if (leaving) menu.hidePopover();
}
document.addEventListener('focusin', closeMenu);
document.addEventListener('click', closeMenu, true);
