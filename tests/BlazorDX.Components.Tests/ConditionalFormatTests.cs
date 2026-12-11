using System.Globalization;
using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Grid;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

[GridRow]
public sealed class GrowthRow
{
    [GridColumn("Growth")] public double Growth { get; set; }
}

/// <summary>
/// <see cref="ConditionalFormat"/> on <see cref="DxDataGrid{TRow}"/> columns and the <see cref="DxPivotGrid{TRow}"/>
/// measure: data bars, colour scales, icon sets and thresholds, with the text contrast checked by
/// this file's own WCAG formula rather than the component's.
/// </summary>
public sealed class ConditionalFormatTests : AsyncBunitContext
{
    private static readonly List<WidgetRow> Rows =
    [
        new() { Name = "Alpha", Quantity = 10 },
        new() { Name = "Beta", Quantity = 20 },
        new() { Name = "Gamma", Quantity = 30 },
    ];

    public ConditionalFormatTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        Services.AddLocalization();
    }

    private IRenderedComponent<DxDataGrid<WidgetRow>> Grid(ConditionalFormat format, IReadOnlyList<WidgetRow>? rows = null) =>
        Render<DxDataGrid<WidgetRow>>(parameters => parameters
            .Add(g => g.Items, rows ?? Rows)
            .Add(g => g.Accessor, new WidgetRowGridAccessor())
            .Add(g => g.ViewportHeight, 5000)   // every row rendered, none virtualized away
            .Add(g => g.ConditionalFormats, new Dictionary<int, ConditionalFormat> { [1] = format }));

    // The Quantity cells, in row order.
    private static List<IElement> QuantityCells(IRenderedComponent<DxDataGrid<WidgetRow>> grid) =>
        [.. grid.FindAll(".dx-grid-body .dx-grid-row").Select(row => row.QuerySelectorAll("[role=gridcell]")[1])];

    [Fact]
    public void A_data_bar_runs_from_zero_and_keeps_the_value_as_text()
    {
        List<IElement> cells = QuantityCells(Grid(new ConditionalFormat { DataBar = true }));

        Assert.Equal(["inline-size:33.3%", "inline-size:66.7%", "inline-size:100%"],
            cells.Select(cell => cell.QuerySelector(".dx-cf-bar")!.GetAttribute("style")));
        Assert.All(cells, cell => Assert.Equal("true", cell.QuerySelector(".dx-cf-bar")!.GetAttribute("aria-hidden")));
        Assert.Equal(["10", "20", "30"], cells.Select(cell => cell.TextContent));
    }

    [Fact]
    public void A_three_colour_scale_puts_the_middle_colour_at_the_middle_of_the_range()
    {
        List<IElement> cells = QuantityCells(Grid(new ConditionalFormat { ColorScale = ["#ff0000", "#ffff00", "#00ff00"] }));

        Assert.Equal(["#ff0000", "#ffff00", "#00ff00"], cells.Select(cell => Colours(cell).Background));
        Assert.All(cells, cell => Assert.Contains("dx-cf", cell.ClassList));
    }

    // Growth from 0 is infinite. It takes the last colour, and the others share the scale without it.
    [Fact]
    public void An_infinite_value_takes_the_end_of_a_colour_scale()
    {
        IRenderedComponent<DxDataGrid<GrowthRow>> grid = Render<DxDataGrid<GrowthRow>>(parameters => parameters
            .Add(g => g.Items, [new() { Growth = 1 }, new() { Growth = 2 }, new() { Growth = double.PositiveInfinity }])
            .Add(g => g.Accessor, new GrowthRowGridAccessor())
            .Add(g => g.ConditionalFormats, new Dictionary<int, ConditionalFormat> { [0] = new() { ColorScale = ["#ff0000", "#00ff00"] } }));

        Assert.Equal(["#ff0000", "#00ff00", "#00ff00"],
            grid.FindAll(".dx-grid-body [role=gridcell]").Select(cell => Colours(cell).Background));
    }

    [Theory]
    [InlineData("#000000", "#ffffff")]
    [InlineData("#767676", "#777777")]   // both sides of where black and white text cross over
    [InlineData("#2563eb", "#dc2626")]
    [InlineData("#f8696b", "#63be7b")]
    [InlineData("#1e293b", "#e2e8f0")]   // the dark theme's surface and text
    public void Every_coloured_cell_keeps_its_text_at_4_5_to_1(string low, string high)
    {
        List<WidgetRow> rows = [.. Enumerable.Range(0, 101).Select(i => new WidgetRow { Name = $"R{i}", Quantity = i })];

        List<IElement> cells = QuantityCells(Grid(new ConditionalFormat { ColorScale = [low, high] }, rows));

        Assert.Equal(101, cells.Count);
        Assert.All(cells, cell =>
        {
            (string background, string text) = Colours(cell);
            double ratio = Contrast(background, text);
            Assert.True(ratio >= 4.5, $"{text} on {background} is {ratio:0.00}:1");
        });
        Assert.Equal(low, Colours(cells[0]).Background);
        Assert.Equal(high, Colours(cells[100]).Background);
    }

    [Fact]
    public void An_icon_set_shows_a_shape_per_third_and_names_it_for_screen_readers()
    {
        using CultureScope scope = CultureScope.Invariant();
        List<IElement> cells = QuantityCells(Grid(new ConditionalFormat { IconSet = true }));

        Assert.Equal(["▼", "●", "▲"], cells.Select(cell => cell.QuerySelector(".dx-cf-icon")!.TextContent));
        Assert.All(cells, cell => Assert.Equal("true", cell.QuerySelector(".dx-cf-icon")!.GetAttribute("aria-hidden")));
        Assert.Equal([", Low", ", Medium", ", High"], cells.Select(cell => cell.QuerySelector(".dx-cf-sr")!.TextContent));
    }

    [Fact]
    public void Thresholds_add_bold_class_colour_and_a_spoken_rule_to_matching_cells_only()
    {
        using CultureScope scope = CultureScope.Invariant();
        List<IElement> cells = QuantityCells(Grid(new ConditionalFormat
        {
            Thresholds =
            [
                new(ThresholdOperator.GreaterThan, 25) { Color = "#dc2626" },
                new(ThresholdOperator.LessThan, 15) { CssClass = "low" },
                new(ThresholdOperator.Between, 15, 25) { Label = "on target" },
            ],
        }));

        Assert.All(cells, cell => Assert.Contains("dx-cf-match", cell.ClassList));
        Assert.Contains("low", cells[0].ClassList);
        Assert.Equal(", below 15", cells[0].QuerySelector(".dx-cf-sr")!.TextContent);
        Assert.Equal(", on target", cells[1].QuerySelector(".dx-cf-sr")!.TextContent);
        Assert.Equal(", above 25", cells[2].QuerySelector(".dx-cf-sr")!.TextContent);
        Assert.Equal("#dc2626", Colours(cells[2]).Background);
        Assert.True(Contrast(Colours(cells[2]).Background, Colours(cells[2]).Text) >= 4.5);
        Assert.DoesNotContain("background", cells[0].GetAttribute("style") ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cell_no_rule_touches_and_a_text_column_render_plain()
    {
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render<DxDataGrid<WidgetRow>>(parameters => parameters
            .Add(g => g.Items, Rows)
            .Add(g => g.Accessor, new WidgetRowGridAccessor())
            .Add(g => g.ConditionalFormats, new Dictionary<int, ConditionalFormat>
            {
                [0] = new() { DataBar = true, IconSet = true },   // Name: no numbers
                [1] = new() { Thresholds = [new(ThresholdOperator.GreaterThan, 25) { Color = "#dc2626" }] },
            }));

        // Only Gamma (30) matches; Alpha and Beta, and every Name cell, carry no formatting.
        Assert.Single(grid.FindAll(".dx-cf"));
        Assert.Equal("30", grid.Find(".dx-cf").TextContent.Split(',')[0]);
    }

    [Fact]
    public void Min_and_Max_fix_the_range()
    {
        List<IElement> cells = QuantityCells(Grid(new ConditionalFormat { DataBar = true, Min = 0, Max = 60 }));

        Assert.Equal("inline-size:50%", cells[2].QuerySelector(".dx-cf-bar")!.GetAttribute("style"));
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#ff0000;background-image:url(x)")]
    public void A_colour_that_is_not_hex_is_refused_not_written_into_the_style(string colour)
    {
        Assert.Throws<ArgumentException>(() => Grid(new ConditionalFormat { ColorScale = [colour, "#ffffff"] }));
    }

    [Fact]
    public void The_labels_are_German_under_a_German_culture()
    {
        using CultureScope _ = CultureScope.For("de-DE");

        List<IElement> cells = QuantityCells(Grid(new ConditionalFormat
        {
            IconSet = true,
            Thresholds = [new(ThresholdOperator.GreaterThan, 25.5)],
        }));

        Assert.Equal(", Hoch, über 25,5", cells[2].QuerySelector(".dx-cf-sr")!.TextContent);
    }

    [Fact]
    public void The_pivot_formats_its_innermost_cells_over_their_own_range_and_leaves_subtotals_and_totals_plain()
    {
        List<GeoSaleRow> sales =
        [
            new() { Region = "Europe", Country = "Germany", City = "Berlin", Tier = "Pro", Amount = 100 },
            new() { Region = "Europe", Country = "Germany", City = "Munich", Tier = "Pro", Amount = 60 },
            new() { Region = "Europe", Country = "France", City = "Lyon", Tier = "Pro", Amount = 10 },
        ];

        IRenderedComponent<DxPivotGrid<GeoSaleRow>> pivot = Render<DxPivotGrid<GeoSaleRow>>(parameters => parameters
            .Add(p => p.Items, sales)
            .Add(p => p.Accessor, new GeoSaleRowGridAccessor())
            .Add(p => p.RowFields, [0, 1, 2])
            .Add(p => p.ColumnField, 3)
            .Add(p => p.ValueField, 4)
            .Add(p => p.ConditionalFormat, new ConditionalFormat { IconSet = true }));

        // Subtotal rows (Europe 170, Germany 160, France 10), the Total column and the totals row stay plain.
        Assert.All(pivot.FindAll("tr.dx-pivot-subtotal td, td.dx-pivot-total, tfoot td"),
            cell => Assert.DoesNotContain("dx-cf", cell.ClassList));

        // The three city cells range 10..100 among themselves; Germany's 160 would otherwise top the scale.
        Dictionary<string, string> icons = pivot.FindAll("td.dx-cf").ToDictionary(
            cell => cell.TextContent.Split(',')[0][1..], cell => cell.QuerySelector(".dx-cf-icon")!.TextContent);
        Assert.Equal(new Dictionary<string, string> { ["100"] = "▲", ["60"] = "●", ["10"] = "▼" }, icons);
    }

    [Fact]
    public void Under_nested_columns_the_pivot_leaves_subtotal_columns_plain_and_ranges_the_leaf_cells_only()
    {
        List<QuarterSaleRow> sales =
        [
            new() { Region = "Europe", Country = "Germany", Year = "2024", Quarter = "Q1", Amount = 100 },
            new() { Region = "Europe", Country = "Germany", Year = "2024", Quarter = "Q2", Amount = 60 },
            new() { Region = "Europe", Country = "France", Year = "2024", Quarter = "Q1", Amount = 10 },
        ];

        IRenderedComponent<DxPivotGrid<QuarterSaleRow>> pivot = Render<DxPivotGrid<QuarterSaleRow>>(parameters => parameters
            .Add(p => p.Items, sales)
            .Add(p => p.Accessor, new QuarterSaleRowGridAccessor())
            .Add(p => p.RowFields, [0, 1])       // Region > Country
            .Add(p => p.ColumnFields, [2, 3])    // Year > Quarter
            .Add(p => p.ValueField, 4)
            .Add(p => p.ConditionalFormat, new ConditionalFormat { IconSet = true }));

        Assert.Equal("treegrid", pivot.Find("table").GetAttribute("role"));   // the rows keep their treegrid
        Assert.All(pivot.FindAll("td.dx-pivot-subtotal, tr.dx-pivot-subtotal td, td.dx-pivot-total, tfoot td"),
            cell => Assert.DoesNotContain("dx-cf", cell.ClassList));

        // Germany's 2024 subtotal (160) would top the scale; the leaf cells range 10..100 among themselves.
        Dictionary<string, string> icons = pivot.FindAll("td.dx-cf").ToDictionary(
            cell => cell.TextContent.Split(',')[0][1..], cell => cell.QuerySelector(".dx-cf-icon")!.TextContent);
        Assert.Equal(new Dictionary<string, string> { ["100"] = "▲", ["60"] = "●", ["10"] = "▼" }, icons);

        pivot.FindAll(".dx-pivot-tools button")[3].Click();   // Collapse all columns: only subtotal columns are left
        Assert.Empty(pivot.FindAll("td.dx-cf"));
    }

    private static (string Background, string Text) Colours(IElement cell)
    {
        Dictionary<string, string> style = (cell.GetAttribute("style") ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split(':', 2))
            .ToDictionary(pair => pair[0].Trim(), pair => pair[1].Trim());
        return (style["background-color"], style["color"]);
    }

    // WCAG 2.2 contrast ratio, written out here independently of ConditionalFormatter.
    private static double Contrast(string a, string b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double[] c = [.. Enumerable.Range(0, 3).Select(i =>
        {
            double v = int.Parse(hex.AsSpan(1 + (i * 2), 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        })];
        return (0.2126 * c[0]) + (0.7152 * c[1]) + (0.0722 * c[2]);
    }
}
