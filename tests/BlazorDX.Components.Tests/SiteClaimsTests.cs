using System.Globalization;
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
    private const string ChartTooltips = "samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/ChartTooltips.razor";
    private const string Adr22 = "docs/adr/0022-chart-keyboard-tooltips.md";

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
    [InlineData("README.md", "largely untested")]
    [InlineData("README.md", "has had only limited testing")]
    [InlineData("docs/ROADMAP.md", "only limited real-world testing")]
    [InlineData("samples/BlazorDX.Demo/BlazorDX.Demo/Components/Pages/Faq.razor", "only lightly tested")]
    [InlineData(DocsHome, "a parameter table and a link to its demo")]
    [InlineData("samples/BlazorDX.Demo/BlazorDX.Demo/wwwroot/llms.txt", "each component's parameters and a link")]
    [InlineData("samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Layout.razor", "Every component ships with")]
    [InlineData("samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Layout.razor", "Select, and the grid")]
    [InlineData("Directory.Build.props", "a secure-by-default")]
    [InlineData(".github/SECURITY.md", "secure-by-default")]
    [InlineData("docs/COMPONENTS.md", "/insights/articles/")]
    [InlineData(Catalog, "<DxMarkdown Value=\"readme\"")]
    [InlineData(Llms, "A template makes the other charts keyboard-operable")]
    [InlineData(Llms, "a map's marks and a box plot's boxes are images")]
    [InlineData("docs/COMPONENTS.md", "a map's or box plot's status says it")]
    [InlineData("docs/learn/chart-tooltips.md", "ShowTip")]
    [InlineData("docs/learn/cross-highlighting.md", "byte for byte")]
    [InlineData("docs/learn/stacked-charts.md", "An interactive 100% bar")]
    [InlineData("docs/learn/scheduler.md", "darkened via color-mix")]
    [InlineData(ChartTooltips, "On the bar chart, the line chart and the treemap")]
    // DX-20, the checkers' round-1 findings: the docs said what the code did not.
    [InlineData(Adr22, "docs still describe main's model")]
    [InlineData(Adr22, "\"East: 10\", as before")]
    [InlineData(Adr22, "ChartTip<MapMark>")]
    [InlineData(Adr22, "dragged ? Task.CompletedTask")]
    [InlineData(Adr22, "as AddClick does now")]
    [InlineData(Adr22, "closing it there is the upgrade")]
    [InlineData(Adr22, "no longer closes it there")]
    [InlineData(Adr22, "apart from its legend's buttons: a")]
    [InlineData(Adr22, "Ctrl acts as plain there")]
    [InlineData("CHANGELOG.md", "Ctrl acts as plain there")]
    [InlineData("docs/learn/chart-tooltips.md", "Ctrl acts as plain there")]
    [InlineData(Llms, "Ctrl acts as plain there")]
    [InlineData("CHANGELOG.md", "where DxMap closed it")]
    [InlineData("CHANGELOG.md", "its legend's buttons come after it. The arrow")]
    [InlineData(Llms, "its legend's buttons come after it. The arrow")]
    [InlineData("docs/learn/chart-tooltips.md", "one stop, then to its legend's buttons, then on")]
    [InlineData("docs/learn/maps.md", "with Ctrl (Cmd on a")]
    [InlineData("src/BlazorDX.Components/DxBarChart.cs", "renders exactly as before")]
    [InlineData("src/BlazorDX.Components/DxAreaChart.cs", "renders exactly as before")]
    [InlineData("src/BlazorDX.Components/DxLineChart.cs", "renders exactly as before")]
    [InlineData("src/BlazorDX.Components/DxLineChart.cs", "byte-for-byte identical to before this feature existed")]
    [InlineData("src/BlazorDX.Components/ChartTooltip.cs", "A chart that never calls Target")]
    // Round 2: a tooltip hides while its mark is away, the gauges, KPI card and sparkline take no keys, and the recipe's
    // Label call and the count of changed labels match the code.
    [InlineData("docs/learn/chart-tooltips.md", "follows it out")]
    [InlineData("docs/COMPONENTS.md", "(every chart and map;")]
    [InlineData(Llms, "Chart keys and tooltips:** every chart and map is one tab stop")]
    [InlineData(Adr22, "ChartSeries.Label(FieldNames,")]
    [InlineData(Adr22, "ChartSeries.Label builds every label")]
    [InlineData(Adr22, "the four labels the Decision lists")]
    [InlineData("CHANGELOG.md", "list the flows that leave them after their own value")]
    // Round 3: the sparkline and gauges take no TooltipTemplate, and Escape also leaves no point active.
    [InlineData(Llms, "Every chart and map takes TooltipTemplate")]
    [InlineData("src/BlazorDX.Primitives/Charts/ChartSelectionPrimitive.cs", "or -1 when nothing has been focused yet")]
    // Round 4: FilterState.Toggle follows Ctrl, and the combo chart is one tab stop over named marks, not one image.
    [InlineData(Adr22, "toggles the mark either way")]
    [InlineData("docs/learn/chart-tooltips.md", "toggles the mark with or without Ctrl")]
    [InlineData("src/BlazorDX.Components/ChartData.cs", "toggles the point either way")]
    [InlineData(Llms, "Category; selecting the same bar again clears it")]
    [InlineData("src/BlazorDX.Components/DxComboChart.cs", "a single image with no selection")]
    // Round 6: a map's aria-pressed comes once Selected is passed, the zoom primitive quotes no deleted comment, and
    // ChartField does not tie Y2 to the candlestick alone.
    [InlineData("docs/learn/maps.md", "With OnSelected a mark is a button with aria-pressed")]
    [InlineData(Llms, "with OnSelected the marks are buttons with aria-pressed")]
    [InlineData("src/BlazorDX.Primitives/Charts/ChartZoomPrimitive.cs", "better served by a future")]
    [InlineData("src/BlazorDX.Components/ChartData.cs", "(candlestick High)")]
    // Round 7: Y3 is a bullet row's maximum too, the time grid's keys scroll to its active slot, and no chart passes its
    // viewBox to the tooltip, which positioning.ts places again after a zoom.
    [InlineData("src/BlazorDX.Components/ChartData.cs", "(a candle's low).</summary>")]
    [InlineData("docs/learn/scheduler.md", "do not scroll the page")]
    [InlineData(Adr22, "TooltipTemplate, view);")]
    [InlineData("docs/learn/chart-tooltips.md", "passes its viewBox as `View`")]
    // Round 8: the facts test no longer places a tooltip after a zoom; ChartZoomE2ETests does, in a browser.
    [InlineData(Adr22, "a zoomable chart's open tooltip placed again after a zoom")]
    // DX-56 (GR-02): Interactive Server runs no DOM bridge, so the grid stops at its first window there.
    [InlineData("docs/adr/0003-rust-wasm-heavy-compute.md", "grid works in static SSR and Interactive Server")]
    [InlineData("docs/COMPONENTS.md", "every component works in SSR and on the server")]
    [InlineData(Llms, "(or InteractiveServer)")]
    [InlineData("docs/powerbi-accessibility.md", "(WebAssembly / Interactive Server) page")]
    public void The_site_no_longer_says(string file, string claim) =>
        Assert.DoesNotContain(claim, Text(file));

    // Each install or render-mode page says the components need WebAssembly and what does nothing on Interactive Server (DX-56).
    [Theory]
    [InlineData("README.md")]
    [InlineData(Llms)]
    [InlineData(DocsHome)]
    [InlineData("docs/adr/0003-rust-wasm-heavy-compute.md")]
    [InlineData("docs/adr/0013-render-mode-selection.md")]
    [InlineData("docs/COMPONENTS.md")]
    public void Each_install_page_says_the_components_need_WebAssembly(string file)
    {
        string text = Text(file);
        Assert.Contains("need Interactive WebAssembly", text);
        Assert.Contains("Interactive Server", text);
    }

    // The changelog records the sample fixes, the htmx bump and the README's warning (DX-32, PLAT-273, DX-C1).
    [Theory]
    [InlineData("The demo's code samples match the library (DX-32)")]
    [InlineData("The demo loads htmx 2.0.11 (PLAT-273)")]
    [InlineData("no longer says BlazorDX is \"largely untested\" (DX-C1)")]
    [InlineData("Every chart and map takes the keyboard and shows tooltips as a Power BI visual does (DX-20)")]
    // What DX-20 changes beyond the keys (round-1 findings): the event arguments' ToString, JSON and equality, the
    // marks whose names changed with FieldNames null, and the named pie's value before its share.
    [InlineData("It does change their ToString and JSON")]
    [InlineData("With FieldNames null, six marks' names changed")]
    [InlineData("named by their label alone before")]
    [InlineData("reset its zoom with Home")]
    [InlineData("ArrowLeft moves to the next mark and ArrowRight to the one before")]
    [InlineData("a pie slice, a 100% stacked bar and a 100% stacked area add the value before its share")]
    // Round 3: every chart that draws titles where it had none, and two fixes to what 0.7.0 shipped.
    [InlineData("line, area, stacked bar, funnel and plain scatter charts, a radar chart with nothing wired and a candlestick chart with a selection or hover callback now draw titles")]
    [InlineData("A zoomed DxAreaChart keeps its size (DX-20)")]
    [InlineData("A chart's first tooltip sits over the mark the keys moved to (DX-20)")]
    // Round 4: the seven charts that had no tab stop with nothing wired, and Power BI's selection in FilterState.Toggle.
    [InlineData("and a treemap, sunburst, Sankey, chord, network, parallel coordinates or word cloud chart with no callback and no template")]
    [InlineData("FilterState.Toggle(field, ChartPointEventArgs) selects as Power BI does")]
    // Round 6: a click on a mark no callback selects, Ctrl+H and the scheduler's scroll, and a tooltip over moved data.
    [InlineData("a click no longer makes the mark active")]
    [InlineData("Ctrl+H on an active mark scrolled out of sight brings it back with its tooltip showing")]
    [InlineData("scrolls DxScheduler's active slot into view")]
    [InlineData("An open chart tooltip follows its mark when new data moves it (DX-20)")]
    public void The_changelog_records(string entry) =>
        Assert.Contains(entry, Text("CHANGELOG.md"));

    // ADR 0022 names what it leaves out and the labels that differ (DX-20, round-1 findings).
    [Theory]
    [InlineData("Selecting on the line, area, combo, box plot and histogram charts")]
    [InlineData("add the value before its share when named")]
    [InlineData("Six labels changed from main with null too")]
    public void ADR_0022_records(string claim) =>
        Assert.Contains(claim, Text(Adr22));

    // The /chart-tooltips demo shows field names, Ctrl multi-select and tooltips off, and says the keys (DX-20).
    [Theory]
    [InlineData("FieldNames=\"regionFields\"")]
    [InlineData("ShowTooltips=\"false\"")]
    [InlineData("e.MultiSelect")]
    [InlineData("Ctrl+H")]
    [InlineData("Escape")]
    public void The_chart_tooltips_demo_shows(string claim) =>
        Assert.Contains(claim, Text(ChartTooltips));

    // Each `File.ext:N` or `:N` pin in docs/learn that cites a name ("`Name` (`:N`)", "[`Name` at `:N`]", "(`:N`) (`Name`")
    // points at a line holding it. A bare `:N` is in the file its link names, else the last pin or src link before it.
    [Fact]
    public void Each_learn_page_pin_points_at_a_line_holding_the_name_it_cites()
    {
        string root = AuditChecklistDriftTests.RepositoryRoot();
        ILookup<string, string> src = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj|node_modules)[\\/]")).ToLookup(f => Path.GetFileName(f));
        List<string> wrong = [];
        foreach (string page in Directory.EnumerateFiles(Path.Combine(root, "docs", "learn"), "*.md"))
        {
            string text = File.ReadAllText(page);
            foreach (Match pin in Regex.Matches(text,
                @"(?:`(?<name>[\w.-]+)[^`]*`(?:,\s*|\s+\(|\s+at\s+)\[?)?`(?<file>[\w.-]+\.\w+)?:(?<line>\d+)`(?:\]\((?<link>[^)]*)\))?(?:\)?\s*\(`(?<name>[\w.-]+))?"))
            {
                string? file = pin.Groups["file"].Success ? pin.Groups["file"].Value
                    : pin.Groups["link"].Success ? Path.GetFileName(pin.Groups["link"].Value)
                    : Regex.Matches(text[..pin.Index], @"`(?<f>[\w.-]+\.\w+):\d+`|\]\([^)]*/src/[^)]*?(?<f>[\w.-]+\.\w+)\)").LastOrDefault()?.Groups["f"].Value;
                string[] lines = src[file ?? string.Empty].Select(File.ReadAllLines).FirstOrDefault() ?? [];
                int line = int.Parse(pin.Groups["line"].Value, CultureInfo.InvariantCulture);
                string? name = pin.Groups["name"].Captures.FirstOrDefault()?.Value.Split('.')[^1];
                if (line > lines.Length || (name is not null && !lines[line - 1].Contains(name, StringComparison.Ordinal)))
                {
                    wrong.Add($"{Path.GetFileName(page)}: {file}:{line} {name}");
                }
            }
        }

        Assert.Empty(wrong);
    }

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
