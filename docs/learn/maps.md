# Maps — Concept → Code → Why

**Demo:** `/maps` · **Source:** [`DxMap.cs`](../../src/BlazorDX.Components/DxMap.cs),
[`DxTileMap.cs`](../../src/BlazorDX.Components/DxTileMap.cs),
[`MapFrame.cs`](../../src/BlazorDX.Components/MapFrame.cs),
[`GeoJson.cs`](../../src/BlazorDX.Primitives/Geo/GeoJson.cs),
[`GeoProjection.cs`](../../src/BlazorDX.Primitives/Geo/GeoProjection.cs)

## Concept

Two geographic components for the shaded-region and point maps that Power BI, Tableau and Domo
draw:

- **`DxMap`** takes a GeoJSON FeatureCollection (Polygon, MultiPolygon and Point features),
  projects it (equirectangular, Web Mercator, Albers equal-area, or `AlbersUsa`: the United States
  with Alaska and Hawaii in framed insets), shades each region by its
  value with a five-class legend (a choropleth), and draws a bubble layer of `MapPoint`s placed by
  latitude and longitude, each bubble's area proportional to its value.
- **`DxTileMap`** needs no boundary data: the 50 US states and DC are equal tiles on a fixed grid,
  each roughly where it sits on the map, keyed by postal code. Every state is the same size, so
  Rhode Island reads as clearly as Texas.

```razor
@using BlazorDX.Primitives.Geo

<DxTileMap Values="byState" Label="Subscriptions by state" OnSelected="e => picked = e.Id" />

<DxMap GeoJson="@territoriesJson" Values="salesByTerritoryId" Points="offices"
       Projection="GeoProjectionKind.Albers" Label="Sales by territory"
       OnSelected="e => picked = e.Name" />
@code {
    Dictionary<string, double> byState = new() { ["CA"] = 594, ["TX"] = 576 };
    MapPoint[] offices = [new("Dunmore", Latitude: 35, Longitude: -90, Value: 12)];
}
```

Link `_content/BlazorDX.Components/dx-map.css` alongside `dx-theme.css`.

## Zoom and pan

Small countries and the dense states of the Northeast are hard to see and harder to hit at a
world or national scale. `Zoomable` (off by default, as the charts' `Zoomable`, so a map never
takes the page's wheel scroll unless asked) lets the user zoom and pan, up to 50 times:

```razor
<DxMap Features="countries" Values="scoreByIsoCode" Label="Score by country" Zoomable />
```

| Input | Does |
| --- | --- |
| Wheel over the map | Zooms in or out about the centre, without scrolling the page |
| Drag (when zoomed) | Pans; the content follows the pointer, and the click that ends the drag selects nothing |
| `+` / `-` (or `=` / `_`), Ctrl+Up / Ctrl+Down | Zoom in / out; Ctrl with `+`, `-` and `0` stays the browser's own zoom |
| Shift+arrows | Pan a tenth of the view; the plain arrows still move between regions |
| `0`, Ctrl+Home, **Reset zoom** | Show the whole map |
| **Zoom to …** | Fits the focused region or point, with a margin, in the map's shape; a region split at the 180th meridian (Russia, Fiji) fits its largest piece |

The buttons sit under the map in a group named "Zoom", followed by the level ("Zoom 135%") in a
polite `role="status"`. A new projection, size or set of shapes shows the whole map again; new
values keep the zoom. There is no tiled basemap: a tile provider brings its own terms.

## Loading real boundaries

BlazorDX bundles no boundary data, deliberately: boundaries are large, they change, and which
ones you need (countries, states, sales regions) is yours to decide. Any GeoJSON
FeatureCollection works. A common public-domain source is
[Natural Earth](https://www.naturalearthdata.com/), whose raster and vector data are in the public
domain. The `/maps` demo is a worked example: its world and US states maps draw Natural Earth's
1:110m countries and states.

1. Download the layer you need yourself, as GeoJSON, at a small scale — for example
   `ne_110m_admin_0_countries.geojson` (countries) or `ne_110m_admin_1_states_provinces.geojson`
   (US states). Trim it before shipping: the demo's copies,
   [`countries-110m.json`](../../samples/BlazorDX.Demo/BlazorDX.Demo.Client/wwwroot/geo/countries-110m.json)
   and [`us-states-110m.json`](../../samples/BlazorDX.Demo/BlazorDX.Demo.Client/wwwroot/geo/us-states-110m.json),
   keep only an `id` (ISO code or postal code) and a `name` and round coordinates to 2 decimals,
   which takes the two files from about 1 MB to about 210 KB; their
   [README](../../samples/BlazorDX.Demo/BlazorDX.Demo.Client/wwwroot/geo/README.md) gives the
   sources' sha256 and the rules. Simplify a larger scale with a tool such as mapshaper.
2. Put it in your app's `wwwroot` and serve it as a static file (the demo's are in the
   WebAssembly client's `wwwroot/geo`).
3. Fetch and parse it **once**, and pass the parsed features. The demo fetches on the server: its
   static `/maps` page,
   [`Maps.razor`](../../samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/Maps.razor), fetches
   the files with an absolute URI built from `NavigationManager.BaseUri` (the server's
   `HttpClient` has no base address) and passes their text as parameters to the interactive maps,
   [`MapsDemo.razor`](../../samples/BlazorDX.Demo/BlazorDX.Demo.Client/Pages/MapsDemo.razor),
   which parse it. Blazor writes a WebAssembly component's parameters into the HTML, so the browser
   draws the maps at once and never fetches the files or shows a loading state, whether it
   arrives by a page load, a link or Back. A `[PersistentState]` property on an interactive page
   covers only some of those: arriving by enhanced navigation from another WebAssembly page,
   .NET 10.0 hands the new component none of the prerender's state, so it fetches. Either way the
   text is in the HTML too (base64), so it suits files of a few hundred KB:

   ```razor
   @* Maps.razor: no render mode, so it renders on the server only *@
   <MapsDemo @rendermode="InteractiveWebAssembly" CountriesJson="@countriesJson" />

   @code {
       private string? countriesJson;

       protected override async Task OnInitializedAsync() =>
           countriesJson = await Http.GetStringAsync(new Uri(new Uri(Nav.BaseUri), "geo/countries-110m.json"));
   }
   ```

   ```csharp
   // MapsDemo.razor: interactive; the text arrives with the component. Not OnInitialized: the
   // prerender first renders it with null, before the page's fetch is done.
   [Parameter] public string? CountriesJson { get; set; }

   protected override void OnParametersSet() =>
       countries = CountriesJson is null ? null : [.. GeoJsonReader.Read(CountriesJson).OrderBy(f => f.Name, StringComparer.InvariantCulture)];
   ```

   The keys step through regions in the order you pass them, so sort them by name, as the demo
   does, for an alphabetical order.

   ```razor
   <DxMap Features="countries" Values="scoreByIsoCode" Projection="GeoProjectionKind.Equirectangular" />
   ```

**Keys.** A feature's `Id` is its GeoJSON `id`, else its `name` property (matched in any case,
so Natural Earth's `NAME` works), else its position. Natural Earth features carry no `id`, so key
`Values` by country name, or rewrite the ids from a property you prefer (`ISO_A3`) before passing
`Features`. Natural Earth also carries localized names (`NAME_DE`, `NAME_FR`, ...); copy one into
`name` if you want the regions named in the user's language.

**Untrusted files.** `GeoJsonReader.Read` throws `JsonException` on text that is not a
FeatureCollection and skips malformed positions and unsupported geometry types (LineString,
GeometryCollection). Parse a user-supplied file yourself inside a `try` rather than passing the
text to `DxMap.GeoJson`, which throws on render.

**The antimeridian.** No wrapping is done: a feature crossing ±180° fits to its full longitude
span and draws stretched. Natural Earth already splits Russia, Fiji and Antarctica at the 180th
meridian, so they draw whole on the demo's world map in both equirectangular and Web Mercator
(which clamps the poles to ±85.0511°). Split or shift other such data first, or crop to your area
of interest.

## Code

- **Tier split (ADR 0001).** GeoJSON reading and the projection math are headless and in
  `BlazorDX.Primitives.Geo`: `GeoJsonReader` deserializes through a source-generated
  `JsonSerializerContext` (ADR 0002: no reflection, trim/AOT-safe) and walks the coordinate arrays
  as `JsonElement`s, since their nesting depends on the geometry type. `GeoProjection` fits every
  position into the SVG box with one uniform scale, north up.
- **Albers** puts its standard parallels at 1/6 and 5/6 of the data's latitude span and its
  central meridian in the middle, so the same component suits any region. Data symmetric about
  the equator would make the cone a cylinder (n = 0); a floor on n keeps it the equal-area
  cylindrical limit instead of dividing by zero.
- **AlbersUsa** is a composite with fixed, standard parameters: the lower 48 in Albers (standard
  parallels 29.5° and 45.5° N, central meridian 96° W), Alaska in its own Albers (55° and 65° N,
  154° W) at 0.35 scale and Hawaii in its own (8° and 18° N, 157° W) at full scale, each moved
  into an inset at the lower left, under California and Arizona. Drawn where they are, Alaska and
  Hawaii left the lower 48 about half the map's width; the composite gives them most of it. Each
  position picks its part by latitude and longitude (Alaska: north of 50° N and west of 129° W,
  or east of 170° E for the far Aleutians; Hawaii: 15° to 25° N, 165° to 150° W), so a
  `MapPoint` in Anchorage lands in Alaska's inset too. `GeoProjection.Insets` gives a frame
  around each inset that holds a position, a little larger than what it holds, and `DxMap` draws
  them as thin `aria-hidden` rectangles under the shapes; data with nothing in Alaska or Hawaii
  gets no empty frames. It is for US data: anything outside the three parts (Canada's Yukon would
  fall in Alaska's box) draws in the lower 48's projection.
- **Projected once per shape.** A world map has over 10,000 positions, so `DxMap` projects them
  again only when a feature, the points, the projection or the size changes; a parent's re-render
  or new `Values` only reshade. Features compare one by one (by id, name, rings list and point), so give a
  changed shape a new `GeoFeature`.
- **Holes and islands.** Every ring of every polygon becomes one subpath of a single `<path>`
  with `fill-rule="evenodd"`, so a lake stays a hole and an island belongs to its region.
- **Shared frame.** `MapFrame` (internal) gives both components the same keyboard model, status
  line, legend and data table; each component only draws its shapes.

## Why (accessibility + non-negotiables)

- **One tab stop, virtual focus (ADR 0012).** The SVG is a `role="application"` with
  `aria-activedescendant`, as the charts are: arrow keys, Home and End move through the regions,
  then the points, and open the active mark's tooltip; Ctrl+H shows or hides it, and Escape closes
  it and leaves the marks. Enter, Space or a click raises `OnSelected`; Ctrl+Enter, Ctrl+Space or
  Ctrl+click (Cmd+click on a Mac) set `MultiSelect`. The SVG's `data-dx-nav-keys` names the keys it uses, so the library's
  listener (`BlazorDX.Components.lib.module.js`) cancels exactly those keys and never Tab, so focus can always leave the map (WCAG 2.1.2). The focused shape gets a thick outline in the text colour, redrawn on top of
  its neighbours with a `<use>`; a region's ring stays under the bubbles.
- **Highlight and selection (DX-19).** `Highlight` and `Selected` take region, point or postal-code
  ids, as the charts take keys ([cross-highlighting.md](cross-highlighting.md)): the marks a
  highlight leaves out fade and the held or selected ones are outlined in the text colour (rules in
  `dx-map.css`). With `OnSelected` a mark is a button, with `aria-pressed` once `Selected` is passed; without
  it, an image in the map's one tab stop, which may not carry it. Either way a polite status names the selection and the
  highlight by their names ("Selected: Texas").
- **Typeahead.** With 177 countries, stepping is slow, so a letter moves to the next region or
  point whose name starts with it (in any case), and pressing it again cycles through them; a key
  with Ctrl, Alt or Meta is left to the browser, and the listener never cancels a letter.
- **The tile map moves on its grid.** `DxTileMap`'s arrow keys go to the nearest tile on that
  side, a step across counting double, so Down from Vermont is Rhode Island below it, not New
  Hampshire beside it in row order; with no tile on that side the focus stays. Home and End still
  go to the first and last tile in row order. The grid is not mirrored under `dir="rtl"`, so
  neither are the arrows: Left always goes west.
- **Every value is text (WCAG 1.4.1).** Each region's name and value are its accessible name and
  its tooltip; the focused one is shown under the map in a polite `role="status"` line; a
  `<details>` data table lists every region and point. Tiles print their code and value. "No data"
  is a dashed border as well as a neutral fill.
- **Borders and contrast.** Region borders use the muted text colour, which holds 3:1 against the
  surface; tile text sits on a halo of the surface colour, so it keeps its contrast on every
  class, in light and dark themes. The five classes mix the accent into the surface, so a theme
  recolours the scale.
- **RTL.** The SVG is not mirrored under `dir="rtl"`: east stays to the right. The legend and the
  table use logical properties and flip.
- **Small targets.** Bubbles have a 5-unit minimum radius and some regions are tiny. The keyboard
  path and the data table are the alternative, and WCAG 2.5.8 exempts a presentation that is
  essential, as geography is.
- **Verified by** [`DxMapTests.cs`](../../tests/BlazorDX.Components.Tests/DxMapTests.cs)
  (reading, projections, AlbersUsa's insets, classes, bubbles, keyboard, typeahead, the tile map's
  grid moves, selection, table, tile layout, German and French names, projecting once per shape),
  the axe gate on `/maps` and `/maps?dir=rtl` in
  [`AccessibilityE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/AccessibilityE2ETests.cs), and
  [`MapsE2ETests.cs`](../../tests/BlazorDX.E2E.Tests/MapsE2ETests.cs) (the Natural Earth maps: 177
  countries and 51 states drawn, Russia and Fiji whole and every position inside the map in both
  world projections, alphabetical keys and typeahead, the data table, no fetch and no blink on a
  page load or on a link or Back from a WebAssembly page, and Alaska and Hawaii inside their
  frames).
- **Zoom (DX-23).** `MapFrame` keeps the view in the charts' `ChartRectZoomPrimitive`, over the
  viewBox, so the map stays one SVG and the projection is never redone. Every zoom keeps the map's
  shape (a fitted region's short side grows to it), so one pixel scale serves both axes of a drag;
  the width is measured once per press through `IChartZoomInterop`, as a chart's drag-pan does.
  Lines keep their width on screen (`vector-effect: non-scaling-stroke`, through a custom property
  so the focus ring's `<use>` copy inherits it) and bubbles their size. The keyboard never leaves the
  focused mark wholly outside a zoomed view: a move to one out of it centres it, at the same zoom
  (WCAG 2.4.11). The buttons are at least 24 by 24 pixels, never disappear or disable under focus,
  and the level is text as well as announced. A zoomed map takes touch drags as pans
  (`touch-action: none`); at full view it leaves them to the page. `DxTileMap` does not zoom: its
  tiles are all one size already. Verified by
  [`DxMapZoomTests.cs`](../../tests/BlazorDX.Components.Tests/DxMapZoomTests.cs) and, in a
  browser, `MapsE2ETests`' wheel, drag and ring fact.
