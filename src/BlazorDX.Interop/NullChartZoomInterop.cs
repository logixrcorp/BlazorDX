using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Server-side / non-browser implementation of <see cref="IChartZoomInterop"/>. There is no DOM
/// to measure outside WebAssembly, so it reports a width of 0 — a zoomable chart's drag-pan
/// gesture reads that as "measurement unavailable" and simply doesn't start for that gesture
/// (wheel-zoom and keyboard zoom/pan don't depend on this interop at all, so they still work).
/// With a logger, the first skipped measurement logs a warning.
/// </summary>
public sealed class NullChartZoomInterop : IChartZoomInterop
{
    private const string Pan = "drag-to-pan on a zoomable chart";

    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullChartZoomInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullChartZoomInterop(ILogger<NullChartZoomInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask<double> MeasureWidthAsync(string elementId) => log.Skip(Pan, 0.0);

    public ValueTask<(double Left, double Top)> MeasureOffsetAsync(string elementId) => log.Skip(Pan, (0.0, 0.0));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
