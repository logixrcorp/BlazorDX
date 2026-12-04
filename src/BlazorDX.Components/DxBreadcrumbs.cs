using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>One entry in a <see cref="DxBreadcrumbs"/> trail.</summary>
/// <param name="Text">Visible label.</param>
/// <param name="Href">Optional link target; the last item is rendered as the current page.</param>
public readonly record struct BreadcrumbItem(string Text, string? Href = null);

/// <summary>
/// A breadcrumb navigation trail. Renders a semantic <c>&lt;nav&gt;</c> /
/// <c>&lt;ol&gt;</c>; the final item is marked <c>aria-current="page"</c> and is
/// never a link. Styling is token-driven (see dx-structure.css).
/// </summary>
/// <remarks>
/// With <see cref="OnItemSelected"/> wired, an item without <see cref="BreadcrumbItem.Href"/> (but the
/// last) is a button that raises it: an in-page trail, such as <see cref="DxDrillDown{TRow}"/>'s.
/// </remarks>
public sealed class DxBreadcrumbs : ComponentBase
{
    [Parameter] public IReadOnlyList<BreadcrumbItem> Items { get; set; } = [];

    /// <summary>Separator glyph between items.</summary>
    [Parameter] public string Separator { get; set; } = "/";

    [Parameter] public string? AriaLabel { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Raised with the index of a chosen item that has no <see cref="BreadcrumbItem.Href"/>. When the
    /// chosen item becomes the last, focus moves to it, so it does not fall to the page with its button.
    /// </summary>
    [Parameter] public EventCallback<int> OnItemSelected { get; set; }

    private ElementReference current;
    private int chosen = -1;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxBreadcrumbs>? s;

    private DxStrings<DxBreadcrumbs> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "nav");
        builder.AddAttribute(1, "class", $"dx-breadcrumbs {Class}".TrimEnd());
        builder.AddAttribute(2, "aria-label", AriaLabel ?? S["BreadcrumbLabel", "Breadcrumb"]);

        builder.OpenElement(3, "ol");
        builder.AddAttribute(4, "class", "dx-breadcrumbs-list");

        for (int index = 0; index < Items.Count; index++)
        {
            BreadcrumbItem item = Items[index];
            bool isLast = index == Items.Count - 1;

            builder.OpenElement(5, "li");
            builder.SetKey(index);
            builder.AddAttribute(6, "class", "dx-breadcrumb-item");

            bool button = string.IsNullOrEmpty(item.Href) && OnItemSelected.HasDelegate;
            if (isLast || (string.IsNullOrEmpty(item.Href) && !button))
            {
                builder.OpenElement(7, "span");
                builder.AddAttribute(8, "class", "dx-breadcrumb-current");
                if (isLast)
                {
                    builder.AddAttribute(9, "aria-current", "page");
                }

                if (isLast && OnItemSelected.HasDelegate)
                {
                    builder.AddAttribute(19, "tabindex", "-1");
                    builder.AddElementReferenceCapture(20, element => current = element);
                }

                builder.AddContent(10, item.Text);
                builder.CloseElement();
            }
            else if (button)
            {
                int captured = index;
                builder.OpenElement(21, "button");
                builder.AddAttribute(22, "type", "button");
                builder.AddAttribute(23, "class", "dx-breadcrumb-link dx-breadcrumb-button");
                builder.AddAttribute(24, "onclick", EventCallback.Factory.Create(this, () => SelectAsync(captured)));
                builder.AddContent(25, item.Text);
                builder.CloseElement();
            }
            else
            {
                builder.OpenElement(11, "a");
                builder.AddAttribute(12, "class", "dx-breadcrumb-link");
                builder.AddAttribute(13, "href", item.Href);
                builder.AddContent(14, item.Text);
                builder.CloseElement();
            }

            if (!isLast)
            {
                builder.OpenElement(15, "span");
                builder.AddAttribute(16, "class", "dx-breadcrumb-sep");
                builder.AddAttribute(17, "aria-hidden", "true");
                builder.AddContent(18, Separator);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }

    private Task SelectAsync(int index)
    {
        chosen = index;
        return OnItemSelected.InvokeAsync(index);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        int picked = chosen;
        chosen = -1;
        if (picked >= 0 && picked == Items.Count - 1)
        {
            await current.FocusAsync();
        }
    }
}
