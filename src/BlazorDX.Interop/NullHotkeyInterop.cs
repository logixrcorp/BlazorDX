using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Off-browser hotkey bridge (static SSR, prerendering, Interactive Server), where there
/// is no document to listen on. With a logger, the first skipped subscription logs a warning.
/// </summary>
public sealed class NullHotkeyInterop : IHotkeyInterop
{
    private const string Keys = "keyboard shortcuts (DxHotkeys)";

    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullHotkeyInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullHotkeyInterop(ILogger<NullHotkeyInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask SubscribeAsync(Action<string> onMatch) => log.Skip(Keys);

    public ValueTask SetBindingsAsync(string[] combos) => log.Skip(Keys);

    public ValueTask UnsubscribeAsync() => ValueTask.CompletedTask;
}
