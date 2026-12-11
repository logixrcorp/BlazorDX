using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// DX-25: <see cref="DxStackedBarChart.Percent"/> (100% stacked bars) and <see cref="DxAreaChart"/>'s stacked
/// and 100% stacked series. The pinned markup was captured from both charts before the change, the stacked
/// bar chart's on dcb178e and the area chart's on DX-20's a65664a (with its tooltip targets); only the
/// per-instance chart id and Blazor's event-handler ids are normalised. Then the owner's "Mirror what PowerBI does"
/// (DX-20, 2026-12-05, <see cref="ChartKeyboardTooltipFactsTests"/>): every stacked bar chart is one tab stop whose
/// bars are named, titled images unless it selects (data-dx-nav-keys="chart tip"), where before a plain one was an
/// image whose bars had no name and no title; and the area chart's <c>ChartTip.Target</c> writes its focus target's
/// role and keys last, and each point keeps its title. The area chart's svg also takes the width and height the line
/// chart's has, so a zoom no longer makes it taller (DX-20 round 2).
/// </summary>
public sealed class DxStackedChartsTests : AsyncBunitContext
{
    private const string Stacked =
        """
        <div class="dx-chart dx-stacked-chart"><svg class="dx-chart-svg" viewBox="0 0 640 260" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip" aria-label="Stacked bar chart, 2 series across 3 categories"><rect class="dx-bar-rect dx-chart-drawin" x="5" y="183.5" width="203.3" height="56.5" fill="#2563eb" style="animation-delay:0ms" id="dx-stacked-ID-p0" role="img" aria-label="North, Q1: 10" blazor:onmouseover blazor:onmouseout><title>North, Q1: 10</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="5" y="14" width="203.3" height="169.5" fill="#123456" style="animation-delay:18ms" id="dx-stacked-ID-p1" role="img" aria-label="South, Q1: 30" blazor:onmouseover blazor:onmouseout><title>South, Q1: 30</title></rect><text class="dx-bar-label" x="106.7" y="254" text-anchor="middle">Q1</text><rect class="dx-bar-rect dx-chart-drawin" x="218.3" y="127" width="203.3" height="113" fill="#2563eb" style="animation-delay:36ms" id="dx-stacked-ID-p2" role="img" aria-label="North, Q2: 20" blazor:onmouseover blazor:onmouseout><title>North, Q2: 20</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="218.3" y="127" width="203.3" height="0" fill="#123456" style="animation-delay:54ms" id="dx-stacked-ID-p3" role="img" aria-label="South, Q2: 0" blazor:onmouseover blazor:onmouseout><title>South, Q2: 0</title></rect><text class="dx-bar-label" x="320" y="254" text-anchor="middle">Q2</text><rect class="dx-bar-rect dx-chart-drawin" x="431.7" y="70.5" width="203.3" height="169.5" fill="#2563eb" style="animation-delay:72ms" id="dx-stacked-ID-p4" role="img" aria-label="North, Q3: 30" blazor:onmouseover blazor:onmouseout><title>North, Q3: 30</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="431.7" y="14" width="203.3" height="56.5" fill="#123456" style="animation-delay:90ms" id="dx-stacked-ID-p5" role="img" aria-label="South, Q3: 10" blazor:onmouseover blazor:onmouseout><title>South, Q3: 10</title></rect><text class="dx-bar-label" x="533.3" y="254" text-anchor="middle">Q3</text></svg><ul class="dx-pie-legend"><li class="dx-pie-legend-item"><button type="button" class="dx-pie-legend-btn" aria-pressed="true" blazor:onclick><span class="dx-pie-swatch" style="background:#2563eb" aria-hidden="true"></span>North</button></li><li class="dx-pie-legend-item"><button type="button" class="dx-pie-legend-btn" aria-pressed="true" blazor:onclick><span class="dx-pie-swatch" style="background:#123456" aria-hidden="true"></span>South</button></li></ul></div>
        """;

    private const string Grouped =
        """
        <div class="dx-chart dx-stacked-chart"><svg class="dx-chart-svg" viewBox="0 0 640 260" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip" aria-label="Grouped bar chart, 2 series across 3 categories"><rect class="dx-bar-rect dx-chart-drawin" x="5" y="164.7" width="100.7" height="75.3" fill="#2563eb" style="animation-delay:0ms" id="dx-stacked-ID-p0" role="img" aria-label="North, Q1: 10" blazor:onmouseover blazor:onmouseout><title>North, Q1: 10</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="106.7" y="14" width="100.7" height="226" fill="#123456" style="animation-delay:18ms" id="dx-stacked-ID-p1" role="img" aria-label="South, Q1: 30" blazor:onmouseover blazor:onmouseout><title>South, Q1: 30</title></rect><text class="dx-bar-label" x="106.7" y="254" text-anchor="middle">Q1</text><rect class="dx-bar-rect dx-chart-drawin" x="218.3" y="89.3" width="100.7" height="150.7" fill="#2563eb" style="animation-delay:36ms" id="dx-stacked-ID-p2" role="img" aria-label="North, Q2: 20" blazor:onmouseover blazor:onmouseout><title>North, Q2: 20</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="320" y="240" width="100.7" height="0" fill="#123456" style="animation-delay:54ms" id="dx-stacked-ID-p3" role="img" aria-label="South, Q2: 0" blazor:onmouseover blazor:onmouseout><title>South, Q2: 0</title></rect><text class="dx-bar-label" x="320" y="254" text-anchor="middle">Q2</text><rect class="dx-bar-rect dx-chart-drawin" x="431.7" y="14" width="100.7" height="226" fill="#2563eb" style="animation-delay:72ms" id="dx-stacked-ID-p4" role="img" aria-label="North, Q3: 30" blazor:onmouseover blazor:onmouseout><title>North, Q3: 30</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="533.3" y="164.7" width="100.7" height="75.3" fill="#123456" style="animation-delay:90ms" id="dx-stacked-ID-p5" role="img" aria-label="South, Q3: 10" blazor:onmouseover blazor:onmouseout><title>South, Q3: 10</title></rect><text class="dx-bar-label" x="533.3" y="254" text-anchor="middle">Q3</text></svg><ul class="dx-pie-legend"><li class="dx-pie-legend-item"><button type="button" class="dx-pie-legend-btn" aria-pressed="true" blazor:onclick><span class="dx-pie-swatch" style="background:#2563eb" aria-hidden="true"></span>North</button></li><li class="dx-pie-legend-item"><button type="button" class="dx-pie-legend-btn" aria-pressed="true" blazor:onclick><span class="dx-pie-swatch" style="background:#123456" aria-hidden="true"></span>South</button></li></ul></div>
        """;

    private const string StackedInteractive =
        """
        <div class="dx-chart dx-stacked-chart"><svg class="dx-chart-svg" viewBox="0 0 640 260" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip" aria-label="Stacked bar chart, 2 series across 3 categories"><rect class="dx-bar-rect dx-chart-drawin" x="5" y="183.5" width="203.3" height="56.5" fill="#2563eb" style="animation-delay:0ms" id="dx-stacked-ID-p0" role="button" aria-label="North, Q1: 10" blazor:onmouseover blazor:onmouseout blazor:onclick><title>North, Q1: 10</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="5" y="14" width="203.3" height="169.5" fill="#123456" style="animation-delay:18ms" id="dx-stacked-ID-p1" role="button" aria-label="South, Q1: 30" blazor:onmouseover blazor:onmouseout blazor:onclick><title>South, Q1: 30</title></rect><text class="dx-bar-label" x="106.7" y="254" text-anchor="middle">Q1</text><rect class="dx-bar-rect dx-chart-drawin" x="218.3" y="127" width="203.3" height="113" fill="#2563eb" style="animation-delay:36ms" id="dx-stacked-ID-p2" role="button" aria-label="North, Q2: 20" blazor:onmouseover blazor:onmouseout blazor:onclick><title>North, Q2: 20</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="218.3" y="127" width="203.3" height="0" fill="#123456" style="animation-delay:54ms" id="dx-stacked-ID-p3" role="button" aria-label="South, Q2: 0" blazor:onmouseover blazor:onmouseout blazor:onclick><title>South, Q2: 0</title></rect><text class="dx-bar-label" x="320" y="254" text-anchor="middle">Q2</text><rect class="dx-bar-rect dx-chart-drawin" x="431.7" y="70.5" width="203.3" height="169.5" fill="#2563eb" style="animation-delay:72ms" id="dx-stacked-ID-p4" role="button" aria-label="North, Q3: 30" blazor:onmouseover blazor:onmouseout blazor:onclick><title>North, Q3: 30</title></rect><rect class="dx-bar-rect dx-chart-drawin" x="431.7" y="14" width="203.3" height="56.5" fill="#123456" style="animation-delay:90ms" id="dx-stacked-ID-p5" role="button" aria-label="South, Q3: 10" blazor:onmouseover blazor:onmouseout blazor:onclick><title>South, Q3: 10</title></rect><text class="dx-bar-label" x="533.3" y="254" text-anchor="middle">Q3</text></svg><ul class="dx-pie-legend"><li class="dx-pie-legend-item"><button type="button" class="dx-pie-legend-btn" aria-pressed="true" blazor:onclick><span class="dx-pie-swatch" style="background:#2563eb" aria-hidden="true"></span>North</button></li><li class="dx-pie-legend-item"><button type="button" class="dx-pie-legend-btn" aria-pressed="true" blazor:onclick><span class="dx-pie-swatch" style="background:#123456" aria-hidden="true"></span>South</button></li></ul></div>
        """;

    private const string Area =
        """
        <div class="dx-chart"><svg id="dx-area-ID" class="dx-chart-svg" viewBox="0 0 640 220" width="640" height="220" preserveAspectRatio="none" aria-label="Area chart of 20 downsampled points" role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip"><polygon class="dx-area-fill dx-chart-reveal" points="8,212 8,110.2 33.5,70.4 71.7,24.2 97.1,9.4 122.6,10.6 160.8,41.1 186.3,75.9 237.2,155.4 275.4,199.3 300.9,211.7 326.4,208.2 364.6,174.7 390,138.7 441,59.7 479.2,18.3 504.7,8.1 530.1,14 568.3,50.4 593.8,87.4 632,147.6 632,212"></polygon><polyline class="dx-chart-line dx-chart-reveal" fill="none" vector-effect="non-scaling-stroke" points="8,110.2 33.5,70.4 71.7,24.2 97.1,9.4 122.6,10.6 160.8,41.1 186.3,75.9 237.2,155.4 275.4,199.3 300.9,211.7 326.4,208.2 364.6,174.7 390,138.7 441,59.7 479.2,18.3 504.7,8.1 530.1,14 568.3,50.4 593.8,87.4 632,147.6"></polyline><line class="dx-chart-hit" x1="8" y1="110.2" x2="8" y2="110.2" vector-effect="non-scaling-stroke" id="dx-area-ID-p0" role="img" aria-label="0: 2" blazor:onmouseover blazor:onmouseout><title>0: 2</title></line><line class="dx-chart-hit" x1="33.5" y1="70.4" x2="33.5" y2="70.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p1" role="img" aria-label="2: 2.39" blazor:onmouseover blazor:onmouseout><title>2: 2.39</title></line><line class="dx-chart-hit" x1="71.7" y1="24.2" x2="71.7" y2="24.2" vector-effect="non-scaling-stroke" id="dx-area-ID-p2" role="img" aria-label="5: 2.84" blazor:onmouseover blazor:onmouseout><title>5: 2.84</title></line><line class="dx-chart-hit" x1="97.1" y1="9.4" x2="97.1" y2="9.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p3" role="img" aria-label="7: 2.99" blazor:onmouseover blazor:onmouseout><title>7: 2.99</title></line><line class="dx-chart-hit" x1="122.6" y1="10.6" x2="122.6" y2="10.6" vector-effect="non-scaling-stroke" id="dx-area-ID-p4" role="img" aria-label="9: 2.97" blazor:onmouseover blazor:onmouseout><title>9: 2.97</title></line><line class="dx-chart-hit" x1="160.8" y1="41.1" x2="160.8" y2="41.1" vector-effect="non-scaling-stroke" id="dx-area-ID-p5" role="img" aria-label="12: 2.68" blazor:onmouseover blazor:onmouseout><title>12: 2.68</title></line><line class="dx-chart-hit" x1="186.3" y1="75.9" x2="186.3" y2="75.9" vector-effect="non-scaling-stroke" id="dx-area-ID-p6" role="img" aria-label="14: 2.33" blazor:onmouseover blazor:onmouseout><title>14: 2.33</title></line><line class="dx-chart-hit" x1="237.2" y1="155.4" x2="237.2" y2="155.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p7" role="img" aria-label="18: 1.56" blazor:onmouseover blazor:onmouseout><title>18: 1.56</title></line><line class="dx-chart-hit" x1="275.4" y1="199.3" x2="275.4" y2="199.3" vector-effect="non-scaling-stroke" id="dx-area-ID-p8" role="img" aria-label="21: 1.13" blazor:onmouseover blazor:onmouseout><title>21: 1.13</title></line><line class="dx-chart-hit" x1="300.9" y1="211.7" x2="300.9" y2="211.7" vector-effect="non-scaling-stroke" id="dx-area-ID-p9" role="img" aria-label="23: 1.01" blazor:onmouseover blazor:onmouseout><title>23: 1.01</title></line><line class="dx-chart-hit" x1="326.4" y1="208.2" x2="326.4" y2="208.2" vector-effect="non-scaling-stroke" id="dx-area-ID-p10" role="img" aria-label="25: 1.04" blazor:onmouseover blazor:onmouseout><title>25: 1.04</title></line><line class="dx-chart-hit" x1="364.6" y1="174.7" x2="364.6" y2="174.7" vector-effect="non-scaling-stroke" id="dx-area-ID-p11" role="img" aria-label="28: 1.37" blazor:onmouseover blazor:onmouseout><title>28: 1.37</title></line><line class="dx-chart-hit" x1="390" y1="138.7" x2="390" y2="138.7" vector-effect="non-scaling-stroke" id="dx-area-ID-p12" role="img" aria-label="30: 1.72" blazor:onmouseover blazor:onmouseout><title>30: 1.72</title></line><line class="dx-chart-hit" x1="441" y1="59.7" x2="441" y2="59.7" vector-effect="non-scaling-stroke" id="dx-area-ID-p13" role="img" aria-label="34: 2.49" blazor:onmouseover blazor:onmouseout><title>34: 2.49</title></line><line class="dx-chart-hit" x1="479.2" y1="18.3" x2="479.2" y2="18.3" vector-effect="non-scaling-stroke" id="dx-area-ID-p14" role="img" aria-label="37: 2.9" blazor:onmouseover blazor:onmouseout><title>37: 2.9</title></line><line class="dx-chart-hit" x1="504.7" y1="8.1" x2="504.7" y2="8.1" vector-effect="non-scaling-stroke" id="dx-area-ID-p15" role="img" aria-label="39: 3" blazor:onmouseover blazor:onmouseout><title>39: 3</title></line><line class="dx-chart-hit" x1="530.1" y1="14" x2="530.1" y2="14" vector-effect="non-scaling-stroke" id="dx-area-ID-p16" role="img" aria-label="41: 2.94" blazor:onmouseover blazor:onmouseout><title>41: 2.94</title></line><line class="dx-chart-hit" x1="568.3" y1="50.4" x2="568.3" y2="50.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p17" role="img" aria-label="44: 2.58" blazor:onmouseover blazor:onmouseout><title>44: 2.58</title></line><line class="dx-chart-hit" x1="593.8" y1="87.4" x2="593.8" y2="87.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p18" role="img" aria-label="46: 2.22" blazor:onmouseover blazor:onmouseout><title>46: 2.22</title></line><line class="dx-chart-hit" x1="632" y1="147.6" x2="632" y2="147.6" vector-effect="non-scaling-stroke" id="dx-area-ID-p19" role="img" aria-label="49: 1.63" blazor:onmouseover blazor:onmouseout><title>49: 1.63</title></line></svg><div class="dx-chart-caption">20 of 50 points · Managed C#</div></div>
        """;

    private const string AreaZoomable =
        """
        <div class="dx-chart"><svg id="dx-area-ID" class="dx-chart-svg dx-chart-zoomable" viewBox="0 0 640 220" width="640" height="220" preserveAspectRatio="none" aria-label="Area chart of 20 downsampled points" blazor:onwheel blazor:onwheel:preventDefault blazor:onpointerdown blazor:ondblclick blazor:onpointermove blazor:onpointerup role="application" tabindex="0" blazor:onkeydown data-dx-nav-keys="chart tip"><polygon class="dx-area-fill dx-chart-reveal" points="8,212 8,110.2 33.5,70.4 71.7,24.2 97.1,9.4 122.6,10.6 160.8,41.1 186.3,75.9 237.2,155.4 275.4,199.3 300.9,211.7 326.4,208.2 364.6,174.7 390,138.7 441,59.7 479.2,18.3 504.7,8.1 530.1,14 568.3,50.4 593.8,87.4 632,147.6 632,212"></polygon><polyline class="dx-chart-line dx-chart-reveal" fill="none" vector-effect="non-scaling-stroke" points="8,110.2 33.5,70.4 71.7,24.2 97.1,9.4 122.6,10.6 160.8,41.1 186.3,75.9 237.2,155.4 275.4,199.3 300.9,211.7 326.4,208.2 364.6,174.7 390,138.7 441,59.7 479.2,18.3 504.7,8.1 530.1,14 568.3,50.4 593.8,87.4 632,147.6"></polyline><line class="dx-chart-hit" x1="8" y1="110.2" x2="8" y2="110.2" vector-effect="non-scaling-stroke" id="dx-area-ID-p0" role="img" aria-label="0: 2" blazor:onmouseover blazor:onmouseout><title>0: 2</title></line><line class="dx-chart-hit" x1="33.5" y1="70.4" x2="33.5" y2="70.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p1" role="img" aria-label="2: 2.39" blazor:onmouseover blazor:onmouseout><title>2: 2.39</title></line><line class="dx-chart-hit" x1="71.7" y1="24.2" x2="71.7" y2="24.2" vector-effect="non-scaling-stroke" id="dx-area-ID-p2" role="img" aria-label="5: 2.84" blazor:onmouseover blazor:onmouseout><title>5: 2.84</title></line><line class="dx-chart-hit" x1="97.1" y1="9.4" x2="97.1" y2="9.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p3" role="img" aria-label="7: 2.99" blazor:onmouseover blazor:onmouseout><title>7: 2.99</title></line><line class="dx-chart-hit" x1="122.6" y1="10.6" x2="122.6" y2="10.6" vector-effect="non-scaling-stroke" id="dx-area-ID-p4" role="img" aria-label="9: 2.97" blazor:onmouseover blazor:onmouseout><title>9: 2.97</title></line><line class="dx-chart-hit" x1="160.8" y1="41.1" x2="160.8" y2="41.1" vector-effect="non-scaling-stroke" id="dx-area-ID-p5" role="img" aria-label="12: 2.68" blazor:onmouseover blazor:onmouseout><title>12: 2.68</title></line><line class="dx-chart-hit" x1="186.3" y1="75.9" x2="186.3" y2="75.9" vector-effect="non-scaling-stroke" id="dx-area-ID-p6" role="img" aria-label="14: 2.33" blazor:onmouseover blazor:onmouseout><title>14: 2.33</title></line><line class="dx-chart-hit" x1="237.2" y1="155.4" x2="237.2" y2="155.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p7" role="img" aria-label="18: 1.56" blazor:onmouseover blazor:onmouseout><title>18: 1.56</title></line><line class="dx-chart-hit" x1="275.4" y1="199.3" x2="275.4" y2="199.3" vector-effect="non-scaling-stroke" id="dx-area-ID-p8" role="img" aria-label="21: 1.13" blazor:onmouseover blazor:onmouseout><title>21: 1.13</title></line><line class="dx-chart-hit" x1="300.9" y1="211.7" x2="300.9" y2="211.7" vector-effect="non-scaling-stroke" id="dx-area-ID-p9" role="img" aria-label="23: 1.01" blazor:onmouseover blazor:onmouseout><title>23: 1.01</title></line><line class="dx-chart-hit" x1="326.4" y1="208.2" x2="326.4" y2="208.2" vector-effect="non-scaling-stroke" id="dx-area-ID-p10" role="img" aria-label="25: 1.04" blazor:onmouseover blazor:onmouseout><title>25: 1.04</title></line><line class="dx-chart-hit" x1="364.6" y1="174.7" x2="364.6" y2="174.7" vector-effect="non-scaling-stroke" id="dx-area-ID-p11" role="img" aria-label="28: 1.37" blazor:onmouseover blazor:onmouseout><title>28: 1.37</title></line><line class="dx-chart-hit" x1="390" y1="138.7" x2="390" y2="138.7" vector-effect="non-scaling-stroke" id="dx-area-ID-p12" role="img" aria-label="30: 1.72" blazor:onmouseover blazor:onmouseout><title>30: 1.72</title></line><line class="dx-chart-hit" x1="441" y1="59.7" x2="441" y2="59.7" vector-effect="non-scaling-stroke" id="dx-area-ID-p13" role="img" aria-label="34: 2.49" blazor:onmouseover blazor:onmouseout><title>34: 2.49</title></line><line class="dx-chart-hit" x1="479.2" y1="18.3" x2="479.2" y2="18.3" vector-effect="non-scaling-stroke" id="dx-area-ID-p14" role="img" aria-label="37: 2.9" blazor:onmouseover blazor:onmouseout><title>37: 2.9</title></line><line class="dx-chart-hit" x1="504.7" y1="8.1" x2="504.7" y2="8.1" vector-effect="non-scaling-stroke" id="dx-area-ID-p15" role="img" aria-label="39: 3" blazor:onmouseover blazor:onmouseout><title>39: 3</title></line><line class="dx-chart-hit" x1="530.1" y1="14" x2="530.1" y2="14" vector-effect="non-scaling-stroke" id="dx-area-ID-p16" role="img" aria-label="41: 2.94" blazor:onmouseover blazor:onmouseout><title>41: 2.94</title></line><line class="dx-chart-hit" x1="568.3" y1="50.4" x2="568.3" y2="50.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p17" role="img" aria-label="44: 2.58" blazor:onmouseover blazor:onmouseout><title>44: 2.58</title></line><line class="dx-chart-hit" x1="593.8" y1="87.4" x2="593.8" y2="87.4" vector-effect="non-scaling-stroke" id="dx-area-ID-p18" role="img" aria-label="46: 2.22" blazor:onmouseover blazor:onmouseout><title>46: 2.22</title></line><line class="dx-chart-hit" x1="632" y1="147.6" x2="632" y2="147.6" vector-effect="non-scaling-stroke" id="dx-area-ID-p19" role="img" aria-label="49: 1.63" blazor:onmouseover blazor:onmouseout><title>49: 1.63</title></line></svg><div class="dx-chart-caption">20 of 50 points · Managed C#</div></div>
        """;

    private static readonly string[] Quarters = ["Q1", "Q2", "Q3"];

    public DxStackedChartsTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
    }

    // South has no Q2 point: its share there is 0 and North's is 100%.
    private static IReadOnlyList<ChartPoint> Sales() =>
    [
        new(Category: "Q1", Y: 10, Series: "North"),
        new(Category: "Q2", Y: 20, Series: "North"),
        new(Category: "Q3", Y: 30, Series: "North"),
        new(Category: "Q1", Y: 30, Series: "South"),
        new(Category: "Q3", Y: 10, Series: "South", Color: "#123456"),
    ];

    private static IReadOnlyList<ChartPoint> Wave(string? series = null) =>
        [.. Enumerable.Range(0, 50).Select(i => new ChartPoint(X: i, Y: Math.Sin(i / 5.0) + 2, Series: series))];

    // A is 1 everywhere; B is 1 at an even X and 3 at an odd one, so both B's share and the total move.
    private static IReadOnlyList<ChartPoint> Layers() =>
    [
        .. Enumerable.Range(0, 10).Select(i => new ChartPoint(X: i, Y: 1, Series: "A")),
        .. Enumerable.Range(0, 10).Select(i => new ChartPoint(X: i, Y: i % 2 == 0 ? 1 : 3, Series: "B")),
    ];

    // ---- Percent off, or one series: exactly as before ----

    [Fact]
    public void Stacked_bar_chart_without_Percent_renders_as_before()
    {
        Assert.Equal(Stacked, Normalize(Render<DxStackedBarChart>(p => p.Add(c => c.Categories, Quarters).Add(c => c.Points, Sales())).Markup));
        Assert.Equal(Grouped, Normalize(Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, Sales()).Add(c => c.Stacked, false)).Markup));
        Assert.Equal(StackedInteractive, Normalize(Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, Sales()).Add(c => c.OnPointSelected, _ => { })).Markup));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("Only", false)]   // one named series is still one series
    [InlineData("Only", true)]    // and Percent needs two
    public void Area_chart_with_one_series_renders_as_before(string? series, bool percent)
    {
        using CultureScope scope = CultureScope.Invariant();
        Assert.Equal(Area, Normalize(Render<DxAreaChart>(p => p
            .Add(c => c.Points, Wave(series)).Add(c => c.Threshold, 20).Add(c => c.Percent, percent)).Markup));
        Assert.Equal(AreaZoomable, Normalize(Render<DxAreaChart>(p => p
            .Add(c => c.Points, Wave(series)).Add(c => c.Threshold, 20).Add(c => c.Percent, percent).Add(c => c.Zoomable, true)).Markup));
    }

    // ---- DxStackedBarChart.Percent ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // Percent stacks whatever Stacked says
    public void Percent_bars_stack_each_category_to_100_percent_and_read_as_shares(bool stacked)
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, Sales()).Add(c => c.Percent, true)
            .Add(c => c.Stacked, stacked).Add(c => c.OnPointSelected, _ => { }));

        Assert.Equal("100% stacked bar chart, 2 series across 3 categories", chart.Find("svg").GetAttribute("aria-label"));
        var rects = chart.FindAll("rect.dx-bar-rect");
        Assert.Equal(
            ["North, Q1: 25.0%", "South, Q1: 75.0%", "North, Q2: 100.0%", "South, Q2: 0.0%", "North, Q3: 75.0%", "South, Q3: 25.0%"],
            rects.Select(r => r.GetAttribute("aria-label")));

        // Every category fills the plot (Height 260: from y 14 down to the axis at 240), in one column.
        for (int c = 0; c < 3; c++)
        {
            Assert.Equal(226, Num(rects[2 * c], "height") + Num(rects[(2 * c) + 1], "height"), 6);
            Assert.Equal(14, Num(rects[(2 * c) + 1], "y"), 6);
            Assert.Equal(Num(rects[2 * c], "x"), Num(rects[(2 * c) + 1], "x"));
        }

        // A 0-100% axis in the gutter before the first bar, a gridline at each tick.
        Assert.Equal(["0%", "25%", "50%", "75%", "100%"], chart.FindAll("text.dx-stacked-tick").Select(t => t.TextContent));
        Assert.Equal(5, chart.FindAll("line.dx-combo-grid").Count);
        Assert.All(chart.FindAll("text.dx-stacked-tick"), t => Assert.True(Num(t, "x") < Num(rects[0], "x")));
    }

    [Fact]
    public void Percent_bars_and_axis_are_formatted_in_the_current_culture()
    {
        using CultureScope _ = CultureScope.For("de-DE");
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, Sales()).Add(c => c.Percent, true).Add(c => c.OnPointSelected, _ => { }));

        Assert.Equal("North, Q1: 25,0 %", Spaces(chart.Find("rect.dx-bar-rect").GetAttribute("aria-label")!));
        Assert.Equal("100 %", Spaces(chart.FindAll("text.dx-stacked-tick")[^1].TextContent));
    }

    // DX-20: Power BI's tooltip gives a field's own value after its name, so a named share follows the value it is of;
    // under Sales alone it would read as the sales figure. A 100% stacked area's points read the same.
    [Fact]
    public void Named_percent_bars_and_areas_give_the_value_and_its_share_after_it()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, Sales()).Add(c => c.Percent, true)
            .Add(c => c.FieldNames, new Dictionary<ChartField, string> { [ChartField.Series] = "Product", [ChartField.Category] = "Quarter", [ChartField.Y] = "Sales" }));
        IRenderedComponent<DxAreaChart> area = Render<DxAreaChart>(p => p.Add(c => c.Points, Layers()).Add(c => c.Percent, true)
            .Add(c => c.FieldNames, new Dictionary<ChartField, string> { [ChartField.Series] = "Product", [ChartField.X] = "Day", [ChartField.Y] = "Sales" }));

        Assert.Equal("Product: North, Quarter: Q1, Sales: 10 (25.0%)", chart.Find("rect.dx-bar-rect").GetAttribute("aria-label"));
        Assert.Equal("Product: A, Day: 1, Sales: 1 (25.0%)", area.Find("line[id$='-p1']").GetAttribute("aria-label"));
    }

    [Fact]
    public void Hiding_a_series_spreads_the_rest_over_100_percent()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, Sales()).Add(c => c.Percent, true).Add(c => c.OnPointSelected, _ => { }));

        chart.FindAll(".dx-pie-legend-btn")[1].Click();   // hide South

        Assert.Equal(["North, Q1: 100.0%", "North, Q2: 100.0%", "North, Q3: 100.0%"],
            chart.FindAll("rect.dx-bar-rect").Select(r => r.GetAttribute("aria-label")));
        Assert.All(chart.FindAll("rect.dx-bar-rect"), r => Assert.Equal(226, Num(r, "height"), 6));
    }

    // ---- DxStackedBarChart.ShowValues ----

    [Fact]
    public void ShowValues_prints_each_columns_visible_total_or_each_grouped_bars_value()
    {
        using CultureScope _ = CultureScope.For("en-US");
        IReadOnlyList<ChartPoint> sales = [.. Sales().Select(p => p with { Y = p.Y * 100 })];
        IRenderedComponent<DxStackedBarChart> chart = Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, sales).Add(c => c.ShowValues, true));
        IEnumerable<string> Values() => chart.FindAll("text.dx-bar-value").Select(t => t.TextContent);

        Assert.Equal(["4,000", "2,000", "4,000"], Values());
        // Above the column, whose top segment is South's, and below the chart's edge.
        Assert.Equal(16, Num(chart.FindAll("rect.dx-bar-rect")[1], "y"), 6);
        Assert.Equal(12, Num(chart.Find("text.dx-bar-value"), "y"), 6);

        chart.FindAll(".dx-pie-legend-btn")[1].Click();   // hide South
        Assert.Equal(["1,000", "2,000", "3,000"], Values());

        chart.FindAll(".dx-pie-legend-btn")[1].Click();
        chart.Render(p => p.Add(c => c.Stacked, false));
        Assert.Equal(["1,000", "3,000", "2,000", "0", "3,000", "1,000"], Values());
        Assert.Empty(chart.FindAll("text.dx-bar-value ~ rect"));   // a later bar would cover its last digit
        chart.Render(p => p.Add(c => c.Width, 120));                // the end bars' values are anchored to the svg's edges
        IReadOnlyList<IElement> values = chart.FindAll("text.dx-bar-value");
        Assert.Equal(("start", 3.0), (values[0].GetAttribute("text-anchor"), Num(values[0], "x")));
        Assert.Equal(("end", 117.0), (values[^1].GetAttribute("text-anchor"), Num(values[^1], "x")));
        Assert.All(values.Where(t => t.GetAttribute("text-anchor") == "middle"),
            t => Assert.InRange(Num(t, "x"), t.TextContent.Length * 4.2, 120 - (t.TextContent.Length * 4.2)));

        chart.Render(p => p.Add(c => c.Percent, true));
        Assert.Empty(Values());
    }

    // ---- DxAreaChart, two or more series ----

    [Fact]
    public void Area_chart_stacks_each_series_on_the_one_below_with_a_legend()
    {
        IRenderedComponent<DxAreaChart> chart = Render<DxAreaChart>(p => p.Add(c => c.Points, Layers()));

        Assert.Equal("Stacked area chart, 2 series, 20 downsampled points", chart.Find("svg").GetAttribute("aria-label"));
        Assert.Equal("20 of 20 points · Managed C#", chart.Find(".dx-chart-caption").TextContent);
        Assert.Equal(["A", "B"], chart.FindAll(".dx-pie-legend-btn").Select(b => b.TextContent));
        Assert.All(chart.FindAll(".dx-pie-legend-btn"), b => Assert.Equal("true", b.GetAttribute("aria-pressed")));
        Assert.Empty(chart.FindAll("polygon.dx-area-fill"));

        // Height 220, padding 8: the stack's top (4) at y 8, the zero line at 212; A's top (1) at y 161.
        (double X, double Y)[] a = Edge(chart, 0);
        (double X, double Y)[] b = Edge(chart, 1);
        Assert.Equal(10, a.Length);
        Assert.All(a, p => Assert.Equal(161, p.Y, 6));
        Assert.Equal([110.0, 8, 110, 8, 110, 8, 110, 8, 110, 8], b.Select(p => p.Y));
        Assert.Equal(8, a[0].X, 6);
        Assert.Equal(632, a[^1].X, 6);

        // A's band runs down to the zero line, B's down to A's top; each top edge has its own dash.
        Assert.Equal([.. a, .. Enumerable.Reverse(a).Select(p => (p.X, 212.0))], Band(chart, 0));
        Assert.Equal([.. b, .. Enumerable.Reverse(a)], Band(chart, 1));
        Assert.Null(chart.FindAll("polyline.dx-chart-line")[0].GetAttribute("stroke-dasharray"));
        Assert.Equal("6 3", chart.FindAll("polyline.dx-chart-line")[1].GetAttribute("stroke-dasharray"));
        Assert.NotEqual(
            chart.FindAll("polygon.dx-area-layer")[0].GetAttribute("style"),
            chart.FindAll("polygon.dx-area-layer")[1].GetAttribute("style"));
    }

    [Fact]
    public void Percent_area_chart_stacks_each_X_to_100_percent()
    {
        IRenderedComponent<DxAreaChart> chart = Render<DxAreaChart>(p => p.Add(c => c.Points, Layers()).Add(c => c.Percent, true));

        Assert.Equal("100% stacked area chart, 2 series, 20 downsampled points", chart.Find("svg").GetAttribute("aria-label"));

        // A is half the stack at an even X and a quarter at an odd one; B always reaches 100%.
        Assert.Equal([110.0, 161, 110, 161, 110, 161, 110, 161, 110, 161], Edge(chart, 0).Select(p => p.Y));
        Assert.All(Edge(chart, 1), p => Assert.Equal(8, p.Y, 6));
    }

    [Fact]
    public void Area_series_align_by_X_and_a_missing_X_adds_nothing()
    {
        // Out of order on purpose, and B has no point at X 5.
        IRenderedComponent<DxAreaChart> chart = Render<DxAreaChart>(p => p.Add(c => c.Points, (IReadOnlyList<ChartPoint>)
        [
            new(X: 10, Y: 2, Series: "A"), new(X: 0, Y: 2, Series: "A"), new(X: 5, Y: 2, Series: "A"),
            new(X: 10, Y: 2, Series: "B"), new(X: 0, Y: 2, Series: "B"),
        ]));

        // Laid out by the index of each distinct X (0, 5, 10); the stack reaches 4 at X 0 and 10, 2 at X 5.
        Assert.Equal([(8.0, 110.0), (320.0, 110.0), (632.0, 110.0)], Edge(chart, 0));
        Assert.Equal([(8.0, 8.0), (320.0, 110.0), (632.0, 8.0)], Edge(chart, 1));
    }

    [Fact]
    public void Area_legend_hides_a_layer_and_restacks_the_rest()
    {
        ChartLegendToggledEventArgs? toggled = null;
        IRenderedComponent<DxAreaChart> chart = Render<DxAreaChart>(p => p
            .Add(c => c.Points, Layers()).Add(c => c.OnLegendToggled, e => toggled = e));

        chart.FindAll(".dx-pie-legend-btn")[0].Click();   // hide A

        Assert.Equal(new ChartLegendToggledEventArgs("A", false), toggled);
        Assert.Equal("false", chart.FindAll(".dx-pie-legend-btn")[0].GetAttribute("aria-pressed"));
        Assert.Contains("dx-pie-legend-hidden", chart.FindAll(".dx-pie-legend-item")[0].ClassName);
        Assert.Equal("Stacked area chart, 1 series, 10 downsampled points", chart.Find("svg").GetAttribute("aria-label"));
        Assert.Single(chart.FindAll("polygon.dx-area-layer"));

        // B alone sits on the zero line, scaled to its own top (3), and keeps its dash.
        (double X, double Y)[] b = Edge(chart, 0);
        Assert.Equal([144.0, 8, 144, 8, 144, 8, 144, 8, 144, 8], b.Select(p => p.Y));
        Assert.Equal([.. b, .. Enumerable.Reverse(b).Select(p => (p.X, 212.0))], Band(chart, 0));
        Assert.Equal("6 3", chart.Find("polyline.dx-chart-line").GetAttribute("stroke-dasharray"));
    }

    [Fact]
    public void Each_area_series_is_downsampled_on_its_own_and_drawn_at_the_union()
    {
        // A spikes at index 100 and B at 700; a pass over either alone could drop the other's spike.
        IReadOnlyList<ChartPoint> points =
        [
            .. Enumerable.Range(0, 1000).Select(i => new ChartPoint(X: i, Y: i == 100 ? 50 : 1, Series: "A")),
            .. Enumerable.Range(0, 1000).Select(i => new ChartPoint(X: i, Y: i == 700 ? 50 : 1, Series: "B")),
        ];
        IRenderedComponent<DxAreaChart> chart = Render<DxAreaChart>(p => p.Add(c => c.Points, points).Add(c => c.Threshold, 20));

        double[] xs = [.. Edge(chart, 0).Select(p => p.X)];
        Assert.Equal(xs, Edge(chart, 1).Select(p => p.X));
        Assert.InRange(xs.Length, 20, 40);
        Assert.Contains(Math.Round(8 + (100 / 999.0 * 624), 1), xs);
        Assert.Contains(Math.Round(8 + (700 / 999.0 * 624), 1), xs);
    }

    [Fact]
    public void Zooming_a_stacked_area_chart_says_so_in_its_label()
    {
        IRenderedComponent<DxAreaChart> chart = Render<DxAreaChart>(p => p
            .Add(c => c.Points, Layers()).Add(c => c.Percent, true).Add(c => c.Zoomable, true));

        chart.Find("svg").TriggerEvent("onwheel", new WheelEventArgs { DeltaY = -100 });

        Assert.Equal("100% stacked area chart, 2 series, 20 downsampled points, zoomed in", chart.Find("svg").GetAttribute("aria-label"));
    }

    [Fact]
    public void Stacked_labels_resolve_their_own_keys()
    {
        Services.AddSingleton<IStringLocalizer<DxChartResources>>(new FakeStringLocalizer<DxChartResources>());

        Assert.Contains("§§PERCENTSTACKEDBARCHARTLABEL§§", Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, Sales()).Add(c => c.Percent, true)).Markup);
        Assert.Contains("§§AREACHARTSTACKEDLABEL§§", Render<DxAreaChart>(p => p.Add(c => c.Points, Layers())).Markup);
        Assert.Contains("§§AREACHARTPERCENTLABEL§§", Render<DxAreaChart>(p => p.Add(c => c.Points, Layers()).Add(c => c.Percent, true)).Markup);
        IRenderedComponent<DxAreaChart> zoomed = Render<DxAreaChart>(p => p.Add(c => c.Points, Layers()).Add(c => c.Zoomable, true));
        zoomed.Find("svg").TriggerEvent("onwheel", new WheelEventArgs { DeltaY = -100 });
        Assert.Contains("§§AREACHARTSTACKEDZOOMEDLABEL§§", zoomed.Markup);
    }

    [Theory]
    [InlineData("de-DE", "Gestapeltes 100-%-Balkendiagramm, 2 Reihen über 3 Kategorien", "Gestapeltes 100-%-Flächendiagramm, 2 Reihen, 20 ausgedünnte Punkte")]
    [InlineData("fr-FR", "Graphique à barres empilées à 100 %, 2 séries sur 3 catégories", "Graphique en aires empilées à 100 %, 2 séries, 20 points échantillonnés")]
    public void Stacked_labels_read_in_German_and_French(string culture, string bars, string areas)
    {
        Services.AddLocalization();
        using CultureScope _ = CultureScope.For(culture);

        Assert.Equal(bars, Spaces(Render<DxStackedBarChart>(p => p
            .Add(c => c.Categories, Quarters).Add(c => c.Points, Sales()).Add(c => c.Percent, true)).Find("svg").GetAttribute("aria-label")!));
        Assert.Equal(areas, Spaces(Render<DxAreaChart>(p => p
            .Add(c => c.Points, Layers()).Add(c => c.Percent, true)).Find("svg").GetAttribute("aria-label")!));
    }

    [Fact]
    public void Area_api_docs_no_longer_say_one_series_and_X_ignored()
    {
        // The demo's API table reads these summaries; DX-25 left them saying "a single series" and that X "is ignored".
        XDocument docs = XDocument.Load(Path.ChangeExtension(typeof(DxAreaChart).Assembly.Location, ".xml"));
        string Summary(string member) => Regex.Replace(docs.Descendants("member")
            .Single(m => (string?)m.Attribute("name") == member).Element("summary")!.Value, @"\s+", " ");

        Assert.DoesNotContain("a single series", Summary("T:BlazorDX.Components.DxAreaChart"));
        Assert.Contains("two or more", Summary("T:BlazorDX.Components.DxAreaChart"));
        Assert.Contains("With two or more", Summary("P:BlazorDX.Components.DxAreaChart.Points"));
    }

    [Theory]
    [InlineData(false, "A, 1: 1", "B, 1: 3")]
    [InlineData(true, "A, 1: 25.0%", "B, 1: 75.0%")]
    public void Area_layer_targets_sit_on_each_top_edge_and_read_the_series_own_value(bool percent, string a, string b)
    {
        using CultureScope _ = CultureScope.For("en-US");
        IRenderedComponent<DxAreaChart> chart = Render<DxAreaChart>(p => p.Add(c => c.Points, Layers()).Add(c => c.Percent, percent));

        // DX-20's targets, A's ten then B's, each on its layer's top edge (not at its own value).
        var targets = chart.FindAll("line.dx-chart-hit");
        Assert.Equal(20, targets.Count);
        Assert.Equal((a, b), (targets[1].GetAttribute("aria-label"), targets[11].GetAttribute("aria-label")));
        for (int n = 0; n < 2; n++)
        {
            Assert.Equal(Edge(chart, n), targets.Skip(10 * n).Take(10).Select(t => (Num(t, "x1"), Num(t, "y1"))));
        }
    }

    private static double Num(IElement e, string attribute) =>
        double.Parse(e.GetAttribute(attribute)!, CultureInfo.InvariantCulture);

    // A culture's percent sign may follow a no-break or narrow no-break space.
    private static string Spaces(string s) => s.Replace(' ', ' ').Replace(' ', ' ');

    private static (double X, double Y)[] Pairs(string points) =>
        [.. points.Split(' ').Select(p => p.Split(',')).Select(p =>
            (double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture)))];

    // The n-th drawn layer's top edge, and its filled band.
    private static (double X, double Y)[] Edge(IRenderedComponent<DxAreaChart> chart, int n) =>
        Pairs(chart.FindAll("polyline.dx-chart-line")[n].GetAttribute("points")!);

    private static (double X, double Y)[] Band(IRenderedComponent<DxAreaChart> chart, int n) =>
        Pairs(chart.FindAll("polygon.dx-area-layer")[n].GetAttribute("points")!);

    private static string Normalize(string markup)
    {
        markup = Regex.Replace(markup, "[0-9a-f]{32}", "ID");
        return Regex.Replace(markup, @"blazor:(on\w+)=""\d+""", "blazor:$1");
    }
}
