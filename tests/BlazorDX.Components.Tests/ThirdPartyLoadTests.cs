using System.Text.RegularExpressions;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// Keeps blazordx.com's third-party loads and browser storage to what its /privacy page lists
/// (DX-30): htmx comes from unpkg on the 3 htmx demos only, the Power BI wrapper loads one pinned
/// SDK release whose bytes the browser checks against an integrity hash, and /audit is the one page
/// that writes to browser storage. Read as text: the test project does not reference the demo.
/// </summary>
public sealed class ThirdPartyLoadTests
{
    [Fact]
    public void Only_the_htmx_demos_load_anything_from_unpkg()
    {
        string root = AuditChecklistDriftTests.RepositoryRoot();
        string[] scanned = [.. Sources(Path.Combine(root, "samples", "BlazorDX.Demo"), "*.razor", "*.html", "*.js")
            .Concat(Sources(Path.Combine(root, "src"), "*.razor", "*.cs", "*.js"))];
        Assert.NotEmpty(scanned);

        // A URL, not the bare host name: /privacy names unpkg.com in prose.
        string[] loaders = [.. scanned
            .Where(f => File.ReadAllText(f).Contains("//unpkg.com", StringComparison.Ordinal))
            .Select(f => Path.GetFileName(f))
            .Order(StringComparer.Ordinal)];

        Assert.Equal(["Htmx.razor", "HtmxDoc.razor", "Reports.razor"], loaders);
    }

    // A bump that misses a page leaves it on the old release, or on a hash that blocks the script (PLAT-273).
    [Fact]
    public void The_htmx_demos_load_one_release_with_one_hash()
    {
        string pages = Path.Combine(AuditChecklistDriftTests.RepositoryRoot(), "samples", "BlazorDX.Demo", "BlazorDX.Demo", "Components", "Pages");
        string[] tags = [.. new[] { "Htmx.razor", "HtmxDoc.razor", "Reports.razor" }
            .Select(page => Regex.Match(File.ReadAllText(Path.Combine(pages, page)), @"<script src=""https://unpkg\.com/htmx\.org@[^>]+>").Value)];

        // The sha384 of dist/htmx.min.js (the package's "unpkg" file) in the 2.0.11 tarball.
        Assert.Equal(
            """<script src="https://unpkg.com/htmx.org@2.0.11" integrity="sha384-2OatzQy1H+Zd/IIrjr1TcuDGqLXeHhbooAyJY1KdQMKnr4LZ22k31GBLdYKHmVjg" crossorigin="anonymous">""",
            tags[0]);
        Assert.All(tags, tag => Assert.Equal(tags[0], tag));
    }

    [Fact]
    public void The_Power_BI_wrapper_loads_a_pinned_SDK_with_an_integrity_hash()
    {
        string js = File.ReadAllText(Path.Combine(
            AuditChecklistDriftTests.RepositoryRoot(), "src", "BlazorDX.Integrations.PowerBI", "wwwroot", "dx-powerbi.js"));

        Assert.Matches(@"const SDK_URL = ""https://cdn\.jsdelivr\.net/npm/powerbi-client@\d+\.\d+\.\d+/", js);
        Assert.Matches(@"const SDK_INTEGRITY = ""sha(256|384|512)-[A-Za-z0-9+/]{43,}={0,2}"";", js);

        // Every script element the wrapper creates gets the hash, fetched in CORS mode so it is checked.
        int created = Regex.Matches(js, @"createElement\(""script""\)").Count;
        Assert.True(created > 0, "dx-powerbi.js no longer creates a script element; update this test.");
        Assert.Equal(created, Regex.Matches(js, @"\.integrity = SDK_INTEGRITY;").Count);
        Assert.Equal(created, Regex.Matches(js, @"\.crossOrigin = ""anonymous"";").Count);
    }

    [Fact]
    public void Privacy_names_the_one_page_that_keeps_what_you_type_in_browser_storage()
    {
        string root = AuditChecklistDriftTests.RepositoryRoot();
        string demo = Path.Combine(root, "samples", "BlazorDX.Demo");
        string[] writers = [.. Sources(demo, "*.razor", "*.cs", "*.js")
            .Concat(Sources(Path.Combine(root, "src"), "*.razor", "*.cs", "*.js", "*.ts"))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\b(localStorage|sessionStorage|indexedDB)\s*\."))
            .Select(f => Path.GetFileName(f))
            .Order(StringComparer.Ordinal)];

        // A new writer means /privacy needs a sentence for it; then add it here.
        Assert.Equal(["audit.js"], writers);

        string privacy = File.ReadAllText(Path.Combine(
            demo, "BlazorDX.Demo", "Components", "Pages", "Privacy.razor"));
        Assert.Contains("local storage", privacy, StringComparison.Ordinal);
        Assert.Contains("On /audit", privacy, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Sources(string dir, params string[] patterns) =>
        patterns
            .SelectMany(p => Directory.EnumerateFiles(dir, p, SearchOption.AllDirectories))
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj|node_modules)[\\/]"));
}
