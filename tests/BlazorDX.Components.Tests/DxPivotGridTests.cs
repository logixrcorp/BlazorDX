using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Grid;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>A demo row for the pivot tests: City × Tier with a numeric value.</summary>
[GridRow]
public sealed class SaleRow
{
    [GridColumn("City", Order = 0)]
    public string City { get; set; } = string.Empty;

    [GridColumn("Tier", Order = 1)]
    public string Tier { get; set; } = string.Empty;

    [GridColumn("Amount", Order = 2)]
    public int Amount { get; set; }
}

/// <summary>A demo row for the pivot hierarchy tests: Region &gt; Country &gt; City × Tier.</summary>
[GridRow]
public sealed class GeoSaleRow
{
    [GridColumn("Region", Order = 0)]
    public string Region { get; set; } = string.Empty;

    [GridColumn("Country", Order = 1)]
    public string Country { get; set; } = string.Empty;

    [GridColumn("City", Order = 2)]
    public string City { get; set; } = string.Empty;

    [GridColumn("Tier", Order = 3)]
    public string Tier { get; set; } = string.Empty;

    [GridColumn("Amount", Order = 4)]
    public int Amount { get; set; }
}

/// <summary>A demo row for the pivot column hierarchy tests: Region &gt; Country × Year &gt; Quarter.</summary>
[GridRow]
public sealed class QuarterSaleRow
{
    [GridColumn("Region", Order = 0)]
    public string Region { get; set; } = string.Empty;

    [GridColumn("Country", Order = 1)]
    public string Country { get; set; } = string.Empty;

    [GridColumn("Year", Order = 2)]
    public string Year { get; set; } = string.Empty;

    [GridColumn("Quarter", Order = 3)]
    public string Quarter { get; set; } = string.Empty;

    [GridColumn("Amount", Order = 4)]
    public int Amount { get; set; }
}

/// <summary>Cross-tab bucketing + aggregation + totals (managed compute backend).</summary>
public sealed class DxPivotGridTests : AsyncBunitContext
{
    public DxPivotGridTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
    }

    private static List<SaleRow> Sales() =>
    [
        new() { City = "Austin", Tier = "Free", Amount = 10 },
        new() { City = "Austin", Tier = "Pro", Amount = 20 },
        new() { City = "Austin", Tier = "Free", Amount = 5 },
        new() { City = "Berlin", Tier = "Pro", Amount = 100 },
    ];

    private IRenderedComponent<DxPivotGrid<SaleRow>> Render(GridAggregateKind agg = GridAggregateKind.Sum) =>
        Render<DxPivotGrid<SaleRow>>(parameters => parameters
            .Add(p => p.Items, Sales())
            .Add(p => p.Accessor, new SaleRowGridAccessor())
            .Add(p => p.RowField, 0)        // City
            .Add(p => p.ColumnField, 1)     // Tier
            .Add(p => p.ValueField, 2)      // Amount
            .Add(p => p.Aggregate, agg));

    [Fact]
    public void Renders_distinct_row_and_column_keys()
    {
        IRenderedComponent<DxPivotGrid<SaleRow>> pivot = Render();

        // 2 cities (rows) + a totals row.
        Assert.Equal(2, pivot.FindAll("tbody tr").Count);
        Assert.Contains("Austin", pivot.Markup);
        Assert.Contains("Berlin", pivot.Markup);
        // Column headers: Free, Pro, + Total.
        Assert.Contains("Free", pivot.Markup);
        Assert.Contains("Pro", pivot.Markup);
    }

    [Fact]
    public void Sum_aggregates_cells_correctly()
    {
        IRenderedComponent<DxPivotGrid<SaleRow>> pivot = Render();

        // Austin/Free = 10 + 5 = 15.
        var austinRow = pivot.FindAll("tbody tr")[0];
        var cells = austinRow.QuerySelectorAll(".dx-pivot-cell");
        Assert.Equal("15", cells[0].TextContent);   // Free
        Assert.Equal("20", cells[1].TextContent);   // Pro
        Assert.Equal("35", cells[2].TextContent);   // row total (15 + 20)
    }

    [Fact]
    public void Grand_total_sums_every_value()
    {
        IRenderedComponent<DxPivotGrid<SaleRow>> pivot = Render();

        // 10 + 20 + 5 + 100 = 135.
        Assert.Equal("135", pivot.Find(".dx-pivot-grand").TextContent);
    }

    [Fact]
    public void Mean_totals_aggregate_raw_values_not_cell_means()
    {
        IRenderedComponent<DxPivotGrid<SaleRow>> pivot = Render(GridAggregateKind.Mean);

        // Austin mean over raw 10, 20, 5 = 11.67 (not the mean of cell means).
        var austinRow = pivot.FindAll("tbody tr")[0];
        string rowTotal = austinRow.QuerySelectorAll(".dx-pivot-cell")[2].TextContent;
        Assert.Equal("11.67", rowTotal);
    }

    [Fact]
    public void Empty_cell_renders_blank()
    {
        IRenderedComponent<DxPivotGrid<SaleRow>> pivot = Render();

        // Berlin has no "Free" sales -> that cell is blank.
        var berlinRow = pivot.FindAll("tbody tr")[1];
        Assert.Equal(string.Empty, berlinRow.QuerySelectorAll(".dx-pivot-cell")[0].TextContent);
    }

    [Fact]
    public void Caption_names_the_aggregate_value_field_and_backend()
    {
        IRenderedComponent<DxPivotGrid<SaleRow>> pivot = Render();

        string caption = pivot.Find(".dx-pivot-caption").TextContent;
        Assert.Contains("Sum of Amount", caption);
        Assert.Contains("Managed C#", caption);
    }

    // Captured from DxPivotGrid on b0c2b19, before row hierarchies: one row field renders exactly as it did.
    private const string FlatMarkupOnB0c2b19 =
        "<table class=\"dx-pivot\"><caption class=\"dx-pivot-caption\">Sum of Amount · Managed C#</caption>" +
        "<thead><tr><th class=\"dx-pivot-corner\" scope=\"col\">City \\ Tier</th><th class=\"dx-pivot-colhead\" scope=\"col\">Free</th>" +
        "<th class=\"dx-pivot-colhead\" scope=\"col\">Pro</th><th class=\"dx-pivot-colhead dx-pivot-total\" scope=\"col\">Total</th></tr></thead>" +
        "<tbody><tr><th class=\"dx-pivot-rowhead\" scope=\"row\">Austin</th><td class=\"dx-pivot-cell\">15</td><td class=\"dx-pivot-cell\">20</td>" +
        "<td class=\"dx-pivot-cell dx-pivot-total\">35</td></tr><tr><th class=\"dx-pivot-rowhead\" scope=\"row\">Berlin</th>" +
        "<td class=\"dx-pivot-cell\"></td><td class=\"dx-pivot-cell\">100</td><td class=\"dx-pivot-cell dx-pivot-total\">100</td></tr></tbody>" +
        "<tfoot><tr><th class=\"dx-pivot-rowhead dx-pivot-total\" scope=\"row\">Total</th><td class=\"dx-pivot-cell dx-pivot-total\">15</td>" +
        "<td class=\"dx-pivot-cell dx-pivot-total\">120</td><td class=\"dx-pivot-cell dx-pivot-grand\">135</td></tr></tfoot></table>";

    [Fact]
    public void One_row_field_renders_exactly_as_before_row_hierarchies()
    {
        Assert.Equal(FlatMarkupOnB0c2b19, Render().Markup);
    }

    private static List<GeoSaleRow> GeoSales() =>
    [
        new() { Region = "Europe", Country = "Germany", City = "Berlin", Tier = "Free", Amount = 10 },
        new() { Region = "Europe", Country = "Germany", City = "Munich", Tier = "Pro", Amount = 20 },
        new() { Region = "Europe", Country = "France", City = "Paris", Tier = "Pro", Amount = 30 },
        new() { Region = "America", Country = "USA", City = "Austin", Tier = "Free", Amount = 5 },
    ];

    private IRenderedComponent<DxPivotGrid<GeoSaleRow>> RenderHierarchy() =>
        Render<DxPivotGrid<GeoSaleRow>>(parameters => parameters
            .Add(p => p.Items, GeoSales())
            .Add(p => p.Accessor, new GeoSaleRowGridAccessor())
            .Add(p => p.RowFields, [0, 1, 2])   // Region > Country > City
            .Add(p => p.ColumnField, 3)          // Tier
            .Add(p => p.ValueField, 4));         // Amount

    private static string Label(IElement row) => row.QuerySelector("th")!.TextContent.TrimStart('▾', '▸');

    private static string[] Labels(IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot) =>
        pivot.FindAll("tbody tr").Select(Label).ToArray();

    private static IElement Row(IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot, string label) =>
        pivot.FindAll("tbody tr").Single(row => Label(row) == label);

    private static string Active(IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot)
    {
        string id = pivot.Find("[role=treegrid]").GetAttribute("aria-activedescendant")!;
        return Label(pivot.FindAll("tbody tr").Single(row => row.Id == id));
    }

    private static void Key(IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot, string key) =>
        pivot.Find("[role=treegrid]").KeyDown(new KeyboardEventArgs { Key = key });

    // Captured from DxPivotGrid on c370216, before column hierarchies: nested rows (with conditional formatting)
    // over one column field render exactly as they did. ACTIVE stands for the per-instance active-row id.
    private const string NestedRowsMarkupOnC370216 =
        "<div class=\"dx-pivot-tools\"><button type=\"button\" class=\"dx-btn dx-btn-secondary\" blazor:onclick=\"1\">Expand all</button>" +
        "<button type=\"button\" class=\"dx-btn dx-btn-secondary\" blazor:onclick=\"2\">Collapse all</button>" +
        "<span class=\"dx-pivot-sr\" role=\"status\" aria-live=\"polite\"></span></div>" +
        "<table class=\"dx-pivot\" role=\"treegrid\" tabindex=\"0\" aria-activedescendant=\"ACTIVE\" blazor:onkeydown=\"3\" data-dx-nav-keys=\"\">" +
        "<caption class=\"dx-pivot-caption\">Sum of Amount · Managed C#</caption><thead><tr>" +
        "<th class=\"dx-pivot-corner\" scope=\"col\">Region › Country › City \\ Tier</th><th class=\"dx-pivot-colhead\" scope=\"col\">Free</th>" +
        "<th class=\"dx-pivot-colhead\" scope=\"col\">Pro</th><th class=\"dx-pivot-colhead dx-pivot-total\" scope=\"col\">Total</th></tr></thead>" +
        "<tbody><tr class=\"dx-pivot-subtotal dx-grid-row-active\" id=\"ACTIVE\" aria-level=\"1\" aria-expanded=\"true\" blazor:onclick=\"4\">" +
        "<th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:0\">" +
        "<button type=\"button\" class=\"dx-tree-toggle\" tabindex=\"-1\" aria-label=\"Collapse America\" blazor:onclick=\"5\">▾</button>America</th>" +
        "<td class=\"dx-pivot-cell\">5</td><td class=\"dx-pivot-cell\"></td><td class=\"dx-pivot-cell dx-pivot-total\">5</td></tr>" +
        "<tr class=\"dx-pivot-subtotal\" aria-level=\"2\" aria-expanded=\"true\" blazor:onclick=\"6\">" +
        "<th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:1\">" +
        "<button type=\"button\" class=\"dx-tree-toggle\" tabindex=\"-1\" aria-label=\"Collapse USA\" blazor:onclick=\"7\">▾</button>USA</th>" +
        "<td class=\"dx-pivot-cell\">5</td><td class=\"dx-pivot-cell\"></td><td class=\"dx-pivot-cell dx-pivot-total\">5</td></tr>" +
        "<tr aria-level=\"3\" blazor:onclick=\"8\"><th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:2\">" +
        "<span class=\"dx-tree-spacer\" aria-hidden=\"true\"></span>Austin</th><td class=\"dx-pivot-cell dx-cf\">" +
        "<span class=\"dx-cf-icon\" aria-hidden=\"true\">▼</span>5<span class=\"dx-cf-sr\">, Low</span></td><td class=\"dx-pivot-cell\"></td>" +
        "<td class=\"dx-pivot-cell dx-pivot-total\">5</td></tr>" +
        "<tr class=\"dx-pivot-subtotal\" aria-level=\"1\" aria-expanded=\"true\" blazor:onclick=\"9\">" +
        "<th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:0\">" +
        "<button type=\"button\" class=\"dx-tree-toggle\" tabindex=\"-1\" aria-label=\"Collapse Europe\" blazor:onclick=\"10\">▾</button>Europe</th>" +
        "<td class=\"dx-pivot-cell\">10</td><td class=\"dx-pivot-cell\">50</td><td class=\"dx-pivot-cell dx-pivot-total\">60</td></tr>" +
        "<tr class=\"dx-pivot-subtotal\" aria-level=\"2\" aria-expanded=\"true\" blazor:onclick=\"11\">" +
        "<th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:1\">" +
        "<button type=\"button\" class=\"dx-tree-toggle\" tabindex=\"-1\" aria-label=\"Collapse France\" blazor:onclick=\"12\">▾</button>France</th>" +
        "<td class=\"dx-pivot-cell\"></td><td class=\"dx-pivot-cell\">30</td><td class=\"dx-pivot-cell dx-pivot-total\">30</td></tr>" +
        "<tr aria-level=\"3\" blazor:onclick=\"13\"><th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:2\">" +
        "<span class=\"dx-tree-spacer\" aria-hidden=\"true\"></span>Paris</th><td class=\"dx-pivot-cell\"></td><td class=\"dx-pivot-cell dx-cf\">" +
        "<span class=\"dx-cf-icon\" aria-hidden=\"true\">▲</span>30<span class=\"dx-cf-sr\">, High</span></td>" +
        "<td class=\"dx-pivot-cell dx-pivot-total\">30</td></tr>" +
        "<tr class=\"dx-pivot-subtotal\" aria-level=\"2\" aria-expanded=\"true\" blazor:onclick=\"14\">" +
        "<th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:1\">" +
        "<button type=\"button\" class=\"dx-tree-toggle\" tabindex=\"-1\" aria-label=\"Collapse Germany\" blazor:onclick=\"15\">▾</button>Germany</th>" +
        "<td class=\"dx-pivot-cell\">10</td><td class=\"dx-pivot-cell\">20</td><td class=\"dx-pivot-cell dx-pivot-total\">30</td></tr>" +
        "<tr aria-level=\"3\" blazor:onclick=\"16\"><th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:2\">" +
        "<span class=\"dx-tree-spacer\" aria-hidden=\"true\"></span>Berlin</th><td class=\"dx-pivot-cell dx-cf\">" +
        "<span class=\"dx-cf-icon\" aria-hidden=\"true\">▼</span>10<span class=\"dx-cf-sr\">, Low</span></td><td class=\"dx-pivot-cell\"></td>" +
        "<td class=\"dx-pivot-cell dx-pivot-total\">10</td></tr><tr aria-level=\"3\" blazor:onclick=\"17\">" +
        "<th class=\"dx-pivot-rowhead\" scope=\"row\" style=\"--dx-pivot-depth:2\"><span class=\"dx-tree-spacer\" aria-hidden=\"true\">" +
        "</span>Munich</th><td class=\"dx-pivot-cell\"></td><td class=\"dx-pivot-cell dx-cf\">" +
        "<span class=\"dx-cf-icon\" aria-hidden=\"true\">●</span>20<span class=\"dx-cf-sr\">, Medium</span></td>" +
        "<td class=\"dx-pivot-cell dx-pivot-total\">20</td></tr></tbody><tfoot><tr>" +
        "<th class=\"dx-pivot-rowhead dx-pivot-total\" scope=\"row\">Total</th><td class=\"dx-pivot-cell dx-pivot-total\">15</td>" +
        "<td class=\"dx-pivot-cell dx-pivot-total\">50</td><td class=\"dx-pivot-cell dx-pivot-grand\">65</td></tr></tfoot></table>";

    [Fact]
    public void One_column_field_under_nested_rows_renders_exactly_as_before_column_hierarchies()
    {
        IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot = Render<DxPivotGrid<GeoSaleRow>>(parameters => parameters
            .Add(p => p.Items, GeoSales())
            .Add(p => p.Accessor, new GeoSaleRowGridAccessor())
            .Add(p => p.RowFields, [0, 1, 2])
            .Add(p => p.ColumnField, 3)
            .Add(p => p.ValueField, 4)
            .Add(p => p.ConditionalFormat, new ConditionalFormat { IconSet = true }));

        string id = pivot.Find("[role=treegrid]").GetAttribute("aria-activedescendant")!;
        Assert.Equal(NestedRowsMarkupOnC370216, pivot.Markup.Replace(id, "ACTIVE", StringComparison.Ordinal));
    }

    [Fact]
    public void Nested_row_fields_render_a_treegrid_expanded_with_a_subtotal_per_level()
    {
        IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot = RenderHierarchy();

        Assert.Equal("0", pivot.Find("table[role=treegrid]").GetAttribute("tabindex"));
        Assert.Equal("Region › Country › City \\ Tier", pivot.Find(".dx-pivot-corner").TextContent);
        Assert.Equal(
            ["America", "USA", "Austin", "Europe", "France", "Paris", "Germany", "Berlin", "Munich"],
            Labels(pivot));

        IElement europe = Row(pivot, "Europe");
        Assert.Equal("1", europe.GetAttribute("aria-level"));
        Assert.Equal("true", europe.GetAttribute("aria-expanded"));
        Assert.Equal(["10", "50", "60"], europe.QuerySelectorAll("td").Select(td => td.TextContent));   // Free, Pro, total

        IElement germany = Row(pivot, "Germany");
        Assert.Equal("2", germany.GetAttribute("aria-level"));
        Assert.Equal(["10", "20", "30"], germany.QuerySelectorAll("td").Select(td => td.TextContent));

        IElement berlin = Row(pivot, "Berlin");
        Assert.Equal("3", berlin.GetAttribute("aria-level"));
        Assert.Null(berlin.GetAttribute("aria-expanded"));   // a leaf
        Assert.Equal("65", pivot.Find(".dx-pivot-grand").TextContent);
    }

    [Fact]
    public void The_treegrid_marks_its_nav_keys_instead_of_trapping_Tab()
    {
        IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot = RenderHierarchy();

        // Arrows, Home and End move the active row and would scroll the page; data-dx-nav-keys has the
        // library's one listener cancel those, while a blanket keydown preventDefault would trap Tab.
        Assert.True(pivot.Find("table[role=treegrid]").HasAttribute("data-dx-nav-keys"));
        Assert.DoesNotContain("onkeydown:preventDefault", pivot.Markup, StringComparison.Ordinal);
        Assert.False(Render().Find("table").HasAttribute("data-dx-nav-keys"));   // one row field: no keys, no mark
    }

    [Fact]
    public void A_twisty_collapses_and_expands_its_node()
    {
        IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot = RenderHierarchy();

        IElement toggle = Row(pivot, "Europe").QuerySelector(".dx-tree-toggle")!;
        Assert.Equal("Collapse Europe", toggle.GetAttribute("aria-label"));
        toggle.Click();

        Assert.Equal(["America", "USA", "Austin", "Europe"], Labels(pivot));
        Assert.Equal("false", Row(pivot, "Europe").GetAttribute("aria-expanded"));
        Assert.Equal("Expand Europe", Row(pivot, "Europe").QuerySelector(".dx-tree-toggle")!.GetAttribute("aria-label"));

        Row(pivot, "Europe").QuerySelector(".dx-tree-toggle")!.Click();
        Assert.Equal(9, pivot.FindAll("tbody tr").Count);
    }

    [Fact]
    public void Collapse_all_and_expand_all_are_announced_and_keep_the_active_row_on_its_ancestor()
    {
        IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot = RenderHierarchy();
        Row(pivot, "Berlin").Click();
        Assert.Equal("Berlin", Active(pivot));

        pivot.FindAll(".dx-pivot-tools button")[1].Click();   // Collapse all
        Assert.Equal(["America", "Europe"], Labels(pivot));
        Assert.Equal("Europe", Active(pivot));
        Assert.Equal("All rows collapsed", pivot.Find(".dx-pivot-tools [role=status]").TextContent);

        pivot.FindAll(".dx-pivot-tools button")[0].Click();   // Expand all
        Assert.Equal(9, pivot.FindAll("tbody tr").Count);
        Assert.Equal("Europe", Active(pivot));
        Assert.Equal("All rows expanded", pivot.Find(".dx-pivot-tools [role=status]").TextContent);
    }

    [Fact]
    public void Right_and_left_expand_collapse_and_move_between_levels()
    {
        IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot = RenderHierarchy();
        Assert.Equal("America", Active(pivot));

        Key(pivot, "ArrowLeft");    // collapses America
        Assert.Equal("false", Row(pivot, "America").GetAttribute("aria-expanded"));
        Assert.Equal(7, pivot.FindAll("tbody tr").Count);

        Key(pivot, "ArrowRight");   // expands it
        Assert.Equal("true", Row(pivot, "America").GetAttribute("aria-expanded"));

        Key(pivot, "ArrowRight");   // into its first child
        Key(pivot, "ArrowDown");
        Assert.Equal("Austin", Active(pivot));

        Key(pivot, "ArrowLeft");    // a leaf climbs to its parent
        Assert.Equal("USA", Active(pivot));

        Key(pivot, "End");
        Assert.Equal("Munich", Active(pivot));
        Key(pivot, "Home");
        Assert.Equal("America", Active(pivot));
    }

    private static List<QuarterSaleRow> QuarterSales() =>
    [
        new() { Region = "Europe", Country = "Germany", Year = "2024", Quarter = "Q1", Amount = 10 },
        new() { Region = "Europe", Country = "Germany", Year = "2024", Quarter = "Q2", Amount = 20 },
        new() { Region = "Europe", Country = "France", Year = "2025", Quarter = "Q1", Amount = 30 },
        new() { Region = "America", Country = "USA", Year = "2025", Quarter = "Q2", Amount = 5 },
    ];

    private IRenderedComponent<DxPivotGrid<QuarterSaleRow>> RenderColumnHierarchy() =>
        Render<DxPivotGrid<QuarterSaleRow>>(parameters => parameters
            .Add(p => p.Items, QuarterSales())
            .Add(p => p.Accessor, new QuarterSaleRowGridAccessor())
            .Add(p => p.RowField, 1)                 // Country
            .Add(p => p.ColumnFields, [2, 3])        // Year > Quarter
            .Add(p => p.ValueField, 4));             // Amount

    // Each header row as "text:colspan x rowspan", the disclosure glyph dropped.
    private static string[][] Heads(IRenderedComponent<DxPivotGrid<QuarterSaleRow>> pivot) =>
        pivot.FindAll("thead tr").Select(row => row.QuerySelectorAll("th").Select(th =>
            $"{th.TextContent.TrimStart('▾', '▸')}:{th.GetAttribute("colspan") ?? "1"}x{th.GetAttribute("rowspan") ?? "1"}").ToArray()).ToArray();

    private static string[] Cells(IRenderedComponent<DxPivotGrid<QuarterSaleRow>> pivot, string country) =>
        pivot.FindAll("tbody tr").Single(row => row.QuerySelector("th")!.TextContent == country)
            .QuerySelectorAll("td").Select(td => td.TextContent).ToArray();

    [Fact]
    public void Nested_column_fields_render_header_rows_with_spans_and_a_subtotal_column_per_parent()
    {
        IRenderedComponent<DxPivotGrid<QuarterSaleRow>> pivot = RenderColumnHierarchy();

        Assert.Equal(
            [
                ["Country \\ Year › Quarter:1x2", "2024:2x1", "2024 Total:1x2", "2025:2x1", "2025 Total:1x2", "Total:1x2"],
                ["Q1:1x1", "Q2:1x1", "Q1:1x1", "Q2:1x1"],
            ],
            Heads(pivot));
        Assert.Equal(["", "", "", "30", "", "30", "30"], Cells(pivot, "France"));
        Assert.Equal(["10", "20", "30", "", "", "", "30"], Cells(pivot, "Germany"));
        Assert.Equal(["", "", "", "", "5", "5", "5"], Cells(pivot, "USA"));
        Assert.Equal(["10", "20", "30", "30", "5", "35", "65"], pivot.FindAll("tfoot td").Select(td => td.TextContent));

        // A subtotal column is bold, like a subtotal row; the leaves are not.
        Assert.Equal([false, false, true, false, false, true],
            pivot.FindAll("tbody tr")[1].QuerySelectorAll("td").SkipLast(1).Select(td => td.ClassList.Contains("dx-pivot-subtotal")));
        Assert.Null(pivot.Find("table").GetAttribute("role"));   // flat rows stay a plain table
    }

    [Fact]
    public void A_column_header_button_collapses_its_node_to_its_subtotal_column_and_announces_it()
    {
        IRenderedComponent<DxPivotGrid<QuarterSaleRow>> pivot = RenderColumnHierarchy();

        IElement year = pivot.FindAll("thead button")[0];
        Assert.False(year.HasAttribute("tabindex"));   // a native button in Tab order
        Assert.Equal("true", year.GetAttribute("aria-expanded"));
        year.Click();

        Assert.Equal(
            [
                ["Country \\ Year › Quarter:1x2", "2024:1x2", "2025:2x1", "2025 Total:1x2", "Total:1x2"],
                ["Q1:1x1", "Q2:1x1"],
            ],
            Heads(pivot));
        Assert.Equal(["30", "", "", "", "30"], Cells(pivot, "Germany"));
        Assert.Equal("false", pivot.FindAll("thead button")[0].GetAttribute("aria-expanded"));
        Assert.Equal("Column 2024 collapsed", pivot.Find(".dx-pivot-tools [role=status]").TextContent);

        pivot.FindAll("thead button")[0].Click();
        Assert.Equal(7, Cells(pivot, "Germany").Length);
        Assert.Equal("Column 2024 expanded", pivot.Find(".dx-pivot-tools [role=status]").TextContent);
    }

    [Fact]
    public void Arrow_keys_on_a_column_button_leave_the_row_tree_alone()
    {
        IRenderedComponent<DxPivotGrid<QuarterSaleRow>> pivot = Render<DxPivotGrid<QuarterSaleRow>>(parameters => parameters
            .Add(p => p.Items, QuarterSales())
            .Add(p => p.Accessor, new QuarterSaleRowGridAccessor())
            .Add(p => p.RowFields, [0, 1])           // Region > Country: a treegrid
            .Add(p => p.ColumnFields, [2, 3])
            .Add(p => p.ValueField, 4));
        string Rows() => pivot.Find("[role=treegrid]").GetAttribute("aria-activedescendant") + " " +
            string.Join(",", pivot.FindAll("tbody tr").Select(row => row.GetAttribute("aria-expanded")));
        string before = Rows();

        foreach (string key in new[] { "ArrowLeft", "ArrowDown", "End" })
        {
            // The button stops keydown, so it never bubbles to the treegrid's handler.
            Assert.Throws<MissingEventHandlerException>(() =>
                pivot.FindAll("thead button")[0].KeyDown(new KeyboardEventArgs { Key = key }));
        }

        Assert.Equal(before, Rows());
    }

    [Fact]
    public void Collapse_all_columns_and_expand_all_columns_are_announced()
    {
        IRenderedComponent<DxPivotGrid<QuarterSaleRow>> pivot = RenderColumnHierarchy();
        Assert.Equal(["Expand all columns", "Collapse all columns"], pivot.FindAll(".dx-pivot-tools button").Select(b => b.TextContent));

        pivot.FindAll(".dx-pivot-tools button")[1].Click();
        Assert.Equal([["Country \\ Year › Quarter:1x1", "2024:1x1", "2025:1x1", "Total:1x1"]], Heads(pivot));
        Assert.Equal(["30", "", "30"], Cells(pivot, "Germany"));
        Assert.Equal("All columns collapsed", pivot.Find(".dx-pivot-tools [role=status]").TextContent);

        pivot.FindAll(".dx-pivot-tools button")[0].Click();
        Assert.Equal(2, Heads(pivot).Length);
        Assert.Equal("All columns expanded", pivot.Find(".dx-pivot-tools [role=status]").TextContent);
    }

    // GR-05: keys that differ only in case are one row or column, as they are one group in DxDataGrid,
    // so the rows and columns add up to the totals.
    [Fact]
    public void Keys_that_differ_only_in_case_are_one_row_and_one_column()
    {
        IRenderedComponent<DxPivotGrid<SaleRow>> pivot = Render<DxPivotGrid<SaleRow>>(parameters => parameters
            .Add(p => p.Items, [
                new() { City = "east", Tier = "Gold", Amount = 5 },
                new() { City = "East", Tier = "gold", Amount = 10 },
                new() { City = "West", Tier = "Gold", Amount = 1 }])
            .Add(p => p.Accessor, new SaleRowGridAccessor())
            .Add(p => p.RowField, 0)
            .Add(p => p.ColumnField, 1)
            .Add(p => p.ValueField, 2));

        Assert.Equal(["Gold", "Total"], pivot.FindAll("th.dx-pivot-colhead").Select(th => th.TextContent));
        Assert.Equal(["east 15 15", "West 1 1"], pivot.FindAll("tbody tr").Select(row =>
            $"{row.QuerySelector("th")!.TextContent} {string.Join(" ", row.QuerySelectorAll("td").Select(td => td.TextContent))}"));
        Assert.Equal("16", pivot.Find(".dx-pivot-grand").TextContent);

        IRenderedComponent<DxPivotGrid<GeoSaleRow>> nested = Render<DxPivotGrid<GeoSaleRow>>(parameters => parameters
            .Add(p => p.Items, [
                new() { Region = "Europe", Country = "Germany", City = "Berlin", Tier = "Gold", Amount = 10 },
                new() { Region = "europe", Country = "France", City = "Paris", Tier = "Gold", Amount = 5 }])
            .Add(p => p.Accessor, new GeoSaleRowGridAccessor())
            .Add(p => p.RowFields, [0, 1, 2])
            .Add(p => p.ColumnField, 3)
            .Add(p => p.ValueField, 4));

        Assert.Equal(["Europe", "France", "Paris", "Germany", "Berlin"], Labels(nested));
        Assert.Equal(["15", "15"], Row(nested, "Europe").QuerySelectorAll("td").Select(td => td.TextContent));
    }
}
