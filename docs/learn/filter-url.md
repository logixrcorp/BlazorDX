# Filter state in the URL, bookmarks and drill-through — Concept → Code → Why

**Demo:** `/filter-url` and `/filter-url/orders` · **Source:**
[`DxFilterUrl.cs`](../../src/BlazorDX.Components/DxFilterUrl.cs),
[`DxFilterBookmarks.cs`](../../src/BlazorDX.Components/DxFilterBookmarks.cs),
[`FilterState.cs`](../../src/BlazorDX.Components/FilterState.cs)

## Concept

A Power BI report keeps its filters when you share its link, saves views as bookmarks, drills
through from a bar to a detail page that opens already filtered, and syncs a slicer across pages.
A [linked-filtering](filter-scope.md) scope's `FilterState` lived only on its page; four pieces
carry it further:

```razor
@inject FilterState filters   @* builder.Services.AddScoped<FilterState>(): one for the whole app *@

<DxFilterScope State="filters">
    <DxFilterUrl Fields="keys.Keys" />          @* the scope <-> ?filter=Region%3AEast *@
    <DxFilterBar />
    <DxSlicer Field="Region" Items="regions" />
    <DxFilterBookmarks Bookmarks="bookmarks" /> @* named snapshots *@
    <a href="@DxFilterUrl.Link("/orders", filters, "Region", "East")">East orders</a>
</DxFilterScope>
```

- **The URL.** `DxFilterUrl` writes the filters to a query parameter on every change and reads them
  on load, so a copied link or a reload shows the same view.
- **Bookmarks.** `DxFilterBookmarks` saves the current filters under a name and restores them.
- **Drill-through.** `DxFilterUrl.Link` builds a link to another page carrying the filters (and the
  value drilled through); a `DxFilterUrl` on that page reads them back.
- **Synced slicers.** A `FilterState` registered as a scoped service is one object for every page
  that injects it, so a slicer on one page and a slicer on another stay in sync. Nothing else is
  needed: `DxFilterScope`, `DxFilterBar` and `DxFilterUrl` unsubscribe when their page goes, and a
  page that subscribes to `Changed` itself must do the same.

## Code

- **The text** (`FilterState.ToQuery`, `:197`): `Product:Gizmos;Region:East,North;Amount~420–700`.
  `;` separates fields, `,` values, `:` a field from its values; a field set by `SetMatch` carries
  its label after `~`. Those characters and `%` are percent-encoded inside a name or value, so a value
  holding a comma reads back whole. `NavigationManager` escapes the whole text once more for the URL.
- **Ranges survive** (`SetRange`, `:170`): a slicer's range was a predicate no text can carry. It is
  now `SetRange(field, from, to)`, a `SetMatch` whose label is "from–to"; reading a `~` label back
  rebuilds the range from it (numbers, or ISO dates when neither bound is a number). `DxSlicer`'s
  number and date ranges call it, so their URL and bookmarks round-trip.
- **Reading is a trust boundary** (`LoadQuery`, `:210`): the text comes from whoever sent the link.
  It keeps at most 4096 characters, 32 fields and 200 values a field; it drops a name or value over
  200 characters or holding a control or bidirectional-override character (`Unescape`, `:261`), a
  field the page's `Fields` does not name, and a `~` label that is not a range. Values only ever
  reach the page as text (Blazor escapes it), never as markup. It replaces the selection and raises
  `Changed` once, and not at all when nothing differs.
- **Keeping the URL in step** (`DxFilterUrl`): on load the URL's filters replace the state's
  (`OnParametersSet`, `DxFilterUrl.cs:78`); a URL without the parameter keeps the state, so an app-level one
  carries over. After the first render (never while prerendering, `:105`) and on each change, `Write`
  (`:110`) calls `NavigateTo(..., replace: true)`, so a filter change adds no history entry. A
  navigation to the same path (a link, Back or Forward) reads the URL again (`OnLocationChanged`,
  `:128`); one to another path is left alone, because the router is about to replace the page and an
  app-level state must not be cleared by the page it is leaving. On Blazor Server the browser
  confirms each write a round trip later; the confirmation of a write that a newer one has replaced
  is ignored (`Read`, `:130`), so it cannot undo the newer change.
- **Drill-through** (`Link`, `:52`): copies the filters through their text, sets the field drilled
  through to its value, and appends them to the page's URL. The page's own state does not change.
  A page with a fragment (`#`) or its own filter parameter throws `ArgumentException`.
- **Bookmarks** (`DxFilterBookmarks`): `SaveAsync` (`DxFilterBookmarks.cs:42`) stores `ToQuery()` under the typed name (the
  same name replaces it; no name picks the first free "Bookmark n", `:46`); a bookmark's button calls
  `LoadQuery` (`:64`); × deletes it (`:69`). `Bookmarks` is any `IList<FilterBookmark>`: by default
  the component's own, or one the app keeps, and `BookmarksChanged` hands it over to persist.

## Why (accessibility + non-negotiables)

- **No focus or scroll lost (WCAG 2.4.3).** A replace to the same path keeps focus on the slicer and
  the scroll position; Blazor's focus-on-navigate runs only when the path changes.
- **Status messages (WCAG 4.1.3).** Saving, restoring and deleting a bookmark change nothing where
  focus is, so a `role="status"` line (`:156`) says which; it is always in the document. The filter
  bar's own status speaks the filters a restore applied.
- **Named and keyboard-operable.** A fieldset with the legend "Bookmarks", a labelled name box
  (`maxlength` 64), native buttons; each × is named "Delete bookmark {name}". Deleting moves focus to
  the name box, since its button is gone. Buttons are at least 28px tall (WCAG 2.5.8).
- **Localized and RTL-clean (ADR 0016).** Strings in `DxFilterBookmarks.resx` with German and
  French; it is laid out by `dx-slicer.css` (logical properties only, one rule of its own), so it adds no stylesheet.
- **Trim- and AOT-safe.** Hand-written text, `Uri` and `HttpUtility` from the base library; no
  reflection, no JSON.
- **Known ceiling.** Under a static router (per-page interactivity, as in the demo) a
  `NavigateTo` is an enhanced page load: one server GET per filter change. `history.replaceState`
  through JS interop would skip it if it ever shows.
- **Verified by** [`FilterUrlTests.cs`](../../tests/BlazorDX.Components.Tests/FilterUrlTests.cs)
  (round trip with separators inside values and ranges, every bound of the trust boundary, markup in a
  value, load, replace, a write confirmed late, same-path and other-path navigations, a range slicer from the URL, the
  drill-through link read back, bookmarks), [`FilterUrlE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/FilterUrlE2ETests.cs)
  (history length and focus across a tick, a reload, drill-through, slicers and bookmarks shared by
  two pages) and the axe gate on `/filter-url`, `/filter-url?dir=rtl` and `/filter-url/orders` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs).
