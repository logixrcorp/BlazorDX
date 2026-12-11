using System.Globalization;
using System.Text;
using BlazorDX.Primitives.Geo;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>One marker of a <see cref="DxMap"/>'s point layer, placed by latitude and longitude.</summary>
/// <param name="Name">What the marker is called; also its id in <see cref="MapSelectionEventArgs"/>.</param>
/// <param name="Latitude">Degrees north (negative is south).</param>
/// <param name="Longitude">Degrees east (negative is west).</param>
/// <param name="Value">Its value; the bubble's area is proportional to it.</param>
public readonly record struct MapPoint(string Name, double Latitude, double Longitude, double Value);

/// <summary>
/// A geographic map drawn as SVG: GeoJSON regions shaded by value (a choropleth, with a legend)
/// under a layer of bubbles placed by latitude and longitude. Projection and layout are C#
/// (<see cref="GeoProjection"/>), like the charts; no tiles, no JavaScript map library.
/// </summary>
/// <remarks>
/// <para>
/// Regions come from <see cref="GeoJson"/> (a FeatureCollection's text, parsed once per new
/// string) or <see cref="Features"/> (already parsed, e.g. by <see cref="GeoJsonReader.Read"/>).
/// BlazorDX ships no boundary data: docs/learn/maps.md shows how the /maps demo loads Natural Earth's.
/// </para>
/// <para>
/// One tab stop, as a Power BI visual is: arrow keys / Home / End move through the regions, then the
/// points, in list order, and a letter moves to the next one whose name starts with it (pressed again,
/// it cycles). The active or hovered shape shows its tooltip (<see cref="ShowTooltips"/>), Ctrl+H shows
/// or hides it, and Escape leaves the shapes. Wiring <see cref="OnSelected"/> makes the shapes buttons
/// that a click, Enter or Space select; otherwise each is a named image. The focused shape's name and
/// value are shown and announced politely; a data table under the map lists every value. Until the page
/// is interactive (static rendering, or before hydration), and inside another chart's tooltip, the map is an image whose shapes keep their SVG
/// titles. The SVG is not mirrored under <c>dir="rtl"</c>: east stays to the right. Styles: dx-map.css.
/// </para>
/// <para>
/// <see cref="Zoomable"/> adds zoom and pan, through the charts' <see cref="Primitives.Charts.ChartRectZoomPrimitive"/>:
/// the wheel, the buttons under the map and + / - zoom, a drag or Shift+arrows pan, 0 or Reset
/// shows the whole map, and "Zoom to" fits the focused region or point. The level is shown and
/// announced; bubbles keep their size on screen.
/// </para>
/// </remarks>
public sealed class DxMap : ComponentBase
{
    private const double MinRadius = 5;
    private const double MaxRadius = 24;
    private const double Outline = 3;   // the focus outline's width (dx-map.css)

    private MapFrame? frame;
    private string? parsedFrom;
    private IReadOnlyList<GeoFeature> parsed = [];
    private List<MapMark> marks = [];
    private List<string> paths = [];
    private List<(double X0, double Y0, double X1, double Y1)> boxes = [];
    private List<(double X, double Y, double R)> dots = [];
    private List<(double X, double Y)> pointAt = [];
    private IReadOnlyList<(double X, double Y, double Width, double Height)> insets = [];
    private (GeoFeature[] Features, (double, double)[] Points, GeoProjectionKind Kind, int Width, int Height, double Room)? projectedFor;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxMap>? s;

    private DxStrings<DxMap> S => s ??= new(Services);

    private MapFrame Frame => frame ??= new(Services);

    /// <summary>A GeoJSON FeatureCollection (Polygon, MultiPolygon and Point features). Ignored when <see cref="Features"/> is set.</summary>
    /// <exception cref="System.Text.Json.JsonException">Thrown on render when the text is not a FeatureCollection; parse untrusted text yourself with <see cref="GeoJsonReader.Read"/>.</exception>
    [Parameter] public string? GeoJson { get; set; }

    /// <summary>
    /// Already-parsed features; takes precedence over <see cref="GeoJson"/>. The map projects them
    /// again only when a feature, a point's place, the projection, the size or the room its bubbles need
    /// changes, so give a changed shape a new <see cref="GeoFeature"/> rather than editing its rings in
    /// place. Projecting again shows the whole map: a zoomed view's coordinates would show another place.
    /// </summary>
    [Parameter] public IReadOnlyList<GeoFeature>? Features { get; set; }

    /// <summary>Values keyed by <see cref="GeoFeature.Id"/>: they shade regions and size GeoJSON points. A region without one shows "No data".</summary>
    [Parameter] public IReadOnlyDictionary<string, double>? Values { get; set; }

    /// <summary>The bubble layer, drawn over the regions.</summary>
    [Parameter] public IReadOnlyList<MapPoint>? Points { get; set; }

    /// <summary>The projection; <see cref="GeoProjectionKind.AlbersUsa"/> moves Alaska and Hawaii into framed insets.</summary>
    [Parameter] public GeoProjectionKind Projection { get; set; }

    /// <summary>The map's accessible name, e.g. "Sales by territory".</summary>
    [Parameter] public string? Label { get; set; }

    [Parameter] public int Width { get; set; } = 640;

    [Parameter] public int Height { get; set; } = 400;

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Opts into zoom and pan: wheel, buttons, keys and drag. Off by default, as the charts'
    /// <c>Zoomable</c>, so a map never takes the page's wheel scroll unless asked. A map in another chart's tooltip
    /// does not zoom.
    /// </summary>
    [Parameter] public bool Zoomable { get; set; }

    /// <summary>
    /// Raised on a click, or Enter/Space on the focused region or point; Ctrl+click, Ctrl+Enter and Ctrl+Space raise it with
    /// <see cref="MapSelectionEventArgs.MultiSelect"/>.
    /// </summary>
    [Parameter] public EventCallback<MapSelectionEventArgs> OnSelected { get; set; }

    /// <summary>
    /// The regions and points to highlight, by <see cref="MapSelectionEventArgs.Id"/>: the rest fade and
    /// these are outlined (see <see cref="DxBarChart.Highlight"/>); a polite status names them.
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>
    /// The selected regions and points, by the same ids: outlined, named by a polite status, and with
    /// <c>aria-pressed</c> where <see cref="OnSelected"/> makes them buttons (see <see cref="DxBarChart.Selected"/>).
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>
    /// The tooltip's content for a region or point, over its <see cref="MapSelectionEventArgs"/> (see
    /// <see cref="DxBarChart.TooltipTemplate"/>). It opens on hover, when a key makes the shape active, and on
    /// Ctrl+H; unset, the tooltip shows the shape's name and value.
    /// </summary>
    [Parameter] public RenderFragment<MapSelectionEventArgs>? TooltipTemplate { get; set; }

    /// <summary>
    /// Whether a region or point shows its tooltip, and its SVG <c>title</c> until then (see
    /// <see cref="DxBarChart.ShowTooltips"/>). False turns both off. On an interactive page, outside another chart's
    /// tooltip, the map stays a tab stop whose keys move between its named shapes; elsewhere it is an image.
    /// </summary>
    [Parameter] public bool ShowTooltips { get; set; } = true;

    /// <summary>
    /// The names of the fields a region or point shows (see <see cref="DxBarChart.FieldNames"/>):
    /// <see cref="ChartField.Category"/>, its name, and <see cref="ChartField.Y"/>, its value ("State: Iowa, Sales: 3").
    /// Null (the default) shows "Iowa: 3", in the page's language.
    /// </summary>
    [Parameter] public IReadOnlyDictionary<ChartField, string>? FieldNames { get; set; }

    /// <summary>
    /// The .NET numeric format of the values the map's tiles or regions, legend and default tooltips show, as
    /// <see cref="double.ToString(string, IFormatProvider)"/> reads it: "P1" shows 0.764 as "76.4%", "C0" a whole
    /// currency amount, "$#,0,,.0M" 1,200,000 as "$1.2M". Unset, <c>#,0.##</c>. A format .NET cannot read throws, as
    /// ToString does.
    /// </summary>
    [Parameter] public string? ValueFormat { get; set; }

    /// <summary>The culture the map's values are written in; unset, <see cref="CultureInfo.CurrentCulture"/>.</summary>
    [Parameter] public CultureInfo? Culture { get; set; }

    // Inside another chart's tooltip, which never takes focus (WCAG 2.4.3): an image, not a tab stop.
    [CascadingParameter] private ChartTooltip? InTooltip { get; set; }

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(GeoJson, parsedFrom))
        {
            parsed = GeoJson is null ? [] : GeoJsonReader.Read(GeoJson);
            parsedFrom = GeoJson;
        }

        IReadOnlyList<GeoFeature> features = Features ?? parsed;
        List<GeoFeature> regions = [.. features.Where(f => f.Point is null)];
        List<(string Id, string Name, GeoPosition At, double? Value)> points =
        [
            .. features.Where(f => f.Point is not null).Select(f => (f.Id, f.Name, f.Point!.Value, ValueOf(f.Id))),
            .. (Points ?? []).Select(p => (p.Name, p.Name, new GeoPosition(p.Longitude, p.Latitude), (double?)p.Value)),
        ];

        // Room at each edge for the focus outline, and for the largest bubble when there are any. A map
        // that zooms keeps room for the largest there can be, so no new value moves a zoomed view.
        double max = points.Select(p => p.Value ?? 0).DefaultIfEmpty(0).Max();
        double room = Outline + (points.Count == 0 ? 0 : max > 0 || Zoomable ? MaxRadius : MinRadius);
        max = max > 0 ? max : 1;

        // Projecting is the costly part of a render (a world map has over 10,000 positions), so it
        // runs again only when the shapes, the points' places, the projection or the size change: a
        // parent's re-render, new Values or a bubble's new value only reshade and keep the zoom. Only
        // the bubbles' first value on a map that does not zoom needs more room (kept from then on).
        // Features compare one by one, so a list changed in place still redraws.
        (double, double)[] extra = [.. (Points ?? []).Select(p => (p.Latitude, p.Longitude))];
        if (projectedFor is not { } last || (last.Kind, last.Width, last.Height) != (Projection, Width, Height) || last.Room < room
            || !features.SequenceEqual(last.Features) || !extra.SequenceEqual(last.Points))
        {
            List<GeoPosition> extent = [.. regions.SelectMany(r => r.Rings.SelectMany(ring => ring)), .. points.Select(p => p.At)];
            GeoProjection projection = new(Projection, extent, Width, Height, room);
            List<(string D, (double, double, double, double) Box)> shapes = [.. regions.Select(r => PathData(projection, r.Rings))];
            paths = [.. shapes.Select(x => x.D)];
            boxes = [.. shapes.Select(x => x.Box)];
            pointAt = [.. points.Select(p => projection.Project(p.At))];
            insets = projection.Insets;
            projectedFor = ([.. features], extra, Projection, Width, Height, room);
            Frame.ResetZoom();
        }

        dots = [.. points.Select((p, i) => (pointAt[i].X, pointAt[i].Y, Math.Max(MinRadius, MaxRadius * Math.Sqrt(Math.Max(0, p.Value ?? 0) / max))))];

        marks =
        [
            .. regions.Select((r, i) => new MapMark(r.Id, r.Name, ValueOf(r.Id), Box: boxes[i])),
            .. points.Select((p, i) => new MapMark(p.Id, p.Name, p.Value, IsPoint: true, (dots[i].X - dots[i].R, dots[i].Y - dots[i].R, dots[i].X + dots[i].R, dots[i].Y + dots[i].R))),
        ];
        Frame.SetMarks(marks);
        Frame.SetZoom(Zoomable && InTooltip is null, Width, Height);   // a tooltip is not interactive
        (Frame.Highlight, Frame.Selected, Frame.FieldNames, Frame.ShowTooltips, Frame.Template, Frame.InTooltip) =
            (Highlight, Selected, FieldNames, ShowTooltips, TooltipTemplate, InTooltip);
        (Frame.ValueFormat, Frame.Culture) = (ValueFormat, Culture);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder) =>
        Frame.Render(builder, this, () => RendererInfo, Label ?? S["MapLabel", "Map with {0} regions and {1} points", paths.Count, dots.Count],
            Width, Height, Class, OnSelected, BuildShapes);

    // A ring repaints its shape, fill included, so a region's goes under the bubbles it would hide.
    private void BuildShapes(RenderTreeBuilder builder)
    {
        // AlbersUsa's inset frames, under the shapes: a thin box around Alaska and Hawaii.
        foreach ((double x, double y, double w, double h) in insets)
        {
            builder.OpenElement(20, "rect");
            builder.AddAttribute(21, "class", "dx-map-inset");
            builder.AddAttribute(22, "x", MapFrame.F(x));
            builder.AddAttribute(23, "y", MapFrame.F(y));
            builder.AddAttribute(24, "width", MapFrame.F(w));
            builder.AddAttribute(25, "height", MapFrame.F(h));
            builder.AddAttribute(26, "aria-hidden", "true");
            builder.CloseElement();
        }

        BuildMarks(builder, 0, paths.Count);
        Frame.AddRing(builder, 0, paths.Count);
        BuildMarks(builder, paths.Count, marks.Count);
        Frame.AddRing(builder, paths.Count, marks.Count);
    }

    private void BuildMarks(RenderTreeBuilder builder, int first, int end)
    {
        for (int i = first; i < end; i++)
        {
            bool region = i < paths.Count;
            builder.OpenElement(0, region ? "path" : "circle");
            builder.AddAttribute(2, "class", Frame.ClassOf(i, region ? "dx-map-region" : "dx-map-point"));
            if (region)
            {
                builder.AddAttribute(3, "d", paths[i]);
                builder.AddAttribute(4, "fill-rule", "evenodd");
            }
            else
            {
                (double x, double y, double r) = dots[i - paths.Count];
                builder.AddAttribute(5, "cx", MapFrame.F(x));
                builder.AddAttribute(6, "cy", MapFrame.F(y));
                builder.AddAttribute(7, "r", MapFrame.F(r / Frame.Scale));   // the same size on screen at any zoom
            }

            if (Frame.AddMark(builder, 30, this, i))
            {
                builder.OpenElement(10, "title");
                builder.AddContent(11, Frame.LabelOf(marks[i]));
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }

    private double? ValueOf(string id) => Values is not null && Values.TryGetValue(id, out double v) && double.IsFinite(v) ? v : null;

    // The path, and its bounding box for zooming to it (inverted, X1 < X0, when it has no position):
    // all its rings', unless they span over 180° of longitude, as a feature split at the 180th
    // meridian (Russia, Fiji) does, its pieces then at both edges whatever the projection or the
    // map's shape; then its largest ring's.
    // ponytail: over 180° of longitude tells a split; fit the rings on the largest one's side if its islands matter.
    private static (string D, (double X0, double Y0, double X1, double Y1) Box) PathData(
        GeoProjection projection, IReadOnlyList<IReadOnlyList<GeoPosition>> rings)
    {
        StringBuilder d = new();
        (double X0, double Y0, double X1, double Y1) all = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue), largest = all;
        (double west, double east) = (double.MaxValue, double.MinValue);
        foreach (IReadOnlyList<GeoPosition> ring in rings)
        {
            (double x0, double y0, double x1, double y1) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
            for (int i = 0; i < ring.Count; i++)
            {
                (west, east) = (Math.Min(west, ring[i].Longitude), Math.Max(east, ring[i].Longitude));
                (double x, double y) = projection.Project(ring[i]);
                (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
                d.Append(i == 0 ? 'M' : 'L').Append(MapFrame.F(x)).Append(',').Append(MapFrame.F(y));
            }

            d.Append('Z');
            all = (Math.Min(all.X0, x0), Math.Min(all.Y0, y0), Math.Max(all.X1, x1), Math.Max(all.Y1, y1));
            if (x1 >= x0 && (largest.X1 < largest.X0 || (x1 - x0) * (y1 - y0) > (largest.X1 - largest.X0) * (largest.Y1 - largest.Y0)))
            {
                largest = (x0, y0, x1, y1);
            }
        }

        return (d.ToString(), east - west > 180 ? largest : all);
    }
}
