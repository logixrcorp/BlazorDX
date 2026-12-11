using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Non-browser implementation of <see cref="IAnchorInterop"/>. There is no layout
/// to measure off-browser, so positioning is skipped; the floating element renders
/// in normal document flow. With a logger, the first skip logs a warning.
/// </summary>
public sealed class NullAnchorInterop : IAnchorInterop
{
    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullAnchorInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullAnchorInterop(ILogger<NullAnchorInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask AttachAsync(string floatingId, string anchorId, string side, string align, int offset) =>
        log.Skip("positioning a popup next to its anchor, so it renders in the page flow");

    public ValueTask DetachAsync(string floatingId) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
