using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// /.well-known/api-catalog (RFC 9727, DX-46): a linkset whose every API answers, with an OpenAPI
/// document that describes it, and a HEAD that carries the api-catalog Link header. The API it lists,
/// /mcp, answers coding questions from the docs.
/// </summary>
[Collection("e2e")]
public sealed class ApiCatalogE2ETests(PlaywrightFixture fx)
{
    private const string Origin = "https://blazordx.com";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    [SkippableFact]
    public async Task Api_catalog_lists_apis_that_answer_and_are_described()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        string url = $"{fx.BaseUrl}/.well-known/api-catalog";

        using HttpResponseMessage head = await Http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
        Assert.Equal(200, (int)head.StatusCode);
        Assert.Contains("rel=\"api-catalog\"", string.Join(',', head.Headers.GetValues("Link")), StringComparison.Ordinal);

        using HttpResponseMessage get = await Http.GetAsync(url);
        Assert.Equal(200, (int)get.StatusCode);
        Assert.Equal("application/linkset+json", get.Content.Headers.ContentType!.MediaType);
        Assert.Contains("rfc9727", get.Content.Headers.ContentType.ToString(), StringComparison.Ordinal);

        using JsonDocument catalog = JsonDocument.Parse(await get.Content.ReadAsStringAsync());
        JsonElement[] apis = [.. catalog.RootElement.GetProperty("linkset").EnumerateArray()];
        Assert.NotEmpty(apis);
        foreach (JsonElement api in apis)
        {
            string anchor = api.GetProperty("anchor").GetString()!;
            Assert.StartsWith(Origin, anchor, StringComparison.Ordinal);
            string path = anchor[Origin.Length..];
            string doc = api.GetProperty("service-doc")[0].GetProperty("href").GetString()!;
            Assert.StartsWith(Origin, doc, StringComparison.Ordinal);
            string fragment = doc.Contains('#', StringComparison.Ordinal) ? doc[(doc.IndexOf('#', StringComparison.Ordinal) + 1)..] : "";
            Assert.Contains($"id=\"{fragment}\"", await Http.GetStringAsync(fx.BaseUrl + doc[Origin.Length..].Split('#')[0]), StringComparison.Ordinal);

            // The OpenAPI document is served here and describes the anchor's path.
            string spec = api.GetProperty("service-desc")[0].GetProperty("href").GetString()!;
            Assert.StartsWith(Origin, spec, StringComparison.Ordinal);
            using JsonDocument openApi = JsonDocument.Parse(await Http.GetStringAsync(fx.BaseUrl + spec[Origin.Length..]));
            Assert.StartsWith("3.", openApi.RootElement.GetProperty("openapi").GetString(), StringComparison.Ordinal);
            Assert.True(openApi.RootElement.GetProperty("paths").TryGetProperty(path, out _), $"{spec} does not describe {path}");

            // ponytail: every API listed today is MCP; an API of another kind needs its own probe here.
            (JsonElement init, _) = await RpcAsync(fx.BaseUrl + path, null, "initialize",
                """{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"e2e","version":"1"}}""");
            Assert.Equal(JsonValueKind.Object, init.ValueKind);
        }
    }

    // RFC 8288 Link headers on the homepage, for GET and HEAD, each to a page that answers.
    [SkippableFact]
    public async Task Homepage_links_the_catalog_and_the_docs_for_agents()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        foreach (HttpMethod method in new[] { HttpMethod.Get, HttpMethod.Head })
        {
            using HttpResponseMessage home = await Http.SendAsync(new HttpRequestMessage(method, fx.BaseUrl + "/"));
            Assert.Equal(200, (int)home.StatusCode);
            Dictionary<string, string> links = Regex.Matches(string.Join(',', home.Headers.GetValues("Link")), "<([^>]+)>[^,]*?rel=\"([^\"]+)\"")
                .ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value);
            Assert.Equal("api-catalog,describedby,service-desc,service-doc", string.Join(',', links.Keys.Order(StringComparer.Ordinal)));
            foreach (string target in links.Values)
            {
                using HttpResponseMessage res = await Http.GetAsync(fx.BaseUrl + target.Split('#')[0]);
                Assert.True(res.IsSuccessStatusCode, $"{target} answered {(int)res.StatusCode}");
            }
        }
    }

    [SkippableFact]
    public async Task Mcp_answers_coding_questions_from_the_docs()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        string url = $"{fx.BaseUrl}/mcp";
        (_, string? session) = await RpcAsync(url, null, "initialize",
            """{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"e2e","version":"1"}}""");
        Assert.NotNull(session);

        (JsonElement list, _) = await RpcAsync(url, session, "tools/list", "{}");
        Assert.Equal("get_component,read_guide,search_docs", string.Join(',', list.GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString()!).Order(StringComparer.Ordinal)));

        // A developer's question finds the grid, and the grid's answer has its parameters, an example and its guide section.
        Assert.Contains("get_component(\"datagrid\")", await CallAsync(url, session, "search_docs", """{"query":"datagrid column filter"}"""), StringComparison.Ordinal);
        string grid = await CallAsync(url, session, "get_component", """{"name":"DataGrid"}""");
        Assert.Contains("# DxDataGrid<TRow>", grid, StringComparison.Ordinal);
        Assert.Contains("| Items |", grid, StringComparison.Ordinal);
        Assert.Contains("```razor", grid, StringComparison.Ordinal);
        Assert.Contains("### DxDataGrid<TRow>", grid, StringComparison.Ordinal);
        Assert.Contains("[GridRow]", await CallAsync(url, session, "read_guide", """{"section":"Source generators"}"""), StringComparison.Ordinal);
        Assert.Contains("No component named", await CallAsync(url, session, "get_component", """{"name":"DxNoSuchThing"}""", isError: true), StringComparison.Ordinal);
    }

    private static async Task<string> CallAsync(string url, string? session, string tool, string arguments, bool isError = false)
    {
        (JsonElement result, _) = await RpcAsync(url, session, "tools/call", $$"""{"name":"{{tool}}","arguments":{{arguments}}}""");
        Assert.Equal(isError, result.TryGetProperty("isError", out JsonElement e) && e.GetBoolean());
        return result.GetProperty("content")[0].GetProperty("text").GetString()!;
    }

    private static async Task<(JsonElement Result, string? Session)> RpcAsync(string url, string? session, string method, string paramsJson)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, url)
        {
            Content = new StringContent($$"""{"jsonrpc":"2.0","id":1,"method":"{{method}}","params":{{paramsJson}}}""", Encoding.UTF8, "application/json"),
        };
        if (session is not null)
        {
            request.Headers.Add("Mcp-Session-Id", session);
        }

        using HttpResponseMessage response = await Http.SendAsync(request);
        Assert.Equal(200, (int)response.StatusCode);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (body.RootElement.GetProperty("result").Clone(),
            response.Headers.TryGetValues("Mcp-Session-Id", out IEnumerable<string>? ids) ? ids.First() : session);
    }
}
