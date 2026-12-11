using System.Globalization;
using BlazorDX.Primitives.Grid;

namespace BlazorDX.Demo.Client;

/// <summary>One state's sales of one product through one channel in one month, for the sales report (/sales). Made up.</summary>
[GridRow]
public sealed class RetailSale
{
    [GridColumn("Category", Order = 0)] public string Category { get; set; } = string.Empty;
    [GridColumn("Product", Order = 1)] public string Product { get; set; } = string.Empty;
    [GridColumn("Quarter", Order = 2)] public string Quarter { get; set; } = string.Empty;
    [GridColumn("Revenue, $K", Order = 3, Format = "#,##0,.0")] public double Revenue { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public string State { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public double Cost { get; set; }
    public double Units { get; set; }
    public double Returned { get; set; }
}

/// <summary>A product's year, for the sales report's table.</summary>
[GridRow]
public sealed class RetailProduct
{
    [GridColumn("Product", Order = 0)] public string Product { get; set; } = string.Empty;
    [GridColumn("Category", Order = 1)] public string Category { get; set; } = string.Empty;
    [GridColumn("Revenue, $K", Order = 2, Format = "#,##0,.0")] public double Revenue { get; set; }
    [GridColumn("Margin %", Order = 3, Format = "N1")] public double Margin { get; set; }
    [GridColumn("Growth %", Order = 4, Format = "N1")] public double Growth { get; set; }
    [GridColumn("Returns %", Order = 5, Format = "N1")] public double Returns { get; set; }
}

/// <summary>The sales report's made-up data: two years of monthly sales by state, product and channel (about 33,000 rows).</summary>
public static class RetailData
{
    public static readonly string[] Regions = ["Midwest", "Northeast", "South", "West"];
    public static readonly string[] Channels = ["Stores", "Online", "Partners"];
    public static readonly string[] Quarters = ["Q1", "Q2", "Q3", "Q4"];

    /// <summary>Share is of all sales, Margin and Returns are rates, Growth is on last year, Peak is the season's best month.</summary>
    public static readonly (string Category, string Color, string Product, double Share, double Margin, double Growth, double Returns, int Peak)[] Catalog =
    [
        ("Home", "#00805a", "Bedding", .17, .31, .09, .034, 11), ("Home", "#00805a", "Kitchen", .13, .38, .14, .021, 12), ("Home", "#00805a", "Lighting", .08, .42, .05, .018, 11),
        ("Outdoor", "#d97706", "Garden", .14, .29, .17, .026, 5), ("Outdoor", "#d97706", "Camping", .11, .34, .22, .031, 7), ("Outdoor", "#d97706", "Cycling", .09, .24, -.04, .042, 6),
        ("Apparel", "#2563eb", "Jackets", .12, .46, .11, .071, 11), ("Apparel", "#2563eb", "Shoes", .10, .41, -.07, .088, 9), ("Apparel", "#2563eb", "Bags", .06, .52, .19, .029, 12),
    ];

    public static readonly string[] Categories = [.. Catalog.Select(p => p.Category).Distinct()];

    private static readonly (double Share, double Growth)[] ChannelMix = [(.52, -.06), (.36, .12), (.12, -.04)];

    private static readonly (string State, double Size, string Region)[] States =
    [
        .. new (string Region, string List)[]
        {
            ("Midwest", "IL 13 OH 12 MI 10 IN 7 MO 6 WI 6 MN 6 IA 3 KS 3 NE 2 SD 1 ND 1"),
            ("Northeast", "NY 20 PA 13 NJ 9 MA 7 CT 4 NH 2 ME 2 RI 1 VT 1"),
            ("South", "TX 30 FL 22 GA 11 NC 11 VA 9 TN 7 MD 6 SC 5 AL 5 LA 5 KY 5 OK 4 AR 3 MS 3 WV 2 DE 1 DC 1"),
            ("West", "CA 39 WA 8 AZ 7 CO 6 OR 4 UT 3 NV 3 NM 2 ID 2 HI 2 MT 1 AK 1 WY 1"),
        }.SelectMany(r => r.List.Split(' ').Chunk(2).Select(s => (s[0], double.Parse(s[1], CultureInfo.InvariantCulture), r.Region))),
    ];

    public static readonly IReadOnlyList<RetailSale> Sales = Generate();

    // Fixed formulas, not random numbers, so the server and the browser draw the same report.
    private static List<RetailSale> Generate()
    {
        List<RetailSale> rows = [];
        double size = States.Sum(s => s.Size);
        foreach (int year in new[] { 2024, 2025 })
        {
            for (int month = 1; month <= 12; month++)
            {
                foreach ((string state, double weight, string region) in States)
                {
                    for (int p = 0; p < Catalog.Length; p++)
                    {
                        var item = Catalog[p];
                        bool now = year == 2025;
                        double season = 1 + (.28 * Math.Cos((month - item.Peak) * Math.PI / 6));
                        double local = (((state[0] * 37) + (state[1] * 11)) % 21 / 100.0) - .10 + (region == "West" ? .05 : region == "Midwest" ? -.03 : 0);
                        double grown = now ? 1 + item.Growth + local + (month * .004) : 1;
                        double taste = item.Category != "Outdoor" ? 1 : region switch { "West" => 1.9, "Midwest" => .5, "Northeast" => .35, _ => 1 };
                        double wobble = 1 + (.035 * Math.Sin((month * 2.4) + (year - 2023)));
                        double revenue = 46_000_000 / 12 * weight / size * item.Share * season * grown * wobble * taste;
                        double margin = item.Margin + (now ? .008 : 0) + (((((state[0] * 13) + (state[1] * 29)) % 17) - 8) * .003) - (month > 10 ? .03 : 0);
                        double returns = item.Returns * (now ? 1.05 : 1) * (1 + (.3 * Math.Cos((month - 1) * Math.PI / 6)));
                        for (int c = 0; c < Channels.Length; c++)
                        {
                            double part = revenue * ChannelMix[c].Share * (1 + (.3 * Math.Sin((p * 1.7) + (c * 2.1)))) * (now ? 1 + ChannelMix[c].Growth : 1);
                            double units = part / (38 + (p * 9));
                            rows.Add(new RetailSale
                            {
                                Year = year, Month = month, Quarter = Quarters[(month - 1) / 3], State = state, Region = region, Category = item.Category,
                                Product = item.Product, Channel = Channels[c], Revenue = part, Cost = part * (1 - margin), Units = units, Returned = units * returns,
                            });
                        }
                    }
                }
            }
        }

        return rows;
    }
}
