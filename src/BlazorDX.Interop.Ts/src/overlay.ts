// The DOM behaviors shared by every overlay (Dialog, Sheet, Popover, ...):
// focus trapping, scroll locking, and dismissal (Escape + click-outside). Each
// overlay is addressed by element id; opening registers a set of listeners and
// returns nothing, and closing tears them down. The .NET side owns the open/close
// lifecycle and supplies a dismiss callback.

type Cleanup = () => void;

type OverlayEntry = {
  cleanups: Cleanup[];
  // Present only when this overlay was opened with closeOnEsc. Escape is dispatched to at
  // most one overlay - see ensureGlobalEscapeListener - so a nested overlay (e.g. a context
  // menu opened from inside a dialog) doesn't also close everything underneath it.
  onEscape?: () => void;
};

const FOCUSABLE =
  'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

const openOverlays = new Map<string, OverlayEntry>();
let globalEscapeListenerAttached = false;

// The element the last press or key came from, the opener of an overlay given no trigger (DxKeyboardShortcuts,
// DialogPrimitive) when focus is not on it as the overlay opens: WebKit focuses no button on a click, and an
// autofocus control can take focus into the panel first. Capture phase, so no handler stopping the event hides it.
// ponytail: an open that no press caused takes the last press's element; pass the opener as a trigger if that
// matters. Only presses after this module loads count, so a component relying on it preloads it.
let lastPressed: Element | null = null;
const remember = (event: Event) => {
  lastPressed = event.target instanceof Element ? event.target : null;
};
document.addEventListener("pointerdown", remember, true);
document.addEventListener("keydown", remember, true);

// One shared document-level Escape listener for every overlay, instead of one per overlay.
// Multiple independent `document.addEventListener("keydown", ...)` calls (the previous
// design) all fire on the same keypress with nothing to stop propagation between them, so a
// context menu opened inside a dialog would have both close on the same Escape press. Only
// the topmost (most-recently-opened, still-open) overlay's onEscape runs; an overlay opened
// with closeOnEsc:false simply doesn't set onEscape, so if it's topmost, Escape does nothing
// at all rather than falling through to whatever is open underneath it - it's still modal.
function ensureGlobalEscapeListener(): void {
  if (globalEscapeListenerAttached) {
    return;
  }

  globalEscapeListenerAttached = true;
  // Capture phase: pick the topmost overlay before a popup's own Escape handler (Blazor's bubble
  // listener) closes it, which would leave the dialog underneath it topmost and close that too.
  document.addEventListener(
    "keydown",
    (event: KeyboardEvent) => {
      if (event.key !== "Escape") {
        return;
      }

      const entries = Array.from(openOverlays.values());
      const topmost = entries[entries.length - 1];
      topmost?.onEscape?.();
    },
    true,
  );
}

function focusableWithin(root: HTMLElement): HTMLElement[] {
  return Array.from(root.querySelectorAll<HTMLElement>(FOCUSABLE)).filter(
    (el) => el.offsetParent !== null,
  );
}

// Keeps Tab/Shift+Tab cycling inside the overlay, and focus in it when a render removes the focused control, which
// drops focus on the page behind the modal, out of the cycle's reach (DX-37: ContentVault's "Check out" turns into a
// note field and "Check in"). The panel takes it: that scrolls nothing, a key still held down presses nothing there,
// and Tab goes on from where the control was.
function keepFocusIn(root: HTMLElement): Cleanup {
  let held: Node | null = null;
  let onPanel = false; // because a control went away, not because the user clicked the panel
  const place = document.createRange(); // the browser keeps it where the focused control was when that is removed
  const hold = (node: Node) => {
    held = node;
    onPanel = false;
    if (node !== root) {
      place.selectNode(node);
    }
  };
  const onFocusIn = (event: FocusEvent) => hold(event.target as Node);
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key !== "Tab") {
      return;
    }
    const focusable = focusableWithin(root);
    if (focusable.length === 0) {
      event.preventDefault();
      return;
    }
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    const active = document.activeElement as HTMLElement | null;
    if (onPanel && active === root) {
      event.preventDefault();
      const found = focusable.findIndex((el) => place.comparePoint(el, 0) >= 0);
      const next = found < 0 ? focusable.length : found;
      focusable.at((event.shiftKey ? next - 1 : next) % focusable.length)?.focus();
    } else if (event.shiftKey && active === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && active === last) {
      event.preventDefault();
      first.focus();
    }
  };
  const observer = new MutationObserver(() => {
    if (held === null || held.isConnected) {
      return;
    }

    held = null;
    // A task later, so a popup that closed inside the modal can first return focus to its trigger.
    window.setTimeout(() => {
      if (openOverlays.has(root.id) && (document.activeElement ?? document.body) === document.body) {
        root.tabIndex = -1;
        root.focus({ preventScroll: true });
        onPanel = true;
      }
    }, 0);
  });
  focusableWithin(root)[0]?.focus();
  if (root.contains(document.activeElement)) {
    hold(document.activeElement as Node);
  }
  root.addEventListener("focusin", onFocusIn);
  root.addEventListener("keydown", onKeyDown);
  observer.observe(root, { childList: true, subtree: true });
  return () => {
    root.removeEventListener("focusin", onFocusIn);
    root.removeEventListener("keydown", onKeyDown);
    observer.disconnect();
  };
}

export function open(
  elementId: string,
  ignoreId: string,
  trapFocus: boolean,
  lockScroll: boolean,
  closeOnEsc: boolean,
  closeOnOutsideClick: boolean,
  onDismiss: () => void,
  returnFocus = true,
): void {
  const element = document.getElementById(elementId);
  if (element === null) {
    return;
  }

  close(elementId); // never double-register
  const cleanups: Cleanup[] = [];
  let onEscape: (() => void) | undefined;

  // Focus goes back to what opened the overlay when it closes (WCAG 2.4.3; the APG dialog, menu
  // button and combobox patterns): what had focus as it opened, or the trigger when a click did not
  // focus it (Safari, Firefox on macOS: the body, or the nearest focusable ancestor such as
  // DxSkipLink's <main tabindex="-1">, has focus then), or, with no trigger, the focusable element
  // the opening press or key came from. The panel is about to go, so focus would
  // fall to the body. Checked a task later, once Tab's own move is done, so Tab and a click
  // elsewhere keep focus where they put it (a click on the page's background must not refocus a
  // combobox input, which reopens on focus). A click on a popup's text moves focus to an ancestor of
  // the panel, which counts as lost. That ancestor is noted as focus leaves the panel for it: a task
  // after closing, the panel can be gone already (an exit with no animation, or a slow runner whose
  // exit timer fires first: BlazorDX #35's Firefox CI left focus on <main>), and a detached panel has
  // no ancestor.
  // returnFocus false (a chart's tooltip, DX-20): the panel never takes focus, so its close leaves focus be.
  let clickedOutside = false;
  let leftToAncestor: Node | null = null;
  const onFocusOut = (event: FocusEvent) => {
    const to = event.relatedTarget;
    leftToAncestor = to instanceof Node && to.contains(element) ? to : null;
  };
  element.addEventListener("focusout", onFocusOut);
  cleanups.push(() => element.removeEventListener("focusout", onFocusOut));
  const active = document.activeElement;
  const trigger = ignoreId ? document.getElementById(ignoreId) : null;
  const pressed = lastPressed?.closest<HTMLElement>(FOCUSABLE) ?? null;
  const opener =
    active instanceof HTMLElement &&
    active !== document.body &&
    !element.contains(active) &&
    (trigger === null || active === trigger || !active.contains(trigger))
      ? active
      : (trigger ?? (pressed !== null && !element.contains(pressed) ? pressed : null));
  cleanups.push(() =>
    window.setTimeout(() => {
      const now = document.activeElement;
      const lost =
        now === null ||
        now === document.body ||
        now === leftToAncestor ||
        element.contains(now) ||
        now.contains(element);
      if (lost && returnFocus && !clickedOutside && opener?.isConnected && !openOverlays.has(elementId)) {
        opener.focus();
      }
    }, 0),
  );

  if (lockScroll) {
    const previous = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    cleanups.push(() => {
      document.body.style.overflow = previous;
    });
  }

  if (closeOnEsc) {
    onEscape = onDismiss;
    ensureGlobalEscapeListener();
  }

  if (closeOnOutsideClick) {
    const onPointerDown = (event: MouseEvent) => {
      const target = event.target as Node;
      const ignore = ignoreId ? document.getElementById(ignoreId) : null;
      const insideIgnored = ignore !== null && ignore.contains(target);
      if (!element.contains(target) && !insideIgnored) {
        clickedOutside = true;
        onDismiss();
      }
    };
    // Defer one tick so the click that opened the overlay does not dismiss it.
    const timer = window.setTimeout(
      () => document.addEventListener("mousedown", onPointerDown),
      0,
    );
    cleanups.push(() => {
      window.clearTimeout(timer);
      document.removeEventListener("mousedown", onPointerDown);
    });
  }

  if (trapFocus) {
    cleanups.push(keepFocusIn(element));
  }

  openOverlays.set(elementId, { cleanups, onEscape });
}

export function close(elementId: string): void {
  const entry = openOverlays.get(elementId);
  if (entry !== undefined) {
    entry.cleanups.forEach((cleanup) => cleanup());
    openOverlays.delete(elementId);
  }
}
