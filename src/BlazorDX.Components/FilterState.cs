using System.Collections.Frozen;
using System.Globalization;

namespace BlazorDX.Components;

/// <summary>
/// The selection several visuals share: for each field, the values a user picked. Share one
/// through a <see cref="DxFilterScope"/>; <see cref="DxFilterBar"/> shows it, and each visual
/// passes <see cref="Apply{T}"/>'s rows to its own data.
/// </summary>
/// <remarks>
/// A row matches when, for every filtering field, its value is one of that field's selected
/// values (or, for a field set by <see cref="SetMatch"/>, its match accepts it): values of one
/// field are alternatives (OR), fields narrow each other (AND). A field with no selected value is
/// not filtering. Fields and values compare ordinally and enumerate in ordinal order. Not
/// thread-safe: change it from the renderer's context (an event handler), like any other component
/// state. One registered as a scoped service (<c>AddScoped&lt;FilterState&gt;()</c>) is shared by
/// every page that injects it, so their slicers stay in sync; <see cref="ToQuery"/> and
/// <see cref="LoadQuery"/> carry it in a URL (<see cref="DxFilterUrl"/>) or a bookmark
/// (<see cref="DxFilterBookmarks"/>).
/// </remarks>
public sealed class FilterState
{
    // LoadQuery reads text from anyone who sends a link: these bound what it keeps.
    private const int MaxQueryLength = 4096;
    private const int MaxFields = 32;
    private const int MaxValues = 200;
    private const int MaxTextLength = 200;

    private readonly SortedDictionary<string, SortedSet<string>> fields = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<string, bool>> matches = new(StringComparer.Ordinal);
    private bool highlighting;

    /// <summary>Raised after every change that altered the selection, or <see cref="Highlighting"/>.</summary>
    public event Action? Changed;

    /// <summary>
    /// Highlight mode (Power BI's cross-highlight) rather than filter mode: a chart keeps every row
    /// and fades the marks <see cref="Highlight{T}"/> leaves out, where in filter mode it is passed
    /// <see cref="Apply{T}"/>'s rows. The host reads it to choose; a grid, which cannot fade a row,
    /// stays filtered. Setting it raises <see cref="Changed"/>, so a <see cref="DxFilterScope"/>
    /// redraws its visuals in the new mode.
    /// </summary>
    public bool Highlighting
    {
        get => highlighting;
        set
        {
            if (highlighting != value)
            {
                highlighting = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The fields with at least one selected value, in ordinal order.</summary>
    public IReadOnlyCollection<string> Fields => fields.Keys;

    /// <summary>The selected values of <paramref name="field"/>, in ordinal order; empty when it is not filtering.</summary>
    public IReadOnlySet<string> Values(string field) =>
        fields.TryGetValue(field, out SortedSet<string>? values) ? values : FrozenSet<string>.Empty;

    /// <summary>Selects <paramref name="value"/> for <paramref name="field"/>, or deselects it when it was selected.</summary>
    public void Toggle(string field, string value)
    {
        if (matches.Remove(field))
        {
            fields.Remove(field);
        }

        if (!fields.TryGetValue(field, out SortedSet<string>? values))
        {
            fields[field] = new(StringComparer.Ordinal) { value };
        }
        else if (!values.Remove(value))
        {
            values.Add(value);
        }
        else if (values.Count == 0)
        {
            fields.Remove(field);
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Selects <paramref name="value"/> for <paramref name="field"/> as Power BI selects a data point:
    /// with <paramref name="multiSelect"/> (Ctrl held) as <see cref="Toggle(string, string)"/>, adding it or
    /// taking it out; without, it becomes the field's only selected value, or the field is cleared when it
    /// was that already. Pass a chart's or map's <c>MultiSelect</c>: <c>e =&gt; filters.Toggle("State", e.Id, e.MultiSelect)</c>.
    /// </summary>
    public void Toggle(string field, string value, bool multiSelect)
    {
        if (multiSelect)
        {
            Toggle(field, value);
        }
        else
        {
            Set(field, !matches.ContainsKey(field) && Values(field) is { Count: 1 } only && only.Contains(value) ? [] : [value]);
        }
    }

    /// <summary>
    /// Selects the value of a chart's selected point as Power BI does
    /// (<see cref="Toggle(string, string, bool)"/> with its <see cref="ChartPointEventArgs.MultiSelect"/>): its
    /// <see cref="ChartPoint.Tag"/> when that is a string (so a chart can show a formatted label and filter by a
    /// raw key), else its <see cref="ChartPoint.Category"/>. A point with neither changes nothing.
    /// </summary>
    public void Toggle(string field, ChartPointEventArgs selection)
    {
        if ((selection.Point.Tag as string ?? selection.Point.Category) is { } value)
        {
            Toggle(field, value, selection.MultiSelect);
        }
    }

    /// <summary>
    /// Replaces the selected values of <paramref name="field"/>; no values clears it. A grid's
    /// selection maps onto it directly: <c>SelectionChanged="rows => filters.Set("Order", rows.Select(r => r.Id))"</c>.
    /// </summary>
    public void Set(string field, IEnumerable<string> values)
    {
        SortedSet<string> next = new(values, StringComparer.Ordinal);
        if (!matches.Remove(field) && (fields.TryGetValue(field, out SortedSet<string>? current) ? current.SetEquals(next) : next.Count == 0))
        {
            return;
        }

        if (next.Count == 0)
        {
            fields.Remove(field);
        }
        else
        {
            fields[field] = next;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Filters <paramref name="field"/> to the values <paramref name="match"/> accepts, such as a
    /// range, so a value no one listed when it was set still matches. <see cref="Values"/> then
    /// holds <paramref name="label"/> alone, the text a <see cref="DxFilterBar"/> chip shows; the
    /// label names the filter, so the same label again changes nothing. A Toggle, Set or Clear of
    /// the field replaces it.
    /// </summary>
    public void SetMatch(string field, string label, Func<string, bool> match)
    {
        if (matches.ContainsKey(field) && fields[field].Contains(label))
        {
            return;
        }

        matches[field] = match;
        fields[field] = new(StringComparer.Ordinal) { label };
        Changed?.Invoke();
    }

    /// <summary>
    /// Filters <paramref name="field"/> to the values from <paramref name="from"/> to
    /// <paramref name="to"/>, both included, through <see cref="SetMatch"/> with the label
    /// "from–to" (an en dash), which is what <see cref="ToQuery"/> writes and <see cref="LoadQuery"/>
    /// reads back. The bounds are invariant-culture numbers, or ISO dates (<c>yyyy-MM-dd</c>) when
    /// neither is a number; an empty or unreadable bound leaves that end open, and two clear the field.
    /// </summary>
    public void SetRange(string field, string from, string to)
    {
        bool dates = RangeKey(from, date: false) is null && RangeKey(to, date: false) is null;
        double? lo = RangeKey(from, dates);
        double? hi = RangeKey(to, dates);
        if (lo is null && hi is null)
        {
            Clear(field);
            return;
        }

        SetMatch(field, $"{from}–{to}", v => RangeKey(v, dates) is double k && (lo is null || k >= lo) && (hi is null || k <= hi));
    }

    // A range bound or value as a number: an ISO date as its day number.
    internal static double? RangeKey(string value, bool date) => date
        ? DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime day) ? DateOnly.FromDateTime(day).DayNumber : null
        : double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number : null;

    /// <summary>
    /// The selection as one compact string for a URL query parameter or a bookmark:
    /// <c>Product:Gizmos;Region:East,North;Amount~420–700</c>. Fields are separated by <c>;</c>, a
    /// field's values by <c>,</c>, and a field set by <see cref="SetMatch"/> carries its label after
    /// <c>~</c>; a <c>%</c>, <c>:</c>, <c>;</c>, <c>,</c> or <c>~</c> inside a name or value is
    /// percent-encoded. Escape the whole string once more for a URL, as
    /// <c>NavigationManager.GetUriWithQueryParameter</c> does. Empty when nothing filters.
    /// </summary>
    public string ToQuery() => string.Join(';', fields.Select(f => matches.ContainsKey(f.Key)
        ? $"{Escape(f.Key)}~{Escape(f.Value.Min!)}"
        : $"{Escape(f.Key)}:{string.Join(',', f.Value.Select(Escape))}"));

    /// <summary>
    /// Replaces the selection with the one <paramref name="query"/> holds (as <see cref="ToQuery"/>
    /// writes it), raising <see cref="Changed"/> once if that differs; null or empty clears it. The
    /// query is untrusted input, a link anyone can send, so what does not fit is dropped rather than
    /// guessed at: a query over 4096 characters, fields after the 32nd and values after a field's
    /// 200th, a name or value over 200 characters or holding a control or bidirectional-override
    /// character, a field <paramref name="fields"/> (when given) does not name, and a <c>~</c> label
    /// that is not a range (<see cref="SetRange"/>), since only a range's match can be rebuilt.
    /// </summary>
    public void LoadQuery(string? query, IReadOnlyCollection<string>? fields = null)
    {
        query ??= string.Empty;
        if (query == ToQuery())
        {
            return; // Its own text: an app's own SetMatch predicate stays.
        }

        FilterState next = new();
        foreach (string part in query.Length > MaxQueryLength ? [] : query.Split(';').Take(MaxFields))
        {
            int at = part.IndexOfAny([':', '~']);
            string? field = at > 0 ? Unescape(part[..at]) : null;
            if (field is null || (fields is not null && !fields.Contains(field)))
            {
                continue;
            }

            if (part[at] == ':')
            {
                next.Set(field, part[(at + 1)..].Split(',').Take(MaxValues).Select(Unescape).OfType<string>());
            }
            else if (Unescape(part[(at + 1)..])?.Split('–') is [string from, string to])
            {
                next.SetRange(field, from, to);
            }
        }

        if (next.ToQuery() == ToQuery())
        {
            return;
        }

        this.fields.Clear();
        matches.Clear();
        foreach ((string field, SortedSet<string> values) in next.fields)
        {
            this.fields[field] = values;
        }

        foreach ((string field, Func<string, bool> match) in next.matches)
        {
            matches[field] = match;
        }

        Changed?.Invoke();
    }

    private static string Escape(string text) =>
        string.Concat(text.Select(c => c is '%' or ':' or ';' or ',' or '~' ? Uri.HexEscape(c) : c.ToString()));

    private static string? Unescape(string text)
    {
        string value = Uri.UnescapeDataString(text);
        return value.Length <= MaxTextLength && !value.Any(c => char.IsControl(c) || c is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'))
            ? value
            : null;
    }

    /// <summary>Stops <paramref name="field"/> filtering.</summary>
    public void Clear(string field)
    {
        matches.Remove(field);
        if (fields.Remove(field))
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Stops every field filtering.</summary>
    public void ClearAll()
    {
        if (fields.Count == 0)
        {
            return;
        }

        fields.Clear();
        matches.Clear();
        Changed?.Invoke();
    }

    /// <summary>
    /// The rows that match every filtering field but <paramref name="except"/>. A visual passes its
    /// own field there, so it keeps showing every value of that field while the others narrow it
    /// (cross-filtering). <paramref name="keys"/> maps a field to the row's value of it; a
    /// filtering field missing from it does not narrow these rows.
    /// </summary>
    public IReadOnlyList<T> Apply<T>(IEnumerable<T> rows, IReadOnlyDictionary<string, Func<T, string>> keys, string? except = null)
    {
        List<(Func<T, string> Key, Func<string, bool> Match)> active =
            [.. fields.Where(f => f.Key != except && keys.ContainsKey(f.Key)).Select(f => (keys[f.Key], matches.GetValueOrDefault(f.Key) ?? f.Value.Contains))];
        return [.. rows.Where(row => active.TrueForAll(a => a.Match(a.Key(row))))];
    }

    /// <summary>
    /// A chart's <c>Highlight</c>: the values of <paramref name="field"/> (the chart's marks) among
    /// the <paramref name="rows"/> that match every filtering field, or null when they all match,
    /// so nothing fades. Pass the chart's own rows: in highlight mode every row, so a selection in
    /// any visual fades the marks it does not reach; in filter mode <c>Apply(rows, keys, except:
    /// field)</c>, so only the chart's own selection fades the rest of its marks.
    /// </summary>
    public IReadOnlySet<string>? Highlight<T>(IReadOnlyCollection<T> rows, IReadOnlyDictionary<string, Func<T, string>> keys, string field)
    {
        IReadOnlyList<T> matched = Apply(rows, keys);
        return matched.Count == rows.Count ? null : matched.Select(keys[field]).ToHashSet(StringComparer.Ordinal);
    }
}
