using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Off-browser document-viewer bridge (static SSR, prerendering, Interactive Server),
/// where there is no window to print from. With a logger, a skipped print logs a warning.
/// </summary>
public sealed class NullDocumentViewerInterop : IDocumentViewerInterop
{
    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullDocumentViewerInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullDocumentViewerInterop(ILogger<NullDocumentViewerInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask PrintAsync(string frameId) => log.Skip("printing from DxDocumentViewer");
}
