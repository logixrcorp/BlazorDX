using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// Shares one <see cref="FilterState"/> with everything inside it and re-renders its content when
/// the state changes, so every chart and grid fed from <see cref="FilterState.Apply{T}"/> redraws
/// together, whichever visual (or <see cref="DxFilterBar"/> chip) changed it. Renders no markup of
/// its own.
/// </summary>
public sealed class DxFilterScope : ComponentBase, IDisposable
{
    private FilterState? subscribed;

    /// <summary>The shared filter state. The host owns it, so its handlers can change it.</summary>
    [Parameter, EditorRequired] public FilterState State { get; set; } = default!;

    /// <summary>The visuals the state filters.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(subscribed, State))
        {
            return;
        }

        Dispose();
        subscribed = State;
        subscribed.Changed += OnChanged;
    }

    private void OnChanged() => InvokeAsync(StateHasChanged);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<CascadingValue<FilterState>>(0);
        builder.AddComponentParameter(1, "Value", State);
        builder.AddComponentParameter(2, "ChildContent", ChildContent);
        builder.CloseComponent();
    }

    public void Dispose()
    {
        if (subscribed is not null)
        {
            subscribed.Changed -= OnChanged;
        }
    }
}
