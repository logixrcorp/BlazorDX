using BlazorDX.Primitives.Grid;

namespace BlazorDX.Demo.Client;

/// <summary>A demo row for <c>DxPivotGrid</c>: Region › Country › City × Year › Quarter with a numeric Visits value.</summary>
[GridRow]
public sealed class PivotPerson
{
    [GridColumn("Region", Order = 0)]
    public string Region { get; set; } = string.Empty;

    [GridColumn("Country", Order = 1)]
    public string Country { get; set; } = string.Empty;

    [GridColumn("City", Order = 2)]
    public string City { get; set; } = string.Empty;

    [GridColumn("Year", Order = 3)]
    public string Year { get; set; } = string.Empty;

    [GridColumn("Quarter", Order = 4)]
    public string Quarter { get; set; } = string.Empty;

    [GridColumn("Visits", Order = 5, Format = "N0")]
    public int Visits { get; set; }

    public static IReadOnlyList<PivotPerson> Sample()
    {
        (string Region, string Country, string City)[] places =
        [
            ("Americas", "USA", "Austin"), ("Americas", "USA", "Denver"), ("Americas", "Canada", "Toronto"),
            ("Europe", "Germany", "Berlin"), ("Europe", "Germany", "Munich"), ("Europe", "France", "Lyon"),
            ("Africa", "Egypt", "Cairo"),
        ];
        string[] years = ["2024", "2025"];
        string[] quarters = ["Q1", "Q2", "Q3", "Q4"];
        Random random = new(20260617);

        List<PivotPerson> people = new(2000);
        for (int i = 0; i < 2000; i++)
        {
            (string region, string country, string city) = places[random.Next(places.Length)];
            people.Add(new PivotPerson
            {
                Region = region,
                Country = country,
                City = city,
                Year = years[random.Next(years.Length)],
                Quarter = quarters[random.Next(quarters.Length)],
                Visits = random.Next(1, 100),
            });
        }

        return people;
    }
}
