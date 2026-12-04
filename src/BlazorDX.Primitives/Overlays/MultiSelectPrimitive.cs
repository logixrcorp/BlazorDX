using BlazorDX.Interop;
using BlazorDX.Primitives.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Primitives.Overlays;

/// <summary>
/// Tier 1 headless multi-select dropdown: an editable combobox whose text filters an anchored,
/// multiselectable listbox, with the chosen values kept in the order they were chosen. Focus stays in
/// the input and the active option is exposed through aria-activedescendant (the WAI-ARIA combobox
/// pattern). Option index 0 is "Select all", which toggles every visible, enabled option; option
/// <c>i + 1</c> is <c>Items[i]</c>. Renders no markup itself.
/// </summary>
/// <remarks>
/// Keys in the input: Down/Up open the list or move the active option; Enter toggles it; Space toggles
/// it too while the filter is empty or after an arrow key (once you are typing a filter, Space is a
/// space); Backspace in an empty filter removes the last chosen value; Escape and Tab close.
/// </remarks>
/// <typeparam name="TValue">The option value type.</typeparam>
public class MultiSelectPrimitive<TValue> : ComponentBase, IAsyncDisposable
{
    /// <summary>Roving state over [Select all, Items...] (highlight only; focus stays in the input).</summary>
    protected readonly RovingTabIndex Roving = new();

    private readonly string id = $"dx-ms-{Guid.NewGuid():N}";
    private List<TValue> selected = [];
    private ElementReference input;
    private bool behaviorsActive;
    private bool navigated;    // an arrow key moved the active option since the filter last changed
    private bool swallowSpace; // the next input event carries the Space that just toggled an option

    [Parameter] public IReadOnlyList<ListOption<TValue>> Items { get; set; } = [];

    /// <summary>The chosen values; two-way bindable with <c>@bind-Values</c>.</summary>
    [Parameter] public IReadOnlyCollection<TValue>? Values { get; set; }

    [Parameter] public EventCallback<IReadOnlyCollection<TValue>> ValuesChanged { get; set; }

    [Inject] private IOverlayInterop Overlay { get; set; } = default!;
    [Inject] private IAnchorInterop Anchor { get; set; } = default!;

    /// <summary>The box around the chips and the input: the panel's anchor, and inside it a click is not "outside".</summary>
    protected string FieldId => id + "-field";

    protected string PanelId => id + "-panel";

    /// <summary>The polite status region the input is described by.</summary>
    protected string StatusId => id + "-status";

    /// <summary>Current text in the input (the filter).</summary>
    protected string Filter { get; private set; } = string.Empty;

    protected bool IsOpen { get; private set; }

    /// <summary>The chosen values in the order they were chosen.</summary>
    protected IReadOnlyList<TValue> Selected => selected;

    /// <summary>Text of the value the last removal took out (for the status region); null after any other change.</summary>
    protected string? Removed { get; private set; }

    /// <summary>The DOM id of the active option, for aria-activedescendant (empty when none).</summary>
    protected string ActiveOptionId => Roving.ActiveIndex >= 0 ? OptionId(Roving.ActiveIndex) : string.Empty;

    /// <summary>Whether any visible option can be chosen (false: show the empty state, hide Select all).</summary>
    protected bool AnySelectable => Selectable().Any();

    /// <summary>Whether every visible, enabled option is chosen (Select all's aria-selected).</summary>
    protected bool AllSelected => AnySelectable && Selectable().All(IsChosen);

    protected string OptionId(int index) => $"{id}-opt-{index}";

    protected bool IsActive(int index) => Roving.IsActive(index);

    /// <summary>Whether <c>Items[item]</c> passes the filter (case-insensitive substring).</summary>
    protected bool Matches(int item) => Items[item].Text.Contains(Filter, StringComparison.OrdinalIgnoreCase);

    protected bool IsSelected(int item) => IsChosen(Items[item].Value);

    /// <summary>The option text for a chosen value (its ToString when no option carries it).</summary>
    protected string TextOf(TValue value) =>
        Items.FirstOrDefault(option => EqualityComparer<TValue>.Default.Equals(option.Value, value))?.Text
        ?? value?.ToString() ?? string.Empty;

    protected void CaptureInput(ElementReference element) => input = element;

    protected override void OnParametersSet()
    {
        selected = Values?.ToList() ?? [];
        int active = Roving.ActiveIndex;
        Configure();

        // New Items can hide or disable the active option, or leave none: its id would then point at nothing
        // (axe aria-valid-attr-value) and Enter would toggle a value the user cannot see. Keep it if it is
        // still shown and enabled, else move where typing would (DxComboBox re-filters the same way).
        Roving.Clear();
        Roving.MoveTo(active);
        if (IsOpen && Roving.ActiveIndex < 0)
        {
            Roving.MoveFirst();
            if (Filter.Length > 0)
            {
                Roving.MoveNext(); // the first match, not Select all
            }
        }
    }

    protected void OnInput(ChangeEventArgs args)
    {
        if (swallowSpace)
        {
            // ponytail: drops the Space that toggled an option by ignoring the input event it raised; the styled
            // layer marks oninput as updating "value" (SetUpdatesAttributeName), so the render writes Filter back
            // over the browser's text. The space shows for one round trip on Blazor Server; JS preventDefault per
            // key if that flash ever matters.
            swallowSpace = false;
            return;
        }

        Filter = args.Value?.ToString() ?? string.Empty;
        navigated = false;
        IsOpen = true;
        Configure();
        Roving.MoveFirst();
        if (Filter.Length > 0)
        {
            Roving.MoveNext(); // the first match, not Select all
        }
    }

    protected async Task OnKeyDownAsync(KeyboardEventArgs args)
    {
        swallowSpace = false;
        switch (args.Key)
        {
            case "ArrowDown" or "ArrowUp":
                if (!IsOpen)
                {
                    Open();
                }
                else if (args.Key == "ArrowDown")
                {
                    Roving.MoveNext();
                }
                else
                {
                    Roving.MovePrevious();
                }

                navigated = true;
                break;
            case "Enter":
                await ActivateAsync();
                break;
            case " " when Filter.Length == 0 || navigated:
                swallowSpace = true;
                await ActivateAsync();
                break;
            case "Backspace" when Filter.Length == 0 && selected.Count > 0:
                await RemoveAsync(selected[^1]);
                break;
            case "Escape" or "Tab":
                Close();
                break;
        }
    }

    /// <summary>Opens the list (the input's click handler); a no-op when it is already open.</summary>
    protected void Open()
    {
        if (!IsOpen)
        {
            IsOpen = true;
            Roving.MoveFirst();
        }
    }

    /// <summary>Toggles option <paramref name="index"/> (0 = Select all) and makes it the active option.</summary>
    protected Task ToggleAsync(int index)
    {
        Roving.MoveTo(index);
        if (index == 0 && AnySelectable)
        {
            List<TValue> shown = Selectable().ToList();
            return SetAsync(AllSelected ? selected.Except(shown) : selected.Union(shown));
        }

        if (index < 1 || index > Items.Count || Items[index - 1].Disabled || !Matches(index - 1))
        {
            return Task.CompletedTask;
        }

        TValue value = Items[index - 1].Value;
        return SetAsync(IsChosen(value) ? selected.Except([value]) : selected.Append(value));
    }

    /// <summary>Removes one chosen value (a chip's dismiss, or Backspace) and returns focus to the input.</summary>
    protected async Task RemoveAsync(TValue value)
    {
        await SetAsync(selected.Except([value]), TextOf(value));
        await FocusInputAsync(); // the chip button that had focus is gone
    }

    protected async Task ClearAsync()
    {
        await SetAsync([]);
        await FocusInputAsync(); // the Clear button that had focus is gone
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (IsOpen && !behaviorsActive)
        {
            behaviorsActive = true;
            await Anchor.AttachAsync(PanelId, FieldId, "bottom", "start", 4);
            await Overlay.OpenAsync(
                PanelId, FieldId, trapFocus: false, lockScroll: false, closeOnEscape: false, closeOnOutsideClick: true, OnDismiss);
        }
        else if (!IsOpen && behaviorsActive)
        {
            behaviorsActive = false;
            await Overlay.CloseAsync(PanelId);
            await Anchor.DetachAsync(PanelId);
        }
    }

    // ponytail: List.Contains per option is O(options x chosen) a render; a HashSet when lists reach thousands.
    private bool IsChosen(TValue value) => selected.Contains(value);

    private IEnumerable<TValue> Selectable() =>
        Items.Where((option, i) => !option.Disabled && Matches(i)).Select(option => option.Value);

    private void Configure() =>
        Roving.Configure(Items.Count + 1, index => index == 0 ? AnySelectable : !Items[index - 1].Disabled && Matches(index - 1));

    private Task ActivateAsync()
    {
        if (IsOpen)
        {
            return ToggleAsync(Roving.ActiveIndex);
        }

        Open();
        return Task.CompletedTask;
    }

    private async Task SetAsync(IEnumerable<TValue> values, string? removed = null)
    {
        selected = values.ToList();
        Removed = removed;
        await ValuesChanged.InvokeAsync(selected);
    }

    private void Close()
    {
        IsOpen = false;
        Filter = string.Empty;
        navigated = false;
        Configure();
        Roving.Clear();
    }

    private async Task FocusInputAsync()
    {
        try
        {
            await input.FocusAsync();
        }
        catch (InvalidOperationException)
        {
            // Not rendered interactively (prerender); nothing to focus.
        }
    }

    private void OnDismiss() => _ = InvokeAsync(() =>
    {
        Close();
        StateHasChanged();
    });

    public async ValueTask DisposeAsync()
    {
        if (behaviorsActive)
        {
            await Overlay.CloseAsync(PanelId);
            await Anchor.DetachAsync(PanelId);
        }
    }
}
