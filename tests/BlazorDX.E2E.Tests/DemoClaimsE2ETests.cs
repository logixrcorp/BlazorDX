using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// Demo copy that states a fact about the code (DX-33). /word's sample said it came from a
/// parsed model, but <c>BuildSample</c> builds it in C#; /word-edit's said each edit is saved to a file, but
/// <c>OnSave</c> only gets the bytes; /forms offered its <c>input_schema</c> definition to MCP hosts, which read
/// <c>inputSchema</c>.
/// </summary>
[Collection("e2e")]
public sealed class DemoClaimsE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task Word_sample_says_it_is_built_in_csharp()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/word", ".dx-word-viewer");

        string viewer = await page.Locator(".dx-word-viewer").InnerTextAsync();
        Assert.Contains("built in C#", viewer);
        Assert.DoesNotContain("parsed", viewer);
    }

    [SkippableFact]
    public async Task WordEdit_sample_says_edits_become_docx_bytes()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/word-edit", ".dx-word-editor");

        await Assertions.Expect(page.Locator(".dx-word-editor"))
            .ToContainTextAsync("each edit is written out as .docx bytes", new() { Timeout = 15_000 });
    }

    // Without a click: the first render says "Rust (WebAssembly)", before anything has tried to load it.
    [SkippableFact]
    public async Task Grid_says_it_computes_in_csharp_when_the_rust_kernels_do_not_load()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        await page.RouteAsync("**/dx_grid*.wasm", route => route.FulfillAsync(new() { Status = 404 }));
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/grid", ".dx-grid");

        await Assertions.Expect(page.GetByText("Compute backend:")).ToHaveTextAsync("Compute backend: Managed C#.", new() { Timeout = 15_000 });
    }

    [SkippableFact]
    public async Task Forms_names_the_key_its_tool_definition_uses()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        const string Definition = "pre[aria-label='Generated tool definition']";
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/forms", Definition);

        ILocator definition = page.Locator(Definition);
        string note = await definition.Locator("xpath=preceding-sibling::p[1]").InnerTextAsync();
        Assert.Contains("\"input_schema\":", await definition.InnerTextAsync());
        Assert.Contains("input_schema", note);
        Assert.DoesNotContain("into an MCP", note);   // MCP tool definitions use inputSchema (McpToolServer)
    }
}
