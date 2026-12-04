using BlazorDX.Primitives.Motion;
using BlazorDX.Primitives.Overlays;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// Tier 2 styled multi-select dropdown. Inherits all behavior from
/// <see cref="MultiSelectPrimitive{TValue}"/> and renders the chosen values as dismissible chips
/// (the rest collapse into "+N"), a filter input with the WAI-ARIA combobox role, a Clear button, a
/// polite status region, and an anchored multiselectable listbox headed by "Select all". The panel
/// reuses DxSelect's option styles (dx-overlay.css); the field is styled by dx-multiselect.css.
/// </summary>
/// <typeparam name="TValue">The option value type.</typeparam>
public sealed class DxMultiSelect<TValue> : MultiSelectPrimitive<TValue>
{
    /// <summary>Accessible name of the combobox and its listbox; falls back to a localized "Options".</summary>
    [Parameter] public string? AriaLabel { get; set; }

    /// <summary>Shown in the input while nothing is chosen; falls back to a localized "Select...".</summary>
    [Parameter] public string? Placeholder { get; set; }

    /// <summary>How many chips show before the rest collapse into "+N".</summary>
    [Parameter] public int MaxVisibleChips { get; set; } = 3;

    [Parameter] public string? Class { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    // DxMultiSelectResources, not DxMultiSelect<TValue>: the default factory derives the resource name from the
    // closed generic type. See docs/localization.md.
    private DxStrings<DxMultiSelectResources>? s;

    private DxStrings<DxMultiSelectResources> S => s ??= new(Services);

    private string Label => AriaLabel ?? S["Label", "Options"];

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-ms {Class}".TrimEnd());

        builder.OpenElement(2, "div");
        builder.AddAttribute(3, "id", FieldId);
        builder.AddAttribute(4, "class", "dx-ms-field");

        for (int i = 0; i < Math.Min(Selected.Count, MaxVisibleChips); i++)
        {
            TValue value = Selected[i];
            string text = TextOf(value);
            builder.OpenComponent<DxChip>(5);
            builder.AddComponentParameter(6, nameof(DxChip.Text), text);
            builder.AddComponentParameter(7, nameof(DxChip.Dismissible), true);
            builder.AddComponentParameter(8, nameof(DxChip.DismissLabel), S["RemoveValue", "Remove {0}", text]);
            builder.AddComponentParameter(9, nameof(DxChip.OnDismiss), EventCallback.Factory.Create(this, () => RemoveAsync(value)));
            builder.CloseComponent();
        }

        if (Selected.Count > MaxVisibleChips)
        {
            builder.OpenElement(10, "span");
            builder.AddAttribute(11, "class", "dx-ms-more");
            builder.AddContent(12, S["More", "+{0}", Selected.Count - MaxVisibleChips]);
            builder.CloseElement();
        }

        builder.OpenElement(13, "input");
        builder.AddAttribute(14, "class", "dx-ms-input");
        builder.AddAttribute(15, "type", "text");
        builder.AddAttribute(16, "role", "combobox");
        builder.AddAttribute(17, "aria-label", Label);
        builder.AddAttribute(18, "aria-autocomplete", "list");
        builder.AddAttribute(19, "aria-expanded", IsOpen ? "true" : "false");
        builder.AddAttribute(20, "aria-describedby", StatusId);
        // Only while the listbox exists: a reference to an id not in the document is axe
        // aria-valid-attr-value (critical). Same guard as DxComboBox.
        if (IsOpen)
        {
            builder.AddAttribute(21, "aria-controls", PanelId);
            if (ActiveOptionId.Length > 0)
            {
                builder.AddAttribute(22, "aria-activedescendant", ActiveOptionId);
            }
        }

        builder.AddAttribute(23, "autocomplete", "off");
        builder.AddAttribute(24, "placeholder", Selected.Count == 0 ? Placeholder ?? S["Placeholder", "Select..."] : null);
        builder.AddAttribute(25, "value", Filter);
        builder.AddAttribute(26, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, OnInput));
        // What @bind emits: the renderer takes the input's text from the event before diffing, so when
        // OnInput keeps Filter (the swallowed Space) the diff writes Filter back over the browser's text.
        builder.SetUpdatesAttributeName("value");
        builder.AddAttribute(27, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnKeyDownAsync));
        builder.AddAttribute(28, "onclick", EventCallback.Factory.Create(this, Open));
        builder.AddElementReferenceCapture(29, CaptureInput);
        builder.CloseElement();

        if (Selected.Count > 0)
        {
            builder.OpenElement(30, "button");
            builder.AddAttribute(31, "type", "button");
            builder.AddAttribute(32, "class", "dx-ms-clear");
            builder.AddAttribute(33, "onclick", EventCallback.Factory.Create(this, ClearAsync));
            builder.AddContent(34, S["Clear", "Clear"]);
            builder.CloseElement();
        }

        builder.CloseElement();

        // Chip removals, Backspace and Select all change the selection without moving focus, so a screen
        // reader would not hear them; the status says what changed.
        builder.OpenElement(35, "span");
        builder.AddAttribute(36, "id", StatusId);
        builder.AddAttribute(37, "class", "dx-ms-sr");
        builder.AddAttribute(38, "role", "status");
        builder.AddContent(39, Removed is null
            ? S["Count", "{0} selected", Selected.Count]
            : S["Removed", "{0} removed, {1} selected", Removed, Selected.Count]);
        builder.CloseElement();

        builder.OpenComponent<PresenceBoundary>(40);
        builder.AddComponentParameter(41, nameof(PresenceBoundary.Visible), IsOpen);
        builder.AddComponentParameter(42, nameof(PresenceBoundary.ExitDurationMs), 120);
        builder.AddComponentParameter(43, nameof(PresenceBoundary.EnterClass), "dx-popover dx-popover-enter");
        builder.AddComponentParameter(44, nameof(PresenceBoundary.LeaveClass), "dx-popover dx-popover-leave");
        builder.AddComponentParameter(45, nameof(PresenceBoundary.ChildContent), (RenderFragment)RenderPanel);
        builder.CloseComponent();

        builder.CloseElement();
    }

    private void RenderPanel(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", PanelId);
        builder.AddAttribute(2, "class", "dx-select-panel dx-ms-panel");
        builder.AddAttribute(3, "role", "listbox");
        builder.AddAttribute(4, "aria-label", Label);
        builder.AddAttribute(5, "aria-multiselectable", "true");
        // Keeps focus in the input when an option is pressed; the toggle runs on click (WCAG 2.5.2).
        builder.AddEventPreventDefaultAttribute(6, "onmousedown", true);
        // Never a Tab stop: Chromium makes a scroller with no focusable child one, so with nothing chosen (no Clear
        // button after the input) Tab from the input landed on this closing panel, then on the page body.
        builder.AddAttribute(13, "tabindex", "-1");

        if (AnySelectable)
        {
            Option(builder, 0, S["SelectAll", "Select all"], AllSelected, disabled: false, "dx-ms-all");
        }
        else
        {
            // A listbox with no option is axe aria-required-children (critical), so the empty state is one.
            builder.OpenElement(7, "div");
            builder.AddAttribute(8, "role", "option");
            builder.AddAttribute(9, "class", "dx-combo-empty");
            builder.AddAttribute(10, "aria-disabled", "true");
            builder.AddAttribute(11, "aria-selected", "false");
            builder.AddContent(12, S["NoMatches", "No matches"]);
            builder.CloseElement();
        }

        for (int i = 0; i < Items.Count; i++)
        {
            if (Matches(i))
            {
                Option(builder, i + 1, Items[i].Text, IsSelected(i), Items[i].Disabled, null);
            }
        }

        builder.CloseElement();
    }

    private void Option(RenderTreeBuilder builder, int index, string text, bool selected, bool disabled, string? extra)
    {
        string css = "dx-select-option";
        css += disabled ? " dx-select-option-disabled" : string.Empty;
        css += selected ? " dx-select-option-selected" : string.Empty;
        css += IsActive(index) ? " dx-select-option-active" : string.Empty;
        css += extra is null ? string.Empty : " " + extra;

        builder.OpenElement(20, "div");
        builder.SetKey(index);
        builder.AddAttribute(21, "id", OptionId(index));
        builder.AddAttribute(22, "role", "option");
        builder.AddAttribute(23, "class", css);
        builder.AddAttribute(24, "aria-selected", selected ? "true" : "false");
        if (disabled)
        {
            builder.AddAttribute(25, "aria-disabled", "true");
        }
        else
        {
            builder.AddAttribute(26, "onclick", EventCallback.Factory.Create(this, () => ToggleAsync(index)));
        }

        builder.AddContent(27, text);
        builder.CloseElement();
    }
}

/// <summary>
/// Resource-name anchor for <see cref="DxMultiSelect{TValue}"/>, which is generic: the default localizer
/// factory derives a resource name from the <i>closed</i> type, so localizing against the component itself
/// would look for a different resource per type argument.
/// </summary>
public sealed class DxMultiSelectResources;
