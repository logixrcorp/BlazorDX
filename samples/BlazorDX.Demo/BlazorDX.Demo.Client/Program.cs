using BlazorDX.Compute;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// HttpClient pointed at the app origin, for pages that fetch the app's own files in the
// browser (the Insights posts read their Markdown from /content).
builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

// IStringLocalizer<T> resolution (ADR 0016's spike) -- needed on both the client
// and server (the server's own AddLocalization() call is in its Program.cs) since
// pages prerender server-side too.
builder.Services.AddLocalization();

// Registers IGridCompute; in the browser this resolves to the Rust/wasm backend.
// (AddBlazorDXCompute also registers every BlazorDX.Interop bridge -- grid DOM/wasm,
// overlay, richtext, hotkeys, image editor, file DnD/hash, scheduler, and document
// viewer -- with their real, browser-only implementations.)
builder.Services.AddBlazorDXCompute();

// DxPowerBiReport's browser bridge (the [JSImport] wrapper over dx-powerbi.js).
// The embed token + embedUrl come from the server's /powerbi/embedconfig endpoint;
// only the interop is needed client-side — the AAD token never reaches WASM. Scoped,
// never Singleton, per the state-isolation rule. Guarded by IsBrowser so the
// browser-only [JSImport] type is registered only where it is supported (CA1416).
if (OperatingSystem.IsBrowser())
{
    builder.Services.AddScoped<BlazorDX.Integrations.PowerBI.IPowerBiInterop,
        BlazorDX.Integrations.PowerBI.PowerBiInterop>();
}

// Scoped toast service (never Singleton — per the state-isolation rule).
builder.Services.AddScoped<BlazorDX.Components.ToastService>();

// TicketDesk demo data — Scoped for the same state-isolation reason.
builder.Services.AddScoped<BlazorDX.Demo.Client.TicketDesk.TicketStore>();

// ContentVault (ECM) and Mailbox example-app data — Scoped, same isolation rule.
builder.Services.AddScoped<BlazorDX.Demo.Client.Ecm.EcmStore>();
builder.Services.AddScoped<BlazorDX.Demo.Client.Mail.MailStore>();
builder.Services.AddScoped<BlazorDX.Demo.Client.Hr.HrStore>();

// Demo observability sink: BlazorDX components report failures here (the /errors page shows them).
builder.Services.AddScoped<BlazorDX.Demo.Client.DemoDiagnosticsLog>();
builder.Services.AddScoped<BlazorDX.Primitives.Diagnostics.IDxDiagnostics>(
    sp => sp.GetRequiredService<BlazorDX.Demo.Client.DemoDiagnosticsLog>());

// One FilterState for the whole app: the /filter-url pages' slicers share it, so they stay in
// sync (DX-22); their bookmarks last the session. Scoped, per the state-isolation rule.
builder.Services.AddScoped<BlazorDX.Components.FilterState>();
builder.Services.AddScoped<IList<BlazorDX.Components.FilterBookmark>>(_ => new List<BlazorDX.Components.FilterBookmark>());

await builder.Build().RunAsync();
