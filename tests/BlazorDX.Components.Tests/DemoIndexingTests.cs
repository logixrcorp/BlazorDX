using System.Text.RegularExpressions;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// What the demo site tells search engines comes from one source per question (DX-27, DX-31), so
/// a page cannot be listed in /sitemap.xml while it says noindex. Read as text: the test project
/// does not reference the demo.
/// </summary>
public sealed class DemoIndexingTests
{
    private static readonly string Client = Path.Combine(
        AuditChecklistDriftTests.RepositoryRoot(), "samples", "BlazorDX.Demo", "BlazorDX.Demo.Client");

    // The sitemap adds the Insights pages once the catalog has an entry, so their noindex has to
    // lift at the same moment: the list pages read InsightsCatalog.IsEmpty, a post page its entry.
    [Fact]
    public void Insights_pages_are_noindex_exactly_while_the_sitemap_leaves_them_out()
    {
        string[] pages = [.. Directory.GetFiles(Path.Combine(Client, "Insights"), "*.razor")
            .Where(p => File.ReadAllText(p).Contains("<PageMeta", StringComparison.Ordinal))];
        Assert.Equal(6, pages.Length);
        foreach (string page in pages)
        {
            string noIndex = Regex.Match(File.ReadAllText(page), "<PageMeta[^>]*NoIndex=\"([^\"]*)\"").Groups[1].Value;
            Assert.True(noIndex is "@InsightsCatalog.IsEmpty" or "@(entry is null)", $"{Path.GetFileName(page)}: NoIndex=\"{noIndex}\"");
        }

        string program = File.ReadAllText(Path.Combine(Client, "..", "BlazorDX.Demo", "Program.cs"));
        Assert.Contains("(!InsightsCatalog.IsEmpty || !p.StartsWith(\"/insights\"", program, StringComparison.Ordinal);
    }

    // /sitemap.xml, the docs sidebar and the guide page's title and 404 all read DocsGuide.Guides. The
    // page's @switch holds each guide's text, so it has exactly one case per guide, and the sidebar
    // names no guide of its own.
    [Fact]
    public void Each_docs_guide_is_named_once_and_has_its_text()
    {
        string page = File.ReadAllText(Path.Combine(Client, "Pages", "DocsGuide.razor"));
        string[] guides = [.. Regex.Matches(page, @"^\s*new\(""([a-z]+)"",", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];
        string[] cases = [.. Regex.Matches(page, @"^\s*case ""([a-z]+)"":", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];
        Assert.NotEmpty(guides);
        Assert.Equal(guides, cases);

        string sidebar = File.ReadAllText(Path.Combine(Client, "Docs", "DocsSidebar.razor"));
        Assert.Contains("in DocsGuide.Guides)", sidebar, StringComparison.Ordinal);
        Assert.DoesNotContain(guides, slug => sidebar.Contains(slug, StringComparison.Ordinal));
    }
}
