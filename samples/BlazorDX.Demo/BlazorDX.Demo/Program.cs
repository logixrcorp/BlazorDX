using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Xml.Linq;
using BlazorDX.Compute;
using BlazorDX.Demo;
using BlazorDX.Demo.Client;
using BlazorDX.Demo.Client.Docs;
using BlazorDX.Demo.Client.Hr;
using BlazorDX.Demo.Client.Insights;
using BlazorDX.Demo.Client.Pages;
using BlazorDX.Demo.Client.TicketDesk;
using BlazorDX.Demo.Components;
using BlazorDX.Integrations.PowerBI;
using BlazorDX.Integrations.Reporting;
using BlazorDX.MockReportServer;
using BlazorDX.Primitives.Forms;
using Microsoft.AspNetCore.Components.Endpoints;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// Behind a reverse proxy / Cloudflare tunnel (TLS terminates at the edge, the origin is
// plain HTTP), honor X-Forwarded-Proto/For so the app sees the real https scheme and client
// IP — otherwise UseHttpsRedirection would bounce every request into a redirect loop. Gated
// by config so local `dotnet run` is unaffected; the container sets UseForwardedHeaders=true.
bool behindProxy = builder.Configuration.GetValue<bool>("UseForwardedHeaders");
if (behindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        // The tunnel sidecar isn't on a loopback network, so don't restrict the proxy list.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

// Persist DataProtection keys (antiforgery tokens, auth cookies) to a fixed path outside the
// app's own publish tree, rather than the container default (an ephemeral in-memory/per-container
// key ring). Without this, every container restart or redeploy generates a fresh key ring, so any
// browser holding a cookie encrypted under the old keys gets a hard AntiforgeryValidationException
// on its next form submit. SetApplicationName pins the key-ring discriminator explicitly — without
// it, DataProtection derives one from the content root path, which can itself change between
// image builds and silently orphan a persisted key ring. The container Dockerfile documents that
// this path needs an operator-mounted persistent volume in production; local `dotnet run` just
// gets a stable folder under its own content root, which is already persistent across restarts.
string dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "dataprotection-keys");
builder.Services.AddDataProtection()
    .SetApplicationName("BlazorDX.Demo")
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));

// IStringLocalizer<T> resolution (ADR 0016's spike) -- also registered client-side
// (see BlazorDX.Demo.Client's Program.cs) since pages prerender server-side too.
builder.Services.AddLocalization();

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddInteractiveWebAssemblyComponents();

// IGridCompute for server-side prerender of the grid (resolves to managed C#).
builder.Services.AddBlazorDXCompute();

// Scoped toast service, also needed for server-side prerender of WASM pages.
builder.Services.AddScoped<BlazorDX.Components.ToastService>();

// TicketDesk demo data — Scoped, registered server-side too so /app pages prerender.
builder.Services.AddScoped<BlazorDX.Demo.Client.TicketDesk.TicketStore>();

// True when Blazor's enhanced navigation sent the request. /app/record/{id} answers 404 for an
// unknown id to any other request; a record created in the browser is unknown to the server.
builder.Services.AddHttpContextAccessor();
builder.Services.AddCascadingValue("EnhancedNavigation", sp =>
    sp.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request.Headers.Accept.ToString()
        .Contains("blazor-enhanced-nav=on", StringComparison.Ordinal) == true);

// ContentVault (ECM) + Mailbox example-app data — also server-side so /ecm and /mail prerender.
builder.Services.AddScoped<BlazorDX.Demo.Client.Ecm.EcmStore>();
builder.Services.AddScoped<BlazorDX.Demo.Client.Mail.MailStore>();
builder.Services.AddScoped<BlazorDX.Demo.Client.Hr.HrStore>();

// Same observability sink registered server-side so the /errors page prerenders.
builder.Services.AddScoped<BlazorDX.Demo.Client.DemoDiagnosticsLog>();
builder.Services.AddScoped<BlazorDX.Primitives.Diagnostics.IDxDiagnostics>(
    sp => sp.GetRequiredService<BlazorDX.Demo.Client.DemoDiagnosticsLog>());

// The /filter-url pages' app-level filters and bookmarks (DX-22) — also server-side so they prerender.
builder.Services.AddScoped<BlazorDX.Components.FilterState>();
builder.Services.AddScoped<IList<BlazorDX.Components.FilterBookmark>>(_ => new List<BlazorDX.Components.FilterBookmark>());

// SSRS reporting (ADR 0010): wire the URL-Access render client + REST parameter
// source against the mock SSRS server mounted in-process below. The server-side
// HttpClient base address is absolute: by default this app's own address (8080 in
// the container, the launch profile's port under dotnet run). The DxReportViewer's
// browser-facing iframe and export URLs are relative (/ReportServer), so they load
// same-origin. Credentials would live here, server-side only; the mock is open.
string selfBase = MockReportServerExtensions.SelfBaseUrl(builder.Configuration);
string reportServerBase =
    builder.Configuration["Reporting:ServerUrl"] ?? selfBase + "/ReportServer";
string reportRestBase =
    builder.Configuration["Reporting:RestUrl"] ?? selfBase + "/reports";
builder.Services.AddBlazorDXReporting(o =>
{
    o.ServerUrl = reportServerBase;
    o.RestUrl = reportRestBase;
});

// Power BI embedding (ADR 0010): the embed-token service mints a short-lived embed
// config server-side against the mock Power BI REST API mounted in-process below.
// The Azure AD token is held server-side by the StaticPowerBiTokenProvider (a real
// host swaps in MSAL); only the minted embed token + embedUrl ever cross to the
// browser via the /powerbi/embedconfig endpoint. ApiBaseUrl points at this same
// origin so the service's /v1.0/myorg/... REST calls hit the in-process mock.
const string PowerBiWorkspaceId = "ws-demo-0001";
string powerBiApiBase =
    builder.Configuration["PowerBI:ApiBaseUrl"] ?? selfBase;
builder.Services.AddBlazorDXPowerBi(o =>
{
    o.ApiBaseUrl = powerBiApiBase;
    o.WorkspaceId = PowerBiWorkspaceId;
}).UseTokenProvider(new StaticPowerBiTokenProvider("demo-aad-token"));

// Used (Production / PowerBI:PlaygroundSample) to fetch the Power BI playground sample config.
builder.Services.AddHttpClient();

// The app sends HSTS, not Cloudflare (Cloudflare's own 403 and 404 pages carry none). A year, subdomains included.
builder.Services.AddHsts(o =>
{
    o.MaxAge = TimeSpan.FromDays(365);
    o.IncludeSubDomains = true;
});

// The docs pages' parameter descriptions, read from the libraries' XML docs on first use (DX-28).
builder.Services.AddKeyedSingleton<IReadOnlyDictionary<string, string>>(
    "api-docs", (_, _) => ApiDocs.Load(AppContext.BaseDirectory));

var app = builder.Build();

// Must run before UseHttpsRedirection so the forwarded https scheme is applied first.
if (behindProxy)
{
    app.UseForwardedHeaders();
}

// The strictest CSP the whole showcase passes (see docs/csp.md for what each source is for).
const string csp =
    "default-src 'self'; " +
    "script-src 'self' 'nonce-{nonce}' 'wasm-unsafe-eval' https://unpkg.com https://cdn.jsdelivr.net https://static.cloudflareinsights.com; " +
    "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
    "font-src 'self' https://fonts.gstatic.com; " +
    "img-src 'self' data: blob: https://avatars.githubusercontent.com; " +
    "connect-src 'self'; " +
    "frame-src 'self' data: https://app.powerbi.com https://playground.powerbi.com; " +
    "object-src data:; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";

// Header-only security hardening applied to every response (incl. static assets):
// stop MIME sniffing, limit referrer leakage, gate powerful browser features off, and
// restrict what a page may load or run.
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    // A fresh nonce per response: the one inline script (the import map) is the only one allowed to run.
    string nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
    context.Items["csp-nonce"] = nonce;
    headers["Content-Security-Policy"] = csp.Replace("{nonce}", nonce);
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] =
        "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";
    // Agent discovery on the homepage (RFC 8288, RFC 9727 §3; DX-46). The OpenAPI document and the
    // docs describe /mcp, so those 2 links name it as their anchor.
    if (context.Request.Path == "/")
    {
        headers.Link =
            "</.well-known/api-catalog>; rel=\"api-catalog\", " +
            "</openapi.json>; rel=\"service-desc\"; anchor=\"/mcp\"; type=\"application/json\", " +
            "</docs#mcp>; rel=\"service-doc\"; anchor=\"/mcp\"; type=\"text/html\", " +
            "</llms.txt>; rel=\"describedby\"; type=\"text/plain\"";
    }

    await next();
});

// Blazor's enhanced navigation patches the next page into the current one and runs no <script> that
// page adds, so a link to an htmx page left htmx out. Without the "blazor-enhanced-nav: allow" header
// Blazor loads the page in full, which covers every link to these pages at once (DX-30).
string[] htmxPages = ["/htmx", "/htmx/doc", "/reports"];
app.Use((context, next) =>
{
    if (htmxPages.Contains(context.Request.Path.Value?.TrimEnd('/'), StringComparer.OrdinalIgnoreCase))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.Remove("blazor-enhanced-nav");
            return Task.CompletedTask;
        });
    }

    return next();
});

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

// Mount the mock SSRS server in-process so the report viewer's render loop is real:
// the URL-Access render endpoint and a slice of the REST parameter API, both backed
// by the canned, deterministic catalog (/Sales/Monthly, /HR/Headcount).
var reportCatalog = new ReportCatalog();
app.MapMockReportServer("/ReportServer", reportCatalog);
app.MapMockReportsRestApi("/reports", reportCatalog);

// Mount the mock Power BI REST API in-process (under /v1.0/myorg, the documented
// prefix the embed service expects) so the embed-token flow is real: the service's
// GET report + POST GenerateToken calls hit this deterministic stand-in instead of
// a live Azure tenant. The returned embed token is a clearly-fake stand-in.
app.MapMockPowerBiApi("/v1.0/myorg");

// The embed-config endpoint DxPowerBiReport fetches from. It runs SERVER-SIDE: it
// calls IPowerBiEmbedService (which uses the AAD token, held server-side, against
// the mock) and returns ONLY the browser-bound config — embedUrl + embedToken +
// reportId. The AAD token never appears in this response. The default report id is
// one the mock recognises so the demo works zero-config.
const string DemoReportId = "11111111-1111-1111-1111-111111111111";
app.MapGet("/powerbi/embedconfig",
    async (HttpContext http, IPowerBiEmbedService embed, IConfiguration cfg, IHttpClientFactory httpFactory) =>
{
    // Live mode (Production): embed the Power BI playground's public sample report by fetching
    // its embed config (EmbedUrl + EmbedToken) from Microsoft's public playground backend.
    if (cfg.GetValue<bool>("PowerBI:PlaygroundSample"))
    {
        try
        {
            return Results.Json(await PlaygroundSample.FetchAsync(httpFactory, http.RequestAborted));
        }
        catch (Exception ex)
        {
            return Results.Json(
                new { error = "Could not load the Power BI playground sample report: " + ex.Message },
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    // Default: the in-process mock (no tenant; deterministic for tests/axe).
    string reportId = http.Request.Query.TryGetValue("reportId", out var v) && v.Count > 0
        ? v[0]!
        : DemoReportId;
    try
    {
        PowerBiEmbedConfig config = await embed.CreateEmbedConfigAsync(reportId, http.RequestAborted);
        return Results.Json(new
        {
            embedUrl = config.EmbedUrl,
            embedToken = config.EmbedToken,
            reportId = config.ReportId,
            expiration = config.Expiration,
        });
    }
    catch (PowerBiEmbedException ex)
    {
        return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
    }
});

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(BlazorDX.Demo.Client._Imports).Assembly)
    // A page answers HEAD as it answers GET; Kestrel sends no body. Pages map GET and POST only, so HEAD was a 405.
    .Add(page =>
    {
        if (page.Metadata.OfType<ComponentTypeMetadata>().Any())
        {
            page.Metadata.Add(new HttpMethodMetadata([HttpMethods.Get, HttpMethods.Head, HttpMethods.Post]));
        }
    });

// Built from the route table and the data the pages read, so a new page is listed without an edit here.
app.MapMethods("/sitemap.xml", [HttpMethods.Get, HttpMethods.Head], (EndpointDataSource routes, TicketStore tickets, HrStore people) =>
    Results.Text(Sitemap.Build(routes.Endpoints, tickets, people), "application/xml; charset=utf-8"));

// RFC 9727 API catalog (DX-46). /mcp, the docs over MCP, is the one API here for outside callers;
// the other endpoints are mocks and fragments the demo pages call. HEAD carries the Link header the RFC asks for.
const string apiCatalog = """
    {"linkset":[{"anchor":"https://blazordx.com/mcp",
     "service-desc":[{"href":"https://blazordx.com/openapi.json","type":"application/json"}],
     "service-doc":[{"href":"https://blazordx.com/docs#mcp","type":"text/html"}]}]}
    """;
app.MapMethods("/.well-known/api-catalog", [HttpMethods.Get, HttpMethods.Head], (HttpContext http) =>
{
    http.Response.Headers.Link = "</.well-known/api-catalog>; rel=\"api-catalog\"";
    return Results.Text(apiCatalog, "application/linkset+json; profile=\"https://www.rfc-editor.org/info/rfc9727\"");
});

// Endpoint backing the HTMX tier demo: returns an HTML fragment that htmx swaps
// into the page. Antiforgery is disabled here only to keep the demo self-contained.
app.MapPost("/htmx/echo", (HttpContext http) =>
{
    string message = http.Request.Form["message"].ToString();
    string safe = HtmlEncoder.Default.Encode(message);
    string fragment = string.IsNullOrWhiteSpace(safe)
        ? "<p class=\"dx-echo\">Type a message and submit — no circuit, no WASM.</p>"
        : $"<p class=\"dx-echo\">Server received: <strong>{safe}</strong></p>";
    return Results.Content(fragment, "text/html");
}).DisableAntiforgery();

// MCP over HTTP — the full Streamable HTTP shape: POST for request/response, GET for the
// Server-Sent Events stream carrying server-initiated messages, DELETE to end a session. The
// same McpToolServer that runs over stdio (samples/BlazorDX.McpServer) is the engine.
//
// McpHttpHost decides every status code and header; this endpoint only moves bytes. That split
// is deliberate: BlazorDX.Primitives is browser-WASM safe and references the Blazor component
// packages rather than the ASP.NET Core framework, so the transport rules cannot mention
// HttpContext. What it costs is the ~30 lines below; what it buys is a transport whose rules are
// unit-tested without a web server.
//
// PRODUCTION: protect this endpoint with `.RequireAuthorization()` and pass an
// `IAiToolAuthorizer` to the McpToolServer so tools are gated per caller. This one serves the
// docs (DX-46): read-only tools anyone may call, each call audited to the diagnostics sink. They
// read what the docs pages read, built on the first call.
McpSessionStore mcpSessions = new();
Lazy<DocsMcp> docsMcp = new(() => new DocsMcp(
    File.ReadAllText(Path.Combine(app.Environment.WebRootPath, "blazordx-llms.md")),
    app.Services.GetRequiredKeyedService<IReadOnlyDictionary<string, string>>("api-docs")));

app.MapMethods("/mcp", ["POST", "GET", "DELETE"], async (HttpContext http) =>
{
    string? body = null;
    if (HttpMethods.IsPost(http.Request.Method))
    {
        using StreamReader reader = new(http.Request.Body);
        body = await reader.ReadToEndAsync(http.RequestAborted);
    }

    // Opportunistic expiry. A client can vanish without a DELETE — a closed tab, a crash, a
    // partition — so something has to reclaim sessions or the store only ever grows. Doing it per
    // request keeps the sample free of a background service; a real server would use one.
    mcpSessions.Sweep(TimeSpan.FromMinutes(30));

    // NotifiesToolListChanged stays off: this server's tool set is fixed, so promising
    // notifications/tools/list_changed would leave a client waiting for a notice never sent.
    McpToolServer mcp = docsMcp.Value.AddTo(new McpToolServer
    {
        ServerName = "BlazorDX docs",
        Diagnostics = http.RequestServices.GetService<BlazorDX.Primitives.Diagnostics.IDxDiagnostics>(),
    });

    McpHttpResponse result = await new McpHttpHost(mcp, mcpSessions).HandleAsync(
        new McpHttpRequest(http.Request.Method, body, http.Request.Headers["Mcp-Session-Id"]),
        http.RequestAborted);

    http.Response.StatusCode = result.StatusCode;
    if (result.SessionId is not null)
    {
        http.Response.Headers["Mcp-Session-Id"] = result.SessionId;
    }

    if (result.Stream is not null)
    {
        // A long-lived response. no-cache and an immediate flush matter: a proxy that buffers
        // this turns "server pushes a message" into "server pushes a message some minutes later",
        // which looks exactly like the feature not working.
        http.Response.ContentType = result.ContentType!;
        http.Response.Headers.CacheControl = "no-cache";
        await http.Response.Body.FlushAsync(http.RequestAborted);

        try
        {
            await foreach (string message in result.Stream.ReadAllAsync(http.RequestAborted))
            {
                await http.Response.WriteAsync(McpSse.Frame(message), http.RequestAborted);
                await http.Response.Body.FlushAsync(http.RequestAborted);
            }
        }
        catch (OperationCanceledException)
        {
            // The client hung up. That is how a listening stream normally ends — letting the
            // cancellation escape would log every ordinary disconnect as a server error.
        }

        return Results.Empty;
    }

    // The status code goes through Results.Content explicitly — it would otherwise write 200 over
    // the 400/404 already set on the response, turning a protocol error into an apparent success
    // carrying an error body.
    return result.Body is null
        ? Results.Empty
        : Results.Content(result.Body, result.ContentType, contentEncoding: null, statusCode: result.StatusCode);
}).DisableAntiforgery();

app.Run();

/// <summary>
/// Fetches the Power BI <em>playground</em> sample report's embed config (EmbedUrl + EmbedToken)
/// from Microsoft's public playground backend, shaped for <c>DxPowerBiReport</c>. Best-effort and
/// defensive: the backend is an unofficial public endpoint whose JSON shape may vary, so the
/// fields are read case-insensitively and any failure surfaces as a 502 (the component then shows
/// its accessible error state). Used only when <c>PowerBI:PlaygroundSample</c> is on.
/// </summary>
internal static class PlaygroundSample
{
    // The playground's own page (https://playground.powerbi.com/sampleReportEmbed) GETs this to mint
    // a short-lived embed token + URL for its public sample report, then calls powerbi.embed with
    // tokenType=Embed. We mirror it exactly. It is an unofficial endpoint and may change again (the
    // previous backend host was retired); any failure surfaces as a 502 and the component shows its
    // accessible error state.
    private const string SampleUrl =
        "https://wabi-us-east-a-primary-redirect.analysis.windows.net/playground/report/45ce895e-0693-46c7-b984-c849948414e1/GenerateToken";

    public static async Task<object> FetchAsync(IHttpClientFactory factory, CancellationToken ct)
    {
        System.Net.Http.HttpClient client = factory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);

        using System.Net.Http.HttpResponseMessage resp = await client.GetAsync(SampleUrl, ct);
        resp.EnsureSuccessStatusCode();

        await using Stream stream = await resp.Content.ReadAsStreamAsync(ct);
        using System.Text.Json.JsonDocument doc = await System.Text.Json.JsonDocument.ParseAsync(stream, default, ct);
        System.Text.Json.JsonElement root = doc.RootElement;

        string embedUrl = Str(root, "embedUrl", "EmbedUrl")
            ?? throw new InvalidOperationException("the playground response had no embedUrl.");
        string embedToken = Token(root)
            ?? throw new InvalidOperationException("the playground response had no embed token.");
        string reportId = Str(root, "id", "Id", "reportId", "ReportId") ?? string.Empty;

        // The playground appends this flag to the embed URL for its demo presentation; match it.
        return new { embedUrl = embedUrl + "&embeddedDemo=true", embedToken, reportId };
    }

    private static string? Str(System.Text.Json.JsonElement el, params string[] names)
    {
        foreach (string name in names)
        {
            if (el.TryGetProperty(name, out System.Text.Json.JsonElement v)
                && v.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                return v.GetString();
            }
        }

        return null;
    }

    // The embed token may be a bare string or an object { Token: "..." }.
    private static string? Token(System.Text.Json.JsonElement root)
    {
        foreach (string name in new[] { "token", "embedToken", "EmbedToken", "Token", "accessToken" })
        {
            if (!root.TryGetProperty(name, out System.Text.Json.JsonElement v))
            {
                continue;
            }

            if (v.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                return v.GetString();
            }

            if (v.ValueKind == System.Text.Json.JsonValueKind.Object
                && v.TryGetProperty("Token", out System.Text.Json.JsonElement t)
                && t.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                return t.GetString();
            }
        }

        return null;
    }
}

/// <summary>/sitemap.xml: every page a search engine should index, at its canonical https://blazordx.com URL.</summary>
internal static class Sitemap
{
    // The error pages and the screen-reader audit kit are not for search engines (DX-26 marks them
    // noindex). Insights stays out while InsightsCatalog.IsEmpty, which also makes its pages noindex.
    private static readonly string[] Unlisted = ["/not-found", "/Error", "/audit"];

    public static string Build(IEnumerable<Endpoint> endpoints, TicketStore tickets, HrStore people)
    {
        // ponytail: a page with a route parameter needs its line below; the record type views
        // (/app/records/{TypeName}) are filters of /app/records, noindex, and stay out.
        IEnumerable<string> paths = endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ComponentTypeMetadata>() is not null && e.RoutePattern.Parameters.Count == 0)
            .Select(e => "/" + e.RoutePattern.RawText!.Trim('/'))
            .Where(p => !Unlisted.Contains(p) && (!InsightsCatalog.IsEmpty || !p.StartsWith("/insights", StringComparison.Ordinal)))
            .Concat(ComponentCatalog.Entries.Select(e => $"/docs/{e.Slug}"))
            .Concat(DocsGuide.Guides.Select(g => $"/docs/guide/{g.Slug}"))
            .Concat(InsightsCatalog.Entries.Select(e => e.Route))
            .Concat(tickets.All().Select(t => $"/app/record/{t.Id}"))
            .Concat(people.All().Select(e => $"/hr/employee/{e.Id}"));

        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        XElement urlset = new(ns + "urlset", paths.Distinct().Order(StringComparer.Ordinal)
            .Select(p => new XElement(ns + "url", new XElement(ns + "loc", "https://blazordx.com" + p))));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + urlset;
    }
}
