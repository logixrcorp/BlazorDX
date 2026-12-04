using System.Globalization;
using BlazorDX.Primitives.Grid;

namespace BlazorDX.Demo.Client;

/// <summary>An order on the /slicers demo; <c>[GridRow]</c> generates its grid accessor.</summary>
[GridRow]
public sealed class SaleRow
{
    [GridColumn("Order", Order = 0)]
    public string Order { get; set; } = string.Empty;

    [GridColumn("Date", Order = 1, Format = "yyyy-MM-dd")]
    public DateOnly Date { get; set; }

    [GridColumn("Region", Order = 2)]
    public string Region { get; set; } = string.Empty;

    [GridColumn("Product", Order = 3)]
    public string Product { get; set; } = string.Empty;

    [GridColumn("Amount", Order = 4, Format = "N0")]
    public int Amount { get; set; }

    /// <summary>The /filter-url pages' regions and products.</summary>
    public static readonly string[] Regions = ["North", "South", "East", "West"];

    public static readonly string[] Products = ["Widgets", "Gadgets", "Gizmos", "Sprockets"];

    /// <summary>48 made-up orders for the /filter-url pages, the same on every load (as on /slicers).</summary>
    public static readonly IReadOnlyList<SaleRow> Sample = [.. Enumerable.Range(0, 48).Select(i => new SaleRow
    {
        Order = $"SO-{1001 + i}",
        Date = new DateOnly(2026, 1, 2).AddDays(i * 4),
        Region = Regions[i % 4],
        Product = Products[((i * 3) + (i / 4)) % 4],
        Amount = 100 + (i * 53 % 17 * 25) + (i % 4 * 60),
    })];

    /// <summary>The fields the /filter-url pages filter by, and each one's value of a row.</summary>
    public static readonly Dictionary<string, Func<SaleRow, string>> Keys = new()
    {
        ["Region"] = o => o.Region,
        ["Product"] = o => o.Product,
        ["Amount"] = o => o.Amount.ToString(CultureInfo.InvariantCulture),
    };
}
