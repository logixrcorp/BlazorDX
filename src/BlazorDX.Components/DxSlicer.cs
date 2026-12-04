using System.Globalization;
using BlazorDX.Primitives.Overlays;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>How a <see cref="DxSlicer"/> picks its field's values.</summary>
public enum SlicerMode
{
    /// <summary>A native checkbox per value, with a search box, Select all and Clear.</summary>
    List,

    /// <summary>A <see cref="DxMultiSelect{TValue}"/> dropdown (its own Select all and Clear).</summary>
    Dropdown,

    /// <summary>Native From and To date inputs; the field's values are ISO dates (<c>yyyy-MM-dd</c>).</summary>
    DateRange,

    /// <summary>Native From and To number inputs; the field's values are invariant-culture numbers.</summary>
    NumberRange,
}

/// <summary>
/// A slicer for one field of the enclosing <see cref="DxFilterScope"/>: it shows the scope's
/// selection of <see cref="Field"/> and writes the user's choice back, so a chart click, a
/// <see cref="DxFilterBar"/> chip or another slicer on the same field updates it too. A fieldset
/// whose legend is <see cref="Label"/>, a visible "n of m selected" count (a polite status), and a
/// list, dropdown, date range or number range body (<see cref="Mode"/>). Native controls only, so
/// Tab, Space and the arrow keys are the browser's own. Renders nothing outside a scope.
/// Styling: dx-slicer.css with dx-input.css and dx-display.css's button classes.
/// </summary>
public sealed class DxSlicer : ComponentBase
{
    private IReadOnlyList<ListOption<string>> options = [];
    private string search = string.Empty;
    private string from = string.Empty;
    private string to = string.Empty;

    [CascadingParameter] private FilterState? State { get; set; }

    /// <summary>The <see cref="FilterState"/> field this slicer reads and writes.</summary>
    [Parameter, EditorRequired] public string Field { get; set; } = string.Empty;

    /// <summary>
    /// The field's values: the options, in display order. A range slicer takes its inputs' min and
    /// max and its count from them; its filter is the range itself, so a value they lack still matches.
    /// </summary>
    [Parameter] public IReadOnlyList<string> Items { get; set; } = [];

    [Parameter] public SlicerMode Mode { get; set; }

    /// <summary>The visible legend and accessible name; falls back to <see cref="Field"/>.</summary>
    [Parameter] public string? Label { get; set; }

    [Parameter] public string? Class { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxSlicer>? s;

    private DxStrings<DxSlicer> S => s ??= new(Services);

    private string Name => Label ?? Field;

    // No Changed subscription: DxFilterScope re-renders on every change, and its cascade then sets
    // this component's parameters again, wherever it is nested.
    protected override void OnParametersSet()
    {
        options = [.. Items.Select(v => new ListOption<string>(v, v))];
        SyncRange();
    }

    // A range's filter is its "from–to" label (SetBound), read back as typed; any other selection
    // (a chart click, a preset) shows as its lowest and highest value.
    private void SyncRange()
    {
        if (Mode is not (SlicerMode.DateRange or SlicerMode.NumberRange) || State is null)
        {
            return;
        }

        IReadOnlySet<string> values = State.Values(Field);
        if (values.Count == 1 && values.First().Split('–') is [string lo, string hi])
        {
            (from, to) = (lo, hi);
            return;
        }

        double[] keys = [.. values.Select(Key).OfType<double>()];
        from = keys.Length == 0 ? string.Empty : Text(keys.Min());
        to = keys.Length == 0 ? string.Empty : Text(keys.Max());
    }

    private double? Key(string value) => FilterState.RangeKey(value, Mode == SlicerMode.DateRange);

    private string Text(double key) => Mode == SlicerMode.DateRange
        ? DateOnly.FromDayNumber((int)key).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : key.ToString(CultureInfo.InvariantCulture);

    private bool Matches(string value) => value.Contains(search, StringComparison.OrdinalIgnoreCase);

    private void SelectAll() => State!.Set(Field, State.Values(Field).Concat(Items.Where(Matches)));

    private void Clear()
    {
        from = to = string.Empty;
        State!.Clear(Field);
    }

    private void SetBound(bool lower, ChangeEventArgs args)
    {
        string value = args.Value?.ToString() ?? string.Empty;
        if (lower)
        {
            from = value;
        }
        else
        {
            to = value;
        }

        // The range itself, not the Items inside it, so a value new since (a cross-filter, a data
        // refresh) matches, the chip reads "Amount: 420–700", and a URL or bookmark rebuilds it.
        State!.SetRange(Field, from, to);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (State is null)
        {
            return;
        }

        IReadOnlySet<string> selected = State.Values(Field);

        // The field's own filter alone (Apply skips the fields its keys do not name), so a range counts too.
        int count = selected.Count == 0 ? 0 : State.Apply(Items, new Dictionary<string, Func<string, string>> { [Field] = v => v }).Count;

        builder.OpenElement(0, "fieldset");
        builder.AddAttribute(1, "class", $"dx-slicer {Class}".TrimEnd());

        builder.OpenElement(2, "legend");
        builder.AddAttribute(3, "class", "dx-slicer-label");
        builder.AddContent(4, Name);
        builder.CloseElement();

        builder.OpenElement(5, "div");
        builder.AddAttribute(6, "class", "dx-slicer-bar");

        builder.OpenElement(7, "span");
        builder.AddAttribute(8, "class", "dx-slicer-count");
        // The dropdown's own status already speaks every change.
        builder.AddAttribute(9, "role", Mode == SlicerMode.Dropdown ? null : "status");
        builder.AddContent(10, S["Count", "{0} of {1} selected", count, Items.Count]);
        builder.CloseElement();

        if (Mode == SlicerMode.List)
        {
            Button(builder, 11, "dx-slicer-all", S["SelectAll", "Select all"], disabled: false, SelectAll);
        }

        if (Mode != SlicerMode.Dropdown)
        {
            // aria-disabled, not disabled: focus stays on it after it clears.
            Button(builder, 12, "dx-slicer-clear", S["Clear", "Clear"], disabled: selected.Count == 0, Clear);
        }

        builder.CloseElement();

        switch (Mode)
        {
            case SlicerMode.List:
                RenderList(builder, selected);
                break;
            case SlicerMode.Dropdown:
                builder.OpenComponent<DxMultiSelect<string>>(13);
                builder.AddComponentParameter(14, nameof(DxMultiSelect<string>.Items), options);
                builder.AddComponentParameter(15, nameof(DxMultiSelect<string>.Values), selected);
                builder.AddComponentParameter(16, nameof(DxMultiSelect<string>.ValuesChanged),
                    EventCallback.Factory.Create<IReadOnlyCollection<string>>(this, values => State!.Set(Field, values)));
                builder.AddComponentParameter(17, nameof(DxMultiSelect<string>.AriaLabel), Name);
                builder.CloseComponent();
                break;
            default:
                RenderRange(builder);
                break;
        }

        builder.CloseElement();
    }

    private void Button(RenderTreeBuilder builder, int sequence, string css, string text, bool disabled, Action onClick)
    {
        builder.OpenRegion(sequence);
        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "type", "button");
        builder.AddAttribute(2, "class", $"dx-btn dx-btn-secondary {css}");
        builder.AddAttribute(3, "aria-disabled", disabled ? "true" : null);
        builder.AddAttribute(4, "onclick", EventCallback.Factory.Create(this, onClick));
        builder.AddContent(5, text);
        builder.CloseElement();
        builder.CloseRegion();
    }

    // ponytail: every matching value renders; virtualize the list if a field ever has thousands.
    private void RenderList(RenderTreeBuilder builder, IReadOnlySet<string> selected)
    {
        builder.OpenElement(20, "input");
        builder.AddAttribute(21, "type", "search");
        builder.AddAttribute(22, "class", "dx-input dx-slicer-search");
        builder.AddAttribute(23, "aria-label", S["Search", "Search {0}", Name]);
        builder.AddAttribute(24, "placeholder", S["SearchPlaceholder", "Search"]);
        builder.AddAttribute(25, "value", search);
        builder.AddAttribute(26, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, e => search = e.Value?.ToString() ?? string.Empty));
        builder.SetUpdatesAttributeName("value");
        builder.CloseElement();

        builder.OpenElement(27, "ul");
        builder.AddAttribute(28, "class", "dx-slicer-items");
        bool any = false;
        foreach (string value in Items.Where(Matches))
        {
            any = true;
            builder.OpenElement(29, "li");
            builder.OpenElement(30, "label");
            builder.AddAttribute(31, "class", "dx-slicer-item");
            builder.OpenElement(32, "input");
            builder.AddAttribute(33, "type", "checkbox");
            builder.AddAttribute(34, "checked", selected.Contains(value));
            builder.AddAttribute(35, "onchange", EventCallback.Factory.Create(this, () => State!.Toggle(Field, value)));
            builder.CloseElement();
            builder.AddContent(36, value);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();

        // Always in the document, so the search's "No matches" is announced when it appears.
        builder.OpenElement(37, "p");
        builder.AddAttribute(38, "class", "dx-slicer-empty");
        builder.AddAttribute(39, "role", "status");
        builder.AddContent(40, any ? string.Empty : S["NoMatches", "No matches"]);
        builder.CloseElement();
    }

    private void RenderRange(RenderTreeBuilder builder)
    {
        double[] keys = [.. Items.Select(Key).OfType<double>()];
        string? min = keys.Length == 0 ? null : Text(keys.Min());
        string? max = keys.Length == 0 ? null : Text(keys.Max());

        builder.OpenElement(50, "div");
        builder.AddAttribute(51, "class", "dx-slicer-range");
        Bound(builder, 52, S["From", "From"], from, min, max, lower: true);
        Bound(builder, 53, S["To", "To"], to, min, max, lower: false);
        builder.CloseElement();
    }

    private void Bound(RenderTreeBuilder builder, int sequence, string text, string value, string? min, string? max, bool lower)
    {
        builder.OpenRegion(sequence);
        builder.OpenElement(0, "label");
        builder.AddAttribute(1, "class", "dx-slicer-bound");
        builder.AddContent(2, text);
        builder.OpenElement(3, "input");
        builder.AddAttribute(4, "type", Mode == SlicerMode.DateRange ? "date" : "number");
        builder.AddAttribute(5, "class", "dx-input");
        builder.AddAttribute(6, "step", Mode == SlicerMode.DateRange ? null : "any");
        builder.AddAttribute(7, "min", min);
        builder.AddAttribute(8, "max", max);
        builder.AddAttribute(9, "value", value);
        builder.AddAttribute(10, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, e => SetBound(lower, e)));
        builder.SetUpdatesAttributeName("value");
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseRegion();
    }
}
