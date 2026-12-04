using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace BlazorDX.Interop;

/// <summary>
/// Compile-time-bound bridge to the export TypeScript module (<c>export.js</c>). Only functional
/// under WebAssembly; the server uses <see cref="NullExportInterop"/>.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed partial class ExportInterop : IExportInterop
{
    private const string ModuleName = "dx/export.js";
    // Relative to /_framework/; "../" reaches the app root's _content/ assets.
    private const string ModulePath = "../_content/BlazorDX.Interop/dx/export.js";

    private bool isLoaded;

    public async ValueTask<bool> ExportSvgAsync(string containerId, string fileName)
    {
        await EnsureLoadedAsync();
        return await ExportSvg(containerId, fileName);
    }

    public async ValueTask<bool> ExportPngAsync(string containerId, string fileName)
    {
        await EnsureLoadedAsync();
        return await ExportPng(containerId, fileName);
    }

    public async ValueTask PrintAsync(string regionId)
    {
        await EnsureLoadedAsync();
        PrintRegion(regionId);
    }

    private async ValueTask EnsureLoadedAsync()
    {
        if (isLoaded)
        {
            return;
        }

        await JSHost.ImportAsync(ModuleName, ModulePath);
        isLoaded = true;
    }

    [JSImport("exportSvg", ModuleName)]
    private static partial Task<bool> ExportSvg(string containerId, string fileName);

    [JSImport("exportPng", ModuleName)]
    private static partial Task<bool> ExportPng(string containerId, string fileName);

    [JSImport("printRegion", ModuleName)]
    private static partial void PrintRegion(string regionId);
}
