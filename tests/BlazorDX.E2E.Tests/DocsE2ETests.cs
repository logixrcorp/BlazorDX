using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BlazorDX.Components;
using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// The docs pages (DX-28): the server's HTML carries the parameter descriptions and the
/// API reference link, and a phone shows the page without sideways scrolling.
/// </summary>
[Collection("e2e")]
public sealed class DocsE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task Every_docs_page_serves_the_descriptions_its_xml_docs_have()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        using HttpClient http = new() { BaseAddress = new Uri(fx.BaseUrl + "/") };

        // Members whose <summary> says something, from the files the libraries serve. An inherited
        // parameter is documented where it is declared: DxDialog's Open is DialogPrimitive's, in
        // BlazorDX.Primitives' file.
        HashSet<string> documented = new(StringComparer.Ordinal);
        foreach (string lib in new[] { "BlazorDX.Components", "BlazorDX.Primitives" })
        {
            XDocument xml = XDocument.Parse(await http.GetStringAsync($"_content/{lib}/api-docs.xml"));
            documented.UnionWith(xml.Descendants("member")
                .Where(m => m.Element("summary")?.Nodes().Any(n => n is XElement || (n is XText t && !string.IsNullOrWhiteSpace(t.Value))) == true)
                .Select(m => (string)m.Attribute("name")!));
        }

        string index = await http.GetStringAsync("docs");
        List<string> slugs = Regex.Matches(index, @"href=""/docs/([a-z0-9]+)""").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.True(slugs.Count > 100, $"found {slugs.Count} component pages in /docs");

        List<string> missing = [];
        int checkedRows = 0;
        foreach (string slug in slugs)
        {
            // No browser: this is the HTML a crawler, and a reader before WebAssembly loads, gets.
            string html = await http.GetStringAsync($"docs/{slug}");
            MatchCollection rows = Regex.Matches(html, @"<tr><td><code>(\w+)</code></td>.*?<td>([^<]*)</td></tr>", RegexOptions.Singleline);
            if (rows.Count == 0)
            {
                continue;
            }

            // The page's API reference link names its type: .../api/BlazorDX.Components.DxForm-1.html is DxForm`1.
            Match link = Regex.Match(html, @"href=""https://logixrcorp\.github\.io/BlazorDX/api/(BlazorDX\.Components\.[\w-]+)\.html""");
            Assert.True(link.Success, $"/docs/{slug} has a parameter table but no API reference link");
            Type type = typeof(DxButton).Assembly.GetType(link.Groups[1].Value.Replace('-', '`'), throwOnError: true)!;

            foreach (Match row in rows)
            {
                Type? declaring = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(p => p.Name == row.Groups[1].Value)?.DeclaringType;
                declaring = declaring is { IsGenericType: true } ? declaring.GetGenericTypeDefinition() : declaring;
                if (documented.Contains($"P:{declaring?.FullName}.{row.Groups[1].Value}"))
                {
                    checkedRows++;
                    if (string.IsNullOrWhiteSpace(row.Groups[2].Value))
                    {
                        missing.Add($"/docs/{slug} {row.Groups[1].Value}");
                    }
                }
            }
        }

        Assert.True(checkedRows > 100, $"only {checkedRows} documented parameters were found to check");
        Assert.Empty(missing);
    }

    [SkippableTheory]
    [InlineData("/docs")]
    [InlineData("/docs/dialog")]
    [InlineData("/docs/datagrid")]
    [InlineData("/docs/guide/theming")]
    public async Task At_390px_a_docs_page_fits_the_width_and_opens_its_sidebar_from_the_keyboard(string route)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.SetViewportSizeAsync(390, 844);
            await page.GotoAsync($"{fx.BaseUrl}{route}", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });

            const string fits = "() => document.documentElement.scrollWidth <= document.documentElement.clientWidth";
            Assert.True(await page.EvaluateAsync<bool>(fits), $"{route} scrolls sideways at 390 px");
            Assert.True(await page.EvaluateAsync<bool>("() => document.querySelector('h1').getBoundingClientRect().bottom <= innerHeight"),
                $"{route}'s heading is below the first screen");
            Assert.Equal(1, await page.EvaluateAsync<int>("() => document.querySelectorAll('main').length"));

            // The sidebar folds behind a checkbox, which Space opens.
            ILocator link = page.Locator(".dx-docs-nav a[href='/docs/guide/theming']");
            Assert.False(await link.IsVisibleAsync());
            ILocator toggle = page.GetByRole(AriaRole.Checkbox, new() { Name = "Show components and guides" });
            await toggle.FocusAsync();
            await page.Keyboard.PressAsync("Space");
            await Assertions.Expect(toggle).ToBeCheckedAsync();
            await Assertions.Expect(link).ToBeVisibleAsync();
            Assert.True(await page.EvaluateAsync<bool>(fits), $"{route} scrolls sideways at 390 px with the sidebar open");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }
}
