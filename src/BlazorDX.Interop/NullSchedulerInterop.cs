using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Server-side / non-browser implementation of <see cref="ISchedulerInterop"/>. There is no DOM and
/// no pointer to watch outside WebAssembly, so registration is a no-op. The scheduler still renders
/// statically and stays fully usable by keyboard and click; drag is a progressive enhancement.
/// With a logger, the first skipped registration logs a warning.
/// </summary>
public sealed class NullSchedulerInterop : ISchedulerInterop
{
    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullSchedulerInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullSchedulerInterop(ILogger<NullSchedulerInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask RegisterTimeGridAsync(
        string gridId,
        int dayCount,
        int startHour,
        int endHour,
        int hourHeight,
        Action<SchedulerDragResult> onDrag) => log.Skip("dragging appointments in DxScheduler");

    public ValueTask UnregisterAsync(string gridId) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
