namespace BlazorDX.Interop;

/// <summary>
/// Shared DOM behaviors for overlays (Dialog, Sheet, Popover, ...): focus
/// trapping, scroll locking, and dismissal via Escape or click-outside. Overlays
/// are addressed by element id so no ElementReference crosses the boundary.
/// Outside WebAssembly these are no-ops (the no-op implementation is used).
/// </summary>
public interface IOverlayInterop : IAsyncDisposable
{
    /// <summary>Ensures the underlying JavaScript module has been imported.</summary>
    ValueTask EnsureLoadedAsync();

    /// <summary>
    /// Activates the overlay's behaviors. <paramref name="onDismiss"/> is invoked
    /// when the user presses Escape or clicks outside (subject to the flags). Clicks
    /// inside <paramref name="ignoreElementId"/> (e.g. the trigger/anchor) do not
    /// count as outside; pass an empty string when there is none. <paramref name="returnFocus"/> false
    /// skips the focus return <see cref="CloseAsync"/> describes, for a panel that never takes focus
    /// (a chart's tooltip).
    /// </summary>
    ValueTask OpenAsync(
        string elementId,
        string ignoreElementId,
        bool trapFocus,
        bool lockScroll,
        bool closeOnEscape,
        bool closeOnOutsideClick,
        Action onDismiss,
        bool returnFocus = true);

    /// <summary>
    /// Tears down the overlay's behaviors (focus trap, scroll lock, listeners). If focus is in the
    /// panel, or was lost with it, it goes back to what had focus when the overlay opened (or to the
    /// <c>ignoreElementId</c> element, or with none to the element the opening press or key came from,
    /// if the module was loaded by then), unless a click outside closed it.
    /// </summary>
    ValueTask CloseAsync(string elementId);
}
