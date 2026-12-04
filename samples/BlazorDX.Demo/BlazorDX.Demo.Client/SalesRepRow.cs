using BlazorDX.Primitives.Grid;

namespace BlazorDX.Demo.Client;

/// <summary>A sales rep on the /formatting demo; <c>[GridRow]</c> generates its grid accessor.</summary>
[GridRow]
public sealed class SalesRepRow
{
    [GridColumn("Rep", Order = 0)]
    public string Rep { get; set; } = string.Empty;

    [GridColumn("Revenue", Order = 1, Format = "N0")]
    public int Revenue { get; set; }

    [GridColumn("Margin %", Order = 2)]
    public int Margin { get; set; }

    [GridColumn("Growth %", Order = 3)]
    public int Growth { get; set; }

    [GridColumn("Returns %", Order = 4)]
    public int Returns { get; set; }

    /// <summary>Twelve made-up reps, the same on every load.</summary>
    public static IReadOnlyList<SalesRepRow> Sample() =>
    [
        .. new (string Rep, int Revenue, int Margin, int Growth, int Returns)[]
        {
            ("Avery", 182000, 31, 14, 2), ("Blake", 96000, 18, -6, 7), ("Casey", 143000, 24, 3, 4),
            ("Devon", 61000, 9, -12, 9), ("Emery", 210000, 35, 21, 1), ("Finley", 125000, 22, 8, 3),
            ("Harper", 77000, 14, -2, 6), ("Jordan", 158000, 27, 11, 2), ("Kendall", 104000, 19, 0, 5),
            ("Logan", 89000, 12, -4, 8), ("Morgan", 171000, 29, 17, 1), ("Quinn", 132000, 21, 5, 4),
        }.Select(r => new SalesRepRow { Rep = r.Rep, Revenue = r.Revenue, Margin = r.Margin, Growth = r.Growth, Returns = r.Returns }),
    ];
}
