namespace BlazorDX.Interop;

/// <summary>
/// Server-side / non-browser implementation of <see cref="IExportInterop"/>. There is no DOM or
/// canvas outside WebAssembly, so an export reports failure and printing does nothing.
/// </summary>
public sealed class NullExportInterop : IExportInterop
{
    public ValueTask<bool> ExportSvgAsync(string containerId, string fileName) => ValueTask.FromResult(false);

    public ValueTask<bool> ExportPngAsync(string containerId, string fileName) => ValueTask.FromResult(false);

    public ValueTask PrintAsync(string regionId) => ValueTask.CompletedTask;
}
