using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Server-side / non-browser implementation of <see cref="IExportInterop"/>. There is no DOM or
/// canvas outside WebAssembly, so an export reports failure and printing does nothing. With a
/// logger, each skipped feature also logs a warning.
/// </summary>
public sealed class NullExportInterop : IExportInterop
{
    private const string Image = "a chart image export (SVG or PNG)";

    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullExportInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullExportInterop(ILogger<NullExportInterop> logger) => log = new(logger);

    public ValueTask<bool> ExportSvgAsync(string containerId, string fileName) => log.Skip(Image, false);

    public ValueTask<bool> ExportPngAsync(string containerId, string fileName) => log.Skip(Image, false);

    public ValueTask PrintAsync(string regionId) => log.Skip("printing (DxPrintRegion, DxChartExport)");
}
