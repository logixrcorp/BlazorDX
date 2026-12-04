using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// The enclosing <see cref="DxFilterScope"/>'s active filters, one dismissible chip per field
/// (styled as <see cref="DxChip"/>), and a Clear all button. A polite live region says what the
/// filters are after each change, since a click on a chart redraws visuals elsewhere on the page.
/// Styling: dx-filterbar.css with dx-display.css's chip and button classes.
/// </summary>
public sealed class DxFilterBar : ComponentBase, IDisposable
{
    private FilterState? subscribed;
    private string announcement = string.Empty;
    private ElementReference clearAll;

    [CascadingParameter] private FilterState? State { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxFilterBar>? s;

    private DxStrings<DxFilterBar> S => s ??= new(Services);

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(subscribed, State))
        {
            return;
        }

        Dispose();
        subscribed = State;
        if (subscribed is not null)
        {
            subscribed.Changed += OnChanged;
        }
    }

    private void OnChanged()
    {
        announcement = subscribed!.Fields.Count == 0
            ? S["NoFilters", "No filters applied"]
            : subscribed.Highlighting
                ? S["HighlightedBy", "Highlighting {0}", string.Join("; ", subscribed.Fields.Select(Describe))]
                : S["FilteredBy", "Filtered by {0}", string.Join("; ", subscribed.Fields.Select(Describe))];
        InvokeAsync(StateHasChanged);
    }

    private string Describe(string field) => S["Filter", "{0}: {1}", field, string.Join(", ", State!.Values(field))];

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (State is null)
        {
            return;
        }

        bool any = State.Fields.Count > 0;

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "dx-filterbar");
        builder.AddAttribute(2, "role", "group");
        builder.AddAttribute(3, "aria-label", S["Label", "Active filters"]);

        if (any)
        {
            builder.OpenElement(4, "ul");
            builder.AddAttribute(5, "class", "dx-filterbar-list");
            foreach (string field in State.Fields)
            {
                string text = Describe(field);
                builder.OpenElement(6, "li");
                builder.SetKey(field);
                builder.AddAttribute(7, "class", "dx-chip dx-chip-default");

                builder.OpenElement(8, "span");
                builder.AddAttribute(9, "class", "dx-chip-label");
                builder.AddContent(10, text);
                builder.CloseElement();

                // Not DxChip itself: its button is named "Remove" whichever chip it is on.
                builder.OpenElement(11, "button");
                builder.AddAttribute(12, "type", "button");
                builder.AddAttribute(13, "class", "dx-chip-remove");
                builder.AddAttribute(14, "aria-label", S["Remove", "Remove filter {0}", text]);
                builder.AddAttribute(15, "onclick", EventCallback.Factory.Create(this, () => RemoveAsync(field)));
                builder.AddContent(16, "×");
                builder.CloseElement();

                builder.CloseElement();
            }

            builder.CloseElement();
        }
        else
        {
            builder.OpenElement(17, "span");
            builder.AddAttribute(18, "class", "dx-filterbar-empty");
            builder.AddContent(19, S["NoFilters", "No filters applied"]);
            builder.CloseElement();
        }

        // aria-disabled, not disabled: focus lands here after a chip goes, and stays after Clear all.
        builder.OpenElement(20, "button");
        builder.AddAttribute(21, "type", "button");
        builder.AddAttribute(22, "class", "dx-btn dx-btn-secondary dx-filterbar-clear");
        builder.AddAttribute(23, "aria-disabled", any ? null : "true");
        builder.AddAttribute(24, "onclick", EventCallback.Factory.Create(this, State.ClearAll));
        builder.AddElementReferenceCapture(25, element => clearAll = element);
        builder.AddContent(26, S["ClearAll", "Clear all"]);
        builder.CloseElement();

        builder.OpenElement(27, "div");
        builder.AddAttribute(28, "class", "dx-filterbar-sr");
        builder.AddAttribute(29, "role", "status");
        builder.AddAttribute(30, "aria-live", "polite");
        builder.AddContent(31, announcement);
        builder.CloseElement();

        builder.CloseElement();
    }

    // ponytail: focus goes to Clear all, not the neighbouring chip; keep a reference per chip if
    // users removing several filters in a row find the extra Shift+Tab awkward.
    private async Task RemoveAsync(string field)
    {
        State!.Clear(field);
        await clearAll.FocusAsync();
    }

    public void Dispose()
    {
        if (subscribed is not null)
        {
            subscribed.Changed -= OnChanged;
        }
    }
}
