# Localization & RTL — rollout runbook

How to localize a BlazorDX component and convert its stylesheet, and what is left to do.

The decisions behind all of this are in [ADR 0016](adr/0016-localization-rtl-strategy.md)
(the mechanism) and [ADR 0021](adr/0021-optional-localization-and-rollout-guardrails.md)
(optional resolution, DX1003, the RTL guard). This document is the procedure.

**Ground rule:** localization is **opt-in for consumers**. A consumer who never calls
`AddLocalization()` gets an English library that works. Nothing in this runbook may
reintroduce a hard dependency on the localization services.

---

## 1. Localizing a component

### The pattern

Three lines of boilerplate, then read strings through `S`:

```csharp
[Inject] private IServiceProvider Services { get; set; } = default!;
private DxStrings<DxAlert>? s;
private DxStrings<DxAlert> S => s ??= new(Services);
```

```csharp
// key, English fallback
builder.AddAttribute(16, "aria-label", S["Dismiss", "Dismiss"]);

// key, English fallback, composite-format arguments
builder.AddContent(147, S["ColumnsToggle", "Columns ({0}/{1})", VisibleColumnCount, Columns.Count]);
```

Do **not** inject `IStringLocalizer<T>` directly. It resolves at component activation
whether or not the string is read, so it makes `AddLocalization()` mandatory for anyone
rendering the component — see ADR 0021, decision 1.

The English text at the call site is the fallback used when no localizer is registered
**and** when the key has no resource entry. That second case matters: a bare
`IStringLocalizer` returns the key itself on a failed lookup, so a typo ships `ColumnsToggle`
into the UI. `DxStrings` returns the English instead.

### Text that isn't at a render call site

Most BlazorDX text is **not** a literal sitting in `AddContent`/`AddAttribute`. It reaches
the DOM through a variable, in three shapes:

| Shape | Example |
|---|---|
| Lookup table | `static readonly (Command, Value, Glyph, Label)[] Tools` in `DxRichTextEditor` |
| Switch expression | `DxKbd.Display` / `DxKbd.Spoken` |
| Local helper argument | `Slider(builder, 20, "Brightness", …)`, `Header(builder, 74, "Name")` |

**The rule: keep the `S["Key", "English"]` pair literal, and put it where the text is
*chosen* rather than where it is rendered.**

```csharp
// Switch arms resolve through the localizer; the method becomes an instance method.
private string Display(string token) => token.ToLowerInvariant() switch
{
    "ctrl" or "control" => S["KeyCapControl", "Ctrl"],
    "cmd" or "command"  => "⌘",   // no letters, no language — deliberately not localized
    // ...
};

// Helper arguments are wrapped at the call site, not inside the helper.
Slider(builder, 20, S["Brightness", "Brightness"], brightness, v => brightness = v);
Header(builder, 74, S["ColumnName", "Name"]);
```

This matters for more than tidiness. **DX1003 cannot see any of these** — the literal is not
at a call site — so the convention is what keeps them covered: because the pair stays
literal, `LocalizedStringConsistencyTests` validates it against the `.resx` wherever in the
file it appears. Hide the text behind a computed key (`S[keyVariable, label]`) and it drops
out of every check at once, and its resource entry then looks orphaned. See
[ADR 0021](adr/0021-optional-localization-and-rollout-guardrails.md), the amendment under
Decision 2.

Two consequences worth planning for:

- A `static` helper that returns user-facing text has to become an **instance** method,
  since `S` is an instance member.
- Give the display form and the spoken form **separate keys** even when the English
  collides. `DxKbd` renders "Ctrl" on the key cap and says "Control" to a screen reader; a
  language that abbreviates differently needs both, and sharing one key would make the
  screen reader announce the abbreviation.

### Defaulted `[Parameter]` text

A `[Parameter]` with an English default cannot use the ordinary pattern at all:

```csharp
[Parameter] public string Label { get; set; } = S["Loading", "Loading"];   // does NOT compile
```

A property initializer cannot call an instance member, and `S` is reached through the injected
`IServiceProvider`, which does not exist until the component is activated. So the parameter
defaults to `null` and the **render site** coalesces:

```csharp
[Parameter] public string? Label { get; set; }
// ...
builder.AddAttribute(3, "aria-label", Label ?? S["Loading", "Loading"]);
```

`string` becomes `string?`. That is a real change to the public surface, and worth being
deliberate about:

- A caller who **sets** the parameter sees no change.
- A caller who **reads** it now gets `null` instead of the English default. Component parameters
  are rarely read from outside, but this is the compatibility cost.
- A caller who explicitly passes `null` used to get an empty string rendered; now they get the
  localized default. That is a behaviour change, and the better behaviour — an empty
  `aria-label` is a control with no accessible name.

**Coalesce once.** When a component only forwards the parameter to another component that owns
the fallback, forward the `null` — `DxForm` passes `SubmitText` straight to `DxFormBody`, and
coalescing in both would localize twice and defeat a caller who deliberately passed nothing.

### The `.resx` files

Put them at the **project root**, next to the `.cs` file, named for the type:

```
src/BlazorDX.Components/DxAlert.resx      # invariant (English)
src/BlazorDX.Components/DxAlert.fr.resx   # French
```

**Never set `ResourcesPath`.** ADR 0016 lost time to this: with `ResourcesPath` set, the
default factory looks for a resource name that the compiler does not emit, every lookup
misses, and — because a miss returns the key — the UI shows key names while every test
still passes. Root-level placement is the configuration that works.

### Generic components need a non-generic marker type

The default factory derives the resource name from the **closed** generic type, so
`DxStrings<DxDataGrid<TRow>>` would look for `DxDataGrid'1[[Widget]]` — a different
resource for every `TRow`. Declare a marker type and localize against that:

```csharp
// One .resx shared by every TRow.
public sealed class DxDataGridResources;

private DxStrings<DxDataGridResources> S => s ??= new(Services);
```

The `.resx` is then `DxDataGridResources.resx`.

### Sharing one resource file across a family

A marker type can also be shared deliberately. All 15 charts localize against
`DxChartResources`, because fifteen `.resx` files averaging two entries would give a translator
fifteen files to open for one recurring sentence pattern.

Keep keys **component-specific** even in a shared file — `PieChartLabel`, not `Label`. Share a
key only when the English is genuinely identical (the four zoomable charts share `ResetZoom`
and `PointsCaption` verbatim). A key shared by two components means one component's translation
silently becomes the other's.

`LocalizedStringConsistencyTests` aggregates usage per *resource file*, so the orphan check
works across a shared one; it would otherwise report each chart's keys as unused by every other
chart.

### The two tests

Every localized component gets both, because each catches what the other cannot:

1. **A sentinel test** — register `FakeStringLocalizer<T>` (returns `§§KEY§§`) and assert
   the sentinel. This is the only assertion that distinguishes "routed through the
   localizer" from "still a hardcoded literal that happens to match", since the English
   fallback usually equals the English resource value.
2. **A real-resource test** — `Services.AddLocalization()`, assert the English value.
   This proves the actual `.resx` round-trips through the real factory rather than a fake.

`tests/BlazorDX.Components.Tests/DxAlertTests.cs` is the worked example, and adds the two
cases that only need to exist once: rendering with **no** localizer registered at all, and
rendering under `CultureInfo.CurrentUICulture = new("fr")` to prove the
`fr-FR` → `fr` → invariant chain resolves.

Only register a localizer in tests that assert something about localization. If you find
yourself adding `Services.AddLocalization()` to make an unrelated test render, something
has reintroduced the hard dependency — fix that instead.

### DX1003 turns itself on

Once a type holds a `DxStrings<…>` member, the `HardcodedStringAnalyzer` starts flagging
hardcoded user-facing literals **in that type**: `AddContent`, the user-facing attributes
(`aria-label`, `aria-description`, `aria-roledescription`, `aria-valuetext`, `alt`,
`placeholder`, `title`), and defaulted `[Parameter] string` properties whose name ends in
`Label`, `Text`, `Title`, `Message`, `Placeholder`, `Description`, `Caption`, `Heading`,
`Hint`, `Tooltip` or `Prompt`. It ignores letter-free glyphs (`"✓"`, `"▾"`), format
strings, and machine-facing attributes.

The parameter-name test is deliberate: `[Parameter] public string DismissLabel = "Dismiss"`
is text a user reads, while `[Parameter] public string Severity = "info"` is a variant token
that ends up in a CSS class. If you add a text-carrying parameter with a name outside that
list, add the suffix to `UserFacingParameterSuffixes` rather than working around the rule.

**DX1003 now fires on every component**, not only ones that already localize. While the rollout
was running it was scoped to types holding a `DxStrings<…>` member, so the unconverted backlog
could not break the build; with the rollout finished that scoping is retired, and a hardcoded
label is an error wherever it appears — including in a brand-new component, which the old
scoping let opt out simply by localizing nothing.

---

## 2. Converting a stylesheet

Replace physical directional properties with logical ones:

| Physical | Logical |
|---|---|
| `margin-left` / `margin-right` | `margin-inline-start` / `margin-inline-end` |
| `padding-left` / `padding-right` | `padding-inline-start` / `padding-inline-end` |
| `border-left` / `border-right` | `border-inline-start` / `border-inline-end` |
| `border-top-left-radius` | `border-start-start-radius` |
| `text-align: left` / `right` | `text-align: start` / `end` |
| `left:` / `right:` (positioning) | `inset-inline-start` / `inset-inline-end` |

Then add the marker to the file header, which is what enables enforcement:

```css
/* rtl-clean — converted to logical properties; see docs/localization.md */
```

`RtlLogicalPropertyTests` checks **only** marked files. An unmarked stylesheet is not
failing, it is simply not converted yet.

### When physical is correct

Some directional CSS should stay physical, and the guard has an escape hatch for it:

```css
inset-inline-start: 0;
right: 0; /* rtl-exempt: DxSheet Side="right" names a physical screen edge — flipping it
             would dock the sheet left under RTL, contradicting the parameter */
```

`src/BlazorDX.Components/wwwroot/dx-overlay.css` is the worked example: converted, marked,
and with every deliberately-physical line carrying a reason. The two categories that
legitimately stay physical are **APIs that name a screen edge** (`DxSheet`'s `Side`) and
**symmetric boxes** pinned to both edges.

Flip the showcase with `?dir=rtl` on any route to check the result by eye.

---

## 3. Translations

Every string ships in **English, French and German**: 65 invariant `.resx` files, 65 per
language, 291 strings each — 582 translations.

`TranslationCompletenessTests` holds them in step. **It infers the shipped languages from the
files rather than listing them**, so adding one `.de.resx` immediately demands the other 64 — a
hardcoded list has to be edited when a language is added, and whoever forgets to edit it also
gets no failure. It checks the three things a translation must not change, all of which fail
invisibly:

- **A missing key** falls back to English. Nothing looks broken; a French user just gets one
  English string among the rest.
- **A dropped placeholder** is worse. "Graphique en secteurs avec {0} parts" without its `{0}`
  is still fluent French and says nothing — and a screen-reader user hears a chart described
  with no numbers in it. Format specifiers count too: losing `:N0` loses the thousands
  separators that make a large count readable.
- **Edge whitespace**, because several strings are sentence fragments joined to a link in
  markup. `"Le PDF ne s'affiche pas ? "` needs its trailing space.

It deliberately does *not* require a translation to differ from the English. They legitimately
coincide for *Message*, *Documents*, *Actions*, *Options*, *Pagination*, *Total*, *Normal*,
*Style*, *Saturation* and *Document* in French, and for *Name*, *Alt*, *Tab*, *Operator* and
*Sepia* in German; a rule demanding a difference would only invite someone to invent one.

`FrenchRenderingTests` and `GermanRenderingTests` cover what a file check cannot: that the
satellite assemblies are built and found. Without them the resources could line up perfectly and
still render in English. **Each language needs its own**, because each is packaged separately and
can fail on its own.

They also pin the fallback chain by rendering under an unshipped language and asserting the
**English** word rather than the absence of a translation — a broken lookup returns the *key*,
and a key like `Loading` looks almost right. That test named `de-DE` until German shipped, at
which point it was asserting that a translated language renders in English, and passing anyway
because the expected string was the same either way. It now names `ja-JP`, and the culture it
names has to stay one the library genuinely does not translate.

### Conventions

- Placeholders are preserved exactly, specifiers included.
- Glyphs travel with their word (`⭳ Télécharger`, `← Précédent`) so a language can move the
  arrow.
- Keyboard names follow each language's own convention rather than translating the English
  word: `Maj`/`Échap`/`Suppr`/`Entrée` in French, `Strg`/`Umschalt`/`Entf`/`Eingabe` in German.
  The rich-text mnemonic caps follow the translated word too — Bold is **G** for *Gras* and
  **F** for *Fett*, never **B**.
- Punctuation is per-language: French takes a no-break space before `:` and uses `« »`; German
  takes neither and uses `„ “`.
- Product and format names are not translated: Power BI, PDF, CSV, Excel, Markdown, QR,
  EAN-13, Code 128, `.docx`, Sankey.

### Adding another language

Copy the `.fr.resx` files to `.<culture>.resx` and translate the values.
`TranslationCompletenessTests` picks the language up on its own — it reads the shipped set off
the files — so the moment one file exists, the missing 64 fail the build. Add a rendering test
for the new language alongside the French and German ones, since each language's satellite
assembly can fail independently, and check whether the unshipped culture in
`FrenchRenderingTests` is still unshipped.

Nothing else needs to change: the resource lookup, the fallback chain and the AOT
satellite-assembly path are all culture-agnostic already.

---

## 4. What is left

Measured, not estimated. (The roadmap previously said "~130 components"; that counted every
file rather than the ones with user-facing text.)

| | Count |
|---|---|
| `.cs` files in `BlazorDX.Components` | 142 |
| …with zero user-facing strings (headless / parameter-driven) | 57 |
| **Components to localize** | **83 — done** (~250–270 unique strings) |
| …localized | **all of them**, plus 5 more packages — 88 types hold a localizer |
| …strings externalized | 309 call sites, across 62 resource files |
| …with 1–3 strings each | 60 |
| …heavy hitters (>10 strings) | 6, holding ~40% of all text |
| Stylesheets converted | **25 of 25 — done** |
| RTL declarations remaining | 0 (104 mechanical rewrites + 22 judgment calls, applied) |

### Batch order

**Strings** — the 6 heavy hitters individually → the 4 near-identical zoomable charts as one
batch → the ~20 remaining charts sharing one `DxChartResources.resx` → 11 editorial
components → ~28 stragglers alphabetically.

Batch 1 landed 4 of the 6 heavy hitters — `DxKbd` (18), `DxImageEditor` (18),
`DxDocumentViewer` (18), `DxFileManager` (14): **68 strings**.

Batch 2 finished the other two — `DxRichTextEditor` (38) and `DxScheduler` (15): **53
strings**, plus `DxScheduler`'s date-formatting fix, which was done in the same pass because
externalizing "Previous month" while every date still rendered through `InvariantCulture`
would have been half a job.

Batch 3 took the whole chart family in one pass — 15 components, **22 strings**, all against a
single shared `DxChartResources.resx`. `DxGraph`, `DxLinearGauge` and `DxRadialGauge` turned out
to carry no user-facing text at all and were left alone. (DX-16 later gave both gauges a default
accessible name, `LinearGaugeLabel` and `RadialGaugeLabel`, for a meter rendered without one.)

Batch 4 closed the defaulted-`[Parameter]` category — 21 parameters across 18 components, plus
every other string in those same files so none was left half-localized (a half-localized
component fails the build, since DX1003 arms itself the moment a `DxStrings` field appears).

Batch 5 finished the tail — 35 components, **63 strings**. The visualization components
(`DxBoxPlot`, `DxHeatmap`, `DxHistogram`, `DxSunburst`, `DxTreemap`, `DxWordCloud`,
`DxChordDiagram`, `DxParallelCoordinates`, `DxGantt`) joined `DxChartResources` rather than
taking nine more resource files.

**The string rollout is done: 83 of 83 components, 267 call sites, 52 resource files, and zero
hardcoded user-facing literals left at a render call site.** `IsInLocalizedType` is retired, so
DX1003 applies everywhere — both ratchets are now closed.

**CSS — finished.** All 25 stylesheets carry `rtl-clean`, and
`RtlLogicalPropertyTests.Every_shipped_stylesheet_is_marked_converted` now makes the marker
**mandatory**, so a new stylesheet cannot opt out of the check by omitting it. That was the one
hole an opt-in ratchet always leaves, and closing it is what "done" means here.

Four physical usages that a rewrite would have got wrong, kept as worked examples of the
`rtl-exempt` reasoning:

- `DxSheet`'s `Side="left"/"right"` names a **physical screen edge** — flipping it would make
  `Side="right"` dock left, contradicting the parameter its caller wrote.
- Boxes pinned to **both** edges (`left: 0; right: 0`) are symmetric; converting them is churn.
- `transform` has no logical form. `DxSwitch`'s thumb travel and the reading-progress bar's
  `transform-origin` needed explicit `[dir="rtl"]` rules — the two places where CSS itself
  cannot express the flip.

**Completion criterion: met.** DX1003 fires on every file in every package, and
every stylesheet carries `rtl-clean`. Both ratchets existed to be removed, and both are gone —
the per-type scoping and the opt-in CSS marker.

### Every package, not just the styled tier

The rollout originally covered `BlazorDX.Components` only, and ADR 0016 had scoped it that way
on a false premise — "zero in `src/BlazorDX.Primitives` — primitives are unlabeled by design".
Four Tier-1 placeholder defaults live there and reach the DOM through the styled tier, so a
French app rendered "Select a date" regardless of culture.

Retiring DX1003's scoping surfaced the rest: **38 strings in five packages** that no earlier
scan had looked at — `BlazorDX.Documents` (21), `BlazorDX.Htmx` (8), `.Integrations.Reporting`
(5), `.Primitives` (4), `.Integrations.PowerBI` (2). All are localized now.

**`DxStrings` is shared source, not a shared package.** It lives at `src/Shared/DxStrings.cs`
and is `<Compile Include>`-linked into each package that renders text, so every assembly
compiles its own `internal` copy from one definition. A thirteenth published package was the
obvious alternative and was rejected: `BlazorDX.Integrations.PowerBI` deliberately references
no BlazorDX project at all, and the type is `internal`, so there is no public surface to share
— taking a dependency to reach a forty-line helper would trade that independence for nothing.
Each package adds only the `Microsoft.Extensions.Localization` reference the helper needs.

Its namespace is `BlazorDX`, not `BlazorDX.Components`, so every consuming namespace resolves
it without a `using`.

**Partial classes.** `DxWordEditor.Find.cs` and `DxSpreadsheetViewer.Editing.cs` use `S[...]`
but declare no field — the type declares it once in its main file. `LocalizedStringConsistency`
`Tests` resolves a partial's resource from `Type.cs`; without that it skipped their call sites
*and* reported the keys they use as orphaned, failing in both directions at once.

### Separate tracks, each needing a different mechanism

- **`FormModelGenerator`'s validation messages** bake English into generated C#; a
  localizer is not reachable from where they are emitted. A DataAnnotations `ErrorMessage` is
  kept as written; `ErrorMessageResourceType` is not read.
- **Tier-1 primitive English defaults** — four primitives carry user-visible English even
  though ADR 0001 says primitives are unlabeled.
- **Date and number formatting** — `DxScheduler` is **done** (batch 2); `DxDatePicker` and
  any other `InvariantCulture` formatting of user-visible values remain. This is a defect on
  its own terms, independent of translation: a French user reading "Monday, June 1" and
  "2:30 PM" is not a missing-translation problem.

  The rule established in batch 2: **culture data comes from .NET, not from a `.resx`.**
  Weekday and month names, date and time patterns, and number formats are already carried
  per-culture by the framework, so `CultureInfo.CurrentCulture.DateTimeFormat` is the source
  — adding seven `Mon`…`Sun` resource strings would duplicate data the framework owns and
  get it wrong for cultures whose abbreviations are not three letters. Two traps:

  - `SomeEnum.ToString()` and `DayOfWeek.ToString()[..3]` are **English identifiers**. They
    read as words, which is what makes them easy to render by accident.
  - `InvariantCulture` is still correct for **machine-facing** strings. `DxScheduler` keeps
    exactly one: a CSS `style` value, where the decimal separator must be `.` in every
    locale. Do not sweep those.

  Tests that assert formatted output become machine-dependent the moment a component honours
  the culture, so use `CultureScope` (`tests/BlazorDX.Components.Tests/CultureScope.cs`):
  `CultureScope.Invariant()` to pin an assertion, `CultureScope.For("fr-FR")` to prove the
  culture is actually honoured.
- **Chart RTL** — `dx-chart.css` scores zero physical properties because chart geometry is
  computed in C# render trees. Its SVG text is reviewed: under `dir="rtl"` every label sits where
  it does in LTR, since `dx-chart.css` swaps the `text-anchor` of each label placed by one edge,
  and a number (a bar's, a heatmap cell's, a gauge's readout, a tile map's tile) or a barcode's
  line of its value keeps `direction: ltr`, so "-26" never reads "26-" (`ComboChartE2ETests`).
  Whether a chart's marks mirror is still decided per chart; only `DxComboChart`'s do.
