// Native HTML5 drag-and-drop for the file manager. Two gestures share one
// module:
//
//   1. Move items within/between panes — a draggable item carries its id in the
//      DataTransfer; a registered drop target reports the (sourceId, targetId)
//      pair back to .NET, which performs the move on the model.
//   2. Drop OS files to upload — a drop target inspects DataTransfer.files (the
//      File API) and reports each dropped file's name/size/type back to .NET.
//
// Everything is addressed by element id so no ElementReference crosses the
// [JSImport] boundary (matching overlay.ts / image-editor.ts). The .NET side
// owns the lifecycle: registering a target attaches listeners; unregistering
// tears them down. One element may be both a drag source and a drop target (a
// folder row), so each role's wiring is kept and replaced separately. Drag-and-drop is purely an enhancement — the keyboard "move"
// buttons and the InputFile upload path work without this module.

type Cleanup = () => void;

// The MIME type carrying our internal move payload (an item id). Distinct from
// OS-file drops, which arrive as DataTransfer.files.
const MOVE_TYPE = "application/x-blazordx-fm-item";

// Wiring is held per element, not per id: rows are re-indexed as the listing
// changes, so an id can move to another element between renders. Unregistering
// a stale id then finds no element and leaves the row that now has a new id alone.
type Role = "drag" | "drop";
const wiring = new WeakMap<HTMLElement, Map<Role, Cleanup>>();

function release(element: HTMLElement, role: Role): void {
  const roles = wiring.get(element);
  roles?.get(role)?.();
  roles?.delete(role);
}

function hold(element: HTMLElement, role: Role, cleanup: Cleanup): void {
  let roles = wiring.get(element);
  if (roles === undefined) {
    roles = new Map();
    wiring.set(element, roles);
  }
  roles.set(role, cleanup);
}

// .NET callback shapes. onMove receives the dragged item id and the drop target
// id; onFiles receives a JSON array of {name,size,contentType} describing the
// dropped OS files (a JSON string is the shape the [JSImport] function marshaler
// accepts — array-of-array params are unsupported).
type MoveCallback = (sourceId: string, targetId: string) => void;
type FilesCallback = (filesJson: string) => void;

// Marks an element draggable and stamps its id into the DataTransfer on
// dragstart. Idempotent: re-registering replaces the prior drag wiring only.
export function registerDraggable(elementId: string): void {
  const element = document.getElementById(elementId);
  if (element === null) {
    return;
  }
  release(element, "drag");

  element.setAttribute("draggable", "true");
  const onDragStart = (event: DragEvent) => {
    if (event.dataTransfer === null) {
      return;
    }
    event.dataTransfer.setData(MOVE_TYPE, elementId);
    event.dataTransfer.effectAllowed = "move";
  };
  element.addEventListener("dragstart", onDragStart);
  hold(element, "drag", () => {
    element.removeEventListener("dragstart", onDragStart);
    element.removeAttribute("draggable");
  });
}

// Wires a drop target. Accepts both internal item moves and OS file drops; the
// relevant .NET callback fires depending on what was dropped. dragover is
// cancelled so the browser permits the drop and shows the copy/move cursor.
// Idempotent: re-registering replaces the prior drop wiring only.
export function registerDropTarget(
  elementId: string,
  onMove: MoveCallback,
  onFiles: FilesCallback,
): void {
  const element = document.getElementById(elementId);
  if (element === null) {
    return;
  }
  release(element, "drop");

  const onDragOver = (event: DragEvent) => {
    event.preventDefault();
    if (event.dataTransfer !== null) {
      const hasFiles = Array.from(event.dataTransfer.types).includes("Files");
      event.dataTransfer.dropEffect = hasFiles ? "copy" : "move";
    }
    // Respect prefers-reduced-motion: users who opt out of motion get a static,
    // non-animated drop indicator instead of the animated hover affordance.
    element.classList.add(prefersReducedMotion() ? "dx-fm-drop-over-static" : "dx-fm-drop-over");
  };
  const onDragLeave = () => clearDropOver(element);
  const onDrop = (event: DragEvent) => {
    event.preventDefault();
    clearDropOver(element);
    const data = event.dataTransfer;
    if (data === null) {
      return;
    }

    if (data.files.length > 0) {
      const described = Array.from(data.files).map((file) => ({
        name: file.name,
        size: file.size,
        contentType: file.type,
      }));
      onFiles(JSON.stringify(described));
      return;
    }

    const sourceId = data.getData(MOVE_TYPE);
    if (sourceId !== "" && sourceId !== elementId) {
      onMove(sourceId, elementId);
    }
  };

  element.addEventListener("dragover", onDragOver);
  element.addEventListener("dragleave", onDragLeave);
  element.addEventListener("drop", onDrop);
  hold(element, "drop", () => {
    element.removeEventListener("dragover", onDragOver);
    element.removeEventListener("dragleave", onDragLeave);
    element.removeEventListener("drop", onDrop);
    clearDropOver(element);
  });
}

// True when the user has asked the OS/browser to minimize non-essential motion.
// Guarded for environments where matchMedia is unavailable.
function prefersReducedMotion(): boolean {
  return (
    typeof window.matchMedia === "function" &&
    window.matchMedia("(prefers-reduced-motion: reduce)").matches
  );
}

// Removes whichever drop affordance was applied (animated or static).
function clearDropOver(element: HTMLElement): void {
  element.classList.remove("dx-fm-drop-over");
  element.classList.remove("dx-fm-drop-over-static");
}

// Moves keyboard focus to an element by id, if it exists. Used by the .NET side to
// place focus after a move/upload so keyboard and screen-reader users are not
// stranded (WCAG 2.4.3). No-op when the id is not in the DOM.
export function focusElement(elementId: string): void {
  document.getElementById(elementId)?.focus();
}

// Tears down both roles on the element the id names now. An id no longer in the
// DOM has nothing live to tear down: its element's listeners went with it.
export function unregister(elementId: string): void {
  const element = document.getElementById(elementId);
  if (element !== null) {
    release(element, "drag");
    release(element, "drop");
  }
}
