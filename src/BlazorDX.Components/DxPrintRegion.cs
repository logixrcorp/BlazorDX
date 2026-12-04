using BlazorDX.Interop;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A dashboard region with a Print button that prints only this region. While it prints,
/// <c>dx-export.css</c> hides the rest of the page, so the browser's print dialog ("Save as PDF")
/// produces a PDF of the region alone; no PDF library is involved. The button itself never prints.
/// </summary>
public sealed class DxPrintRegion : ComponentBase
{
    private readonly string id = $"dx-printregion-{Guid.NewGuid():N}";

    /// <summary>The region's content.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>Extra CSS classes appended to the region.</summary>
    [Parameter] public string? Class { get; set; }

    [Inject] private IExportInterop Interop { get; set; } = default!;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxPrintRegion>? s;

    private DxStrings<DxPrintRegion> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", id);
        builder.AddAttribute(2, "class", $"dx-printregion {Class}".TrimEnd());

        builder.OpenElement(3, "div");
        builder.AddAttribute(4, "class", "dx-printregion-actions");
        builder.OpenElement(5, "button");
        builder.AddAttribute(6, "type", "button");
        builder.AddAttribute(7, "class", "dx-btn dx-btn-secondary");
        builder.AddAttribute(8, "onclick", EventCallback.Factory.Create(this, () => Interop.PrintAsync(id).AsTask()));
        builder.AddContent(9, S["Print", "Print or save as PDF"]);
        builder.CloseElement();
        builder.CloseElement();

        builder.AddContent(10, ChildContent);

        builder.CloseElement();
    }
}
