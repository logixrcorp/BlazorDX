using Bunit;
using Bunit.Rendering;
using Microsoft.AspNetCore.Components;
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
    /// <summary>
    /// What a component's <c>RendererInfo</c> says. Unset, none, as in an app's own bUnit test, and a chart reads
    /// that as an interactive page. A test of the static or prerendered output sets
    /// <c>new RendererInfo("Static", false)</c> before it renders. Setting it builds the renderer, after which no
    /// service can be added, so it is set at the render, not in the constructor.
    /// </summary>
    protected RendererInfo? Rendering { get; set; }

    public override IRenderedComponent<TComponent> Render<TComponent>(Action<ComponentParameterCollectionBuilder<TComponent>>? parameterBuilder = null)
    {
        SetRendering();
        return base.Render(parameterBuilder);
    }

    public override IRenderedComponent<TComponent> Render<TComponent>(RenderFragment renderFragment)
    {
        SetRendering();
        return base.Render<TComponent>(renderFragment);
    }

    public override IRenderedComponent<ContainerFragment> Render(RenderFragment renderFragment)
    {
        SetRendering();
        return base.Render(renderFragment);
    }

    private void SetRendering()
    {
        if (Rendering is { } info)
        {
            SetRendererInfo(info);
        }
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();
}
