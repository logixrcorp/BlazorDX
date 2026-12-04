using BlazorDX.Primitives.Grid;

namespace BlazorDX.Demo.Client;

/// <summary>An order on the /dashboard demo; <c>[GridRow]</c> generates its grid accessor.</summary>
[GridRow]
public sealed class OrderRow
{
    [GridColumn("Order", Order = 0)]
    public string Order { get; set; } = string.Empty;

    [GridColumn("Region", Order = 1)]
    public string Region { get; set; } = string.Empty;

    [GridColumn("Product", Order = 2)]
    public string Product { get; set; } = string.Empty;

    [GridColumn("Amount", Order = 3, Format = "N0")]
    public int Amount { get; set; }
}
