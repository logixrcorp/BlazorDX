# BlazorDX Roadmap

> **Status: early beta.** BlazorDX was built with substantial AI assistance and has had
> only limited real-world testing. This roadmap describes direction and intent, not a
> finished or production-ready product. Dates, scope, and claims below are aspirational and
> subject to change. It is not intended for production use.

The original foundation goal — *explore whether a secure-by-default, AOT-safe, headless
component system is possible* — is largely met as a proof of concept, and the catalog has
grown well past the original plan: **100+ components** on a shared headless engine, a
DataGrid family (flat / tree / pivot, with server-side data and grouping), data
visualization, scheduling, editors, file management, forms (one model that doubles as an
AI/MCP tool), AI chat, standards-verified barcodes/QR, and an **Extended Document Handling**
track (Excel/Word viewers & editors, native PDF, SSRS & Power BI reporting; see
[roadmap-documents-and-reporting.md](roadmap-documents-and-reporting.md)) — built to publish
trim-clean. See [COMPONENTS.md](COMPONENTS.md) and [ARCHITECTURE.md](ARCHITECTURE.md).

This roadmap is now about **finishing the library to a coherent 1.0** and **earning
adoption**, deliberately scoped so we deepen our identity instead of chasing a
commercial suite feature-for-feature.

## What "complete" means here

Complete = **line-of-business-complete + hardened + trusted**, *not* "matches
Syncfusion." Concretely:

- the components a typical app reaches for (Bucket 1 below) exist,
- the flagship DataGrid can bind to a server,
- the differentiating claims are independently verified,
- and there is enough documentation, accessibility evidence, and review for someone
  to bet on it.

Raw component count is explicitly **not** the target — see *Out of scope*.

## Done

- **Engine**: anchored positioning (flip/shift), dismiss layer, focus trap,
  roving-tabindex, selection state, generalized `DxVirtualize<T>`, drag-reorder,
  theme tokens, `PresenceBoundary` motion.
- **DataGrid**: sort, multi-column sort, per-column filter, Excel-style value filter,
  column chooser, group + per-group aggregates (Rust), row selection, inline edit
  (zero-reflection write-back), column reorder, column resize, pinned columns,
  master/detail rows, CSV / Excel (`.xlsx`) / PDF export, clipboard copy, keyboard cell
  navigation, saved layout/state, tree data, pivot, and **server-side data binding with
  server-side grouping + aggregation** (`IGridDataSource` / `IGridGroupDataSource`).
- **Catalog**: overlays, inputs, navigation/layout, 25 chart/gauge/sparkline types,
  scheduling (Scheduler + Gantt), Kanban, editors (Markdown + WYSIWYG + QueryBuilder),
  file manager, AI chat, hotkeys, and pure-C# **EAN-13 / Code 128 / QR** verified against
  published reference vectors. Multiple `[JSImport]` TS bridges; five Rust kernels with
  managed parity.
- **Forms as AI tools**: one source-generated model renders a `DxForm` *and* projects a
  JSON-Schema tool definition served over the **Model Context Protocol** (incl. interop with
  standard `System.ComponentModel.DataAnnotations` models), with a runnable stdio server
  ([`samples/BlazorDX.McpServer`](../samples/BlazorDX.McpServer), which also exposes a grid's
  `IGridDataSource` as the matching read-only tool). The tool surface is **secured**:
  per-tool authorization, audit via the diagnostics sink, cancellation, and `[AiHidden]` /
  `[DxField(Sensitive)]` redaction of PII. See [docs/ai-integration.md](ai-integration.md).
- **Packaging & delivery**: twelve NuGet packages (incl. analyzer/source-gen, and the opt-in
  `Documents`/`Documents.Parsing`/`Integrations.PowerBI`/`Integrations.Reporting` packages) packed
  clean and published to a feed; containerized demo deployment behind a Cloudflare tunnel.
- **Automated checks**: ~950 automated tests (bUnit + compute + analyzer + Playwright E2E)
  and Rust `cargo test` currently pass; **trim-clean publish** under
  `IsTrimmable`/`IsAotCompatible` + warnings-as-errors; 1000-line cap holding via DX1000.
  This is automated coverage only — with limited real-world use, treat the green suite as a
  starting point, not evidence of production readiness.
- **Showcase**: the demo home page is now a developer landing — live previews,
  getting-started code, and a categorized catalog with copy-pasteable examples per
  component, behind a categorized nav.
- **Hosted docs site + API reference**: a full, generated API reference
  (`docs/apidocs`, [DocFX](https://dotnet.github.io/docfx/)) — every public type and
  member across all ten packages, built directly from XML doc comments, rebuilt from
  source on every change rather than hand-maintained. `.github/workflows/docs.yml`
  builds and deploys it to GitHub Pages on every push to `main`; live at
  [logixrcorp.github.io/BlazorDX](https://logixrcorp.github.io/BlazorDX/).

---

## Remaining toward 1.0

Breadth is wide and several high-value depth items are in place (server-side grid binding,
`.xlsx` / PDF export, an AOT pass). What's left is substantial: **trust and real-world
hardening** — the binding constraint on any adoption — plus a number of targeted
enhancements. None of this should be read as "ready"; it is a beta with work ahead.

### Trust (the actual binding constraint)

- **Localization & RTL** — `IStringLocalizer` integration for component-supplied strings
  and a right-to-left layout pass. **Phase 0 done**: the `IStringLocalizer<T>` +
  root-level `.resx` mechanism is proven end to end against the real AOT-publish CI gate
  (not assumed), piloted on `DxAlert` and `DxDataGrid`, with a working RTL CSS pilot
  (`dx-overlay.css` converted to logical properties) and a `?dir=rtl` demo toggle — see
  [ADR 0016](adr/0016-localization-rtl-strategy.md). **Foundation done**: localization is
  now **opt-in for consumers** (`AddLocalization()` is no longer required to render a
  BlazorDX component — the pilot's `[Inject] IStringLocalizer<T>` would have made it
  mandatory library-wide), a broken resource lookup falls back to English instead of
  showing the raw key, and two ratchets keep the rollout from regressing: analyzer DX1003
  bans hardcoded user-facing strings in any component already localized, and
  `RtlLogicalPropertyTests` bans physical directional CSS in any stylesheet marked
  converted — see [ADR 0021](adr/0021-optional-localization-and-rollout-guardrails.md) and
  the runbook at [docs/localization.md](localization.md). **RTL done**: all 25 stylesheets
  are converted to logical properties, and the guard's marker is now **mandatory** rather
  than opt-in, so a new stylesheet cannot skip the check by omitting it. The physical usages
  that remain each carry a written reason — a screen-edge API (`DxSheet`'s `Side`), boxes
  pinned to both edges, and the two places CSS has no logical form (`transform` and
  `transform-origin`, handled with explicit `[dir="rtl"]` rules). **Strings done**: every package now routes user-facing
  text through a localizer — the styled tier plus `Primitives`, `Documents`, `Htmx` and both
  `Integrations` packages — 309 call sites across
  62 resource files — and DX1003's ratchet is retired, so a hardcoded label is a build error
  anywhere, not just in components that already localize. (The "~130 components" figure here
  previously counted every file; 57 have no user-facing text at all.) **Shipped in English, French and
  German**: 65 resource files per language, 291 strings each, with tests holding them in step on
  the things a translation must not change — a missing key (falls back to English silently), a
  dropped placeholder (still fluent, says nothing), and load-bearing edge whitespace. The test
  infers the shipped languages from the files rather than listing them, so adding one file
  demands the rest. Each language also has a rendering test, because satellite assemblies are
  packaged per language and fail independently — a file check cannot tell you one was never
  built. *Remaining: further languages, native-speaker review of the two that ship, and a visual
  RTL pass a static guard cannot do.*
- **Formal accessibility audit + VPAT** — automated **axe-core checks run in CI**
  (`AccessibilityE2ETests`, across Chromium/Firefox/WebKit) over **every route in the
  showcase and the TicketDesk demo app**, with zero serious/critical violations.
  *"Every route" is new, and it mattered:* the sweep previously covered 22 of the demo's 59
  concrete routes, so this bullet was a claim about the listed routes rather than the
  showcase. Adding the other 37 surfaced **26 violations across 17 routes**, most of them in
  the library rather than the demo — ARIA that a role did not permit, a table with no rows, a
  focusable separator with no value, ARIA references pointing at elements that only exist
  while a panel is open, two components with no way to be named at all, a scroll container no
  keyboard could reach, and secondary text that cleared contrast on white but not on the
  tinted surfaces it is actually used on. All are fixed, and every route is swept except
  `/imageeditor`, which reports one serious contrast violation against `:root` on Firefox and
  WebKit only — `:root` is axe's fallback when it cannot attribute a computed colour, so the
  report names no element, and it is excluded with that reason recorded next to the list
  rather than dropped quietly. The remaining work is to lift this to a screen-reader audit and
  an attested **WCAG / VPAT** statement procurement can cite — and to keep in mind that a
  green axe run is evidence about the routes it visits, which is why the theory now enumerates
  them.
- **Independent senior review** — proof of the differentiating claims; see
  [docs/REVIEW.md](REVIEW.md).
- **Production track record** — **the first real consumer arrived 2026-09-04.**
  [HolosThought](../../HolosThought) adopted `BlazorDX.Components` 0.4.4 from NuGet across three
  forms surfaces and one document view. One consumer is not a track record, and the deployed
  showcase is still only a demo — but it is the first evidence from outside this repository, and it
  is worth more than the count suggests because HolosThought is a compliance product whose own
  architecture record now carries the beta dependency as a written decision rather than an inherited
  status.

  **Seven things it found. Not one would have been caught by a green build or a passing suite** —
  every conversion compiled and every test passed while the page changed underneath.

  1. **`BlazorDX.SourceGen` must not be referenced explicitly.** It ships standalone *and* is
     bundled as an analyzer inside `BlazorDX.Primitives`, which `BlazorDX.Components` depends on.
     A consumer who wants the generator and adds the generator package loads it twice, emits every
     descriptor twice, and gets `CS0101` naming **their own type**. The README does say
     `BlazorDX.Components` "transitively pulls … the source generator", so the *fact* is
     documented — what is missing is the *consequence*: that adding it explicitly is actively
     harmful rather than merely redundant, and that the error points at the consumer's code.
     *Cheapest fix: one sentence in the README, or make the standalone package a no-op when
     Primitives is present.*
  2. **`DxForm` cannot express a choice whose option value and visible label differ.**
     `FormContext`'s `FormFieldKind.Enum` branch writes the same string to an option's `value` and
     its content. Any select whose options carry explanatory text — "text — merges nothing" for the
     wire value `text` — has to stay hand-written.
  3. **A field's `Description` is never rendered.** It feeds the AI tool schema alone; `dx-form.css`
     styles only `.dx-field` and its label/error/invalid/req variants. A consumer reasonably expects
     a described field to show that description as help text, and folds it into the label instead.
  4. **The generated input takes a fixed attribute set** — no `AdditionalAttributes`, no
     `CaptureUnmatchedValues` — so `spellcheck="false"` cannot be passed to a field holding a
     repository name or a URL. `InputTemplate` is the supported escape hatch and it works, but it
     means rendering the input yourself.
  5. **The rendered field carries no per-field id or class**, so a page styling its fields
     individually has nothing to select on and needs `LabelTemplate` too. Four and five compound: a
     surface needing both templates leaves `DxForm` supplying the descriptor, the wrapper, errors
     and the binding — but none of the presentation. The consumer's third surface grew from six
     lines of markup to eighteen, and stopped at three conversions partly because of it.
  6. **A dark-themed host silently gets a light theme, and this is the sharpest of the seven.**
     Every colour resolves through a `--dx-*` token with a light-theme fallback compiled in:
     `dx-markdown.css` falls back to `--dx-text` `#0f172a` on `--dx-surface` `#ffffff`. The
     consumer's surface is `#161b24`, so its prose rendered at **1.03:1 — invisible**, with a green
     build, passing tests, and no error anywhere. Overriding the tokens fixed it at 14.57:1, which
     is the documented mechanism working exactly as designed — but nothing tells a dark-themed
     host that anything is needed at all, and the failure mode is silent rather than loud.

     **Corrected 2026-09-09, before this was proposed for merge.** This entry read *"linking
     `dx-theme.css` would not have helped, because its `:root` is also a light theme"*. The
     `:root` is light — and `dx-theme.css:26` is a `[data-dx-theme="dark"]` block, with
     `DxThemeProvider` existing for the sole purpose of setting that attribute. **There is a dark
     theme.** It is simply undocumented: neither the attribute nor the component appears anywhere
     in `README.md` or `docs/*.md`. So the consumer did not work around a missing feature; it
     never found the switch, and reached for token overrides instead. That makes the gap
     documentation rather than design, and the fix smaller.
     *Fixed in the README: the dark switch, and a component→stylesheet map covering all 19
     shipped stylesheets — the old examples named three, and this consumer needed three others.*
  7. **A genuine strength, recorded because it was checked rather than assumed.** The consumer's
     record view renders markdown ingested from arbitrary repositories — untrusted content turned
     into HTML. `DxMarkdown` routes through `BlazorDX.Security.HtmlSanitizer`, whose default policy
     is `WebUtility.HtmlEncode`, with a `DX1001` analyzer error forbidding `MarkupString`
     construction anywhere else and a deliberate refusal to ship a hand-rolled HTML parser on the
     grounds that a weak sanitizer is more dangerous than none. That posture held up to being
     relied on by a product that needed it.

  Six and one are the two worth acting on first: six because it is silent, and one because it
  presents as the consumer's own bug.

### Depth & breadth enhancements

- **AI access** — **done**. The secured core; both transports (stdio, and HTTP+SSE with sessions
  via `McpHttpHost` — `POST`/`GET`/`DELETE`, cryptographically random session ids, bounded
  outbound queues, idle sweep); tools in both directions (an assistant writes through a
  `[DxFormModel]` with `FormAiTool`, and reads through a grid's `IGridDataSource` with
  `GridAiTool` — read-only, columns as a JSON-Schema `enum`, honest `totalCount`); and the rest of
  the surface, `resources/*` and `prompts/*`, with `FormAiPrompt` making one form declaration a
  third surface and `IAiContentAuthorizer` gating both. Sampling and roots are **declined, not
  pending**: they are client responsibilities, and a component library has no business initiating
  model calls on its host's account. See [docs/ai-integration.md](ai-integration.md).
- **Chart interactivity** — shipped in full. Point selection, hover, and legend toggling
  (title-tag tooltips only, not a rich hover card). Zoom/pan for `DxLineChart`/`DxAreaChart`
  (X-only, opt-in via `Zoomable`): see [ADR 0017](adr/0017-chart-zoom-pan-strategy.md).
  Rectangular (both-axes) zoom/pan for `DxScatterChart`/`DxBubbleChart` — wheel to zoom
  uniformly, drag to brush-zoom into a region, Shift+drag to pan, keyboard alternative: see
  [ADR 0020](adr/0020-scatter-bubble-2d-zoom-strategy.md). Every chart kind
  `ChartSelectionPrimitive`/`ChartZoomPrimitive`'s own doc comments ever named as an intended
  target now has the interactivity they described.
- **Forms depth** — shipped in full. Conditional fields (a field gating on another
  field's live value, governing visibility/requiredness/the AI-MCP schema together —
  [ADR 0018](adr/0018-conditional-form-fields.md)), and array + nested-object fields
  (`[DxField]` on a `List<T>` or a `[DxFormModel]`-typed property — recursive rendering,
  validation, and JSON-Schema/`ApplyArguments`, via a new non-generic `IFormModelUntyped`
  face on the generated descriptor — [ADR 0019](adr/0019-array-and-nested-form-fields.md)).

  **"Shipped in full" was true of the features and not of the surface.** The first real consumer
  hit four gaps in the same forms it was converting, none of which a green build or a passing
  suite would have caught — a `Description` that fed the AI schema and rendered nowhere, an enum
  option whose value and visible label could not differ, a generated input that took no extra
  attributes, and a rendered field with no per-field handle to select on. The last two compounded:
  a surface needing both templates left `DxForm` supplying the descriptor, the wrapper, the errors
  and the binding, and none of the presentation, and one conversion grew from six lines of markup
  to eighteen. All four are closed (see **Production track record** below for the findings as
  reported). Worth keeping on the record rather than folding into "shipped": a feature list is
  not a usability report, and only a consumer outside this repository produced the second.
- **Breadth tail** — a handful of leaves still worth adding (FAB/SpeedDial, Mention,
  standalone AutoComplete). The chart-family tail (heatmap, treemap, sankey, and beyond) and
  the month-view Calendar have both shipped since this was written.

---

## Extended document type handling

**Shipped, in 0.3.0 (2026-06-26), short of one gate.** This section called it "a planned
track" for months after that. In-browser viewers and editors are in the opt-in
`BlazorDX.Documents` package, and SSRS and Power BI in server-side `BlazorDX.Integrations.*`
packages, so the trim-clean WASM core carries none of it, as planned. One plan changed: the
`.xlsx`/`.docx` parsers and the formula engine are hand-rolled **C#** in
`BlazorDX.Documents.Parsing`, with no external dependencies, not Rust → wasm.

- **Phase 1** (file manager, scheduler depth, PDF viewer) and **Phase 2** (`DxSpreadsheetViewer`,
  `DxWordViewer`, and the no-JS `DxHtmxDocumentViewer`): complete.
- **Phase 3** (the Office editors): shipped. An editable `DxSpreadsheetViewer` with
  dependency-graph recalc, and `DxWordEditor` with a `.docx` round-trip. The rich-text toolbar's
  toggles expose `aria-pressed`, which that acceptance names (unreleased; see the CHANGELOG). It
  still lacks the manual pass below.
- **Phase 4**: complete. `DxReportViewer` (SSRS) and `DxPowerBiReport`, each verified against a
  mock of its service, not a live one. RDLC is declined.
- **Left across the track:** the manual screen-reader pass, a human task. **WCAG 2.2 AA is a
  per-component done-gate** (axe in CI, target-size and drag-alternative E2E, and that pass), and
  [the checklist](accessibility-screen-reader-checklist.md) records that pass for Phase 4 only.

Phases, what each deferred, and the accessibility gate:
**[roadmap-documents-and-reporting.md](roadmap-documents-and-reporting.md)**.

## Out of scope by design

These remain separate products that would dilute the headless/auditable identity that *is*
the differentiator. Where it makes sense, we expose clean integration seams instead:

- Report **designer** (authoring RDL/RDLC), not just viewing
- Document **generation engines** beyond the existing export (`.xlsx` / PDF / CSV)
- Mapping / GIS
- *Outlook-depth* recurring scheduler (full RRULE: exceptions/EXDATE, per-occurrence edits,
  timezone rules). `DxScheduler` ships core recurrence — daily/weekly/monthly with
  interval/count/until and weekly by-weekday — plus drag-to-move/create; the deep cases above
  stay out of scope. Diagram/flowchart engine.

## Sequencing

With breadth and depth largely in place and hosted docs now live, the path to 1.0 is
**trust-first**: the localization/RTL rollout and the accessibility audit/VPAT are the
highest-leverage remaining items for adoption, alongside an independent review. Raw
component count is explicitly **not** the target — only the trust work moves *adoption*.
