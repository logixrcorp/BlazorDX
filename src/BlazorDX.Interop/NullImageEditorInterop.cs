using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Server-side / non-browser implementation of <see cref="IImageEditorInterop"/>.
/// There is no canvas to paint outside WebAssembly, so loads/renders are no-ops and
/// a render yields an empty data URL. The editor renders its chrome during SSR and
/// works only once interactive in the browser; with a logger, the first skipped
/// call logs a warning.
/// </summary>
public sealed class NullImageEditorInterop : IImageEditorInterop
{
    private const string Edit = "image editing in DxImageEditor (loading, drawing and downloading)";

    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullImageEditorInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullImageEditorInterop(ILogger<NullImageEditorInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask LoadImageAsync(string canvasId, string dataUrl) => log.Skip(Edit);

    public ValueTask<string> RenderAsync(string canvasId, string editsJson) => log.Skip(Edit, string.Empty);

    public ValueTask DownloadAsync(string canvasId, string filename, string mime) => log.Skip(Edit);

    public ValueTask DisposeCanvasAsync(string canvasId) => ValueTask.CompletedTask;
}
