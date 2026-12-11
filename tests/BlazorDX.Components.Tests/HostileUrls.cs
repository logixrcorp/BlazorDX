using Xunit;

namespace BlazorDX;

/// <summary>
/// The one table of hostile URLs every URL guard in the library is tested against (DX-49). Each
/// entry is what a browser's URL parser makes of it, not what a naive string check sees: the
/// parser removes tabs and newlines anywhere, trims C0 controls and spaces at both ends, and on an
/// http(s) page reads a backslash as a slash. Linked into BlazorDX.Integrations.Reporting.Tests, so
/// it uses nothing from a component assembly.
/// </summary>
public static class HostileUrls
{
    /// <summary>A browser reads each of these as a script or HTML scheme. Every guard refuses them.</summary>
    public static TheoryData<string> Script => new()
    {
        "javascript:alert(1)",
        "JaVaScRiPt:alert(1)",
        " javascript:alert(1)",
        "java\tscript:alert(1)//",
        "java\nscript:alert(1)//",
        "java\rscript:alert(1)//",
        "javascript\t:alert(1)//",
        "\u0001javascript:alert(1)//",
        "\u0000\u001F javascript:alert(1)//",
        "\tjava\u000Ascript:alert(1)//\u0001",
        "vbscript:msgbox(1)",
        "vb\tscript:msgbox(1)",
        "data:text/html,<script>alert(1)</script>",
        "da\nta:text/html,<script>alert(1)</script>",
    };

    /// <summary>
    /// Each looks relative, but on an http(s) page it resolves to https://evil.example. The guards
    /// that keep a URL on the page's own origin refuse them.
    /// </summary>
    public static TheoryData<string> OffOrigin => new()
    {
        "//evil.example/x",
        "/\\evil.example/x",
        "\\\\evil.example/x",
        "\\/evil.example/x",
        "/\t/evil.example/x",
        "/\r/evil.example/x",
        "\u0001//evil.example/x",
        " \u0001\\\r/evil.example/x",
    };
}
