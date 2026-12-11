using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// Renders components under a French UI culture and asserts the French text.
/// </summary>
/// <remarks>
/// <para>
/// <c>TranslationCompletenessTests</c> proves the <c>.fr.resx</c> files line up with the invariant
/// ones. That is a check on the files, not on the build: it would still pass if the satellite
/// assemblies were never produced, or produced and never found, in which case every one of these
/// strings would quietly render in English. This is the test that fails in that case.
/// </para>
/// <para>
/// The components below are chosen to cover the ways a resource can be reached, because they fail
/// independently: a plain component resource, a shared marker type (<c>DxChartResources</c>), a
/// composite-format string whose arguments have to survive translation, and a value coalesced from
/// a nullable parameter.
/// </para>
/// </remarks>
public sealed class FrenchRenderingTests : AsyncBunitContext
{
    public FrenchRenderingTests()
    {
        Services.AddLocalization();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
        Services.AddScoped<IGridCompute, ManagedGridCompute>();   // box plot
    }

    [Fact]
    public void A_plain_component_resource_resolves_in_French()
    {
        using CultureScope _ = CultureScope.For("fr-FR");

        IRenderedComponent<DxSpinner> spinner = Render<DxSpinner>();

        Assert.Equal("Chargement", spinner.Find("[aria-label]").GetAttribute("aria-label"));
    }

    [Fact]
    public void A_shared_marker_resource_resolves_in_French()
    {
        // DxChartResources is reached through a marker type rather than the component's own name,
        // so it is packaged and resolved by a different path than DxSpinner's.
        using CultureScope _ = CultureScope.For("fr-FR");

        IRenderedComponent<DxSparkline> spark = Render<DxSparkline>(p => p
            .Add(c => c.Points, [new ChartPoint(X: 1, Y: 1), new ChartPoint(X: 2, Y: 2)]));

        Assert.Contains("Graphique sparkline de 2 points", spark.Markup);
    }

    [Fact]
    public void A_composite_format_string_keeps_its_arguments_in_French()
    {
        // The failure this catches is a translation that reads correctly and says nothing: drop
        // the {0} and "Graphique en secteurs avec parts" is still fluent French.
        using CultureScope _ = CultureScope.For("fr-FR");

        IRenderedComponent<DxPieChart> pie = Render<DxPieChart>(p => p
            .Add(c => c.Points, [
                new ChartPoint(X: 1, Y: 1, Category: "A"),
                new ChartPoint(X: 2, Y: 2, Category: "B"),
                new ChartPoint(X: 3, Y: 3, Category: "C"),
            ]));

        Assert.Contains("Graphique en secteurs avec 3 parts", pie.Markup);
    }

    [Fact]
    public void A_box_plot_without_field_names_keeps_its_French_sentence()
    {
        // Without FieldNames the box's name is the one localized sentence, not ChartSeries.Label's
        // "name: value" join: French puts a no-break space before the colon.
        using CultureScope _ = CultureScope.For("fr-FR");

        IRenderedComponent<DxBoxPlot> chart = Render<DxBoxPlot>(p => p
            .Add(c => c.Groups, [new BoxPlotGroup("G", [1, 2, 3, 4, 9])]));

        Assert.StartsWith("G : médiane 3", chart.Find("rect.dx-boxplot-box").GetAttribute("aria-label"));
    }

    // The words a mark's name adds to its values (a candle's prices, a bubble's size, a bullet row's target, a running
    // total) are French, and under FieldNames a field's name and its value are joined as French writes it, with a
    // no-break space before the colon, so the box plot and the tile map keep their French typography there too.
    [Fact]
    public void A_marks_name_says_its_words_and_joins_a_fields_name_in_French()
    {
        using CultureScope _ = CultureScope.For("fr-FR");
        IReadOnlyDictionary<ChartField, string> names = new Dictionary<ChartField, string> { [ChartField.Category] = "Région", [ChartField.Y] = "Ventes" };
        IReadOnlyList<ChartPoint> candles = [new(X: 0, Y: 10, Y2: 12, Y3: 9, Y4: 11, Category: "A"), new(X: 1, Y: 11, Y2: 13, Y3: 10, Y4: 12, Category: "B")];

        Assert.Contains("A\u00a0: ouverture 10, plus haut 12, plus bas 9, clôture 11", Names(Render<DxCandlestickChart>(p => p.Add(c => c.Points, candles))));
        Assert.Contains("Région\u00a0: A, Ventes\u00a0: 10, plus haut 12, plus bas 9, clôture 11",
            Names(Render<DxCandlestickChart>(p => p.Add(c => c.Points, candles).Add(c => c.FieldNames, names))));
        Assert.Contains("A: +10 (total cumulé 10)", Names(Render<DxWaterfallChart>(p => p.Add(c => c.Points, [new ChartPoint(Y: 10, Category: "A"), new ChartPoint(Y: 5, Category: "B")]))));
        Assert.Contains("Omaha (1; 2)\u00a0: taille 7", Names(Render<DxBubbleChart>(p => p.Add(c => c.Points, [new ChartPoint(X: 1, Y: 2, Y2: 7, Category: "Omaha"), new ChartPoint(X: 3, Y: 4, Y2: 5)]))));
        Assert.Contains("A\u00a0: 10 sur 100, objectif 50", Names(Render<DxBulletChart>(p => p.Add(c => c.Points, [new BulletPoint("A", 10, 50), new BulletPoint("B", 20, 60)]))));
        Assert.StartsWith("Région\u00a0: G, Ventes\u00a0: médiane 3",
            Render<DxBoxPlot>(p => p.Add(c => c.Groups, [new BoxPlotGroup("G", [1, 2, 3, 4, 9]), new BoxPlotGroup("H", [2, 4])]).Add(c => c.FieldNames, names))
                .Find("rect.dx-boxplot-box").GetAttribute("aria-label"));
        Assert.Contains("TX 0, Région\u00a0: Texas, Ventes\u00a0: 0", Names(Render<DxTileMap>(p => p.Add(c => c.Values, new Dictionary<string, double> { ["TX"] = 0 }).Add(c => c.FieldNames, names))));
        // A Sankey node and a chord arc list their flows after their own value, each joined the French way.
        Assert.Contains("A\u00a0: 5 (→ B\u00a0: 5)", Names(Render<DxSankeyChart>(p => p
            .Add(c => c.Nodes, [new SankeyNode("a", "A"), new SankeyNode("b", "B")]).Add(c => c.Links, [new SankeyLink("a", "b", 5)]))));
        Assert.Contains("A\u00a0: 5 (→ B\u00a0: 5)", Names(Render<DxChordDiagram>(p => p
            .Add(c => c.Nodes, [new ChordNode("A"), new ChordNode("B")]).Add(c => c.Links, [new ChordLink(0, 1, 5)]))));
        Assert.Contains("R1, X\u00a0: 1, Y\u00a0: 2", Names(Render<DxParallelCoordinates>(p => p
            .Add(c => c.Axes, ["X", "Y"]).Add(c => c.Rows, [new ParallelCoordinateRow("R1", [1, 2]), new ParallelCoordinateRow("R2", [2, 1])]))));
    }

    [Fact]
    public void A_coalesced_parameter_default_resolves_in_French()
    {
        // The nullable-[Parameter] pattern: nothing supplied, so the localized default is used.
        using CultureScope _ = CultureScope.For("fr-FR");

        IRenderedComponent<DxSkipLink> link = Render<DxSkipLink>();

        Assert.Contains("Aller au contenu principal", link.Markup);
    }

    [Fact]
    public void An_unsupported_culture_falls_back_to_English_rather_than_a_key()
    {
        // The chain that matters when a language is not shipped: ja-JP has no satellite assembly,
        // so resolution walks to the invariant resource. Rendering the key ("Loading") would look
        // almost right here, which is why the assertion is on the English word and not on absence.
        //
        // This said de-DE until German shipped, at which point it started asserting that a
        // translated language renders in English — and passed anyway, because "Loading" is what
        // the missing satellite would also have produced. Any culture named here has to be one
        // the library genuinely does not translate.
        using CultureScope _ = CultureScope.For("ja-JP");

        IRenderedComponent<DxSpinner> spinner = Render<DxSpinner>();

        Assert.Equal("Loading", spinner.Find("[aria-label]").GetAttribute("aria-label"));
    }

    private static List<string?> Names<T>(IRenderedComponent<T> chart)
        where T : Microsoft.AspNetCore.Components.IComponent =>
        [.. chart.FindAll("[role=application] [aria-label]").Select(m => m.GetAttribute("aria-label"))];
}
