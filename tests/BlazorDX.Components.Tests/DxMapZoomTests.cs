using System.Globalization;
using AngleSharp.Dom;
using BlazorDX.Interop;
using BlazorDX.Primitives.Geo;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DX-23: <see cref="DxMap.Zoomable"/>. Wheel, buttons and keys zoom, a drag and Shift+arrows pan,
/// "Zoom to" fits the focused mark, the level is announced, and region navigation is unchanged.
/// </summary>
public sealed class DxMapZoomTests : AsyncBunitContext
{
    private static readonly GeoFeature[] Regions = [Square("West", -120, 30), Square("Middle", -100, 40, 1), Square("East", -75, 45)];

    private static GeoFeature Square(string name, double west, double south, double size = 2) =>
        new(name, name, [[new(west, south), new(west + size, south), new(west + size, south + size), new(west, south + size), new(west, south)]]);

    private IRenderedComponent<DxMap> Map(bool zoomable = true, Action<MapSelectionEventArgs>? selected = null) => Render<DxMap>(p => p
        .Add(c => c.Features, Regions)
        .Add(c => c.Points, [new MapPoint("Depot", 35, -110, 4)])
        .Add(c => c.Zoomable, zoomable)
        .Add(c => c.OnSelected, e => selected?.Invoke(e)));

    private static double[] ViewBox(IRenderedComponent<DxMap> map) =>
        [.. map.Find("svg").GetAttribute("viewBox")!.Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture))];

    private static void Press(IRenderedComponent<DxMap> map, string key, bool shift = false, bool ctrl = false) =>
        map.Find("svg").KeyDown(new KeyboardEventArgs { Key = key, ShiftKey = shift, CtrlKey = ctrl });

    private static string Level(IRenderedComponent<DxMap> map) => map.Find(".dx-map-zoom-level").TextContent;

    private static IElement Button(IRenderedComponent<DxMap> map, string name) =>
        map.FindAll(".dx-map-zoom button").Single(b => (b.GetAttribute("aria-label") ?? b.TextContent) == name);

    // The bounding box of a region's path, from its d.
    private static (double X0, double Y0, double X1, double Y1) BoxOf(IRenderedComponent<DxMap> map, string name)
    {
        IElement path = map.FindAll("path.dx-map-region").Single(p => p.GetAttribute("aria-label")!.StartsWith(name + ":", StringComparison.Ordinal));
        double[][] xy = [.. path.GetAttribute("d")!.Split(['M', 'L', 'Z'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray())];
        return (xy.Min(p => p[0]), xy.Min(p => p[1]), xy.Max(p => p[0]), xy.Max(p => p[1]));
    }

    [Fact]
    public void Without_Zoomable_a_map_has_no_zoom_bar_no_wheel_and_Shift_arrows_still_move()
    {
        IRenderedComponent<DxMap> map = Map(zoomable: false);

        Assert.Equal("0 0 640 400", map.Find("svg").GetAttribute("viewBox"));
        Assert.Equal("dx-map", map.Find("div").GetAttribute("class"));
        Assert.Empty(map.FindAll(".dx-map-zoom"));
        Assert.DoesNotContain("onwheel", map.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("onpointer", map.Markup, StringComparison.Ordinal);

        Press(map, "ArrowRight", shift: true);
        Assert.StartsWith("West:", map.Find(".dx-map-status").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Buttons_the_wheel_and_keys_zoom_about_the_centre_and_the_level_is_announced()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxMap> map = Map();
        IElement group = map.Find(".dx-map-zoom");
        Assert.Equal(("group", "Zoom"), (group.GetAttribute("role"), group.GetAttribute("aria-label")));
        Assert.Equal("status", map.Find(".dx-map-zoom-level").GetAttribute("role"));
        Assert.Equal("Zoom 100%", Level(map));
        Assert.Equal("true", Button(map, "Zoom in").QuerySelector("span")!.GetAttribute("aria-hidden"));
        Assert.Contains("dx-map-zoomable", map.Find("div").ClassList);
        Assert.DoesNotContain("dx-map-zoomed", map.Find("div").ClassList);
        double r = double.Parse(map.Find("circle").GetAttribute("r")!, CultureInfo.InvariantCulture);

        Button(map, "Zoom in").Click();
        Assert.Equal("83 51.9 474.1 296.3", map.Find("svg").GetAttribute("viewBox"));   // 1.35x, the centre fixed, the shape kept
        Assert.Equal("Zoom 135%", Level(map));
        Assert.Contains("dx-map-zoomed", map.Find("div").ClassList);
        Assert.Equal(r / 1.35, double.Parse(map.Find("circle").GetAttribute("r")!, CultureInfo.InvariantCulture), 1);   // a bubble keeps its size on screen

        map.Find("svg").TriggerEvent("onwheel", new WheelEventArgs { DeltaY = -100 });
        Assert.Equal("Zoom 182%", Level(map));
        map.Find("svg").TriggerEvent("onwheel", new WheelEventArgs { DeltaY = 100 });
        Assert.Equal("Zoom 135%", Level(map));
        Assert.Contains("onwheel:preventDefault", map.Markup, StringComparison.OrdinalIgnoreCase);

        Press(map, "+");
        Press(map, "=");
        Assert.Equal("Zoom 246%", Level(map));
        Press(map, "-");
        Press(map, "_");
        Press(map, "ArrowDown", ctrl: true);
        Assert.Equal("Zoom 100%", Level(map));
        Button(map, "Zoom out").Click();   // at the whole map, a no-op
        Assert.Equal("0 0 640 400", map.Find("svg").GetAttribute("viewBox"));

        Press(map, "ArrowUp", ctrl: true);
        Press(map, "+", ctrl: true);       // the browser's own zoom, never the map's
        Assert.Equal("Zoom 135%", Level(map));
        Press(map, "0");
        Assert.Equal("Zoom 100%", Level(map));
        Press(map, "+");
        Press(map, "Home", ctrl: true);
        Assert.Equal("0 0 640 400", map.Find("svg").GetAttribute("viewBox"));
        Press(map, "+");
        Button(map, "Reset zoom").Click();
        Assert.Equal("0 0 640 400", map.Find("svg").GetAttribute("viewBox"));
        Assert.Empty(map.FindAll(".dx-map-active"));   // no key so far moved between marks
    }

    [Fact]
    public void Shift_arrows_pan_while_plain_arrows_still_move_between_marks()
    {
        IRenderedComponent<DxMap> map = Map();
        Press(map, "ArrowRight", shift: true);   // the whole map shows: nowhere to pan, and no move
        Assert.Equal("0 0 640 400", map.Find("svg").GetAttribute("viewBox"));
        Assert.Equal(string.Empty, map.Find(".dx-map-status").TextContent);

        Press(map, "+");
        double[] before = ViewBox(map);
        Press(map, "ArrowRight", shift: true);
        Press(map, "ArrowDown", shift: true);
        double[] after = ViewBox(map);
        Assert.Equal(before[0] + (before[2] / 10), after[0], 1);   // a tenth of the view east
        Assert.Equal(before[1] + (before[3] / 10), after[1], 1);   // and south
        Press(map, "ArrowUp", shift: true);
        Press(map, "ArrowLeft", shift: true);
        Assert.Equal(before, ViewBox(map));
        Assert.Equal(string.Empty, map.Find(".dx-map-status").TextContent);

        Press(map, "ArrowRight");
        string active = map.Find("svg").GetAttribute("aria-activedescendant")!;
        Press(map, "ArrowRight", shift: true);
        Assert.Equal(active, map.Find("svg").GetAttribute("aria-activedescendant"));
        Press(map, "ArrowRight");
        Assert.StartsWith("Middle:", map.Find(".dx-map-status").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Zoom_to_fits_the_focused_region_or_point_in_the_maps_shape()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxMap> map = Map();
        Assert.DoesNotContain(map.FindAll(".dx-map-zoom button"), b => b.TextContent.StartsWith("Zoom to", StringComparison.Ordinal));

        Press(map, "ArrowRight");
        Press(map, "ArrowRight");   // Middle, the smallest
        Button(map, "Zoom to Middle").Click();

        double[] view = ViewBox(map);
        (double x0, double y0, double x1, double y1) = BoxOf(map, "Middle");
        Assert.Equal(640.0 / 400, view[2] / view[3], tolerance: 0.01);   // the viewBox is rounded to a tenth
        Assert.True(view[0] < x0 && view[1] < y0 && view[0] + view[2] > x1 && view[1] + view[3] > y1, $"{string.Join(' ', view)} misses Middle");
        Assert.True(view[3] < (y1 - y0) * 1.3, $"{view[3]} is far taller than Middle's {y1 - y0}");   // fitted, a tenth of margin each side
        Assert.NotEqual("Zoom 100%", Level(map));

        Press(map, "End");
        Button(map, "Zoom to Depot").Click();
        IElement dot = map.Find("circle");
        double cx = double.Parse(dot.GetAttribute("cx")!, CultureInfo.InvariantCulture);
        view = ViewBox(map);
        Assert.InRange(cx, view[0], view[0] + view[2]);
    }

    [Fact]
    public void The_keys_bring_a_focused_mark_back_into_a_zoomed_view()
    {
        IRenderedComponent<DxMap> map = Map();
        Press(map, "Home");
        Button(map, "Zoom to West").Click();
        double[] west = ViewBox(map);
        (double x0, double _, double x1, double _) = BoxOf(map, "East");
        Assert.True(x0 > west[0] + west[2], "East should start out of view");

        Press(map, "e");   // typeahead, as the arrows: the view follows, at the same zoom
        double[] view = ViewBox(map);
        Assert.InRange((x0 + x1) / 2, view[0], view[0] + view[2]);
        Assert.Equal(west[2], view[2], 1);

        Press(map, "ArrowLeft");   // Middle, also out of view
        view = ViewBox(map);
        (x0, _, x1, _) = BoxOf(map, "Middle");
        Assert.InRange((x0 + x1) / 2, view[0], view[0] + view[2]);
    }

    // Ctrl+H shows the active mark's tooltip, making the first mark active when none is: the view follows to the mark
    // it shows, as it follows the arrows, so the tooltip never names a mark the view leaves out.
    [Fact]
    public void Ctrl_H_brings_the_mark_whose_tooltip_it_shows_into_a_zoomed_view()
    {
        IRenderedComponent<DxMap> map = Map();
        Press(map, "e");
        Button(map, "Zoom to East").Click();
        Assert.False(InView(map, "West"), "West should start out of view");
        Press(map, "Escape");   // no mark is active
        Press(map, "h", ctrl: true);   // the first, West
        TipOn(map, "West");

        for (int i = 0; i < 10; i++)
        {
            Press(map, "ArrowRight", shift: true);
        }

        Assert.False(InView(map, "West"), "the pan should leave West out of view");
        Press(map, "h", ctrl: true);   // brings West back with its tooltip, which hid while West was away
        Assert.True(InView(map, "West"), "Ctrl+H should bring West back into view");
        TipOn(map, "West");
        Press(map, "h", ctrl: true);   // West is in view now: Ctrl+H hides its tooltip
        Assert.Empty(map.FindAll(".dx-chart-tip"));
    }

    // The tooltip stays on its mark when the view moves under it, by keys, the wheel, a button or a drag. The browser's
    // positioning bridge places it again over the moved mark (MapsE2ETests).
    [Fact]
    public void A_tooltip_stays_on_its_mark_when_the_view_moves_under_it()
    {
        Services.AddScoped<IChartZoomInterop>(_ => new HalfWidth());
        IRenderedComponent<DxMap> map = Map();
        IElement Svg() => map.Find("svg");
        void Follows(Action move)
        {
            string tip = Assert.Single(map.FindAll(".dx-chart-tip")).TextContent;
            move();
            Assert.Equal(tip, Assert.Single(map.FindAll(".dx-chart-tip")).TextContent);
        }

        Press(map, "ArrowRight");
        Follows(() => Press(map, "+"));
        Follows(() => Press(map, "ArrowRight", shift: true));
        Follows(() => Svg().TriggerEvent("onwheel", new WheelEventArgs { DeltaY = -100 }));
        Follows(() => Button(map, "Zoom out").Click());
        Follows(() =>
        {
            Svg().TriggerEvent("onpointerdown", new PointerEventArgs { ClientX = 100, ClientY = 100 });
            Svg().TriggerEvent("onpointermove", new PointerEventArgs { ClientX = 80, ClientY = 100 });
            Svg().TriggerEvent("onpointerup", new PointerEventArgs { ClientX = 80, ClientY = 100 });
        });
        Press(map, "Escape");
        map.FindAll("path.dx-map-region")[1].MouseOver();   // the pointer's tooltip, on Middle
        Follows(() => Press(map, "+"));
        Follows(() => Press(map, "0"));
    }

    private static bool InView(IRenderedComponent<DxMap> map, string name)
    {
        (double x0, double y0, double x1, double y1) = BoxOf(map, name);
        double[] view = ViewBox(map);
        return (x0 + x1) / 2 > view[0] && (x0 + x1) / 2 < view[0] + view[2] && (y0 + y1) / 2 > view[1] && (y0 + y1) / 2 < view[1] + view[3];
    }

    private static void TipOn(IRenderedComponent<DxMap> map, string name)
    {
        Assert.StartsWith(name + ":", Assert.Single(map.FindAll(".dx-chart-tip")).TextContent, StringComparison.Ordinal);
        Assert.StartsWith(name + ":", map.Find(".dx-map-status").TextContent, StringComparison.Ordinal);
        Assert.True(InView(map, name), $"{string.Join(' ', ViewBox(map))} misses {name}");
    }

    [Fact]
    public void The_keys_bring_a_bubble_into_view_by_the_size_it_is_drawn_at()
    {
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.Features, Regions)
            .Add(c => c.Points, [new MapPoint("Small", 35, -110, 1), new MapPoint("Big", 35, -109.2, 100)])
            .Add(c => c.Zoomable, true));
        Press(map, "Home");   // the first key focuses the first mark
        Press(map, "End");
        Press(map, "ArrowLeft");   // Small
        Button(map, "Zoom to Small").Click();
        for (int i = 0; i < 12; i++)
        {
            Press(map, "+");   // 50 times: Big's box at 100% still overlaps the view, its drawn circle does not
        }

        double Edge(int sign) => double.Parse(map.FindAll("circle")[1].GetAttribute("cx")!, CultureInfo.InvariantCulture)
            + (sign * double.Parse(map.FindAll("circle")[1].GetAttribute("r")!, CultureInfo.InvariantCulture));
        double[] view = ViewBox(map);
        Assert.True(Edge(-1) > view[0] + view[2], "Big should start out of view");

        Press(map, "ArrowRight");   // Big
        view = ViewBox(map);
        Assert.True(Edge(1) > view[0] && Edge(-1) < view[0] + view[2], $"{string.Join(' ', view)} misses Big");
    }

    [Fact]
    public void Zoom_to_a_region_split_at_the_180th_meridian_fits_its_largest_piece()
    {
        using CultureScope _ = CultureScope.For("en-US");
        GeoFeature fiji = new("FJ", "Fiji", [.. new[] { Square("a", 177, -18), Square("b", -180, -17, 1) }.SelectMany(f => f.Rings)]);
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p.Add(c => c.Features, [Regions[0], fiji]).Add(c => c.Zoomable, true));
        string d = map.FindAll("path.dx-map-region")[1].GetAttribute("d")!;   // the 177-179 piece is the first ring
        double x = double.Parse(d[1..d.IndexOf(',', StringComparison.Ordinal)], CultureInfo.InvariantCulture);

        Press(map, "Home");
        Press(map, "End");
        Button(map, "Zoom to Fiji").Click();
        Assert.NotEqual("Zoom 100%", Level(map));
        double[] view = ViewBox(map);
        Assert.InRange(x, view[0], view[0] + view[2]);

        Press(map, "Home");
        Button(map, "Zoom to West").Click();
        view = ViewBox(map);
        Assert.True(x > view[0] + view[2], "Fiji should start out of view");
        Press(map, "f");   // typeahead: the view follows to Fiji's main piece
        view = ViewBox(map);
        Assert.InRange(x, view[0], view[0] + view[2]);
    }

    [Fact]
    public void Zoom_to_a_split_region_fits_its_largest_piece_on_a_Web_Mercator_world_under_half_the_maps_width()
    {
        // A wide world map, nearly pole to pole, so Web Mercator draws the world about 345 wide and a
        // split region's pieces sit under half the map's width apart.
        GeoFeature fiji = new("FJ", "Fiji", [.. new[] { Square("a", 177, -18), Square("b", -180, -17, 1) }.SelectMany(f => f.Rings)]);
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.Features, [Square("Pole", -60, -85, 170), fiji])
            .Add(c => c.Projection, GeoProjectionKind.WebMercator)
            .Add(c => c.Width, 720)
            .Add(c => c.Height, 350)
            .Add(c => c.Zoomable, true));
        (double x0, _, double x1, _) = BoxOf(map, "Fiji");
        Assert.InRange(x1 - x0, 300, 360);

        Press(map, "Home");
        Press(map, "End");
        Button(map, "Zoom to Fiji").Click();
        Assert.True(ViewBox(map)[2] < 72, $"{string.Join(' ', ViewBox(map))} should fit Fiji's main piece, not both edges");
    }

    [Fact]
    public void Shapes_projected_again_show_the_whole_map_while_new_values_keep_the_zoom()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxMap> map = Map();
        Press(map, "Home");
        Button(map, "Zoom to West").Click();
        double[] west = ViewBox(map);

        map.Render(p => p.Add(c => c.Values, new Dictionary<string, double> { ["West"] = 1 }));
        map.Render(p => p.Add(c => c.Points, [new MapPoint("Depot", 35, -110, 9)]));   // a bubble's new value, in the same place
        Assert.Equal(west, ViewBox(map));

        // The old view's coordinates would show another place, or lose the map's shape.
        map.Render(p => p.Add(c => c.Projection, GeoProjectionKind.WebMercator));
        Assert.Equal("0 0 640 400", map.Find("svg").GetAttribute("viewBox"));
        Assert.Equal("Zoom 100%", Level(map));
        Assert.DoesNotContain("dx-map-zoomed", map.Find("div").ClassList);

        Press(map, "+");
        Press(map, "+");
        map.Render(p => p.Add(c => c.Height, 300));
        Assert.Equal("0 0 640 300", map.Find("svg").GetAttribute("viewBox"));
        Assert.Equal("Zoom 100%", Level(map));

        Press(map, "+");
        map.Render(p => p.Add(c => c.Features, Regions[1..]));
        Assert.Equal("0 0 640 300", map.Find("svg").GetAttribute("viewBox"));
    }

    [Fact]
    public void Bubbles_that_get_their_first_values_keep_the_zoom_and_the_place_it_shows()
    {
        IRenderedComponent<DxMap> map = Render<DxMap>(p => p
            .Add(c => c.Features, [.. Regions, new GeoFeature("office", "Office", [], new GeoPosition(-90, 40))])
            .Add(c => c.Points, [new MapPoint("Depot", 35, -110, 0)])
            .Add(c => c.Zoomable, true));
        Press(map, "+");
        (string, string) Shown() => (map.Find("svg").GetAttribute("viewBox")!, map.Find("path").GetAttribute("d")!);
        (string, string) before = Shown();
        Assert.NotEqual("0 0 640 400", before.Item1);

        map.Render(p => p.Add(c => c.Values, new Dictionary<string, double> { ["office"] = 5 }));   // a GeoJSON point's
        Assert.Equal(before, Shown());
        map.Render(p => p.Add(c => c.Points, [new MapPoint("Depot", 35, -110, 9)]));
        Assert.Equal(before, Shown());
    }

    [Fact]
    public void A_drag_pans_the_zoomed_map_and_the_click_that_ends_it_selects_nothing()
    {
        Services.AddScoped<IChartZoomInterop>(_ => new HalfWidth());
        MapSelectionEventArgs? selected = null;
        IRenderedComponent<DxMap> map = Map(selected: e => selected = e);
        IElement Svg() => map.Find("svg");
        Assert.Throws<MissingEventHandlerException>(() => Svg().TriggerEvent("onpointermove", new PointerEventArgs()));   // hovering costs nothing

        Svg().TriggerEvent("onpointerdown", new PointerEventArgs { ClientX = 100, ClientY = 100 });   // the whole map shows
        Assert.Throws<MissingEventHandlerException>(() => Svg().TriggerEvent("onpointermove", new PointerEventArgs()));

        Svg().TriggerEvent("onwheel", new WheelEventArgs { DeltaY = -100 });
        double[] before = ViewBox(map);
        Svg().TriggerEvent("onpointerdown", new PointerEventArgs { ClientX = 100, ClientY = 100 });
        Svg().TriggerEvent("onpointermove", new PointerEventArgs { ClientX = 98, ClientY = 101 });   // within the slop: still a click
        Assert.Equal(before, ViewBox(map));
        Svg().TriggerEvent("onpointermove", new PointerEventArgs { ClientX = 90, ClientY = 95 });
        Svg().TriggerEvent("onpointerup", new PointerEventArgs { ClientX = 90, ClientY = 95 });
        map.FindAll("path.dx-map-region")[0].Click();

        double[] after = ViewBox(map);
        double perPixel = before[2] / 320;   // rendered at half the viewBox's width
        Assert.Equal(before[0] + (10 * perPixel), after[0], 1);   // the content follows the pointer left and up
        Assert.Equal(before[1] + (5 * perPixel), after[1], 1);
        Assert.Null(selected);
        Assert.Null(Svg().GetAttribute("aria-activedescendant"));   // nor does it make the region under it the active one
        Assert.Throws<MissingEventHandlerException>(() => Svg().TriggerEvent("onpointermove", new PointerEventArgs()));

        Svg().TriggerEvent("onpointerdown", new PointerEventArgs { ClientX = 90, ClientY = 95 });
        Svg().TriggerEvent("onpointerup", new PointerEventArgs { ClientX = 90, ClientY = 95 });
        map.FindAll("path.dx-map-region")[0].Click();
        Assert.Equal("West", selected?.Name);
        Assert.Equal(after, ViewBox(map));

        // A key ends the drag: Enter after one selects the active mark.
        Svg().TriggerEvent("onpointerdown", new PointerEventArgs { ClientX = 90, ClientY = 95 });
        Svg().TriggerEvent("onpointermove", new PointerEventArgs { ClientX = 70, ClientY = 95 });
        Svg().TriggerEvent("onpointerup", new PointerEventArgs { ClientX = 70, ClientY = 95 });
        selected = null;
        Press(map, "Enter");
        Assert.Equal("West", selected?.Name);

        // A drag that starts with a mark active leaves that one active, not the region it ends on.
        Press(map, "ArrowRight");
        string? middle = Svg().GetAttribute("aria-activedescendant");
        Assert.NotNull(middle);
        Svg().TriggerEvent("onpointerdown", new PointerEventArgs { ClientX = 70, ClientY = 95 });
        Svg().TriggerEvent("onpointermove", new PointerEventArgs { ClientX = 90, ClientY = 95 });
        Svg().TriggerEvent("onpointerup", new PointerEventArgs { ClientX = 90, ClientY = 95 });
        selected = null;
        map.FindAll("path.dx-map-region")[0].Click();
        Assert.Null(selected);
        Assert.Equal(middle, Svg().GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public void A_drag_that_ends_before_the_width_is_measured_still_pans_and_selects_nothing()
    {
        TaskCompletionSource<double> width = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Services.AddScoped<IChartZoomInterop>(_ => new HalfWidth(width.Task));
        MapSelectionEventArgs? selected = null;
        IRenderedComponent<DxMap> map = Map(selected: e => selected = e);
        map.Find("svg").TriggerEvent("onwheel", new WheelEventArgs { DeltaY = -100 });
        double[] before = ViewBox(map);

        _ = map.Find("svg").TriggerEventAsync("onpointerdown", new PointerEventArgs { ClientX = 100, ClientY = 100 });
        map.Find("svg").TriggerEvent("onpointermove", new PointerEventArgs { ClientX = 80, ClientY = 100 });
        map.Find("svg").TriggerEvent("onpointerup", new PointerEventArgs { ClientX = 80, ClientY = 100 });
        map.FindAll("path.dx-map-region")[0].Click();
        Assert.Null(selected);
        Assert.Equal(before, ViewBox(map));

        width.SetResult(320);
        map.WaitForAssertion(() => Assert.Equal(before[0] + (20 * before[2] / 320), ViewBox(map)[0], 1));
    }

    [Theory]
    [InlineData("de-DE", "Vergrößern", "Zoom zurücksetzen")]
    [InlineData("fr-FR", "Zoom avant", "Réinitialiser le zoom")]
    public void The_zoom_bar_is_localized(string culture, string zoomIn, string reset)
    {
        Services.AddLocalization();
        using CultureScope _ = CultureScope.For(culture);
        IRenderedComponent<DxMap> map = Map();

        Assert.NotNull(Button(map, zoomIn));
        Assert.NotNull(Button(map, reset));
        Assert.Equal("Zoom " + 1.0.ToString("P0", CultureInfo.CurrentCulture), Level(map));
    }

    // Rendered at half the viewBox's 640 width, measured at once or when the test says so.
    private sealed class HalfWidth(Task<double>? measured = null) : IChartZoomInterop
    {
        public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

        public ValueTask<double> MeasureWidthAsync(string elementId) => new(measured ?? Task.FromResult(320.0));

        public ValueTask<(double Left, double Top)> MeasureOffsetAsync(string elementId) => ValueTask.FromResult((0.0, 0.0));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
