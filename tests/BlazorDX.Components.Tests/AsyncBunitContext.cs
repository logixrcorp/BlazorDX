using Bunit;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// bUnit 2's <see cref="BunitContext"/> has to be disposed asynchronously once its services hold
/// an IAsyncDisposable-only interop (the Null*Interop doubles), but xunit v2 only calls Dispose()
/// on a test class. IAsyncLifetime.DisposeAsync runs first, so the container is already gone when
/// Dispose() follows.
/// </summary>
// ponytail: drop this when the tests move to xunit v3, which awaits a test class's DisposeAsync itself.
public abstract class AsyncBunitContext : BunitContext, IAsyncLifetime
{
    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();
}
