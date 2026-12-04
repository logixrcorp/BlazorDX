namespace BlazorDX.Interop;

/// <summary>
/// The browser work behind <c>DxChartExport</c> and <c>DxPrintRegion</c>: serializing a chart's
/// SVG with its computed styles inlined, rasterizing it to PNG on a canvas, and printing one region
/// of the page. Elements are addressed by id, same as <see cref="IGridDomInterop"/>.
/// </summary>
public interface IExportInterop
{
    /// <summary>
    /// Downloads the first <c>svg</c> inside the element as <paramref name="fileName"/>, styled on its
    /// own. False when there is no svg to export (or no DOM at all).
    /// </summary>
    ValueTask<bool> ExportSvgAsync(string containerId, string fileName);

    /// <summary>
    /// Downloads the first <c>svg</c> inside the element as a PNG named <paramref name="fileName"/>,
    /// scaled by the device pixel ratio. False when there is nothing to export or the canvas refused.
    /// </summary>
    ValueTask<bool> ExportPngAsync(string containerId, string fileName);

    /// <summary>Opens the browser's print dialog with only the element printing.</summary>
    ValueTask PrintAsync(string regionId);
}
