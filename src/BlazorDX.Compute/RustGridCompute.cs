using System.Runtime.Versioning;
using BlazorDX.Interop;

namespace BlazorDX.Compute;

/// <summary>
/// Browser implementation of <see cref="IGridCompute"/> that delegates to the
/// Rust <c>dx_grid</c> wasm kernels through <see cref="IGridWasmInterop"/>. Only
/// resolved when running under WebAssembly; the server path uses
/// <see cref="ManagedGridCompute"/>, and so does this class when the kernels
/// cannot load.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class RustGridCompute(IGridWasmInterop interop) : IGridCompute
{
    private readonly ManagedGridCompute fallback = new();
    private bool loadFailed;

    public string Backend => loadFailed ? fallback.Backend : "Rust (WebAssembly)";

    public async ValueTask<int[]> SortAsync(double[] values, bool descending) =>
        await CanRunRustAsync()
            ? await interop.SortAsync(values, descending)
            : await fallback.SortAsync(values, descending);

    public async ValueTask<int[]> FilterGreaterOrEqualAsync(double[] values, double threshold) =>
        await CanRunRustAsync()
            ? await interop.FilterGreaterOrEqualAsync(values, threshold)
            : await fallback.FilterGreaterOrEqualAsync(values, threshold);

    public async ValueTask<GridAggregate> AggregateAsync(double[] values)
    {
        if (!await CanRunRustAsync())
        {
            return await fallback.AggregateAsync(values);
        }

        // [count, sum, min, max, mean] from the Rust kernel.
        double[] stats = await interop.AggregateAsync(values);
        return new GridAggregate(stats[0], stats[1], stats[2], stats[3], stats[4]);
    }

    public async ValueTask<int[]> HistogramAsync(double[] values, int bins, double min, double max) =>
        await CanRunRustAsync()
            ? await interop.HistogramAsync(values, bins, min, max)
            : await fallback.HistogramAsync(values, bins, min, max);

    public async ValueTask<int[]> DownsampleAsync(double[] x, double[] y, int threshold) =>
        await CanRunRustAsync()
            ? await interop.DownsampleAsync(x, y, threshold)
            : await fallback.DownsampleAsync(x, y, threshold);

    // dx_grid.wasm or its JavaScript can be missing: a deploy that left a file out, a proxy that blocks .wasm, a lost
    // connection. The grid then sorts and totals in C# until the page reloads, instead of throwing at every sort.
    private async ValueTask<bool> CanRunRustAsync()
    {
        if (!loadFailed)
        {
            try
            {
                await interop.EnsureLoadedAsync();
            }
            catch (Exception error)
            {
                // Every component that waits for the kernels gets here; the first one says it.
                if (!loadFailed)
                {
                    // Not Console.Error: Blazor shows its "unhandled error" bar for anything written there.
                    Console.WriteLine($"BlazorDX computes in C#, because its Rust kernels did not load: {error.Message}");
                }

                loadFailed = true;
            }
        }

        return !loadFailed;
    }
}
