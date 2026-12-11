using BlazorDX.Interop;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// Renders only the items intersecting the scroll viewport (plus a small overscan),
/// keeping the DOM small for arbitrarily large lists. This is the grid's
/// virtualization windowing, generalized into a reusable component for any
/// fixed-height list (option lists, logs, timelines). Reuses the shared scroll/DOM
/// bridge; off-browser it renders the initial window, and on Interactive Server the bridge
/// logs that scrolling past it was skipped.
/// </summary>
/// <typeparam name="TItem">The item type.</typeparam>
public sealed class DxVirtualize<TItem> : ComponentBase, IAsyncDisposable
{
    private int firstVisible;
    private int visibleCount;
    private bool scrollSubscribed;

    [Parameter, EditorRequired] public IReadOnlyList<TItem> Items { get; set; } = [];

    [Parameter, EditorRequired] public RenderFragment<TItem> ChildContent { get; set; } = default!;

    /// <summary>Fixed height of each row in pixels (the windowing math depends on it).</summary>
    [Parameter] public int ItemHeight { get; set; } = 32;

    [Parameter] public int ViewportHeight { get; set; } = 400;

    [Parameter] public int Overscan { get; set; } = 8;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Optional ARIA role for the scroll container (e.g. <c>"rowgroup"</c> when the
    /// virtualizer hosts the body rows of a <c>role="grid"</c>). Defaults to none.
    /// </summary>
    [Parameter] public string? Role { get; set; }

    /// <summary>
    /// Optional ARIA role for each item wrapper. Set to <c>"presentation"</c> so the
    /// wrapper does not interrupt a grid/row/cell hierarchy supplied by the child
    /// content; defaults to none (a plain element).
    /// </summary>
    [Parameter] public string? ItemRole { get; set; }

    /// <summary>
    /// Optional <c>tabindex</c> for the scroll container. Because the container is the
    /// scrollable region, set this to <c>0</c> so it is keyboard-reachable when the
    /// items themselves are not individually focusable (WCAG 2.1.1).
    /// </summary>
    [Parameter] public int? TabIndex { get; set; }

    [Inject] private IGridDomInterop Dom { get; set; } = default!;

    private string ContainerId { get; } = $"dx-virt-{Guid.NewGuid():N}";

    private int LastVisible => Math.Min(Items.Count, firstVisible + visibleCount);

    protected override void OnParametersSet() =>
        visibleCount = (int)Math.Ceiling((double)ViewportHeight / ItemHeight) + (Overscan * 2);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        double topPadding = (double)firstVisible * ItemHeight;
        double bottomPadding = Math.Max(0, (double)(Items.Count - LastVisible) * ItemHeight);

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", ContainerId);
        builder.AddAttribute(2, "class", $"dx-virtualize {Class}".TrimEnd());
        builder.AddAttribute(3, "style", $"height:{ViewportHeight}px;overflow-y:auto;");
        if (Role is not null)
        {
            builder.AddAttribute(12, "role", Role);
        }

        // Always focusable unless the consumer overrides it. This element sets overflow-y:auto on
        // a fixed height, so it is always a scroll container — and a scroll container with no tab
        // stop cannot be scrolled from a keyboard at all (axe scrollable-region-focusable, and
        // WCAG 2.1.1 underneath it). Leaving it to the caller meant the default was unusable.
        builder.AddAttribute(16, "tabindex", TabIndex ?? 0);

        // Spacer rows preserve scroll geometry. When the container declares an ARIA
        // role, mark them presentational so they never interrupt a row hierarchy.
        builder.OpenElement(4, "div");
        builder.AddAttribute(5, "style", $"height:{topPadding}px;");
        if (Role is not null)
        {
            builder.AddAttribute(13, "role", "presentation");
        }

        builder.CloseElement();

        for (int i = firstVisible; i < LastVisible; i++)
        {
            builder.OpenElement(6, "div");
            builder.SetKey(i);
            builder.AddAttribute(7, "class", "dx-virtualize-item");
            builder.AddAttribute(8, "style", $"height:{ItemHeight}px;");
            if (ItemRole is not null)
            {
                builder.AddAttribute(14, "role", ItemRole);
            }

            builder.AddContent(9, ChildContent, Items[i]);
            builder.CloseElement();
        }

        builder.OpenElement(10, "div");
        builder.AddAttribute(11, "style", $"height:{bottomPadding}px;");
        if (Role is not null)
        {
            builder.AddAttribute(15, "role", "presentation");
        }

        builder.CloseElement();

        builder.CloseElement();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || scrollSubscribed)
        {
            return;
        }

        scrollSubscribed = true;
        await Dom.SubscribeScrollAsync(ContainerId, OnScroll);
        await UpdateWindowAsync();
    }

    private void OnScroll() => _ = UpdateWindowAsync();

    private async Task UpdateWindowAsync()
    {
        (double scrollTop, double clientHeight, _) = await Dom.MeasureViewportAsync(ContainerId);
        int viewport = clientHeight > 0 ? (int)clientHeight : ViewportHeight;

        int desiredFirst = Math.Max(0, (int)(scrollTop / ItemHeight) - Overscan);
        int desiredCount = (int)Math.Ceiling((double)viewport / ItemHeight) + (Overscan * 2);
        if (desiredFirst == firstVisible && desiredCount == visibleCount)
        {
            return;
        }

        firstVisible = desiredFirst;
        visibleCount = desiredCount;
        await InvokeAsync(StateHasChanged);
    }

    public ValueTask DisposeAsync() => Dom.DisposeAsync();
}
