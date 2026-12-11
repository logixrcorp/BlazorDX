using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Server-side / non-browser implementation of <see cref="IGridDomInterop"/>.
/// There is no DOM to measure outside WebAssembly, so it reports an empty
/// viewport, ignores subscriptions and reports a clipboard write as failed. The grid
/// renders its initial window, which is what static SSR and prerendering should
/// produce. On Interactive Server the grid never scrolls past that window, so with a
/// logger each skipped feature logs a warning once.
/// </summary>
public sealed class NullGridDomInterop : IGridDomInterop
{
    private const string Scroll =
        "scroll tracking, so DxDataGrid, DxTreeGrid, DxVirtualize and an editable DxSpreadsheetViewer show only their first window of rows";

    private const string Download = "a file download, so the export saves nothing";

    private const string Focus = "moving keyboard focus";

    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullGridDomInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullGridDomInterop(ILogger<NullGridDomInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask<(double ScrollTop, double ClientHeight, double ScrollHeight)> MeasureViewportAsync(
        string elementId) => log.Skip<(double, double, double)>(Scroll, (0, 0, 0));

    public ValueTask<(double ScrollTop, double ScrollLeft, double ClientHeight, double ClientWidth)>
        MeasureViewport2dAsync(string elementId) =>
        log.Skip<(double, double, double, double)>(Scroll, (0, 0, 0, 0));

    public ValueTask SubscribeScrollAsync(string elementId, Action onScroll) => log.Skip(Scroll);

    public ValueTask FocusFirstAsync(string elementId) => log.Skip(Focus);

    public ValueTask FocusElementAsync(string elementId) => log.Skip(Focus);

    public ValueTask DownloadTextAsync(string filename, string mime, string content) => log.Skip(Download);

    public ValueTask DownloadBytesAsync(string filename, string mime, byte[] content) => log.Skip(Download);

    public ValueTask<bool> WriteClipboardAsync(string text) => log.Skip("the clipboard copy", false);

    public ValueTask ScrollToAsync(string elementId, double top) => log.Skip("scrolling the active row into view");

    public ValueTask SuppressArrowKeysAsync(string elementId) =>
        log.Skip("stopping the arrow keys from scrolling the page while a grid has focus");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
