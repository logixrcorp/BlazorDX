using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A tile map of the United States: the 50 states and DC as equal squares on a fixed grid, each
/// roughly where it sits on the map, shaded by value. Needs no boundary data, and every state is
/// the same size, so small states read as clearly as large ones.
/// </summary>
/// <remarks>
/// Each tile shows its postal code and value as text. The keyboard model, status line, legend and
/// data table are <see cref="DxMap"/>'s, except that an arrow key moves to the nearest tile on that
/// side of the grid (Down from Vermont is Rhode Island). The grid is not mirrored under
/// <c>dir="rtl"</c>, so neither are the arrows: Left is always west. Home and End go to the first
/// and last tile, row by row, and a letter to the next state by name. State names are localized.
/// Styles: dx-map.css.
/// </remarks>
public sealed class DxTileMap : ComponentBase
{
    private const int Tile = 48;
    private const int Step = Tile + 4;
    private const int Columns = 11;
    private const int Rows = 8;

    // The tile grid, row by row (north to south), west to east within a row.
    private static readonly (string Code, int Row, int Col)[] Layout =
    [
        ("AK", 0, 0), ("ME", 0, 10),
        ("VT", 1, 9), ("NH", 1, 10),
        ("WA", 2, 0), ("ID", 2, 1), ("MT", 2, 2), ("ND", 2, 3), ("MN", 2, 4), ("IL", 2, 5), ("WI", 2, 6),
        ("MI", 2, 7), ("NY", 2, 8), ("RI", 2, 9), ("MA", 2, 10),
        ("OR", 3, 0), ("NV", 3, 1), ("WY", 3, 2), ("SD", 3, 3), ("IA", 3, 4), ("IN", 3, 5), ("OH", 3, 6),
        ("PA", 3, 7), ("NJ", 3, 8), ("CT", 3, 9),
        ("CA", 4, 0), ("UT", 4, 1), ("CO", 4, 2), ("NE", 4, 3), ("MO", 4, 4), ("KY", 4, 5), ("WV", 4, 6),
        ("VA", 4, 7), ("MD", 4, 8), ("DE", 4, 9),
        ("AZ", 5, 1), ("NM", 5, 2), ("KS", 5, 3), ("AR", 5, 4), ("TN", 5, 5), ("NC", 5, 6), ("SC", 5, 7),
        ("DC", 5, 8),
        ("OK", 6, 3), ("LA", 6, 4), ("MS", 6, 5), ("AL", 6, 6), ("GA", 6, 7),
        ("HI", 7, 0), ("TX", 7, 3), ("FL", 7, 8),
    ];

    private MapFrame? frame;
    private List<MapMark> marks = [];

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxMap>? s;

    private DxStrings<DxMap> S => s ??= new(Services);

    private MapFrame Frame => frame ??= new(Services, Spatial);

    /// <summary>Values keyed by two-letter postal code ("CA", "DC"). A state without one shows "No data".</summary>
    [Parameter] public IReadOnlyDictionary<string, double>? Values { get; set; }

    /// <summary>The map's accessible name, e.g. "Subscriptions by state".</summary>
    [Parameter] public string? Label { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>Raised on a click, or Enter/Space on the focused tile; <see cref="MapSelectionEventArgs.Id"/> is the postal code.</summary>
    [Parameter] public EventCallback<MapSelectionEventArgs> OnSelected { get; set; }

    /// <summary>
    /// The regions and points to highlight, by <see cref="MapSelectionEventArgs.Id"/>: the rest fade and
    /// these are outlined (see <see cref="DxBarChart.Highlight"/>); a polite status names them.
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Highlight { get; set; }

    /// <summary>
    /// The selected regions and points, by the same ids: outlined, and named by a polite status
    /// (see <see cref="DxBarChart.Selected"/>; a region is an image inside the map's one tab stop, so
    /// the status says it, not <c>aria-pressed</c>).
    /// </summary>
    [Parameter] public IReadOnlySet<string>? Selected { get; set; }

    protected override void OnParametersSet()
    {
        marks = [.. Layout.Select(t => new MapMark(t.Code, StateName(t.Code),
            Values is not null && Values.TryGetValue(t.Code, out double v) && double.IsFinite(v) ? v : null))];
        Frame.SetMarks(marks);
        (Frame.Highlight, Frame.Selected) = (Highlight, Selected);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder) =>
        Frame.Render(builder, this, Label ?? S["TileMapLabel", "Tile map of the United States"],
            (Columns * Step) - 4, (Rows * Step) - 4, Class, OnSelected, BuildTiles);

    private void BuildTiles(RenderTreeBuilder builder)
    {
        for (int i = 0; i < Layout.Length; i++)
        {
            (string code, int row, int col) = Layout[i];
            double x = col * Step, y = row * Step;
            string label = Frame.LabelOf(marks[i]);

            // The group is the mark, so the focus ring (a <use> of it) redraws the tile's text too.
            // An img, so it may carry its name (WebKit refuses one on a role-less shape); not a
            // button, whose name would have to contain the visible state code (WCAG 2.5.3).
            builder.OpenElement(0, "g");
            builder.AddAttribute(1, "id", Frame.MarkId(i));
            builder.AddAttribute(2, "class", Frame.ClassOf(i, "dx-map-tile"));
            builder.AddAttribute(13, "role", "img");
            builder.AddAttribute(3, "aria-label", label);
            Frame.AddClick(builder, 4, this, i, OnSelected);
            builder.OpenElement(5, "title");
            builder.AddContent(6, label);
            builder.CloseElement();
            builder.OpenElement(7, "rect");
            builder.AddAttribute(8, "x", MapFrame.F(x));
            builder.AddAttribute(9, "y", MapFrame.F(y));
            builder.AddAttribute(10, "width", Tile);
            builder.AddAttribute(11, "height", Tile);
            builder.AddAttribute(12, "rx", 4);
            builder.CloseElement();
            TileText(builder, x, y + 20, "dx-map-tile-code", code);
            if (marks[i].Value is { } value)
            {
                TileText(builder, x, y + 36, "dx-map-tile-value", Frame.ValueText(value));
            }

            builder.CloseElement();
        }

        Frame.AddRing(builder, 0, marks.Count);
    }

    // The nearest tile on the arrow's side, a step across counting double, so a tile straight down
    // beats one down and over; ties go to the first in row order. No tile on that side: stay.
    private static int Spatial(int from, string key)
    {
        (int down, int right) = key switch { "ArrowUp" => (-1, 0), "ArrowDown" => (1, 0), "ArrowLeft" => (0, -1), _ => (0, 1) };
        int best = from, bestCost = int.MaxValue;
        for (int i = 0; i < Layout.Length; i++)
        {
            int rows = Layout[i].Row - Layout[from].Row, cols = Layout[i].Col - Layout[from].Col;
            int along = (rows * down) + (cols * right);
            int cost = along + (2 * Math.Abs((rows * right) + (cols * down)));
            if (along > 0 && cost < bestCost)
            {
                (best, bestCost) = (i, cost);
            }
        }

        return best;
    }

    private static void TileText(RenderTreeBuilder builder, double x, double y, string cssClass, string text)
    {
        builder.OpenElement(20, "text");
        builder.AddAttribute(21, "class", cssClass);
        builder.AddAttribute(22, "x", MapFrame.F(x + (Tile / 2.0)));
        builder.AddAttribute(23, "y", MapFrame.F(y));
        builder.AddAttribute(24, "text-anchor", "middle");
        builder.AddAttribute(25, "aria-hidden", "true");
        builder.AddContent(26, text);
        builder.CloseElement();
    }

    private string StateName(string code) => code switch
    {
        "AL" => S["StateAL", "Alabama"],
        "AK" => S["StateAK", "Alaska"],
        "AZ" => S["StateAZ", "Arizona"],
        "AR" => S["StateAR", "Arkansas"],
        "CA" => S["StateCA", "California"],
        "CO" => S["StateCO", "Colorado"],
        "CT" => S["StateCT", "Connecticut"],
        "DE" => S["StateDE", "Delaware"],
        "DC" => S["StateDC", "District of Columbia"],
        "FL" => S["StateFL", "Florida"],
        "GA" => S["StateGA", "Georgia"],
        "HI" => S["StateHI", "Hawaii"],
        "ID" => S["StateID", "Idaho"],
        "IL" => S["StateIL", "Illinois"],
        "IN" => S["StateIN", "Indiana"],
        "IA" => S["StateIA", "Iowa"],
        "KS" => S["StateKS", "Kansas"],
        "KY" => S["StateKY", "Kentucky"],
        "LA" => S["StateLA", "Louisiana"],
        "ME" => S["StateME", "Maine"],
        "MD" => S["StateMD", "Maryland"],
        "MA" => S["StateMA", "Massachusetts"],
        "MI" => S["StateMI", "Michigan"],
        "MN" => S["StateMN", "Minnesota"],
        "MS" => S["StateMS", "Mississippi"],
        "MO" => S["StateMO", "Missouri"],
        "MT" => S["StateMT", "Montana"],
        "NE" => S["StateNE", "Nebraska"],
        "NV" => S["StateNV", "Nevada"],
        "NH" => S["StateNH", "New Hampshire"],
        "NJ" => S["StateNJ", "New Jersey"],
        "NM" => S["StateNM", "New Mexico"],
        "NY" => S["StateNY", "New York"],
        "NC" => S["StateNC", "North Carolina"],
        "ND" => S["StateND", "North Dakota"],
        "OH" => S["StateOH", "Ohio"],
        "OK" => S["StateOK", "Oklahoma"],
        "OR" => S["StateOR", "Oregon"],
        "PA" => S["StatePA", "Pennsylvania"],
        "RI" => S["StateRI", "Rhode Island"],
        "SC" => S["StateSC", "South Carolina"],
        "SD" => S["StateSD", "South Dakota"],
        "TN" => S["StateTN", "Tennessee"],
        "TX" => S["StateTX", "Texas"],
        "UT" => S["StateUT", "Utah"],
        "VT" => S["StateVT", "Vermont"],
        "VA" => S["StateVA", "Virginia"],
        "WA" => S["StateWA", "Washington"],
        "WV" => S["StateWV", "West Virginia"],
        "WI" => S["StateWI", "Wisconsin"],
        _ => S["StateWY", "Wyoming"],
    };
}
