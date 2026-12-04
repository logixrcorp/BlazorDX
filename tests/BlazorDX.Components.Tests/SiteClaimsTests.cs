using System.Net;
using System.Text.RegularExpressions;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// Claims on blazordx.com, the AI guide and the README that once said more than the analyzers do
/// (DX-29). DX1001 sees only <c>new MarkupString(x)</c> and <c>(MarkupString)x</c> in .cs files,
/// and DX1002 only the T of <c>AddSingleton&lt;T&gt;()</c>.
/// </summary>
public sealed class SiteClaimsTests
{
    private const string Home = "samples/BlazorDX.Demo/BlazorDX.Demo/Components/Pages/Home.razor";
    private const string Faq = "samples/BlazorDX.Demo/BlazorDX.Demo/Components/Pages/Faq.razor";
    private const string Llms = "samples/BlazorDX.Demo/BlazorDX.Demo/wwwroot/blazordx-llms.md";
    private const string Guide = "samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/DocsGuide.razor";
    private const string DocsHome = "samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/DocsHome.razor";
    private const string Catalog = "samples/BlazorDX.Demo/BlazorDX.Demo.Client/Docs/ComponentCatalog.cs";

    [Theory]
    [InlineData(Home)]
    [InlineData(Faq)]
    [InlineData(Llms)]
    [InlineData(Guide)]
    [InlineData("README.md")]
    public void Each_analyzer_claim_says_what_DX1001_and_DX1002_check(string file)
    {
        string text = Text(file);
        Assert.Contains(".razor markup", text);
        Assert.Contains("AddSingleton<T>()", text);
    }

    [Theory]
    [InlineData("README.md", "run on every C# project,")]
    [InlineData("README.md", "Every .cs")]
    [InlineData(Llms, "the build enforces these")]
    [InlineData(Llms, "the build fails (warnings-as-errors) if you violate them")]
    [InlineData(Llms, "+ MSBuild target")]
    [InlineData(Home, "OOXML parser and no NuGet dependencies")]
    [InlineData(Home, "from two overlaid")]
    [InlineData(DocsHome, "one Markdown file")]
    [InlineData(Llms, "Four more")]
    [InlineData("samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Charts.razor", "a few hundred points")]
    [InlineData(Home, "Headless, two-tier")]
    [InlineData("src/BlazorDX.Components/DxKanban.cs", "HTML5 native drag — no")]
    [InlineData("src/BlazorDX.Components/DxRadarChart.cs", "no JS")]
    [InlineData("src/BlazorDX.Primitives/Files/FileManagerPrimitive.cs", "no JS")]
    [InlineData("src/BlazorDX.Components/DxEditorialFooter.cs", "zero runtime reflection")]
    [InlineData("src/BlazorDX.Documents/DxSpreadsheetViewer.Editing.cs", "no JS interop: focus")]
    [InlineData("src/BlazorDX.Documents.Parsing/DocxReader.cs", "Deferred / not interpreted")]
    [InlineData("src/BlazorDX.Documents.Parsing/DocxReader.cs", "hyperlinks render as their")]
    [InlineData("src/BlazorDX.Documents.Parsing/DocxWriter.cs", "Deferred / not round-tripped")]
    [InlineData("src/BlazorDX.Documents.Parsing/WordModel.cs", "Nesting is flattened in v1")]
    [InlineData("src/BlazorDX.Primitives/Forms/FormAttributes.cs", "model, two faces")]
    [InlineData("docs/apidocs/index.md", "secure-by-default")]
    [InlineData("docs/apidocs/index.md", "AOT-safe")]
    [InlineData("docs/apidocs/index.md", "never drifts")]
    [InlineData("docs/apidocs/index.md", "a live demo of every component")]
    [InlineData("docs/apidocs/index.md", "Excel/Word/PDF")]
    [InlineData("docs/apidocs/index.md", "IGridDataSource")]
    [InlineData("docs/apidocs/README.md", "never drift")]
    [InlineData("README.md", "secure-by-default")]
    [InlineData("README.md", "AOT-safe")]
    [InlineData("README.md", "a live demo page per component")]
    [InlineData("README.md", "which blazordx.com sends")]
    [InlineData(DocsHome, "a parameter table and a link to its demo")]
    [InlineData("samples/BlazorDX.Demo/BlazorDX.Demo/wwwroot/llms.txt", "each component's parameters and a link")]
    [InlineData("samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Layout.razor", "Every component ships with")]
    [InlineData("samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Layout.razor", "Select, and the grid")]
    [InlineData("Directory.Build.props", "a secure-by-default")]
    [InlineData(".github/SECURITY.md", "secure-by-default")]
    [InlineData("docs/COMPONENTS.md", "/insights/articles/")]
    public void The_site_no_longer_says(string file, string claim) =>
        Assert.DoesNotContain(claim, Text(file));

    // Rows 3, 4 and 6 of the 2026-12-03 claims table: each is true only in part, so no page makes it bare (DX-33).
    [Theory]
    [InlineData("secure-by-default")]
    [InlineData("AOT-safe")]
    [InlineData("zero reflection")]
    public void No_demo_page_makes_a_partly_true_claim(string claim)
    {
        string demo = Path.Combine(AuditChecklistDriftTests.RepositoryRoot(), "samples", "BlazorDX.Demo");
        string[] pages = [.. Directory.EnumerateFiles(demo, "*.razor", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]") && File.ReadAllText(f).Contains(claim, StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetFileName(f))];
        Assert.Empty(pages);
    }

    // The site says it in words: no emoji or dingbat icons, no all-caps labels, no gradients (DX-35).
    [Fact]
    public void The_demo_site_has_no_emoji_all_caps_labels_or_gradients()
    {
        string demo = Path.Combine(AuditChecklistDriftTests.RepositoryRoot(), "samples", "BlazorDX.Demo");
        string[] tells = [.. Directory.EnumerateFiles(demo, "*", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(f, @"\.(razor|cs|css)$") && !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"[\u2600-\u27BF\u2B00-\u2BFF\uD83C-\uD83E]|text-transform:\s*uppercase|(linear|radial)-?gradient", RegexOptions.IgnoreCase)
                .Select(m => $"{Path.GetFileName(f)}: {m.Value}"))];
        Assert.Empty(tells);
    }

    // An emoji is a picture that differs per system and ignores the theme, so the components draw Icon's outlines (DX-37).
    [Fact]
    public void The_library_draws_no_emoji()
    {
        string src = Path.Combine(AuditChecklistDriftTests.RepositoryRoot(), "src");
        Assert.Empty(Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]") && Regex.IsMatch(File.ReadAllText(f), @"[\uD83C-\uD83E]"))
            .Select(f => Path.GetFileName(f)));
    }

    // The summaries on / and /docs count in digits, "6 variants" and not "six variants" (DX-33).
    [Fact]
    public void Component_summaries_count_in_digits()
    {
        string[] summaries = [.. Regex.Matches(
                File.ReadAllText(Path.Combine(AuditChecklistDriftTests.RepositoryRoot(), Catalog)),
                @"new\(""[a-z0-9]+"", ""[^""]+"", ""[^""]+"", ""((?:[^""\\]|\\.)*)""")
            .Select(m => m.Groups[1].Value)];
        Assert.True(summaries.Length > 70, $"found {summaries.Length} component summaries");
        Assert.DoesNotContain(summaries, s => Regex.IsMatch(
            s, @"\b(two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|twenty|hundred|thousand|dozen)\b(?!-way)", RegexOptions.IgnoreCase));
    }

    // The copy as a reader sees it: no <code> tags or backticks, entities decoded, one space per gap.
    private static string Text(string file) =>
        Regex.Replace(
            WebUtility.HtmlDecode(Regex.Replace(
                File.ReadAllText(Path.Combine(AuditChecklistDriftTests.RepositoryRoot(), file)), "</?code>|`", "")),
            @"\s+",
            " ");
}
