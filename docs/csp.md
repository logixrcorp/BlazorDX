# Content-Security-Policy for BlazorDX apps

BlazorDX's XSS defences are the sanitizer, the analyzer that bans other `MarkupString` use, and
Markdown that is encoded before it renders ([ADR 0007](adr/0007-security-baseline.md)). A CSP is
the layer that still holds when a consumer's own sanitizer policy is wrong. The showcase
(`samples/BlazorDX.Demo`) sends the policy below on every response, and the whole E2E suite
passes under it.

## The policy

```
default-src 'self';
script-src 'self' 'nonce-{per-response}' 'wasm-unsafe-eval' https://unpkg.com https://cdn.jsdelivr.net https://static.cloudflareinsights.com;
style-src 'self' 'unsafe-inline' https://fonts.googleapis.com;
font-src 'self' https://fonts.gstatic.com;
img-src 'self' data: blob: https://avatars.githubusercontent.com;
connect-src 'self';
frame-src 'self' data: https://app.powerbi.com https://playground.powerbi.com;
object-src data:;
base-uri 'self'; form-action 'self'; frame-ancestors 'self'
```

It is built in `samples/BlazorDX.Demo/BlazorDX.Demo/Program.cs`. Keep only the sources your app
uses. The ones that are the **demo's own**, not BlazorDX's, are marked below.

| Directive | Why |
|---|---|
| `script-src 'self'` | Every script BlazorDX ships is a static file served from your origin. No component emits an inline script. |
| `'nonce-…'` | The framework's `<ImportMap />` is an inline `<script type="importmap">`, and its content changes with each build, so it cannot be hashed. Send a fresh nonce per response and pass it on: `<ImportMap nonce="@nonce" />`. Anything else inline stays blocked. |
| `'wasm-unsafe-eval'` | Blazor WebAssembly and the Rust compute module compile WebAssembly. It permits that and not `eval`. |
| `https://unpkg.com` | **Demo.** The static-SSR tier (`BlazorDX.Htmx`) loads htmx from there with an `integrity` attribute. Self-host htmx and drop this. |
| `https://static.cloudflareinsights.com` | **Demo.** Cloudflare Web Analytics, which Cloudflare adds to each page at its edge, so it is not in the source. The beacon loads from this host and reports to the site's own `/cdn-cgi/rum`, which `connect-src 'self'` covers. Drop it if you do not use Web Analytics. |
| `https://cdn.jsdelivr.net` | Only if you use `DxPowerBiReport` against a live tenant: `dx-powerbi.js` injects the `powerbi-client` SDK from there. Self-host the SDK and drop it. |
| `style-src 'unsafe-inline'` | See the next section. |
| `https://fonts.googleapis.com`, `https://fonts.gstatic.com` | **Demo.** Its web fonts. |
| `img-src data: blob:` | `data:` for the document and image viewers' sources, `blob:` for the image editor and for downloads. |
| `https://avatars.githubusercontent.com` | **Demo.** One avatar on the `/elements` page. |
| `frame-src` `https://app.powerbi.com …` | Only if you embed Power BI. `'self'` is for the report viewer, which frames a page from your own origin. |
| `frame-src data:` and `object-src data:` | `DxDocumentViewer` shows a PDF in an `<embed>` whose source is a `data:` URL. Chromium's PDF viewer **needs both**: with `object-src data:` alone it shows a broken-page icon, and the only sign is a `Framing ''` message in the console. Leave both out if your PDFs are served from a URL. |
| `frame-ancestors 'self'` | Blazor already sends this on component responses. The policy repeats it so static files get it too. |
| `connect-src 'self'` | Every fetch goes to your origin. The showcase uses only `InteractiveWebAssembly`, so a Blazor Server circuit was **not** run under this policy. CSP3 says `'self'` covers a same-origin WebSocket; if a browser you support does not honour that, add `wss://your-host`. `DxChartExport` fetches the fonts a chart's text uses to embed them in the image, so text in a font whose host `connect-src` does not allow exports in a system font (`'self'` covers self-hosted fonts). |

## Why `style-src` needs `'unsafe-inline'`

Components write `style="…"` attributes from render code: **94 sites in `src/`, every one built
from a value computed at render time**, such as a column width, a chart coordinate, a scroll
offset or a bar's length. A stylesheet cannot hold a value that differs per element and per
render, so no static CSS file can replace them. A strict `style-src` blocks all of them.

Most are in the data-heavy components. `DxDataGrid` (18), `DxScheduler` (9), `DxGantt` (7),
`DxTreeGrid` (6), `DxWordViewer` (5) and `DxVirtualize` (4) hold the most. The rest are one to
three each, in the chart components, `DxSplitter`, `DxTileLayout`, `DxProgress`,
`DxRangeSlider`, `DxColorPicker`, `DxContextMenu` and others.

A dry run confirms it from the other side. With `style-src 'self'` as a report-only header, the
accessibility sweep passed and 61 of its routes reported inline-style violations, 4,626 in all.
The run cannot say which component caused one: the demo's own layout used an inline style too
(the footer's), so every page reported. The attribution above is from the source.

`'unsafe-inline'` in `style-src` is a much weaker concession than in `script-src`: injected CSS
cannot run code, though it can restyle a page or leak an attribute through a selector. Removing
the need means moving each of those values to a CSS custom property set from script
(`element.style.setProperty`, which CSP allows). That is a rewrite of the components and is not
part of this change.

## What this was and was not tested against

- Chromium 154 against the demo, running the whole E2E suite in `tests/BlazorDX.E2E.Tests`:
  **91 of 91 pass** under this policy, with the TypeScript interop bundle and the Rust
  WebAssembly module built. The 9 `BlazorDX.Interop.Ts` unit tests pass too. Firefox and WebKit
  have not been run under it; the CI matrix will.
- The suite logs any CSP violation to the console. Under this policy the only ones left come
  from the accessibility sweep: axe-core fetches the demo's Google Fonts stylesheet from the
  page, which `connect-src 'self'` blocks. axe skips that stylesheet and the sweep still passes.
- A Blazor Server circuit was not run under it (see `connect-src` above).
- The component tests do not send headers. A CSP is a property of the host app, so the demo is
  where it is tested.
- Writes to `style` through `element.style.x = …` are allowed by CSP; `setAttribute('style', …)`
  is not. The interop bundle uses only the first.
