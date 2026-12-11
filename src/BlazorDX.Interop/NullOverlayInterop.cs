using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Non-browser implementation of <see cref="IOverlayInterop"/>. Overlays still open
/// and close as Blazor state, but without DOM-level focus trapping, focus return, scroll
/// locking, Escape or click-outside dismissal (there is no DOM to wire them to off-browser).
/// With a logger, the first skipped open logs a warning.
/// </summary>
public sealed class NullOverlayInterop : IOverlayInterop
{
    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullOverlayInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullOverlayInterop(ILogger<NullOverlayInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask OpenAsync(
        string elementId,
        string ignoreElementId,
        bool trapFocus,
        bool lockScroll,
        bool closeOnEscape,
        bool closeOnOutsideClick,
        Action onDismiss,
        bool returnFocus = true) =>
        log.Skip("an overlay's focus trap, focus return, scroll lock, Escape and click-outside dismissal (dialogs, menus, popovers, selects, pickers)");

    public ValueTask CloseAsync(string elementId) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
