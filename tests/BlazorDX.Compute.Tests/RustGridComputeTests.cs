using System.Runtime.Versioning;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Xunit;

namespace BlazorDX.Compute.Tests;

/// <summary>When dx_grid.wasm cannot load, the browser computes in C# instead of throwing at every sort.</summary>
[SupportedOSPlatform("browser")]
public sealed class RustGridComputeTests
{
    [Fact]
    public async Task Computes_in_csharp_when_the_rust_kernels_do_not_load()
    {
        FakeInterop interop = new() { LoadError = new InvalidOperationException("dx_grid.wasm request failed: 404 Not Found") };
        RustGridCompute compute = new(interop);

        int[] sorted = await compute.SortAsync([3.0, 1.0, 2.0], descending: false);
        int[] filtered = await compute.FilterGreaterOrEqualAsync([3.0, 1.0, 2.0], 2);
        GridAggregate total = await compute.AggregateAsync([3.0, 1.0, 2.0]);
        int[] bins = await compute.HistogramAsync([0.0, 1.0, 2.0], 2, 0, 2);
        int[] kept = await compute.DownsampleAsync([0.0, 1.0], [5.0, 6.0], 10);

        Assert.Equal([1, 2, 0], sorted);
        Assert.Equal([0, 2], filtered);
        Assert.Equal(6, total.Sum);
        Assert.Equal([1, 2], bins);
        Assert.Equal([0, 1], kept);
        Assert.Equal("Managed C#", compute.Backend);
        Assert.Equal(1, interop.Loads);
    }

    [Fact]
    public async Task Says_once_that_it_computes_in_csharp_when_several_components_wait_for_the_kernels()
    {
        FakeInterop interop = new() { LoadError = new InvalidOperationException("404") };
        RustGridCompute compute = new(interop);
        interop.Loading = async () =>
        {
            if (interop.Loads < 4)   // the next component asks before this load fails
            {
                await compute.AggregateAsync([1.0]);
            }
        };
        TextWriter console = Console.Out;
        using StringWriter written = new();
        Console.SetOut(written);
        try
        {
            await compute.AggregateAsync([1.0]);
        }
        finally
        {
            Console.SetOut(console);
        }

        Assert.Equal(4, interop.Loads);
        Assert.Equal(2, written.ToString().Split("BlazorDX computes in C#").Length);
    }

    [Fact]
    public async Task Computes_in_rust_when_the_kernels_load()
    {
        FakeInterop interop = new();
        RustGridCompute compute = new(interop);

        int[] sorted = await compute.SortAsync([3.0, 1.0, 2.0], descending: false);

        Assert.Equal([42], sorted);
        Assert.Equal("Rust (WebAssembly)", compute.Backend);
    }

    private sealed class FakeInterop : IGridWasmInterop
    {
        public Exception? LoadError { get; init; }

        public Func<Task> Loading { get; set; } = () => Task.CompletedTask;

        public int Loads { get; private set; }

        public async ValueTask EnsureLoadedAsync()
        {
            Loads++;
            await Loading();
            await Rust(0);
        }

        public ValueTask<int[]> SortAsync(double[] values, bool descending) => Rust(new[] { 42 });

        public ValueTask<int[]> FilterGreaterOrEqualAsync(double[] values, double threshold) => Rust(new[] { 42 });

        public ValueTask<double[]> AggregateAsync(double[] values) => Rust(new double[5]);

        public ValueTask<int[]> HistogramAsync(double[] values, int bins, double min, double max) => Rust(new[] { 42 });

        public ValueTask<int[]> DownsampleAsync(double[] x, double[] y, int threshold) => Rust(new[] { 42 });

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private ValueTask<T> Rust<T>(T result) =>
            LoadError is null ? ValueTask.FromResult(result) : ValueTask.FromException<T>(LoadError);
    }
}
