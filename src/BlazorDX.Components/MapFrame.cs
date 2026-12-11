using System.Globalization;
using BlazorDX.Interop;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorDX.Components;

/// <summary>
/// The region or point a <see cref="DxMap"/> or <see cref="DxTileMap"/> was selected on, and the one their
/// <c>TooltipTemplate</c> shows, where <see cref="MultiSelect"/> is false.
/// </summary>
/// <param name="Id">The feature's id: a <see cref="Primitives.Geo.GeoFeature.Id"/>, a state's postal code, or a <see cref="MapPoint.Name"/>.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Value">Its value, or null when it has none.</param>
public readonly record struct MapSelectionEventArgs(string Id, string Name, double? Value)
{
    /// <summary>Whether Ctrl was held: Power BI's multi-select (see <see cref="ChartPointEventArgs.MultiSelect"/>).</summary>
    public bool MultiSelect { get; init; }
}

/// <summary>
/// One focusable thing on a map: a region (shaded by value) or a point (sized by value), with its
/// bounding box in the map's coordinates (what zooming to it fits; X1 &lt; X0 when it has no shape).
/// </summary>
internal readonly record struct MapMark(
    string Id, string Name, double? Value, bool IsPoint = false, (double X0, double Y0, double X1, double Y1) Box = default);

/// <summary>
/// What <see cref="DxMap"/> and <see cref="DxTileMap"/> share around their shapes: one tab stop
/// whose arrow keys move a virtual focus over the marks (<c>aria-activedescendant</c>, through the
/// charts' <see cref="ChartTip{T}"/>, so a mark shows its tooltip and Ctrl+H and Escape work as on a
/// chart) and whose letters jump to the next mark by name, a visible polite status line giving
/// the focused mark's name and value, a legend of the value classes, and a data table as the
/// non-visual alternative. Colour is never the only signal: every value is also text (status,
/// tooltip, table) and "no data" is a dashed border. A map that opts into zoom (<see cref="SetZoom"/>)
/// also zooms by wheel, buttons and keys and pans by drag and Shift+arrows, through the charts'
/// <see cref="ChartRectZoomPrimitive"/> over the viewBox.
/// </summary>
/// <param name="services">For the localized strings.</param>
/// <param name="arrow">
/// Where an arrow key moves the focus from mark index to mark index, when the marks have a layout
/// to move over (the tile map's grid); null steps through them in list order.
/// </param>
internal sealed class MapFrame(IServiceProvider services, Func<int, string, int>? arrow = null)
{
    private const int Classes = 5;
    private const double Step = 1.35;   // the charts' wheel and key step
    private const double DragSlop = 4;  // CSS pixels a press moves before it pans rather than clicks

    private readonly ChartSelectionPrimitive focus = new();
    private readonly string id = $"dx-map-{Guid.NewGuid():N}";
    private ChartTip<MapSelectionEventArgs>? tip;
    private IReadOnlyList<MapMark> marks = [];
    private double min;
    private double span;
    private bool shaded;
    private bool anyMissing;
    private DxStrings<DxMap>? s;
    private DxStrings<DxChartResources>? chartStrings;
    private ChartRectZoomPrimitive? zoom;   // null unless the map opted in
    private bool pressed;
    private bool dragged;
    private double pixelWidth;              // the SVG's rendered width, measured once per press
    private double downX;
    private double downY;
    private double lastX;   // where the pan has been applied up to
    private double lastY;
    private double atX;     // where the pointer is
    private double atY;
    private int activeAtPress = -1;

    private DxStrings<DxMap> S => s ??= new(services);

    // The charts' strings, for a field's name and its value (ChartSeries.Label).
    private DxStrings<DxChartResources> ChartStrings => chartStrings ??= new(services);

    private ChartTip<MapSelectionEventArgs> Tip => tip ??= new(focus, $"{id}-tip");

    /// <summary>The host's <c>Highlight</c>, by mark id: the marks it leaves out fade, the ones it holds are outlined.</summary>
    public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>The host's <c>Selected</c>, by mark id: outlined, named by a polite status, and <c>aria-pressed</c> where a mark is a button.</summary>
    public IReadOnlySet<string>? Selected { get; set; }

    /// <summary>The host's <c>FieldNames</c>: null labels a mark "Texas: 3", in the page's language.</summary>
    public IReadOnlyDictionary<ChartField, string>? FieldNames { get; set; }

    /// <summary>The map's <c>ValueFormat</c> and <c>Culture</c>, for its values, tooltips and legend.</summary>
    public string? ValueFormat { get; set; }

    public CultureInfo? Culture { get; set; }

    /// <summary>The host's <c>ShowTooltips</c>.</summary>
    public bool ShowTooltips { get; set; } = true;

    /// <summary>The host's <c>TooltipTemplate</c>.</summary>
    public RenderFragment<MapSelectionEventArgs>? Template { get; set; }

    /// <summary>The chart tooltip the map is drawn in, if any: the map is an image there, with no data table.</summary>
    public ChartTooltip? InTooltip { get; set; }

    /// <summary>
    /// Whether the shapes show their ids as text (the tile map's postal codes). A mark's label then holds the id too,
    /// "Texas TX: 3", so a tile that is a button is named by the text it shows (WCAG 2.5.3, Label in Name). Not in
    /// parentheses, which axe's label-content-name-mismatch reads past. With <see cref="FieldNames"/> the label starts
    /// with that text, "TX 3, State: Texas, Sales: 3", as a field's name between the code and the value would split it.
    /// </summary>
    public bool ShowsIds { get; init; }

    /// <summary>How many times the view is magnified: 1 when it shows the whole map.</summary>
    public double Scale => zoom is null ? 1 : zoom.X.DataMax / zoom.X.VisibleSpan;

    /// <summary>Turns zoom on or off for a map <paramref name="width"/> by <paramref name="height"/>.</summary>
    public void SetZoom(bool on, double width, double height)
    {
        zoom = on ? zoom ?? new() : null;
        zoom?.SetDomain(0, width, 0, height);
    }

    /// <summary>Shows the whole map again: a map calls it when it projects its shapes again (a new projection, size or shapes), as the old view's coordinates would then show another place.</summary>
    public void ResetZoom() => zoom?.Reset();

    public void SetMarks(IReadOnlyList<MapMark> value)
    {
        marks = value;
        focus.ClampTo(marks.Count);
        double[] values = [.. marks.Where(m => !m.IsPoint && m.Value is not null).Select(m => m.Value!.Value)];
        shaded = values.Length > 0;
        anyMissing = marks.Any(m => !m.IsPoint && m.Value is null);
        min = shaded ? values.Min() : 0;
        span = shaded ? values.Max() - min : 0;
    }

    private string MarkId(int index) => $"{id}-m{index}";

    /// <summary>The shape's classes: its own, its value class (regions only), its highlight or selection, and the focus ring.</summary>
    public string ClassOf(int index, string shape)
    {
        MapMark mark = marks[index];
        string css = (mark.IsPoint ? shape : $"{shape} {FillClass(mark.Value)}") + ChartSeries.Emphasis(Highlight, Selected, mark.Id);
        return focus.IsActive(index) ? css + " dx-map-active" : css;
    }

    public string LabelOf(MapMark mark)
    {
        if (FieldNames is not null)
        {
            string named = ChartSeries.Label(ChartStrings, FieldNames, (ChartField.Category, mark.Name), (ChartField.Y, ValueText(mark.Value)));
            string shown = mark.Value is null ? mark.Id : $"{mark.Id} {ValueText(mark.Value)}";   // the tile's text
            return ShowsIds ? $"{shown}, {named}" : named;
        }

        return S["MarkLabel", "{0}: {1}", ShowsIds ? $"{mark.Name} {mark.Id}" : mark.Name, ValueText(mark.Value)];
    }

    public string ValueText(double? value) =>
        value is { } v ? ChartSeries.Num(v, ValueFormat, Culture) : S["NoData", "No data"];

    /// <summary>
    /// Mark <paramref name="index"/>'s id, role, name and hover, and where the map selects its click and <c>aria-pressed</c>
    /// (<see cref="ChartTip{T}.Point"/>; the click that ends a drag-pan selects nothing). Uses nine sequence numbers.
    /// Returns whether the shape keeps its SVG <c>title</c>, which the map draws.
    /// </summary>
    public bool AddMark(RenderTreeBuilder builder, int sequence, ComponentBase owner, int index)
    {
        MapMark mark = marks[index];
        bool titled = Tip.Point(builder, sequence, owner, index, MarkId(index), new(mark.Id, mark.Name, mark.Value), LabelOf(mark), Template is not null);
        if (Tip.Selects)
        {
            ChartSeries.Pressed(builder, sequence + 8, Selected, mark.Id);
        }

        return titled;
    }

    /// <summary>
    /// The focused shape drawn again on top, so its whole outline shows over its neighbours, when
    /// it is one of marks <paramref name="first"/> to <paramref name="end"/> (exclusive). A map calls
    /// this after drawing those marks and before any layer the redrawn shape must not cover.
    /// </summary>
    public void AddRing(RenderTreeBuilder builder, int first, int end)
    {
        if (focus.HasActive && focus.ActiveIndex >= first && focus.ActiveIndex < end)
        {
            builder.OpenElement(70, "use");
            builder.AddAttribute(71, "class", "dx-map-ring");
            builder.AddAttribute(72, "href", "#" + MarkId(focus.ActiveIndex));
            builder.AddAttribute(73, "aria-hidden", "true");
            builder.CloseElement();
        }
    }

    /// <summary>
    /// The map. <paramref name="rendererInfo"/> is the host's <c>() =&gt; RendererInfo</c>: until the page is interactive,
    /// and in another chart's tooltip, the map is an image (<see cref="ChartTip{T}.Target"/>).
    /// </summary>
    public void Render(
        RenderTreeBuilder builder, ComponentBase owner, Func<RendererInfo> rendererInfo, string label, double width, double height,
        string? cssClass, EventCallback<MapSelectionEventArgs> onSelected, RenderFragment shapes)
    {
        builder.OpenElement(0, "div");
        string zoomClass = zoom is null ? string.Empty : zoom.IsZoomed ? " dx-map-zoomable dx-map-zoomed" : " dx-map-zoomable";
        builder.AddAttribute(1, "class", $"dx-map{zoomClass} {cssClass}".TrimEnd());

        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "id", id);
        builder.AddAttribute(4, "class", "dx-map-svg");
        string view = zoom is { } z
            ? $"{F(z.X.VisibleMin)} {F(z.Y.VisibleMin)} {F(z.X.VisibleSpan)} {F(z.Y.VisibleSpan)}"
            : $"0 0 {F(width)} {F(height)}";
        builder.AddAttribute(5, "viewBox", view);
        builder.AddAttribute(7, "aria-label", label);
        // The click that ends a drag-pan selects nothing. With no marks and no zoom no key does anything, so none is cancelled.
        // The diff takes an element's attributes in rising order: what follows takes numbers above Target's.
        Tip.Target(builder, 100, owner, rendererInfo, InTooltip, ShowTooltips, marks.Count, MarkId,
            select: onSelected.HasDelegate ? (i, multi) => dragged ? KeepActive() : SelectAsync(i, multi, onSelected) : null,
            onKey: marks.Count > 0 || zoom is not null ? OnKeyDownAsync : null);
        if (zoom is not null)
        {
            AddGestures(builder, owner);
        }

        builder.AddContent(19, shapes);
        builder.CloseElement();

        if (zoom is not null)
        {
            BuildZoomBar(builder, owner);
        }

        builder.OpenElement(20, "p");
        builder.AddAttribute(21, "class", "dx-map-status");
        builder.AddAttribute(22, "role", "status");
        if (focus.HasActive)
        {
            builder.AddContent(23, LabelOf(marks[focus.ActiveIndex]));
        }

        builder.CloseElement();
        ChartSeries.Announce(builder, 25, Selected, Highlight, id => marks.FirstOrDefault(m => m.Id == id).Name);

        if (shaded)
        {
            BuildLegend(builder);
        }

        if (marks.Count > 0 && InTooltip is null)   // in a tooltip its summary would be a tab stop
        {
            builder.OpenElement(40, "details");
            builder.AddAttribute(41, "class", "dx-map-data");
            builder.OpenElement(42, "summary");
            builder.AddContent(43, S["DataTable", "Data table"]);
            builder.CloseElement();
            BuildTable(builder, S["Regions", "Regions"], marks.Where(m => !m.IsPoint));
            BuildTable(builder, S["Points", "Points"], marks.Where(m => m.IsPoint));
            builder.CloseElement();
        }

        // Last, after the highest sequence number before it: in the middle, its coming and going made the diff draw the
        // zoom bar again, and a button pressed as the tooltip closed was gone before its click.
        Tip.Render(builder, 980, owner, MarkId(focus.TipIndex), Template);
        builder.CloseElement();
    }

    private void BuildLegend(RenderTreeBuilder builder)
    {
        builder.OpenElement(30, "ul");
        builder.AddAttribute(31, "class", "dx-map-legend");
        builder.AddAttribute(32, "aria-label", S["Legend", "Legend"]);
        for (int k = 0; k < Classes; k++)
        {
            LegendItem(builder, $"dx-map-c{k}",
                $"{ValueText(min + (span * k / Classes))} – {ValueText(min + (span * (k + 1) / Classes))}");
        }

        if (anyMissing)
        {
            LegendItem(builder, "dx-map-none", ValueText(null));
        }

        builder.CloseElement();
    }

    private static void LegendItem(RenderTreeBuilder builder, string fillClass, string text)
    {
        builder.OpenElement(33, "li");
        builder.OpenElement(34, "span");
        builder.AddAttribute(35, "class", $"dx-map-swatch {fillClass}");
        builder.AddAttribute(36, "aria-hidden", "true");
        builder.CloseElement();
        builder.AddContent(37, text);
        builder.CloseElement();
    }

    private void BuildTable(RenderTreeBuilder builder, string caption, IEnumerable<MapMark> rows)
    {
        if (!rows.Any())
        {
            return;
        }

        builder.OpenElement(50, "table");
        builder.AddAttribute(51, "class", "dx-map-table");
        builder.OpenElement(52, "caption");
        builder.AddContent(53, caption);
        builder.CloseElement();
        builder.OpenElement(54, "thead");
        builder.OpenElement(55, "tr");
        HeaderCell(builder, "col", S["ColumnName", "Name"]);
        HeaderCell(builder, "col", S["ColumnValue", "Value"]);
        builder.CloseElement();
        builder.CloseElement();
        builder.OpenElement(56, "tbody");
        foreach (MapMark mark in rows)
        {
            builder.OpenElement(57, "tr");
            HeaderCell(builder, "row", mark.Name);
            builder.OpenElement(58, "td");
            builder.AddContent(59, ValueText(mark.Value));
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }

    private static void HeaderCell(RenderTreeBuilder builder, string scope, string text)
    {
        builder.OpenElement(60, "th");
        builder.AddAttribute(61, "scope", scope);
        builder.AddContent(62, text);
        builder.CloseElement();
    }

    // ponytail: five equal-interval classes; quantile classes when skewed data hides its middle.
    private string FillClass(double? value) => value is { } v
        ? $"dx-map-c{(span == 0 ? Classes - 1 : Math.Clamp((int)((v - min) / span * Classes), 0, Classes - 1))}"
        : "dx-map-none";

    // Ctrl+H and Escape go to the tip first, as on a chart. Enter and Space go to it too, so they select, Ctrl+Enter and
    // Ctrl+Space multi-select, and the page keeps them, only where the map selects.
    private async Task OnKeyDownAsync(KeyboardEventArgs args)
    {
        int before = focus.ActiveIndex;
        dragged = false;   // a key ends no drag: Enter and Space select
        if (Tip.Toggle(args))
        {
            Reveal();   // the mark it shows: the first one, when none was active, or one a zoom or pan left outside the view
            return;
        }

        if (Tip.Escape(args) || (zoom is not null && ZoomKey(args)))
        {
            return;
        }

        if (arrow is not null && focus.HasActive && args.Key.StartsWith("Arrow", StringComparison.Ordinal))
        {
            Activate(arrow(focus.ActiveIndex, args.Key));
        }
        else if (args.Key is "Enter" or " ")
        {
            await Tip.KeyDownAsync(args);
        }
        else if (!focus.MoveActive(args.Key, marks.Count) && args.Key.Length == 1 && !args.CtrlKey && !args.AltKey && !args.MetaKey)
        {
            Typeahead(args.Key);
        }

        if (focus.ActiveIndex != before)
        {
            Reveal();
        }
    }

    // A letter moves to the next mark after the focused one whose name starts with it, wrapping, so
    // pressing it again cycles through them all. The listener never cancels a letter.
    // ponytail: one character per press; match a typed prefix ("new y") when cycling one letter gets too long.
    private void Typeahead(string key)
    {
        for (int step = 1; step <= marks.Count; step++)
        {
            int i = (focus.ActiveIndex + step) % marks.Count;
            if (marks[i].Name.StartsWith(key, StringComparison.CurrentCultureIgnoreCase))
            {
                Activate(i);
                return;
            }
        }
    }

    // A key other than the arrows ChartSelectionPrimitive moves by (the tile map's grid, a letter) made mark i the active
    // one: its tooltip shows, as at an arrow key.
    private void Activate(int index)
    {
        focus.SetActive(index, marks.Count, byPointer: false);
        focus.CloseTip();
        focus.ShowActiveTip();
    }

    // ChartTip has made the mark active before it raises this, on a click and on Enter or Space.
    private Task SelectAsync(int index, bool multi, EventCallback<MapSelectionEventArgs> onSelected)
    {
        MapMark mark = marks[index];
        return onSelected.InvokeAsync(new MapSelectionEventArgs(mark.Id, mark.Name, mark.Value) { MultiSelect = multi });
    }

    // The click that ends a drag-pan selects nothing and leaves the active mark where the press found it.
    private Task KeepActive()
    {
        if (activeAtPress < 0)
        {
            focus.ClearActive();
        }
        else
        {
            focus.SetActive(activeAtPress, marks.Count, byPointer: false);
        }

        return Task.CompletedTask;
    }

    // The wheel zooms (preventDefault, so only on a map that opted in, as the charts' Zoomable). A
    // press anywhere may become a drag that pans the zoomed view; the move handlers exist only
    // while a button is down, so hovering costs no events.
    private void AddGestures(RenderTreeBuilder builder, ComponentBase owner)
    {
        builder.AddAttribute(112, "onwheel", EventCallback.Factory.Create<WheelEventArgs>(owner, e => ZoomBy(e.DeltaY < 0 ? Step : 1 / Step)));
        builder.AddEventPreventDefaultAttribute(113, "onwheel", true);
        builder.AddAttribute(114, "onpointerdown", EventCallback.Factory.Create<PointerEventArgs>(owner, PressAsync));
        if (pressed)
        {
            builder.AddAttribute(115, "onpointermove", EventCallback.Factory.Create<PointerEventArgs>(owner, Drag));
            builder.AddAttribute(116, "onpointerup", EventCallback.Factory.Create(owner, Release));
            builder.AddAttribute(117, "onpointerleave", EventCallback.Factory.Create(owner, Release));
            builder.AddAttribute(118, "onpointercancel", EventCallback.Factory.Create(owner, Release));
        }
    }

    // Buttons, then the level as a polite status. None ever disappears or disables under the
    // pointer or focus, so focus never falls to the page; at a limit a press does nothing.
    private void BuildZoomBar(RenderTreeBuilder builder, ComponentBase owner)
    {
        builder.OpenElement(80, "div");
        builder.AddAttribute(81, "class", "dx-map-zoom");
        builder.AddAttribute(82, "role", "group");
        builder.AddAttribute(83, "aria-label", S["Zoom", "Zoom"]);
        ZoomButton(builder, owner, "+", S["ZoomIn", "Zoom in"], () => ZoomBy(Step));
        ZoomButton(builder, owner, "\u2212", S["ZoomOut", "Zoom out"], () => ZoomBy(1 / Step));
        ZoomButton(builder, owner, null, S["ResetZoom", "Reset zoom"], () => zoom!.Reset());
        if (focus.HasActive)
        {
            MapMark mark = marks[focus.ActiveIndex];
            ZoomButton(builder, owner, null, S["ZoomTo", "Zoom to {0}", mark.Name], () => ZoomTo(mark.Box));
        }

        builder.OpenElement(84, "span");
        builder.AddAttribute(85, "class", "dx-map-zoom-level");
        builder.AddAttribute(86, "role", "status");
        builder.AddContent(87, S["ZoomLevel", "Zoom {0}", Scale.ToString("P0", CultureInfo.CurrentCulture)]);
        builder.CloseElement();
        builder.CloseElement();
    }

    // A symbol button (+, minus) shows the symbol and is named by its label; the others show the label.
    private static void ZoomButton(RenderTreeBuilder builder, ComponentBase owner, string? symbol, string label, Action onClick)
    {
        builder.OpenElement(90, "button");
        builder.AddAttribute(91, "type", "button");
        builder.AddAttribute(92, "class", symbol is null ? "dx-map-zoom-btn" : "dx-map-zoom-btn dx-map-zoom-symbol");
        builder.AddAttribute(93, "onclick", EventCallback.Factory.Create(owner, onClick));
        if (symbol is null)
        {
            builder.AddContent(94, label);
        }
        else
        {
            builder.AddAttribute(95, "aria-label", label);
            builder.OpenElement(96, "span");
            builder.AddAttribute(97, "aria-hidden", "true");
            builder.AddContent(98, symbol);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private void ZoomBy(double factor) => zoom!.ZoomIn(factor);

    // Shift+arrows pan a tenth of the view (the plain arrows still move between marks); + and -,
    // or Ctrl+Up and Ctrl+Down, zoom; 0 or Ctrl+Home shows the whole map: DxScatterChart's keys,
    // less Ctrl with +, - and 0, which stay the browser's own zoom. North is up whatever the
    // page's direction, as the map is never mirrored.
    private bool ZoomKey(KeyboardEventArgs e)
    {
        ChartRectZoomPrimitive z = zoom!;
        switch (e.Key)
        {
            case "ArrowLeft" or "ArrowRight" or "ArrowUp" or "ArrowDown" when e.ShiftKey && !e.CtrlKey:
                z.PanByFraction(e.Key switch { "ArrowLeft" => -0.1, "ArrowRight" => 0.1, _ => 0 },
                    e.Key switch { "ArrowUp" => -0.1, "ArrowDown" => 0.1, _ => 0 });
                return true;
            case "+" or "=" when !e.CtrlKey && !e.AltKey && !e.MetaKey:
            case "ArrowUp" when e.CtrlKey:
                ZoomBy(Step);
                return true;
            case "-" or "_" when !e.CtrlKey && !e.AltKey && !e.MetaKey:
            case "ArrowDown" when e.CtrlKey:
                ZoomBy(1 / Step);
                return true;
            case "0" when !e.CtrlKey && !e.AltKey && !e.MetaKey:
            case "Home" when e.CtrlKey:
                z.Reset();
                return true;
            default:
                return false;
        }
    }

    // Fits the box with a tenth of margin each side, its short side grown to the map's shape so
    // both axes zoom alike, and slid inside the map rather than cut at its edge.
    private void ZoomTo((double X0, double Y0, double X1, double Y1) box)
    {
        ChartRectZoomPrimitive z = zoom!;
        if (box.X1 < box.X0)
        {
            return;
        }

        double width = z.X.DataMax, height = z.Y.DataMax;
        double w = Math.Max(box.X1 - box.X0, 1) * 1.2, h = Math.Max(box.Y1 - box.Y0, 1) * 1.2;
        (w, h) = w / h > width / height ? (w, w * height / width) : (h * width / height, h);
        (w, h) = (Math.Min(w, width), Math.Min(h, height));
        double left = Math.Clamp(((box.X0 + box.X1) / 2) - (w / 2), 0, width - w);
        double top = Math.Clamp(((box.Y0 + box.Y1) / 2) - (h / 2), 0, height - h);
        z.ZoomToBox(left, left + w, top, top + h);
    }

    // The keys never leave the focused mark wholly outside a zoomed view (WCAG 2.4.11): one that
    // is gets centred, at the same zoom. A bubble is tested at the size it is drawn, its box (at
    // 100%) shrunk about its centre by the zoom.
    // ponytail: tests the bounding box; a mark whose box shows but whose shape does not stays hidden.
    private void Reveal()
    {
        if (zoom is not { IsZoomed: true } z || !focus.HasActive)
        {
            return;
        }

        MapMark mark = marks[focus.ActiveIndex];
        (double X0, double Y0, double X1, double Y1) b = mark.Box;
        if (mark.IsPoint)
        {
            double inset = (b.X1 - b.X0) * (1 - (1 / Scale)) / 2;
            b = (b.X0 + inset, b.Y0 + inset, b.X1 - inset, b.Y1 - inset);
        }

        if (b.X1 >= b.X0 && (b.X1 < z.X.VisibleMin || b.X0 > z.X.VisibleMax || b.Y1 < z.Y.VisibleMin || b.Y0 > z.Y.VisibleMax))
        {
            z.X.PanBy(((b.X0 + b.X1) / 2) - ((z.X.VisibleMin + z.X.VisibleMax) / 2));
            z.Y.PanBy(((b.Y0 + b.Y1) / 2) - ((z.Y.VisibleMin + z.Y.VisibleMax) / 2));
            focus.ShowActiveTip();   // as ChartTip.Reveal: Ctrl+H on a mark the pan brings back shows its tooltip
        }
    }

    // The move handlers go on with the render this press causes, before the width is measured:
    // moves and a release during the measurement are kept, and land once it does.
    private async Task PressAsync(PointerEventArgs e)
    {
        (dragged, activeAtPress) = (false, focus.ActiveIndex);
        if (!zoom!.IsZoomed)
        {
            return;   // nothing to pan: the whole map shows
        }

        pressed = true;
        (downX, downY, lastX, lastY, atX, atY) = (e.ClientX, e.ClientY, e.ClientX, e.ClientY, e.ClientX, e.ClientY);
        pixelWidth = 0;
        pixelWidth = services.GetService<IChartZoomInterop>() is { } js ? await js.MeasureWidthAsync(id) : 0;
        Pan();
    }

    // Past the slop a press is a drag, measured or not, so the click that ends it selects nothing.
    private void Drag(PointerEventArgs e)
    {
        if (pressed)
        {
            (atX, atY) = (e.ClientX, e.ClientY);
            dragged |= Math.Abs(atX - downX) + Math.Abs(atY - downY) >= DragSlop;
            Pan();
        }
    }

    // Grab and drag: the content follows the pointer. The view keeps the map's shape, so one
    // scale serves both axes.
    // ponytail: the pan ends where the pointer leaves the map; the charts' full-window overlay if that bites.
    private void Pan()
    {
        if (!dragged || pixelWidth <= 0)
        {
            return;
        }

        double perPixel = zoom!.X.VisibleSpan / pixelWidth;
        zoom.X.PanBy(-(atX - lastX) * perPixel);
        zoom.Y.PanBy(-(atY - lastY) * perPixel);
        (lastX, lastY) = (atX, atY);
    }

    private void Release() => pressed = false;

    internal static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}
