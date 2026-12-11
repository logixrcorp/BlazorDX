using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Non-browser implementation of <see cref="IFileDndInterop"/>. There is no DOM to
/// attach native drag-and-drop listeners to off-browser, so every method is a no-op.
/// The file manager's keyboard "move" buttons and its <c>InputFile</c> upload path
/// remain fully functional without it (drag-and-drop is an enhancement only).
/// With a logger, each skipped feature logs a warning once.
/// </summary>
public sealed class NullFileDndInterop : IFileDndInterop
{
    private const string Drag = "drag and drop in DxFileManager";

    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullFileDndInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullFileDndInterop(ILogger<NullFileDndInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask RegisterDraggableAsync(string elementId) => log.Skip(Drag);

    public ValueTask RegisterDropTargetAsync(
        string elementId,
        Action<string, string> onMove,
        Action<IReadOnlyList<DroppedFile>> onFiles) => log.Skip(Drag);

    public ValueTask UnregisterAsync(string elementId) => ValueTask.CompletedTask;

    public ValueTask FocusElementAsync(string elementId) => log.Skip("moving keyboard focus");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
