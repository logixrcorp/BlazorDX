using BlazorDX.Primitives.Motion;
using BlazorDX.Primitives.Overlays;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// Tier 2 styled combo box (typeahead). Inherits all behavior from
/// <see cref="ComboBoxPrimitive{TValue}"/> and renders a filtering text input plus
/// an anchored dropdown of matching options, following the WAI-ARIA combobox
/// pattern (focus stays in the input; the active option is exposed via
/// aria-activedescendant). Styling is CSS-variable driven (see dx-overlay.css).
/// </summary>
/// <typeparam name="TValue">The option value type.</typeparam>
public sealed class DxComboBox<TValue> : ComboBoxPrimitive<TValue>
{
    [Parameter] public string? Class { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    // DxComboBoxResources, not DxComboBox<TValue>: the default factory derives the resource name from the closed
    // generic type, so localizing against the component would look for a different
    // resource per TValue. See docs/localization.md.
    private DxStrings<DxComboBoxResources>? s;

    private DxStrings<DxComboBoxResources> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-combo-root {Class}".TrimEnd());

        builder.OpenElement(2, "input");
        builder.AddAttribute(3, "id", AnchorId);
        builder.AddAttribute(4, "class", "dx-combo-input");
        builder.AddAttribute(5, "type", "text");
        builder.AddAttribute(6, "role", "combobox");
        builder.AddAttribute(7, "aria-autocomplete", "list");
        builder.AddAttribute(8, "aria-expanded", IsOpen ? "true" : "false");
        // Only while the panel exists. The listbox renders on open, so emitting this
        // unconditionally left aria-controls pointing at an id that is not in the document
        // whenever the combo was closed — axe aria-valid-attr-value, critical, and a screen
        // reader following the reference finds nothing.
        if (IsOpen)
        {
            builder.AddAttribute(9, "aria-controls", PanelId);
        }

        builder.AddAttribute(10, "placeholder", ResolvedPlaceholder);
        builder.AddAttribute(11, "value", Filter);
        // Same reasoning as aria-controls above: the options only exist while the panel is open,
        // so a closed combo pointed aria-activedescendant at an element that is not in the
        // document. Both had to be guarded — fixing only aria-controls left the rule reporting.
        if (IsOpen && ActiveOptionId.Length > 0)
        {
            builder.AddAttribute(12, "aria-activedescendant", ActiveOptionId);
        }

        builder.AddAttribute(13, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, OnInput));
        builder.AddAttribute(14, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnInputKeyDownAsync));
        builder.AddAttribute(15, "onfocus", EventCallback.Factory.Create(this, OpenFromFocus));
        builder.CloseElement();

        builder.OpenComponent<PresenceBoundary>(16);
        builder.AddComponentParameter(17, nameof(PresenceBoundary.Visible), IsOpen);
        builder.AddComponentParameter(18, nameof(PresenceBoundary.ExitDurationMs), ExitDurationMs);
        builder.AddComponentParameter(19, nameof(PresenceBoundary.EnterClass), "dx-popover dx-popover-enter");
        builder.AddComponentParameter(20, nameof(PresenceBoundary.LeaveClass), "dx-popover dx-popover-leave");
        builder.AddComponentParameter(21, nameof(PresenceBoundary.ChildContent), (RenderFragment)RenderPanel);
        builder.CloseComponent();

        builder.CloseElement();
    }

    private void RenderPanel(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", PanelId);
        builder.AddAttribute(2, "class", "dx-select-panel");
        builder.AddAttribute(3, "role", "listbox");
        // Never a Tab stop: the list scrolls, and Chromium makes a scroller with no focusable child one, so Tab
        // from the input landed here. Focus stays in the input; the options are reached by aria-activedescendant.
        builder.AddAttribute(4, "tabindex", "-1");
        // A press anywhere in the list keeps focus in the input (no blur, list stays open); an option is chosen on
        // click, the up-event, so a press that moves off it before release is cancelled (WCAG 2.5.2). A press on the
        // padding or "No matches" took focus off the input, and choosing an option then refocused the input, which
        // reopened the list as it was leaving.
        builder.AddEventPreventDefaultAttribute(5, "onmousedown", true);

        if (Filtered.Count == 0)
        {
            builder.OpenElement(6, "div");
            builder.AddAttribute(7, "class", "dx-combo-empty");
            builder.AddContent(8, S["NoMatches", "No matches"]);
            builder.CloseElement();
        }

        for (int index = 0; index < Filtered.Count; index++)
        {
            ListOption<TValue> option = Filtered[index];
            int captured = index;

            string css = "dx-select-option";
            if (option.Disabled)
            {
                css += " dx-select-option-disabled";
            }

            if (IsActive(index))
            {
                css += " dx-select-option-active";
            }

            builder.OpenElement(9, "div");
            builder.SetKey(option);
            builder.AddAttribute(10, "id", OptionId(index));
            builder.AddAttribute(11, "role", "option");
            builder.AddAttribute(12, "class", css);
            if (!option.Disabled)
            {
                builder.AddAttribute(13, "onclick", EventCallback.Factory.Create(this, () => SelectAsync(captured)));
            }

            builder.AddContent(14, option.Text);
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}

/// <summary>
/// Resource-name anchor for <see cref="DxComboBox{TValue}"/>, which is generic: the default localizer
/// factory derives a resource name from the <i>closed</i> type, so localizing against the
/// component itself would look for a different resource per type argument.
/// </summary>
public sealed class DxComboBoxResources;
