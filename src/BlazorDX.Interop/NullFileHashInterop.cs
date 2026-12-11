using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Server-side / non-browser implementation of <see cref="IFileHashInterop"/>. There is no Web
/// Crypto and no selected-file element outside WebAssembly, so it reports no client hashes. The
/// authoritative side is the receiver's own re-hash of the bytes it received (the
/// <c>FileHasher</c> streaming verifier), which runs regardless. With a logger, the first skipped
/// hash logs a warning.
/// </summary>
public sealed class NullFileHashInterop : IFileHashInterop
{
    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullFileHashInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullFileHashInterop(ILogger<NullFileHashInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask<IReadOnlyList<FileHashResult>> HashInputFilesAsync(string elementId, string algorithm) =>
        log.Skip<IReadOnlyList<FileHashResult>>(
            "hashing the selected files in the browser (the receiver's own re-hash still runs)", []);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
