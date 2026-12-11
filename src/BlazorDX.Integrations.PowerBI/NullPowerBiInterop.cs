using Microsoft.Extensions.Logging;

namespace BlazorDX.Integrations.PowerBI;

/// <summary>
/// Off-browser no-op Power BI bridge (static SSR, prerendering, Interactive Server),
/// where there is no DOM and no Power BI SDK to call. Lets <c>DxPowerBiReport</c>
/// render its accessible container, loading, and error states without a runtime
/// dependency on the browser; the real embed happens only once the component is
/// interactive in WebAssembly and <see cref="PowerBiInterop"/> is resolved. On
/// Interactive Server the report never embeds, so with a logger the first skipped
/// embed logs a warning.
/// </summary>
public sealed class NullPowerBiInterop : IPowerBiInterop
{
    private readonly ILogger? logger;
    private bool warned;

    /// <summary>A bridge that skips without logging.</summary>
    public NullPowerBiInterop()
    {
    }

    /// <summary>A bridge that logs a warning the first time it skips an embed (dependency injection picks this one).</summary>
    public NullPowerBiInterop(ILogger<NullPowerBiInterop> logger) => this.logger = logger;

    /// <inheritdoc />
    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask EmbedAsync(string elementId, string configJson)
    {
        if (logger is not null && !warned)
        {
            warned = true;
            logger.LogWarning(
                "BlazorDX skipped embedding the Power BI report: that needs the browser, and this component is not running in it. BlazorDX components need Interactive WebAssembly (or Auto once it runs on WebAssembly).");
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask UnmountAsync(string elementId) => ValueTask.CompletedTask;
}
