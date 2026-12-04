using System.Globalization;
using System.Text;

namespace BlazorDX.Components;

/// <summary>The accessible name of a day cell whose visible text is the bare day number.</summary>
internal static class DayLabel
{
    /// <summary>
    /// The culture's long date with the day number unpadded: day 1 is "Tuesday, 1 December 2026", not
    /// "Tuesday, 01 December 2026". The invariant culture's pattern ("dddd, dd MMMM yyyy") pads it, and
    /// a name without the visible "1" fails WCAG 2.5.3, Label in Name (axe's label-content-name-mismatch).
    /// A server running with no locale prerenders in the invariant culture.
    /// </summary>
    public static string For(DateOnly day, CultureInfo culture)
    {
        // Each run of 'd' is a day token: "dd" (padded number) becomes "d"; "ddd"/"dddd" (day names) stay.
        string pattern = culture.DateTimeFormat.LongDatePattern;
        StringBuilder unpadded = new(pattern.Length);
        for (int i = 0; i < pattern.Length;)
        {
            int end = i;
            while (end < pattern.Length && pattern[end] == 'd')
            {
                end++;
            }

            if (end == i)
            {
                unpadded.Append(pattern[i++]);
                continue;
            }

            unpadded.Append(end - i == 2 ? "d" : pattern[i..end]);
            i = end;
        }

        return day.ToString(unpadded.ToString(), culture);
    }
}
