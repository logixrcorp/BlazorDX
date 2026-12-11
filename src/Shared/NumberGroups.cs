using System.Globalization;

namespace BlazorDX;

// Shared source like DxStrings.cs, linked into BlazorDX.Components and .Primitives: DxNumeric and the grid's editor check a
// typed number the same way, and neither package reaches into the other's internals.

/// <summary>Whether a typed number's group separators sit where its culture writes them.</summary>
/// <remarks>
/// .NET's parser takes a group separator anywhere before the decimal point, so a German "12.5" parses as 125 and an English
/// "1,5" as 15: the decimal point of another culture, read as a number ten or a thousand times too big. A separator counts
/// only in the first run of digits, between groups of the culture's sizes (3, or India's 3 then 2s).
/// </remarks>
internal static class NumberGroups
{
    /// <summary>Whether every <paramref name="group"/> separator between two digits of <paramref name="text"/> fits <paramref name="sizes"/>.</summary>
    public static bool Fit(string text, string group, int[] sizes)
    {
        text = Spaced(text);
        group = Spaced(group);
        if (group.Length == 0)
        {
            return true;
        }

        // The first run of digits and the separators that join them, as the lengths of its groups from the left.
        List<int> groups = [];
        int end = text.AsSpan().IndexOfAnyInRange('0', '9');
        for (int start = end; start >= 0; start = Joins(text, end, group) ? end + group.Length : -1)
        {
            end = start;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            groups.Add(end - start);
        }

        // One after the first run follows a decimal point, where no culture groups: a German "1,234.5". .NET refuses it, but
        // the grid's editor strips separators before it parses, and would keep 1.2345.
        for (int i = Math.Max(end, 0); i < text.Length; i++)
        {
            if (Joins(text, i, group))
            {
                return false;
            }
        }

        // From the right each whole group has the culture's size for it (the last size repeats; 0 groups no further), and
        // the leftmost has no more digits than that.
        for (int k = 1; k < groups.Count; k++)
        {
            int size = Size(sizes, groups.Count - 1 - k);
            if (size == 0 || groups[k] != size)
            {
                return false;
            }
        }

        int lead = groups.Count < 2 ? 0 : Size(sizes, groups.Count - 1);
        return lead == 0 || groups[0] <= lead;
    }

    /// <summary>
    /// Whether <paramref name="text"/> fits both a number's and a price's grouping in <paramref name="format"/>: .NET's
    /// parser takes either (Austria groups 182 000 as a number and 182.000 as a price).
    /// </summary>
    public static bool Fit(string text, NumberFormatInfo format)
    {
        // A group separator that is also a decimal point is read as the point: English in Germany writes 1.234,5 and €1,234.50.
        bool Fits(string group, int[] sizes) =>
            group == format.NumberDecimalSeparator || group == format.CurrencyDecimalSeparator || Fit(text, group, sizes);

        return Fits(format.NumberGroupSeparator, format.NumberGroupSizes)
            && Fits(format.CurrencyGroupSeparator, format.CurrencyGroupSizes);
    }

    // Whether a group separator at i stands between two digits.
    private static bool Joins(string text, int i, string group) =>
        i > 0 && char.IsAsciiDigit(text[i - 1]) && text.AsSpan(i).StartsWith(group)
        && i + group.Length < text.Length && char.IsAsciiDigit(text[i + group.Length]);

    private static int Size(int[] sizes, int fromRight) => sizes.Length == 0 ? 0 : sizes[Math.Min(fromRight, sizes.Length - 1)];

    // French groups with a narrow no-break space and Austrian with a no-break one; a keyboard types a space, which .NET takes.
    private static string Spaced(string text) => text.Replace(' ', ' ').Replace(' ', ' ');
}
