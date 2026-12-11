using System.Text.RegularExpressions;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DX-6: one series renders exactly as it did before multi-series support. The expected markup was
/// captured from DxBarChart and DxLineChart on b0c2b19, before the change; only the per-instance
/// chart id, the per-process gradient hash and Blazor's event-handler ids are normalised.
/// One deliberate change since: a keyboard-operable chart (BarInteractive, LineZoomable) lost its
/// static <c>blazor:onkeydown:preventDefault</c>, which trapped Tab, and carries
/// <c>data-dx-nav-keys</c> instead (DX-7's <c>NavKeysTests</c>, <see cref="DxMultiSeriesChartsTests"/>).
/// And DX-20 asked every chart for a tooltip: a line chart is a tab stop (role="application",
/// arrow keys) with a target per drawn point (<see cref="ChartTooltipTests"/>); its line is drawn as before.
/// Then the owner's "Mirror what PowerBI does" (2026-12-05, <see cref="ChartKeyboardTooltipFactsTests"/>): every bar
/// chart is that one tab stop too, its bars named images unless it selects, the module cancels only the keys it uses
/// (data-dx-nav-keys="chart tip": the arrows, Home, End and Ctrl+H, and "select" Enter and Space where it selects, once a
/// mark is active, so BarInteractive, drawn before any key, has none),
/// and a line chart's points carry the SVG title a plain chart's marks have. Last, the line chart writes its tab stop's
/// role and keys after its name and zoom handlers, numbered above them: Blazor's diff takes an element's attributes in
/// rising order, and Escape, which takes the active mark off the chart, took the name with it (WCAG 4.1.2).
/// </summary>
public sealed class ChartSingleSeriesPinTests : AsyncBunitContext
{
    private const string BarVertical =
        """
        <div class="dx-chart"><svg class="dx-chart-svg" viewBox="0 0 640 240" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip" aria-label="Bar chart with 3 categories"><rect class="dx-bar-rect dx-chart-drawin" x="4" y="119.5" width="205.3" height="98.5" rx="3" fill="#2563eb" style="animation-delay:0ms" id="dx-bar-ID-p0" role="img" aria-label="A: 10" blazor:onmouseover blazor:onmouseout><title>A: 10</title></rect><text class="dx-bar-value" x="106.7" y="115.5" text-anchor="middle">10</text><text class="dx-bar-label" x="106.7" y="234" text-anchor="middle">A</text><rect class="dx-bar-rect dx-chart-drawin" x="217.3" y="16" width="205.3" height="202" rx="3" fill="#16a34a" style="animation-delay:22ms" id="dx-bar-ID-p1" role="img" aria-label="B: 20.5" blazor:onmouseover blazor:onmouseout><title>B: 20.5</title></rect><text class="dx-bar-value" x="320" y="12" text-anchor="middle">20.5</text><text class="dx-bar-label" x="320" y="234" text-anchor="middle">B</text><rect class="dx-bar-rect dx-chart-drawin" x="430.7" y="168.7" width="205.3" height="49.3" rx="3" fill="#123456" style="animation-delay:44ms" id="dx-bar-ID-p2" role="img" aria-label="C: 5" blazor:onmouseover blazor:onmouseout><title>C: 5</title></rect><text class="dx-bar-value" x="533.3" y="164.7" text-anchor="middle">5</text><text class="dx-bar-label" x="533.3" y="234" text-anchor="middle">C</text></svg></div>
        """;

    private const string BarHorizontalGradient =
        """
        <div class="dx-chart"><svg class="dx-chart-svg" viewBox="0 0 640 240" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip" aria-label="Bar chart with 3 categories"><defs><linearGradient id="dx-bar-ID-grad-N" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stop-color="#2563eb"></stop><stop offset="100%" stop-color="#2563eb" stop-opacity="0.45"></stop></linearGradient><linearGradient id="dx-bar-ID-grad-N" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stop-color="#16a34a"></stop><stop offset="100%" stop-color="#16a34a" stop-opacity="0.45"></stop></linearGradient><linearGradient id="dx-bar-ID-grad-N" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stop-color="#123456"></stop><stop offset="100%" stop-color="#123456" stop-opacity="0.45"></stop></linearGradient></defs><text class="dx-bar-label" x="90" y="44" text-anchor="end">A</text><rect class="dx-bar-rect dx-chart-drawin" x="96" y="4" width="245.9" height="72" rx="3" fill="url(#dx-bar-ID-grad-N)" style="animation-delay:0ms" id="dx-bar-ID-p0" role="img" aria-label="A: 10" blazor:onmouseover blazor:onmouseout><title>A: 10</title></rect><text class="dx-bar-value" x="345.9" y="44" text-anchor="start">10</text><text class="dx-bar-label" x="90" y="124" text-anchor="end">B</text><rect class="dx-bar-rect dx-chart-drawin" x="96" y="84" width="504" height="72" rx="3" fill="url(#dx-bar-ID-grad-N)" style="animation-delay:22ms" id="dx-bar-ID-p1" role="img" aria-label="B: 20.5" blazor:onmouseover blazor:onmouseout><title>B: 20.5</title></rect><text class="dx-bar-value" x="604" y="124" text-anchor="start">20.5</text><text class="dx-bar-label" x="90" y="204" text-anchor="end">C</text><rect class="dx-bar-rect dx-chart-drawin" x="96" y="164" width="122.9" height="72" rx="3" fill="url(#dx-bar-ID-grad-N)" style="animation-delay:44ms" id="dx-bar-ID-p2" role="img" aria-label="C: 5" blazor:onmouseover blazor:onmouseout><title>C: 5</title></rect><text class="dx-bar-value" x="222.9" y="204" text-anchor="start">5</text></svg></div>
        """;

    private const string BarInteractive =
        """
        <div class="dx-chart"><svg class="dx-chart-svg" viewBox="0 0 640 240" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip" aria-label="Bar chart with 3 categories"><rect class="dx-bar-rect dx-chart-drawin" x="4" y="119.5" width="205.3" height="98.5" rx="3" fill="#2563eb" style="animation-delay:0ms" id="dx-bar-ID-p0" role="button" aria-label="A: 10" blazor:onmouseover blazor:onmouseout blazor:onclick><title>A: 10</title></rect><text class="dx-bar-value" x="106.7" y="115.5" text-anchor="middle">10</text><text class="dx-bar-label" x="106.7" y="234" text-anchor="middle">A</text><rect class="dx-bar-rect dx-chart-drawin" x="217.3" y="16" width="205.3" height="202" rx="3" fill="#16a34a" style="animation-delay:22ms" id="dx-bar-ID-p1" role="button" aria-label="B: 20.5" blazor:onmouseover blazor:onmouseout blazor:onclick><title>B: 20.5</title></rect><text class="dx-bar-value" x="320" y="12" text-anchor="middle">20.5</text><text class="dx-bar-label" x="320" y="234" text-anchor="middle">B</text><rect class="dx-bar-rect dx-chart-drawin" x="430.7" y="168.7" width="205.3" height="49.3" rx="3" fill="#123456" style="animation-delay:44ms" id="dx-bar-ID-p2" role="button" aria-label="C: 5" blazor:onmouseover blazor:onmouseout blazor:onclick><title>C: 5</title></rect><text class="dx-bar-value" x="533.3" y="164.7" text-anchor="middle">5</text><text class="dx-bar-label" x="533.3" y="234" text-anchor="middle">C</text></svg></div>
        """;

    private const string Line =
        """
        <div class="dx-chart"><svg id="dx-line-ID" class="dx-chart-svg" viewBox="0 0 640 220" width="640" height="220" preserveAspectRatio="none" aria-label="Line chart of 20 downsampled points" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip"><polyline class="dx-chart-line dx-chart-reveal" fill="none" vector-effect="non-scaling-stroke" points="8,110.2 33.5,70.4 71.7,24.2 97.1,9.4 122.6,10.6 160.8,41.1 186.3,75.9 237.2,155.4 275.4,199.3 300.9,211.7 326.4,208.2 364.6,174.7 390,138.7 441,59.7 479.2,18.3 504.7,8.1 530.1,14 568.3,50.4 593.8,87.4 632,147.6"></polyline>
        """ + LineTargets +
        """
        </svg><div class="dx-chart-caption">20 of 50 points · Managed C#</div></div>
        """;

    private const string LineZoomable =
        """
        <div class="dx-chart"><svg id="dx-line-ID" class="dx-chart-svg dx-chart-zoomable" viewBox="0 0 640 220" width="640" height="220" preserveAspectRatio="none" aria-label="Line chart of 20 downsampled points" blazor:onwheel blazor:onwheel:preventDefault blazor:onpointerdown blazor:ondblclick blazor:onpointermove blazor:onpointerup data-dx-interactive="true" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip"><polyline class="dx-chart-line dx-chart-reveal" fill="none" vector-effect="non-scaling-stroke" points="8,110.2 33.5,70.4 71.7,24.2 97.1,9.4 122.6,10.6 160.8,41.1 186.3,75.9 237.2,155.4 275.4,199.3 300.9,211.7 326.4,208.2 364.6,174.7 390,138.7 441,59.7 479.2,18.3 504.7,8.1 530.1,14 568.3,50.4 593.8,87.4 632,147.6"></polyline>
        """ + LineTargets +
        """
        </svg><div class="dx-chart-caption">20 of 50 points · Managed C#</div></div>
        """;

    // DX-20: a target per drawn point, named by its label (the value to two decimals), for the point's tooltip.
    private const string LineTargets =
        """
        <line class="dx-chart-hit" x1="8" y1="110.2" x2="8" y2="110.2" vector-effect="non-scaling-stroke" id="dx-line-ID-p0" role="img" aria-label="0: 0" blazor:onmouseover blazor:onmouseout><title>0: 0</title></line><line class="dx-chart-hit" x1="33.5" y1="70.4" x2="33.5" y2="70.4" vector-effect="non-scaling-stroke" id="dx-line-ID-p1" role="img" aria-label="2: 0.39" blazor:onmouseover blazor:onmouseout><title>2: 0.39</title></line><line class="dx-chart-hit" x1="71.7" y1="24.2" x2="71.7" y2="24.2" vector-effect="non-scaling-stroke" id="dx-line-ID-p2" role="img" aria-label="5: 0.84" blazor:onmouseover blazor:onmouseout><title>5: 0.84</title></line><line class="dx-chart-hit" x1="97.1" y1="9.4" x2="97.1" y2="9.4" vector-effect="non-scaling-stroke" id="dx-line-ID-p3" role="img" aria-label="7: 0.99" blazor:onmouseover blazor:onmouseout><title>7: 0.99</title></line><line class="dx-chart-hit" x1="122.6" y1="10.6" x2="122.6" y2="10.6" vector-effect="non-scaling-stroke" id="dx-line-ID-p4" role="img" aria-label="9: 0.97" blazor:onmouseover blazor:onmouseout><title>9: 0.97</title></line><line class="dx-chart-hit" x1="160.8" y1="41.1" x2="160.8" y2="41.1" vector-effect="non-scaling-stroke" id="dx-line-ID-p5" role="img" aria-label="12: 0.68" blazor:onmouseover blazor:onmouseout><title>12: 0.68</title></line><line class="dx-chart-hit" x1="186.3" y1="75.9" x2="186.3" y2="75.9" vector-effect="non-scaling-stroke" id="dx-line-ID-p6" role="img" aria-label="14: 0.33" blazor:onmouseover blazor:onmouseout><title>14: 0.33</title></line><line class="dx-chart-hit" x1="237.2" y1="155.4" x2="237.2" y2="155.4" vector-effect="non-scaling-stroke" id="dx-line-ID-p7" role="img" aria-label="18: -0.44" blazor:onmouseover blazor:onmouseout><title>18: -0.44</title></line><line class="dx-chart-hit" x1="275.4" y1="199.3" x2="275.4" y2="199.3" vector-effect="non-scaling-stroke" id="dx-line-ID-p8" role="img" aria-label="21: -0.87" blazor:onmouseover blazor:onmouseout><title>21: -0.87</title></line><line class="dx-chart-hit" x1="300.9" y1="211.7" x2="300.9" y2="211.7" vector-effect="non-scaling-stroke" id="dx-line-ID-p9" role="img" aria-label="23: -0.99" blazor:onmouseover blazor:onmouseout><title>23: -0.99</title></line><line class="dx-chart-hit" x1="326.4" y1="208.2" x2="326.4" y2="208.2" vector-effect="non-scaling-stroke" id="dx-line-ID-p10" role="img" aria-label="25: -0.96" blazor:onmouseover blazor:onmouseout><title>25: -0.96</title></line><line class="dx-chart-hit" x1="364.6" y1="174.7" x2="364.6" y2="174.7" vector-effect="non-scaling-stroke" id="dx-line-ID-p11" role="img" aria-label="28: -0.63" blazor:onmouseover blazor:onmouseout><title>28: -0.63</title></line><line class="dx-chart-hit" x1="390" y1="138.7" x2="390" y2="138.7" vector-effect="non-scaling-stroke" id="dx-line-ID-p12" role="img" aria-label="30: -0.28" blazor:onmouseover blazor:onmouseout><title>30: -0.28</title></line><line class="dx-chart-hit" x1="441" y1="59.7" x2="441" y2="59.7" vector-effect="non-scaling-stroke" id="dx-line-ID-p13" role="img" aria-label="34: 0.49" blazor:onmouseover blazor:onmouseout><title>34: 0.49</title></line><line class="dx-chart-hit" x1="479.2" y1="18.3" x2="479.2" y2="18.3" vector-effect="non-scaling-stroke" id="dx-line-ID-p14" role="img" aria-label="37: 0.9" blazor:onmouseover blazor:onmouseout><title>37: 0.9</title></line><line class="dx-chart-hit" x1="504.7" y1="8.1" x2="504.7" y2="8.1" vector-effect="non-scaling-stroke" id="dx-line-ID-p15" role="img" aria-label="39: 1" blazor:onmouseover blazor:onmouseout><title>39: 1</title></line><line class="dx-chart-hit" x1="530.1" y1="14" x2="530.1" y2="14" vector-effect="non-scaling-stroke" id="dx-line-ID-p16" role="img" aria-label="41: 0.94" blazor:onmouseover blazor:onmouseout><title>41: 0.94</title></line><line class="dx-chart-hit" x1="568.3" y1="50.4" x2="568.3" y2="50.4" vector-effect="non-scaling-stroke" id="dx-line-ID-p17" role="img" aria-label="44: 0.58" blazor:onmouseover blazor:onmouseout><title>44: 0.58</title></line><line class="dx-chart-hit" x1="593.8" y1="87.4" x2="593.8" y2="87.4" vector-effect="non-scaling-stroke" id="dx-line-ID-p18" role="img" aria-label="46: 0.22" blazor:onmouseover blazor:onmouseout><title>46: 0.22</title></line><line class="dx-chart-hit" x1="632" y1="147.6" x2="632" y2="147.6" vector-effect="non-scaling-stroke" id="dx-line-ID-p19" role="img" aria-label="49: -0.37" blazor:onmouseover blazor:onmouseout><title>49: -0.37</title></line>
        """;

    public ChartSingleSeriesPinTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    private static IReadOnlyList<ChartPoint> Bars(string? series = null) =>
    [
        new(Category: "A", Y: 10, Series: series),
        new(Category: "B", Y: 20.5, Series: series),
        new(Category: "C", Y: 5, Color: "#123456", Series: series),
    ];

    private static IReadOnlyList<ChartPoint> Wave(string? series = null) =>
        [.. Enumerable.Range(0, 50).Select(i => new ChartPoint(X: i, Y: Math.Sin(i / 5.0), Series: series))];

    [Theory]
    [InlineData(null)]
    [InlineData("Only")]   // one named series is still one series
    public void Bar_chart_with_one_series_renders_as_before(string? series)
    {
        using CultureScope scope = CultureScope.Invariant();
        Assert.Equal(BarVertical, Normalize(Render<DxBarChart>(p => p.Add(c => c.Points, Bars(series))).Markup));
        Assert.Equal(BarHorizontalGradient, Normalize(Render<DxBarChart>(p => p
            .Add(c => c.Points, Bars(series)).Add(c => c.Horizontal, true).Add(c => c.Gradient, true)).Markup));
        Assert.Equal(BarInteractive, Normalize(Render<DxBarChart>(p => p
            .Add(c => c.Points, Bars(series)).Add(c => c.OnPointSelected, _ => { })).Markup));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Only")]
    public void Line_chart_with_one_series_renders_as_before(string? series)
    {
        using CultureScope scope = CultureScope.Invariant();
        Assert.Equal(Named(Line, series), Normalize(Render<DxLineChart>(p => p
            .Add(c => c.Points, Wave(series)).Add(c => c.Threshold, 20)).Markup));
        Assert.Equal(Named(LineZoomable, series), Normalize(Render<DxLineChart>(p => p
            .Add(c => c.Points, Wave(series)).Add(c => c.Threshold, 20).Add(c => c.Zoomable, true)).Markup));
    }

    // DX-20: a named series names each point's target.
    private static string Named(string markup, string? series) =>
        series is null ? markup : markup
            .Replace("role=\"img\" aria-label=\"", $"role=\"img\" aria-label=\"{series}, ", StringComparison.Ordinal)
            .Replace("<title>", $"<title>{series}, ", StringComparison.Ordinal);

    private static string Normalize(string markup)
    {
        markup = Regex.Replace(markup, "[0-9a-f]{32}", "ID");
        markup = Regex.Replace(markup, @"grad-\d+", "grad-N");
        return Regex.Replace(markup, @"blazor:(on\w+)=""\d+""", "blazor:$1");
    }
}
