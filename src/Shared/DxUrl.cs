namespace BlazorDX;

// Shared source, linked into BlazorDX.Components, .Htmx and .Integrations.Reporting: one URL reader for every
// guard that decides whether a URL may become a live href or src (DX-49). See DxStrings.cs for why shared
// source rather than a package.

/// <summary>
/// Reads a URL as a browser's URL parser (WHATWG URL Standard) does, so a guard checks the URL the browser will
/// load, not the string it was given. Three hand-rolled checks used to read <c>java&lt;TAB&gt;script:</c>,
/// <c>&lt;U+0001&gt;javascript:</c> or <c>/\host</c> as harmless relative paths, which a browser does not.
/// </summary>
internal static class DxUrl
{
    private static readonly char[] C0ControlOrSpace = Enumerable.Range(0, 0x21).Select(c => (char)c).ToArray();

    /// <summary>
    /// What the parser does before it reads anything: it removes ASCII tab, LF and CR wherever they are and
    /// trims C0 control characters and spaces from both ends.
    /// </summary>
    internal static string Normalize(string url) =>
        url.Replace("\t", "", StringComparison.Ordinal)
           .Replace("\n", "", StringComparison.Ordinal)
           .Replace("\r", "", StringComparison.Ordinal)
           .Trim(C0ControlOrSpace);

    /// <summary>
    /// The scheme of a <see cref="Normalize"/>d URL in lower case, or null when the URL is relative. As in the
    /// parser, a scheme is an ASCII letter followed by ASCII letters, digits, <c>+</c>, <c>-</c> or <c>.</c>, up to
    /// the first <c>:</c>; anything else before that colon makes the colon part of a relative path.
    /// </summary>
    internal static string? Scheme(string url)
    {
        int colon = url.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || !char.IsAsciiLetter(url[0]))
        {
            return null;
        }

        for (int i = 1; i < colon; i++)
        {
            if (!char.IsAsciiLetterOrDigit(url[i]) && url[i] is not ('+' or '-' or '.'))
            {
                return null;
            }
        }

        return url[..colon].ToLowerInvariant();
    }

    /// <summary>
    /// True for a <see cref="Normalize"/>d relative URL that names another host: <c>//host</c>, and, since an http(s)
    /// page reads a backslash as a slash, <c>/\host</c>, <c>\/host</c> and <c>\\host</c>.
    /// </summary>
    internal static bool IsSchemeRelative(string url) =>
        url.Length >= 2 && url[0] is '/' or '\\' && url[1] is '/' or '\\';
}
