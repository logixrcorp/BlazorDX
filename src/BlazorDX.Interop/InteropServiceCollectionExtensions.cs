using Microsoft.Extensions.DependencyInjection;

namespace BlazorDX.Interop;

/// <summary>
/// Registers the browser bridges with platform-appropriate implementations:
/// the real Rust/DOM bridges under WebAssembly, no-op/absent ones elsewhere
/// (which log what they skip when an <c>ILogger</c> is registered).
/// All registrations are scoped, never Singleton.
/// </summary>
public static class InteropServiceCollectionExtensions
{
    public static IServiceCollection AddBlazorDXInterop(this IServiceCollection services)
    {
        if (OperatingSystem.IsBrowser())
        {
            services.AddScoped<IGridWasmInterop, GridWasmInterop>();
            services.AddScoped<IGridDomInterop, GridDomInterop>();
            services.AddScoped<IOverlayInterop, OverlayInterop>();
            services.AddScoped<IAnchorInterop, AnchorInterop>();
            services.AddScoped<IRichTextInterop, RichTextInterop>();
            services.AddScoped<IHotkeyInterop, HotkeyInterop>();
            services.AddScoped<IImageEditorInterop, ImageEditorInterop>();
            services.AddScoped<IFileDndInterop, FileDndInterop>();
            services.AddScoped<IFileHashInterop, FileHashInterop>();
            services.AddScoped<ISchedulerInterop, SchedulerInterop>();
            services.AddScoped<IDocumentViewerInterop, DocumentViewerInterop>();
            services.AddScoped<IChartZoomInterop, ChartZoomInterop>();
            services.AddScoped<IExportInterop, ExportInterop>();
        }
        else
        {
            // No DOM and no wasm runtime off-browser; the DOM/overlay/anchor/richtext
            // bridges skip their work and the wasm bridge is simply not registered (the
            // managed compute fallback is used instead). Prerendering calls none of them;
            // on Interactive Server each logs a warning the first time it skips a feature.
            services.AddScoped<IGridDomInterop, NullGridDomInterop>();
            services.AddScoped<IOverlayInterop, NullOverlayInterop>();
            services.AddScoped<IAnchorInterop, NullAnchorInterop>();
            services.AddScoped<IRichTextInterop, NullRichTextInterop>();
            services.AddScoped<IHotkeyInterop, NullHotkeyInterop>();
            services.AddScoped<IImageEditorInterop, NullImageEditorInterop>();
            services.AddScoped<IFileDndInterop, NullFileDndInterop>();
            services.AddScoped<IFileHashInterop, NullFileHashInterop>();
            services.AddScoped<ISchedulerInterop, NullSchedulerInterop>();
            services.AddScoped<IDocumentViewerInterop, NullDocumentViewerInterop>();
            services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
            services.AddScoped<IExportInterop, NullExportInterop>();
        }

        return services;
    }
}
