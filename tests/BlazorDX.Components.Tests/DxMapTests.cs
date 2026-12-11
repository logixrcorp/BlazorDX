using System.Text.Json;
using AngleSharp.Dom;
using BlazorDX.Primitives.Geo;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DX-11: GeoJSON reading, the three projections, <see cref="DxMap"/> (choropleth, bubbles,
/// keyboard, selection, data table) and <see cref="DxTileMap"/> (layout, localized state names).
/// </summary>
public sealed class DxMapTests : AsyncBunitContext
{
    // Two squares (one with a hole, one a MultiPolygon with an island), a point, and a line string
    // the reader must skip.
    private const string Territories = """
        {
          "type": "FeatureCollection",
          "features": [
            { "type": "Feature", "id": "north", "properties": { "name": "North" },
              "geometry": { "type": "Polygon", "coordinates": [
                [[-100, 45], [-90, 45], [-90, 40], [-100, 40], [-100, 45]],
                [[-96, 43], [-94, 43], [-94, 42], [-96, 42], [-96, 43]] ] } },
            { "type": "Feature", "id": 7, "properties": { "NAME": "South" },
              "geometry": { "type": "MultiPolygon", "coordinates": [
                [[[-100, 40], [-90, 40], [-90, 35], [-100, 35], [-100, 40]]],
                [[[-88, 34], [-87, 34], [-87, 33], [-88, 34]]] ] } },
            { "type": "Feature", "properties": { "name": "Depot" },
              "geometry": { "type": "Point", "coordinates": [-95, 38] } },
            { "type": "Feature", "properties": { "name": "Road" },
              "geometry": { "type": "LineString", "coordinates": [[-100, 40], [-90, 40]] } }
          ]
        }
        """;

    private static readonly Dictionary<string, double> Sales = new() { ["north"] = 100, ["7"] = 500 };

    [Fact]
    public void Reader_keeps_polygons_multipolygons_and_points_with_their_ids_and_names()
    {
        IReadOnlyList<GeoFeature> features = GeoJsonReader.Read(Territories);

        Assert.Equal(new[] { "north", "7", "Depot" }, features.Select(f => f.Id));
        Assert.Equal(new[] { "North", "South", "Depot" }, features.Select(f => f.Name));
        Assert.Equal(2, features[0].Rings.Count);      // outer ring + hole
        Assert.Equal(2, features[1].Rings.Count);      // mainland + island
        Assert.Equal(new GeoPosition(-95, 38), features[2].Point);
    }

    [Fact]
    public void Reader_skips_malformed_positions_and_rejects_text_that_is_not_a_collection()
    {
        IReadOnlyList<GeoFeature> features = GeoJsonReader.Read("""
            { "features": [ { "geometry": { "type": "Polygon", "coordinates": [[[0, 0], ["x", 1], [1, 1]]] } },
                            { "geometry": { "type": "Point", "coordinates": [1e999, 0] } } ] }
            """);

        Assert.Empty(features);   // a two-position ring and an overflowing longitude are both dropped
        Assert.ThrowsAny<JsonException>(() => GeoJsonReader.Read("""{ "features": 3 }"""));
        Assert.ThrowsAny<JsonException>(() => GeoJsonReader.Read("not json"));

        // Valid JSON that is not a FeatureCollection must not read as an empty map.
        Assert.ThrowsAny<JsonException>(() => GeoJsonReader.Read("null"));
        Assert.ThrowsAny<JsonException>(() => GeoJsonReader.Read("""{ "type": "FeatureCollection" }"""));
        Assert.ThrowsAny<JsonException>(() => GeoJsonReader.Read("""{ "type": "Feature", "geometry": { "type": "Point", "coordinates": [1, 2] } }"""));
        Assert.ThrowsAny<JsonException>(() => GeoJsonReader.Read("""{ "type": "Feature", "features": [] }"""));
    }

    [Theory]
    [InlineData(GeoProjectionKind.Equirectangular)]
    [InlineData(GeoProjectionKind.WebMercator)]
    [InlineData(GeoProjectionKind.Albers)]
    public void Every_projection_fits_the_box_with_north_up_and_east_right(GeoProjectionKind kind)
    {
        GeoPosition nw = new(-125, 49), se = new(-67, 25);
        GeoProjection projection = new(kind, [nw, se, new(-125, 25), new(-67, 49)], 600, 400, padding: 10);

        (double x1, double y1) = projection.Project(nw);
        (double x2, double y2) = projection.Project(se);

        Assert.True(x1 < x2 && y1 < y2, $"{kind}: NW ({x1}, {y1}) should be up-left of SE ({x2}, {y2})");
        Assert.All(new[] { x1, x2 }, x => Assert.InRange(x, 9.9, 590.1));
        Assert.All(new[] { y1, y2 }, y => Assert.InRange(y, 9.9, 390.1));
    }

    [Fact]
    public void Mercator_clamps_the_poles_and_Albers_survives_parallels_symmetric_about_the_equator()
    {
        GeoProjection mercator = new(GeoProjectionKind.WebMercator, [new(0, -90), new(10, 90)], 100, 100);
        (double _, double poleY) = mercator.Project(new GeoPosition(5, 90));
        Assert.True(double.IsFinite(poleY));

        GeoProjection albers = new(GeoProjectionKind.Albers, [new(0, -30), new(20, 30)], 100, 100);
        (double ax, double ay) = albers.Project(new GeoPosition(10, 0));
        Assert.InRange(ax, 40, 60);
        Assert.InRange(ay, 40, 60);
    }

    // The lower 48's corners, then Alaska (its west and north edges, the panhandle and Attu, the far
    // Aleutians east of 180°) and Hawaii (Niihau and the Big Island).
    private static readonly GeoPosition[] Lower48 = [new(-124.7, 48.4), new(-67, 44.8), new(-97.4, 25.9), new(-80.4, 25.2)];
    private static readonly GeoPosition[] Alaska = [new(-168, 65.6), new(-156.8, 71.3), new(-130, 55.5), new(173.2, 52.9)];
    private static readonly GeoPosition[] Hawaii = [new(-160.2, 21.9), new(-154.8, 19.5)];

    [Fact]
    public void AlbersUsa_draws_Alaska_and_Hawaii_in_framed_insets_at_the_lower_start_corner()
    {
        GeoProjection usa = new(GeoProjectionKind.AlbersUsa, [.. Lower48, .. Alaska, .. Hawaii], 720, 420);
        GeoProjection plain = new(GeoProjectionKind.Albers, [.. Lower48, .. Alaska, .. Hawaii], 720, 420);
        double Width(GeoProjection p) => Lower48.Max(g => p.Project(g).X) - Lower48.Min(g => p.Project(g).X);
        static bool Inside((double X, double Y) at, (double X, double Y, double Width, double Height) f) =>
            at.X > f.X && at.X < f.X + f.Width && at.Y > f.Y && at.Y < f.Y + f.Height;

        Assert.True(Width(usa) > 0.8 * 720, $"the lower 48 span {Width(usa)} of 720");
        Assert.True(Width(plain) < 0.6 * 720, $"without insets {Width(plain)}");   // what the insets fix

        Assert.Equal(2, usa.Insets.Count);
        Assert.All(Alaska, g => Assert.True(Inside(usa.Project(g), usa.Insets[0]), $"{g} outside Alaska's inset"));
        Assert.All(Hawaii, g => Assert.True(Inside(usa.Project(g), usa.Insets[1]), $"{g} outside Hawaii's inset"));
        Assert.All(usa.Insets, f => Assert.True(f.X < 360 && f.Y > 210 && f.X + f.Width < usa.Insets[1].X + usa.Insets[1].Width + 1, $"{f} is not lower left"));
        Assert.True(usa.Insets[0].X + usa.Insets[0].Width < usa.Insets[1].X, "the insets overlap");
        Assert.All(Lower48, g => Assert.DoesNotContain(usa.Insets, f => Inside(usa.Project(g), f)));

        // No inset holds a position (nothing at all, too): no frame. Every other projection: none.
        Assert.Empty(new GeoProjection(GeoProjectionKind.AlbersUsa, Lower48, 720, 420).Insets);
        Assert.Empty(new GeoProjection(GeoProjectionKind.AlbersUsa, [], 720, 420).Insets);
        Assert.Single(new GeoProjection(GeoProjectionKind.AlbersUsa, [.. Lower48, .. Hawaii], 720, 420).Insets);
        Assert.Empty(plain.Insets);
    }

    [Fact]
    public void A_map_in_AlbersUsa_frames_its_insets_under_the_shapes_and_puts_an_Alaskan_point_in_one()
    {
        GeoFeature[] states =
        [
            new("AK", "Alaska", [Alaska]),
            new("HI", "Hawaii", [Hawaii.Append(new(-157, 20)).ToArray()]),
            new("L48", "Lower 48", [Lower48]),
        ];
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.Features, states)
            .Add(c => c.Points, [new MapPoint("Anchorage", 61.2, -149.9, 1)])
            .Add(c => c.Projection, GeoProjectionKind.AlbersUsa));

        IReadOnlyList<IElement> frames = map.FindAll("rect.dx-map-inset");
        Assert.Equal(2, frames.Count);
        Assert.All(frames, f => Assert.Equal("true", f.GetAttribute("aria-hidden")));
        Assert.Equal(new[] { "rect", "rect", "path", "path", "path", "circle" }, map.Find("svg").Children.Select(e => e.LocalName));

        double N(IElement e, string name) => double.Parse(e.GetAttribute(name)!, System.Globalization.CultureInfo.InvariantCulture);
        IElement dot = map.Find("circle");
        Assert.InRange(N(dot, "cx"), N(frames[0], "x"), N(frames[0], "x") + N(frames[0], "width"));
        Assert.InRange(N(dot, "cy"), N(frames[0], "y"), N(frames[0], "y") + N(frames[0], "height"));

        map.Render(p => p.Add(c => c.Projection, GeoProjectionKind.Albers));
        Assert.Empty(map.FindAll("rect.dx-map-inset"));
    }

    [Fact]
    public void A_lone_point_and_points_on_one_parallel_are_centred_in_the_box()
    {
        IRenderedComponent<DxMap> one = Render<DxMap>(p => p.Add(c => c.Points, [new MapPoint("Only", 41, -96, 5)]));
        IElement only = one.Find("circle");
        Assert.Equal(("320", "200"), (only.GetAttribute("cx"), only.GetAttribute("cy")));   // the default 640 x 400, halved

        IRenderedComponent<DxMap> row = Render<DxMap>(p => p.Add(c => c.Points, [new MapPoint("W", 41, -100, 1), new MapPoint("E", 41, -90, 1)]));
        Assert.All(row.FindAll("circle"), c => Assert.Equal("200", c.GetAttribute("cy")));
    }

    [Fact]
    public void A_map_keeps_room_at_its_edges_only_for_the_focus_outline_and_the_bubbles_it_has()
    {
        GeoFeature tall = new("tall", "Tall", [[new(-91, 30), new(-90, 30), new(-90, 50), new(-91, 50)]]);
        GeoFeature depot = new("depot", "Depot", [], new GeoPosition(-90, 50));
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p.Add(c => c.Features, [tall]));
        (double, double) Ends()   // the shape's top and bottom in the 400-high map
        {
            double[] y = [.. map.Find("path").GetAttribute("d")!.Split(['M', 'L', 'Z'], StringSplitOptions.RemoveEmptyEntries)
                .Select(at => double.Parse(at.Split(',')[1], System.Globalization.CultureInfo.InvariantCulture))];
            return (y.Min(), y.Max());
        }

        Assert.Equal((3, 397), Ends());

        map.Render(p => p.Add(c => c.Features, [tall, depot]));   // a bubble without a value is 5 in radius
        Assert.Equal((8, 392), Ends());

        map.Render(p => p.Add(c => c.Values, new Dictionary<string, double> { ["depot"] = 9 }));   // now 24
        Assert.Equal((27, 373), Ends());

        map.Render(p => p.Add(c => c.Values, new Dictionary<string, double> { ["depot"] = 0 }));
        Assert.Equal((27, 373), Ends());   // kept: a value that comes and goes never moves the map
    }

    [Fact]
    public void Regions_are_shaded_by_value_class_and_named_with_their_value()
    {
        using CultureScope _ = CultureScope.Invariant();
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.GeoJson, Territories)
            .Add(c => c.Values, Sales));

        IReadOnlyList<IElement> regions = map.FindAll("path.dx-map-region");
        Assert.Equal(2, regions.Count);
        Assert.Contains("dx-map-c0", regions[0].ClassList);   // the lowest value
        Assert.Contains("dx-map-c4", regions[1].ClassList);   // the highest
        Assert.Equal("evenodd", regions[0].GetAttribute("fill-rule"));
        Assert.Equal(2, regions[0].GetAttribute("d")!.Count(ch => ch == 'Z'));   // the hole is its own subpath
        Assert.Equal("South: 500", regions[1].GetAttribute("aria-label"));
        Assert.Equal("South: 500", regions[1].QuerySelector("title")!.TextContent);
        Assert.Equal("application", map.Find("svg").GetAttribute("role"));
        Assert.Equal("Map with 2 regions and 1 points", map.Find("svg").GetAttribute("aria-label"));
        Assert.Equal(5, map.FindAll(".dx-map-legend li").Count);
        Assert.Equal("100 – 180", map.FindAll(".dx-map-legend li")[0].TextContent);
    }

    [Fact]
    public void A_region_without_a_value_says_no_data_in_text_and_in_the_legend()
    {
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.GeoJson, Territories)
            .Add(c => c.Values, new Dictionary<string, double> { ["north"] = 1 }));

        IElement south = map.FindAll("path.dx-map-region")[1];
        Assert.Contains("dx-map-none", south.ClassList);
        Assert.Equal("South: No data", south.GetAttribute("aria-label"));
        Assert.Equal("No data", map.FindAll(".dx-map-legend li").Last().TextContent);
    }

    [Fact]
    public void New_values_reshade_without_projecting_again_but_new_shapes_points_or_projection_redraw()
    {
        using CultureScope _ = CultureScope.Invariant();
        CountingRing ring = new(new(-100, 45), new(-90, 45), new(-90, 40), new(-100, 45));
        GeoFeature[] features = [new("a", "A", [ring])];
        MapPoint[] points = [new("Office", 42, -95, 1)];
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.Features, features)
            .Add(c => c.Points, points)
            .Add(c => c.Values, new Dictionary<string, double> { ["a"] = 1 }));
        int reads = ring.Reads;
        string d = map.Find("path").GetAttribute("d")!;
        string cy = map.Find("circle").GetAttribute("cy")!;

        map.Render(p => p.Add(c => c.Values, new Dictionary<string, double> { ["a"] = 2 }));

        Assert.Equal(reads, ring.Reads);   // not projected again
        Assert.Equal(d, map.Find("path").GetAttribute("d"));
        Assert.Equal("A: 2", map.Find("path").GetAttribute("aria-label"));

        points[0] = new("Office", 41, -95, 1);   // changed in place: still redrawn
        map.Render(p => p.Add(c => c.Points, points));
        Assert.NotEqual(cy, map.Find("circle").GetAttribute("cy"));

        reads = ring.Reads;
        map.Render(p => p.Add(c => c.Projection, GeoProjectionKind.WebMercator));
        Assert.True(ring.Reads > reads);

        d = map.Find("path").GetAttribute("d")!;
        features[0] = new("a", "A", [[new(-100, 45), new(-95, 45), new(-95, 40), new(-100, 45)]]);   // in place again
        map.Render(p => p.Add(c => c.Features, features));
        Assert.NotEqual(d, map.Find("path").GetAttribute("d"));
    }

    // A ring that counts how often the map reads it, to tell a projection from a cached one.
    private sealed class CountingRing(params GeoPosition[] positions) : IReadOnlyList<GeoPosition>
    {
        public int Reads { get; private set; }

        public int Count => positions.Length;

        public GeoPosition this[int index]
        {
            get
            {
                Reads++;
                return positions[index];
            }
        }

        public IEnumerator<GeoPosition> GetEnumerator()
        {
            Reads++;
            return ((IEnumerable<GeoPosition>)positions).GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void Bubble_area_is_proportional_to_value_and_GeoJSON_points_join_the_layer()
    {
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.GeoJson, Territories)
            .Add(c => c.Points, [new MapPoint("Big", 41, -97, 400), new MapPoint("Small", 37, -93, 100)]));

        IReadOnlyList<IElement> dots = map.FindAll("circle.dx-map-point");
        Assert.Equal(3, dots.Count);   // the GeoJSON Depot, then the two MapPoints
        double big = double.Parse(dots[1].GetAttribute("r")!, System.Globalization.CultureInfo.InvariantCulture);
        double small = double.Parse(dots[2].GetAttribute("r")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(2, big / small, precision: 1);   // 4x the value, 2x the radius
        Assert.Equal("Depot: No data", dots[0].GetAttribute("aria-label"));
    }

    [Fact]
    public void Arrow_keys_move_focus_and_the_status_line_names_it_then_Enter_selects()
    {
        using CultureScope _ = CultureScope.Invariant();
        MapSelectionEventArgs? selected = null;
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.GeoJson, Territories)
            .Add(c => c.Values, Sales)
            .Add(c => c.OnSelected, e => selected = e));

        Assert.Equal(string.Empty, map.Find(".dx-map-status").TextContent);
        map.Find("svg").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        map.Find("svg").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        string active = map.Find("svg").GetAttribute("aria-activedescendant")!;
        Assert.Equal(active, map.FindAll("path.dx-map-region")[1].Id);
        Assert.Contains("dx-map-active", map.FindAll("path.dx-map-region")[1].ClassList);
        Assert.Equal("#" + active, map.Find("use.dx-map-ring").GetAttribute("href"));
        Assert.Equal("South: 500", map.Find("[role=status]").TextContent);
        Assert.Null(selected);

        map.Find("svg").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(new MapSelectionEventArgs("7", "South", 500), selected);
    }

    [Fact]
    public void A_letter_moves_to_the_next_mark_whose_name_starts_with_it_and_cycles()
    {
        GeoFeature Square(string name, double west) => new(name, name, [[new(west, 40), new(west + 1, 40), new(west + 1, 41), new(west, 40)]]);
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.Features, [Square("Nevada", -120), Square("Ohio", -83), Square("New York", -75)]));
        string Status() => map.Find(".dx-map-status").TextContent;
        void Press(string key, bool ctrl = false) => map.Find("svg").KeyDown(new KeyboardEventArgs { Key = key, CtrlKey = ctrl });

        Press("n");
        Assert.StartsWith("Nevada:", Status(), StringComparison.Ordinal);
        Assert.Equal(Status(), map.Find(".dx-chart-tip").TextContent);   // its tooltip shows, as at an arrow key
        Press("n");
        Assert.StartsWith("New York:", Status(), StringComparison.Ordinal);
        Press("N");   // any case, and round to the first again
        Assert.StartsWith("Nevada:", Status(), StringComparison.Ordinal);
        Press("o");
        Assert.StartsWith("Ohio:", Status(), StringComparison.Ordinal);

        Press("n", ctrl: true);   // a shortcut, not a letter
        Press("x");               // no name starts with it
        Press(" ");               // Space selects, never jumps
        Assert.StartsWith("Ohio:", Status(), StringComparison.Ordinal);

        Press("ArrowLeft");       // the arrows still step through the list
        Assert.StartsWith("Nevada:", Status(), StringComparison.Ordinal);
    }

    [Fact]
    public void Space_selects_the_focused_mark_and_its_page_scroll_is_cancelled()
    {
        MapSelectionEventArgs? selected = null;
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.GeoJson, Territories)
            .Add(c => c.Values, Sales)
            .Add(c => c.OnSelected, e => selected = e));

        map.Find("svg").KeyDown(new KeyboardEventArgs { Key = "Home" });
        map.Find("svg").KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.Equal(new MapSelectionEventArgs("north", "North", 100), selected);
        AssertNavKeys(map.Find("svg"), map.Markup);
    }

    [Fact]
    public void Tile_map_marks_its_nav_keys_instead_of_trapping_Tab()
    {
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>();

        AssertNavKeys(map.Find("svg"), map.Markup);
    }

    // Space, arrows, Home and End move or select a mark and would scroll the page; data-dx-nav-keys
    // has the library's one listener cancel those, while a blanket keydown preventDefault would trap Tab.
    private static void AssertNavKeys(IElement svg, string markup)
    {
        Assert.Equal("0", svg.GetAttribute("tabindex"));
        Assert.True(svg.HasAttribute("data-dx-nav-keys"));
        Assert.DoesNotContain("onkeydown:preventDefault", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_focused_region_is_ringed_under_the_bubbles_and_a_focused_bubble_over_them()
    {
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.GeoJson, Territories)
            .Add(c => c.Points, [new MapPoint("Office", 41, -97, 3)]));
        string[] Layers() => [.. map.Find("svg").Children.Select(e => e.LocalName)];

        map.Find("svg").KeyDown(new KeyboardEventArgs { Key = "Home" });   // North, a region
        Assert.Equal(new[] { "path", "path", "use", "circle", "circle" }, Layers());

        map.Find("svg").KeyDown(new KeyboardEventArgs { Key = "End" });    // Office, a bubble
        Assert.Equal(new[] { "path", "path", "circle", "circle", "use" }, Layers());
    }

    [Fact]
    public void Clicking_a_point_selects_it_and_the_data_table_lists_regions_and_points()
    {
        MapSelectionEventArgs? selected = null;
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.GeoJson, Territories)
            .Add(c => c.Points, [new MapPoint("Office", 41, -97, 3)])
            .Add(c => c.OnSelected, e => selected = e));

        map.FindAll("circle.dx-map-point")[1].Click();

        Assert.Equal(new MapSelectionEventArgs("Office", "Office", 3), selected);
        IReadOnlyList<IElement> tables = map.FindAll("details.dx-map-data table");
        Assert.Equal(new[] { "Regions", "Points" }, tables.Select(t => t.QuerySelector("caption")!.TextContent));
        Assert.Equal(new[] { "North", "South" }, tables[0].QuerySelectorAll("tbody th").Select(th => th.TextContent));
        Assert.Equal(new[] { "Depot", "Office" }, tables[1].QuerySelectorAll("tbody th").Select(th => th.TextContent));
    }

    [Fact]
    public void Tile_map_places_all_50_states_and_DC_on_distinct_tiles()
    {
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>(p => p
            .Add(c => c.Values, new Dictionary<string, double> { ["CA"] = 10, ["TX"] = 20 }));

        IReadOnlyList<IElement> tiles = map.FindAll("g.dx-map-tile");
        Assert.Equal(51, tiles.Count);
        Assert.Equal(51, map.FindAll("g.dx-map-tile > rect").Select(t => (t.GetAttribute("x"), t.GetAttribute("y"))).Distinct().Count());
        Assert.Equal(51, map.FindAll("text.dx-map-tile-code").Select(t => t.TextContent).Distinct().Count());
        Assert.Equal(2, map.FindAll("text.dx-map-tile-value").Count);   // values only where there is one
        Assert.Equal(49, map.FindAll("g.dx-map-none").Count);
        Assert.Contains(tiles, t => t.GetAttribute("aria-label") == "California CA: 10");   // named by the code it shows too (WCAG 2.5.3)
    }

    // WCAG 2.5.3 (Label in Name): a tile that is a button holds the text it shows ("AK 630") in its name, as axe's
    // label-content-name-mismatch reads both (no punctuation, one space, any case), with FieldNames set too.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_tile_is_named_by_the_text_it_shows(bool named)
    {
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>(p => p
            .Add(c => c.Values, new Dictionary<string, double> { ["AK"] = 630, ["TX"] = 3 })
            .Add(c => c.OnSelected, _ => { })
            .Add(c => c.FieldNames, named ? new Dictionary<ChartField, string> { [ChartField.Category] = "State", [ChartField.Y] = "Subscriptions" } : null));
        static string Read(string text) =>
            string.Join(' ', new string([.. text.Where(c => !char.IsPunctuation(c))]).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

        IReadOnlyList<IElement> tiles = map.FindAll("g.dx-map-tile[role=button]");
        Assert.Equal(51, tiles.Count);
        Assert.All(tiles, t => Assert.Contains(
            Read(string.Concat(t.ChildNodes.Where(n => n is not IElement { LocalName: "title" }).Select(n => n.TextContent))),
            Read(t.GetAttribute("aria-label")!), StringComparison.Ordinal));
        Assert.Equal(named ? "AK 630, State: Alaska, Subscriptions: 630" : "Alaska AK: 630", tiles[0].GetAttribute("aria-label"));
    }

    [Fact]
    public void Tile_map_shows_the_outer_tiles_whole_border_and_focus_outline()
    {
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>();
        double[] view = [.. map.Find("svg").GetAttribute("viewBox")!.Split(' ').Select(double.Parse)];

        Assert.All(map.FindAll("g.dx-map-tile > rect"), tile =>
        {
            double N(string name) => double.Parse(tile.GetAttribute(name)!, System.Globalization.CultureInfo.InvariantCulture);
            const double Outside = 1.5;   // half the 3 px focus outline; the border's half is less
            Assert.InRange(N("x"), view[0] + Outside, view[0] + view[2] - N("width") - Outside);
            Assert.InRange(N("y"), view[1] + Outside, view[1] + view[3] - N("height") - Outside);
        });
    }

    [Fact]
    public void Tile_map_arrows_move_to_the_nearest_tile_on_that_side_of_the_grid()
    {
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>();
        string Status() => map.Find(".dx-map-status").TextContent.Split(':')[0][..^3];   // "Alaska AK: No data": Alaska
        string Press(string key)
        {
            map.Find("svg").KeyDown(new KeyboardEventArgs { Key = key });
            return Status();
        }

        Assert.Equal("Alaska", Press("ArrowRight"));        // the first arrow enters on the first tile
        Assert.Equal("Alaska", Press("ArrowLeft"));         // nothing to the west: stay
        Assert.Equal("Washington", Press("ArrowDown"));
        Assert.Equal("Virginia", Press("v"));               // a letter: the next state by name, in row order
        Assert.Equal("Vermont", Press("v"));                // and round again
        Assert.Equal("Rhode Island", Press("ArrowDown"));   // straight down, not on to New Hampshire
        Assert.Equal("Massachusetts", Press("ArrowRight"));
        Assert.Equal("New Hampshire", Press("ArrowUp"));
        Assert.Equal("Maine", Press("ArrowUp"));
        Assert.Equal("Vermont", Press("ArrowLeft"));        // down and over, the nearest to the west
        Assert.Equal("Florida", Press("End"));
        Assert.Equal("District of Columbia", Press("ArrowUp"));
        Assert.Equal("South Carolina", Press("ArrowLeft"));
    }

    [Fact]
    public void Tile_map_selects_by_postal_code()
    {
        MapSelectionEventArgs? selected = null;
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>(p => p
            .Add(c => c.OnSelected, e => selected = e));

        map.FindAll("g.dx-map-tile").Single(t => t.GetAttribute("aria-label")!.StartsWith("Texas", StringComparison.Ordinal)).Click();

        Assert.Equal(new MapSelectionEventArgs("TX", "Texas", null), selected);
        Assert.Equal("use", map.Find("svg").LastElementChild!.LocalName);   // the selected tile's ring, on top
    }

    // DX-19: a map takes Highlight and Selected as the charts do, by mark id: a selection is outlined and said by the
    // status. With no OnSelected its marks are images, which take no aria-pressed.
    [Fact]
    public void A_map_fades_what_a_highlight_leaves_out_outlines_the_selection_and_names_both_by_name()
    {
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.GeoJson, Territories).Add(c => c.Values, Sales)
            .Add(c => c.Highlight, new HashSet<string> { "7", "Depot" }).Add(c => c.Selected, new HashSet<string> { "north" }));

        Assert.Equal(["hl", "hl", "hl"], map.FindAll(".dx-map-region, .dx-map-point").Select(m => m.ClassList.Contains("dx-chart-hl") ? "hl" : "dim"));
        Assert.Empty(map.FindAll("[aria-pressed]"));
        Assert.Equal("Selected: North. Highlighted: South, Depot", map.Find(".dx-chart-sr[role=status]").TextContent);

        map.Render(p => p.Add(c => c.Highlight, new HashSet<string> { "7" }).Add(c => c.Selected, null));
        Assert.Equal(["dim", "hl", "dim"], map.FindAll(".dx-map-region, .dx-map-point").Select(m => m.ClassList.Contains("dx-chart-hl") ? "hl" : m.ClassList.Contains("dx-chart-dim") ? "dim" : "none"));
        Assert.Equal("Highlighted: South", map.Find(".dx-chart-sr[role=status]").TextContent);

        map.Render(p => p.Add(c => c.Highlight, null));
        Assert.Empty(map.FindAll(".dx-chart-hl, .dx-chart-dim, .dx-chart-sr"));   // neither: as before
    }

    [Fact]
    public void A_tile_map_outlines_a_selected_state_and_says_it_by_name()
    {
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>(p => p.Add(c => c.Selected, new HashSet<string> { "TX" }));

        Assert.Equal(["Texas TX: No data"], map.FindAll("g.dx-chart-hl").Select(t => t.GetAttribute("aria-label")));
        Assert.Empty(map.FindAll(".dx-chart-dim"));
        Assert.Equal("Selected: Texas", map.Find(".dx-chart-sr[role=status]").TextContent);

        map.Render(p => p.Add(c => c.Highlight, new HashSet<string> { "CA" }));
        Assert.Equal(49, map.FindAll("g.dx-chart-dim").Count);
    }

    // DX-20: OnSelected makes the marks buttons, as on a chart, and a selected one is pressed.
    [Fact]
    public void A_map_that_selects_presses_its_selected_marks()
    {
        IRenderedComponent<DxTileMap> map = Render<DxTileMap>(p => p
            .Add(c => c.Selected, new HashSet<string> { "TX" }).Add(c => c.OnSelected, _ => { }));

        Assert.Equal(51, map.FindAll("g.dx-map-tile[role=button]").Count);
        Assert.Equal(["Texas TX: No data"], map.FindAll("[aria-pressed=true]").Select(t => t.GetAttribute("aria-label")));
        Assert.Equal(50, map.FindAll("[aria-pressed=false]").Count);
    }

    [Theory]
    [InlineData("de-DE", "Kalifornien CA: Keine Daten", "Kachelkarte der Vereinigten Staaten")]
    [InlineData("fr-FR", "Californie CA : Aucune donnée", "Carte en tuiles des États-Unis")]
    public void Tile_map_state_names_and_labels_are_localized(string culture, string california, string label)
    {
        Services.AddLocalization();
        using CultureScope _ = CultureScope.For(culture);

        IRenderedComponent<DxTileMap> map = Render<DxTileMap>();

        Assert.Equal(label, map.Find("svg").GetAttribute("aria-label"));
        Assert.Contains(map.FindAll("g.dx-map-tile"), t => t.GetAttribute("aria-label") == california);
    }
}
