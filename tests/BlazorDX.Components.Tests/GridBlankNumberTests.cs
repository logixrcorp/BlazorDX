using BlazorDX.Primitives.Grid;
using Xunit;

namespace BlazorDX.Components.Tests;

[GridRow]
public sealed class BlankNumberRow
{
    [GridColumn("Units", Order = 0)] public int? Units { get; set; }
    [GridColumn("Price", Order = 1)] public decimal? Price { get; set; }
    [GridColumn("Rank", Order = 2)] public long Rank { get; set; }
}

/// <summary>A blank number is no value (NaN), not 0: totals skip it, and 10 and a blank have a mean of 10.</summary>
public sealed class GridBlankNumberTests
{
    private static readonly BlankNumberRowGridAccessor Accessor = new();

    [Fact]
    public void A_blank_number_has_no_value()
    {
        BlankNumberRow row = new() { Rank = 7 };

        Assert.True(double.IsNaN(Accessor.GetCellValue(row, 0)));
        Assert.True(double.IsNaN(Accessor.GetCellValue(row, 1)));
        Assert.Equal(7, Accessor.GetCellValue(row, 2));
    }

    [Fact]
    public void A_number_keeps_its_value()
    {
        BlankNumberRow row = new() { Units = -3, Price = 12.5m };

        Assert.Equal(-3, Accessor.GetCellValue(row, 0));
        Assert.Equal(12.5, Accessor.GetCellValue(row, 1));
    }
}
