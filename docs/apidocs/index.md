# BlazorDX API Reference

The API reference for BlazorDX, headless Blazor components for .NET 10 styled through CSS
variables. DocFX builds it from the XML doc comments in the source, so a copy describes the commit
it was built from. The GitHub Pages copy is rebuilt when the GitHub repository's main branch
changes.

> **Beta.** BlazorDX is pre-1.0 and built with substantial AI assistance. The
> [docs site](https://blazordx.com/docs) has the install steps, and for each component in its
> catalog a parameter table and, for most, a link to a live demo. This reference lists every public
> type and member of the 10 packages below, including the libraries that hold no components.

## Packages

| Package | What it covers |
| --- | --- |
| `BlazorDX.Components` | The styled components: DataGrid, forms, charts, dialogs and the rest of the 100+ in the catalog. |
| `BlazorDX.Primitives` | Headless Tier-1 behavior/accessibility primitives the styled Tier-2 components in `BlazorDX.Components` build on. |
| `BlazorDX.Compute` | The `IGridCompute` contract and its 2 implementations, Rust/WebAssembly and managed C#. |
| `BlazorDX.Documents` | Excel and Word viewers and editors. |
| `BlazorDX.Documents.Parsing` | The `.xlsx`/`.docx` reader, writer, and formula engine `BlazorDX.Documents` is built on. |
| `BlazorDX.Htmx` | The static-SSR + HTMX tier: forms and progressive enhancement with no WebAssembly download. |
| `BlazorDX.Integrations.Reporting` | Server-side SSRS report-viewer integration. |
| `BlazorDX.Integrations.PowerBI` | Server-side Power BI embedding integration. |
| `BlazorDX.Interop` | The C# `[JSImport]` browser-bridge surface (DOM, overlay, hotkeys, file drag-and-drop, and the rest). |
| `BlazorDX.Security` | Safe-action dispatch, the sanctioned HTML sanitizer boundary, and scoped-state registration. |

## See also

- [Architecture](https://github.com/logixrcorp/BlazorDX/blob/main/docs/ARCHITECTURE.md)
- [Component catalog](https://github.com/logixrcorp/BlazorDX/blob/main/docs/COMPONENTS.md)
- [Architecture decision records](https://github.com/logixrcorp/BlazorDX/tree/main/docs/adr)
- [Roadmap](https://github.com/logixrcorp/BlazorDX/blob/main/docs/ROADMAP.md)
