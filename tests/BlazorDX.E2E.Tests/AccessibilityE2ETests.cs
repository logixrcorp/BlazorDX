using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using Xunit;
using Xunit.Abstractions;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// Runs the axe-core accessibility engine against the showcase and the TicketDesk demo app in a
/// real browser, and fails on any serious/critical WAI-ARIA / WCAG violation. This is the
/// automated half of the accessibility story (the screen-reader audit is the manual half) — and
/// the backing for the "axe checks pass" claim, enforced in CI rather than asserted in a doc.
/// </summary>
[Collection("e2e")]
public sealed class AccessibilityE2ETests(PlaywrightFixture fx, ITestOutputHelper output)
{
    // WCAG 2.2 A and AA asked for by tag (PLAT-40). axe's default run skips its
    // WCAG 2.2 rules ("disabled by default, until WCAG 2.2 is more widely adopted"), and a tag
    // request runs every rule carrying the tag, disabled or not. Against the default run this
    // adds exactly one rule, `target-size` (2.5.8, impact serious). Nothing is lost: every
    // default rule carries one of these tags, and `experimental`/`deprecated` stay excluded.
    internal static readonly AxeRunOptions Wcag22AA = new()
    {
        RunOnly = new RunOnlyOptions
        {
            Type = "tag",
            Values = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22a", "wcag22aa", "best-practice"],
        },
    };

    [SkippableTheory]
    [InlineData("/")]
    [InlineData("/faq")]
    [InlineData("/app")]
    [InlineData("/app/records")]
    [InlineData("/app/changes")]
    [InlineData("/app/cmdb")]
    [InlineData("/app/kb")]
    [InlineData("/app/new")]
    [InlineData("/app/record/1")]
    [InlineData("/mail")]        // Mailbox example app: its list text was 2.56:1 (DX-32)
    [InlineData("/ecm")]         // ContentVault example app: the selected folder's count was 3.86:1 (DX-32)
    [InlineData("/files")]       // hybrid drag-and-drop file manager
    [InlineData("/calendar")]    // inline month calendar (single + range)
    [InlineData("/scheduler")]   // scheduler month/day/week views
    [InlineData("/docviewer")]   // PDF / document viewer
    [InlineData("/excel")]       // read-only virtualized spreadsheet viewer
    [InlineData("/excel-edit")]  // editable spreadsheet: cell edit + formula recalc
    [InlineData("/word")]        // read-only semantic Word document viewer
    [InlineData("/word-edit")]   // round-trip .docx editor over the rich-text surface
    [InlineData("/htmx/doc")]            // static-SSR + HTMX read-only doc viewer (Excel default)
    [InlineData("/htmx/doc?kind=word")]  // ... Word semantic HTML
    [InlineData("/htmx/doc?kind=pdf")]   // ... PDF embed shell + download fallback
    [InlineData("/reports")]             // static-SSR + HTMX SSRS report viewer (embed + parameter form)
    [InlineData("/powerbi")]             // interactive Power BI embed (wrapper container, loading/error)
    [InlineData("/charts")]              // all 25 chart types, incl. interactive selection (Bar/Treemap/Network graph/Word cloud)
    [InlineData("/charts-multi")]        // clustered bars, several lines, bar + line combo with a second axis
    [InlineData("/charts-multi?dir=rtl")] // the combo chart mirrors: its second axis moves to the left
    [InlineData("/dashboard")]           // linked filtering: bar, pie and grid in one DxFilterScope, DxFilterBar chips
    [InlineData("/slicers")]             // DxSlicer list, dropdown, date and number ranges in one DxFilterScope (DX-8)
    [InlineData("/slicers?dir=rtl")]     // ... mirrored
    // ---- The rest of the showcase ----
    // Added after an audit found 37 of the demo's 59 concrete routes were never swept, which made
    // the roadmap's "zero serious/critical violations over the showcase" a claim about the listed
    // routes rather than the showcase. Adding a route is cheap; the point is that the claim is now
    // checkable against the whole thing, and stays that way as pages are added.
    // The screen-reader audit kit itself. A page that recruits people to the manual pass would be
    // a poor advertisement for it if it were the one route nobody had swept.
    [InlineData("/audit")]
    [InlineData("/barcodes")]
    [InlineData("/chat")]
    [InlineData("/command")]
    [InlineData("/docs")]
    [InlineData("/docs/dialog")]          // a component page: the API table, its scroll region and the sidebar disclosure (DX-28)
    [InlineData("/elements")]
    [InlineData("/errors")]
    [InlineData("/feedback")]
    [InlineData("/formatting")]           // conditional formatting on DxDataGrid columns (DX-13)
    [InlineData("/formatting?dir=rtl")]   // ... the data bars grow from the right
    [InlineData("/forms")]
    [InlineData("/gantt")]
    [InlineData("/grid")]
    [InlineData("/hotkeys")]
    [InlineData("/htmx")]
    // /imageeditor was excluded for months as the one route with an undiagnosable violation. It
    // was diagnosable; the report just never printed the field that identified it. Once the
    // message carried the check text as well as the selector, the answer was immediate and dull:
    // .dx-imgedit-empty at 2.45:1. Both halves of the old note were also wrong — it was never
    // `:root`, and it failed on Chromium too. Every earlier attempt had been reasoning from a
    // symptom the tooling had garbled.
    [InlineData("/imageeditor")]
    [InlineData("/kanban")]
    [InlineData("/keyboard")]
    [InlineData("/kpi")]         // DxKpiCard row (DX-10)
    [InlineData("/layout")]
    [InlineData("/markdown")]
    [InlineData("/menu")]
    [InlineData("/overlays")]
    [InlineData("/paging")]
    [InlineData("/pickers")]
    [InlineData("/pivot")]
    [InlineData("/popover")]
    [InlineData("/query")]
    [InlineData("/rating")]
    [InlineData("/remote")]
    [InlineData("/richtext")]
    [InlineData("/select")]
    [InlineData("/sortable")]
    [InlineData("/structure")]
    [InlineData("/support")]
    [InlineData("/theme")]
    [InlineData("/tiles")]
    [InlineData("/transfer")]
    [InlineData("/tree")]
    [InlineData("/virtualize")]
    [InlineData("/wizard")]
    [InlineData("/dialog")]              // Overlays family (dx-overlay.css): Dialog, backed by DxDialog/DialogPrimitive
    [InlineData("/dialog?dir=rtl")]      // same route under dir="rtl" — ADR 0016's RTL pilot (logical-property CSS)
    // The RTL sweep, widened beyond the pilot. axe reports direction-independent failures
    // (contrast, names, roles), so these catch mirroring that breaks semantics — an overlapped or
    // clipped control loses its accessible name — not mirroring that merely looks wrong. The three
    // routes are the densest directional layouts in the showcase.
    [InlineData("/scheduler?dir=rtl")]   // grid of day columns — the most direction-sensitive layout
    [InlineData("/app/records?dir=rtl")] // DxDataGrid: sort/filter affordances, sticky header, toolbar
    [InlineData("/charts?dir=rtl")]      // chart geometry is C#-computed; ComboChartE2ETests checks its text sits as in LTR
    // Added once every stylesheet was converted. These exercise the sheets whose bare
    // left/right positioning was flipped rather than merely mapped — the judgment calls, which
    // is where a conversion mistake would actually show.
    [InlineData("/controls?dir=rtl")]    // dx-input: DxPassword's affixed reveal button
    [InlineData("/files?dir=rtl")]       // dx-filemanager, plus dx-layout's toast host
    [InlineData("/excel?dir=rtl")]       // dx-spreadsheet: the sticky row-number gutter
    [InlineData("/maps")]                // DxTileMap + DxMap: choropleth, bubbles, legend, data table
    [InlineData("/maps?dir=rtl")]        // the map SVG stays unmirrored; legend and table flip
    [InlineData("/export")]              // DxChartExport + DxPrintRegion: export buttons, live region, print button
    [InlineData("/export?dir=rtl")]
    [InlineData("/drilldown")]           // DxDrillDown: breadcrumb buttons over a bar chart, live region, a scope-filtered pie
    [InlineData("/drilldown?dir=rtl")]
    [InlineData("/filter-url")]          // DxFilterUrl, DxFilterBookmarks, slicers on an app-level FilterState, drill-through links (DX-22)
    [InlineData("/filter-url?dir=rtl")]
    [InlineData("/filter-url/orders")]   // the drill-through page: its slicer shares the state, a grid of the matching orders
    [InlineData("/small-multiples")]     // DxSmallMultiples: a grid of labelled groups, bar charts with selection, line charts
    [InlineData("/small-multiples?dir=rtl")]
    [InlineData("/chart-tooltips")]      // TooltipTemplate on a bar (a bar chart inside), a scatter, a line and a treemap, a pie's default tooltip (DX-20)
    [InlineData("/chart-tooltips?dir=rtl")]
    [InlineData("/charts-stacked")]      // 100% stacked bars with a percent axis, stacked and 100% stacked areas, toggle legends (DX-25)
    [InlineData("/charts-stacked?dir=rtl")]
    [InlineData("/privacy")]             // third parties each page loads (DX-30)
    [InlineData("/hr")]                  // PeopleHub example app: dashboard, directory, onboarding, org chart, time off
    [InlineData("/hr/directory")]
    [InlineData("/hr/onboarding")]
    [InlineData("/hr/org")]
    [InlineData("/hr/timeoff")]
    [InlineData("/sales")]               // the sales report: slicers, KPI cards, charts and a map in one DxFilterScope (DX-45)
    [InlineData("/sales?dir=rtl")]
    public async Task Page_has_no_serious_axe_violations(string route)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();

        // Released in the finally: this theory opens one browser context per route, and they used
        // to survive until the whole run ended. See PlaywrightFixture.CloseAsync.
        try
        {
            // Load, not NetworkIdle. E2EHelpers already documents the hazard: a page that opens a
            // persistent connection during its initial render never goes network-idle, so the wait
            // burns its full 60s timeout on that route. That was survivable at 22 routes and is not
            // at 58 — the WebKit job ran for 38 minutes and was killed by the runner. Nothing is lost,
            // because the readiness signal that actually matters is the hydration wait just below.
            await page.GotoAsync($"{fx.BaseUrl}{route}", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });

            // Let interactive components hydrate so axe inspects the live DOM, not just the prerender.
            try
            {
                await page.WaitForFunctionAsync("() => !!window.DotNet", null, new PageWaitForFunctionOptions { Timeout = 30_000 });
            }
            catch (TimeoutException)
            {
                // Static-only routes never define window.DotNet — the prerendered DOM is what we audit.
            }

            await page.WaitForTimeoutAsync(400);

            AxeResult result = await page.RunAxe(Wcag22AA);

            AxeResultItem[] serious = result.Violations
                .Where(v => v.Impact is "serious" or "critical")
                .ToArray();

            // The message carries the diagnosis, not just the selector. This printed only the
            // target, which is why the /imageeditor contrast failure below has survived three
            // attempts at it: axe reports `:root` when it cannot attribute a computed colour, so
            // the selector alone names nothing to fix, while the check message carries the actual
            // foreground, background and ratio. A CI-only failure is the case where the person
            // reading the log cannot open the page, so the log has to be enough on its own.
            string report = string.Join("\n\n", serious.Select(v =>
            {
                string nodes = string.Join("\n", v.Nodes.Take(3).Select(n =>
                    $"      target : {n.Target}\n"
                    + $"      html   : {Clip(n.Html)}\n"
                    + $"      why    : {Clip(string.Join(" | ", n.Any.Select(c => c.Message)))}"));

                return $"  [{v.Impact}] {v.Id} — {v.Help} ({v.Nodes.Length} node(s))\n{nodes}";
            }));

            Assert.True(serious.Length == 0, $"axe-core found {serious.Length} serious/critical violation(s) on {route}:\n{report}");
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    /// <summary>
    /// Which WCAG 2.2 rules the sweep evaluates, and what the tag request adds over axe's default
    /// run, printed to the log (PLAT-40). Fails if the tags stop reaching axe's 2.2 rules.
    /// </summary>
    [SkippableFact]
    public async Task Reports_the_wcag22_rules_it_evaluates()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoAsync($"{fx.BaseUrl}/", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });
            AxeResultItem[] tagged = Evaluated(await page.RunAxe(Wcag22AA));
            HashSet<string> defaults = [.. Evaluated(await page.RunAxe()).Select(r => r.Id)];

            string[] wcag22 = [.. tagged.Where(r => r.Tags.Any(t => t is "wcag22a" or "wcag22aa")).Select(r => r.Id).Order(StringComparer.Ordinal)];
            string[] added = [.. tagged.Select(r => r.Id).Where(id => !defaults.Contains(id)).Order(StringComparer.Ordinal)];
            output.WriteLine($"axe evaluated {tagged.Length} rules on /. WCAG 2.2 A/AA: {string.Join(", ", wcag22)}. Added over the default run: {string.Join(", ", added)}.");

            Assert.Contains("target-size", wcag22);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    /// <summary>
    /// axe rates a missing h1 or a skipped heading level "moderate", below the sweep's bar, so the
    /// routes that had one (DX-32: /mail had no h1, /ecm began at h2, the other two went h1 to h3;
    /// the sample documents on /markdown, /word, /word-edit, /docviewer and /htmx/doc?kind=word began
    /// with a second h1) are checked here, along with the single <c>&lt;main&gt;</c> their layouts render.
    /// </summary>
    [SkippableTheory]
    [InlineData("/mail")]
    [InlineData("/ecm")]
    [InlineData("/structure")]
    [InlineData("/app/cmdb")]
    [InlineData("/markdown")]
    [InlineData("/word")]
    [InlineData("/word-edit")]
    [InlineData("/docviewer")]
    [InlineData("/htmx/doc?kind=word", false)]
    [InlineData("/htmx/doc?kind=word&page=1", false)]
    public async Task Page_has_one_h1_one_main_and_no_skipped_heading_level(string route, bool interactive = true)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            if (interactive)
            {
                await page.GotoInteractiveAsync($"{fx.BaseUrl}{route}", "h1", WaitUntilState.Load);
            }
            else
            {
                await page.GotoAsync($"{fx.BaseUrl}{route}", new PageGotoOptions { Timeout = 60_000 });
            }

            if (route == "/docviewer")
            {
                // The viewer opens on an image; its Markdown sample is the one with headings.
                await page.Locator(".dx-docview-item", new() { HasText = "README.md" }).ClickAsync();
                await Assertions.Expect(page.Locator(".dx-docview-main").GetByRole(AriaRole.Heading, new() { Name = "BlazorDX" })).ToBeVisibleAsync();
            }

            int[] levels = await page.EvaluateAsync<int[]>("() => [...document.querySelectorAll('h1,h2,h3,h4,h5,h6')].map(h => +h.tagName[1])");

            Assert.Equal(1, levels.Count(l => l == 1));
            Assert.Equal(1, levels[0]);
            for (int i = 1; i < levels.Length; i++)
            {
                Assert.True(levels[i] <= levels[i - 1] + 1, $"{route}: an h{levels[i]} follows an h{levels[i - 1]}");
            }

            Assert.Equal(1, await page.Locator("main").CountAsync());
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // axe does not measure a control's edge against what is behind it (WCAG 1.4.11 asks 3:1). The demo site sets its own
    // --dx-control-border, and "inherit" on the body takes it back to the library's (DX-37).
    [SkippableTheory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("dark", "--dx-surface: #4c566a; --dx-text: #eceff4; --dx-border: #7b88a1; --dx-accent: #88c0d0;")]   // an app's own theme
    public async Task Control_edges_have_3_to_1_contrast(string theme, string tokens = "")
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/controls", ".dx-switch-track");
            string[] faint = await page.EvaluateAsync<string[]>("""
                async ([theme, tokens]) => {
                  document.body.dataset.dxTheme = theme;
                  document.body.style.cssText = tokens + '--dx-control-border: inherit; background: var(--dx-surface)';
                  await Promise.all(document.getAnimations().map(a => a.finished));
                  const canvas = document.createElement('canvas').getContext('2d');
                  const luminance = color => {
                    canvas.fillStyle = color;
                    canvas.fillRect(0, 0, 1, 1);
                    const [r, g, b] = [...canvas.getImageData(0, 0, 1, 1).data].map(v => v / 255).map(v => v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
                    return 0.2126 * r + 0.7152 * g + 0.0722 * b + 0.05;
                  };
                  const behind = luminance(getComputedStyle(document.body).backgroundColor);
                  const controls = [...document.querySelectorAll('.dx-input, .dx-check-box, .dx-radio-dot, .dx-switch-track')];
                  return controls.length < 8 ? ['only ' + controls.length + ' controls'] : controls.flatMap(e => {
                    const style = getComputedStyle(e);
                    const edge = luminance(e.matches('.dx-switch-track') ? style.backgroundColor : style.borderTopColor);
                    const ratio = Math.max(edge, behind) / Math.min(edge, behind);
                    return ratio < 3 ? [`${e.className} ${ratio.toFixed(2)}:1`] : [];
                  });
                }
                """, new[] { theme, tokens });
            Assert.Empty(faint);
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // The sweep above opens /theme in its light theme. In the dark one the tab panel's text was dark on dark (DX-37).
    [SkippableFact]
    public async Task The_theme_demo_has_no_serious_axe_violations_in_dark()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync($"{fx.BaseUrl}/theme", ".dx-tabs");
            await page.GetByRole(AriaRole.Button, new() { Name = "Dark", Exact = true }).ClickAsync();
            await Assertions.Expect(page.Locator("[data-dx-theme=dark]")).ToBeVisibleAsync();
            AxeResult result = await page.RunAxe(Wcag22AA);
            Assert.Empty(result.Violations.Where(v => v.Impact is "serious" or "critical").SelectMany(v => v.Nodes).Select(n => n.Html));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // A grid's group rows, a form's errors and the placeholders had light-theme colours, faint on a dark page (DX-36, DX-37).
    // axe does not measure a placeholder, so it is compared with the muted text colour, which the sweep above measures.
    [SkippableTheory]
    [InlineData("/remote", ".dx-grid-group-count")]
    [InlineData("/forms", ".dx-form", ".dx-field-error")]
    [InlineData("/pickers", ".dx-combo-input")]
    [InlineData("/chat", ".dx-chat-input")]
    public async Task A_dark_page_has_no_faint_text(string route, string ready, string? shown = null)
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        IPage page = await fx.NewPageAsync();
        try
        {
            await page.GotoInteractiveAsync(fx.BaseUrl + route, ready);
            await page.EvaluateAsync("""
                document.body.dataset.dxTheme = 'dark';
                document.body.style.background = 'var(--dx-surface)';
                document.querySelectorAll('[type=submit]').forEach(b => b.click());
                """);
            await page.WaitForSelectorAsync(shown ?? ready);
            string[] faint = await page.EvaluateAsync<string[]>("""
                [...document.querySelectorAll('[class*=dx-][placeholder]')]
                  .filter(e => getComputedStyle(e, '::placeholder').color !== 'rgb(148, 163, 184)').map(e => e.className)
                """);
            Assert.Empty(faint);
            AxeResult result = await page.RunAxe(Wcag22AA);
            Assert.Empty(result.Violations.Where(v => v.Impact is "serious" or "critical").SelectMany(v => v.Nodes).Select(n => n.Html));
        }
        finally
        {
            await PlaywrightFixture.CloseAsync(page);
        }
    }

    // Every rule axe ran, whatever it found.
    private static AxeResultItem[] Evaluated(AxeResult r) => [.. r.Passes, .. r.Violations, .. r.Incomplete, .. r.Inapplicable];

    // Keeps one violation's detail readable in a CI log without letting a minified stylesheet or
    // a data: URI bury the next one.
    private static string Clip(string? text, int max = 300)
    {
        string flat = (text ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ').Trim();
        while (flat.Contains("  ", StringComparison.Ordinal))
        {
            flat = flat.Replace("  ", " ", StringComparison.Ordinal);
        }

        return flat.Length <= max ? flat : flat[..max] + "…";
    }

    /// <summary>
    /// The one RTL assertion about <i>layout</i> rather than semantics: a control's directional
    /// order actually mirrors.
    /// </summary>
    /// <remarks>
    /// Every other RTL check in the suite is axe-based, and axe is direction-agnostic — a
    /// stylesheet could be entirely unconverted and pass all of them. <c>RtlLogicalPropertyTests</c>
    /// closes most of that gap statically, but it can only read CSS text; it cannot tell whether a
    /// browser actually flipped anything. This is the end-to-end half.
    /// <para>
    /// <c>DxSelect</c>'s trigger is the subject because it is the simplest control in the pilot
    /// stylesheet with an unambiguous leading/trailing pair: <c>.dx-select-value</c> then
    /// <c>.dx-select-caret</c>, laid out by <c>justify-content: space-between</c>. If anyone
    /// re-physicalizes that rule — a <c>float</c>, an absolute <c>left:</c>, a fixed
    /// <c>flex-direction: row</c> — the caret stops mirroring and this fails.
    /// </para>
    /// </remarks>
    [SkippableFact]
    public async Task Select_trigger_mirrors_its_caret_under_rtl()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);

        (double value, double caret, string direction) ltr = await MeasureSelectTriggerAsync("/select");
        (double value, double caret, string direction) rtl = await MeasureSelectTriggerAsync("/select?dir=rtl");

        // Guard against the whole test passing vacuously by comparing two LTR pages: if ?dir=rtl
        // ever stops reaching App.razor's <html dir> the mirroring assertion below is meaningless.
        Assert.Equal("ltr", ltr.direction);
        Assert.Equal("rtl", rtl.direction);

        Assert.True(ltr.caret > ltr.value, $"LTR: caret ({ltr.caret}) should sit after the value ({ltr.value}).");
        Assert.True(rtl.caret < rtl.value, $"RTL: caret ({rtl.caret}) should sit before the value ({rtl.value}).");
    }

    private async Task<(double Value, double Caret, string Direction)> MeasureSelectTriggerAsync(string route)
    {
        IPage page = await fx.NewPageAsync();

        // Load, for the same reason as the axe theory above; the hydration wait that follows is
        // what this measurement actually depends on.
        await page.GotoAsync($"{fx.BaseUrl}{route}", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60_000 });

        // /select is @rendermode InteractiveWebAssembly: the server-prerendered markup is thrown
        // away and re-created when the WASM runtime finishes booting. Waiting for an element and
        // then measuring it in a second call straddles that swap — the node found by the wait can
        // be detached by the time it is measured, and BoundingBoxAsync returns null for a detached
        // node instead of re-resolving. That is what made this Firefox-only and intermittent:
        // Firefox is the slowest of the three to start WASM.
        await page.WaitForFunctionAsync("() => !!window.DotNet", null,
            new PageWaitForFunctionOptions { Timeout = 60_000 });

        // So take one atomic in-page measurement, polled until both boxes are laid out. Returning
        // null keeps WaitForFunctionAsync polling, so there is no window between "found" and
        // "measured" for a re-render to slip into.
        //
        // Centres, not edges: the two boxes have different widths, so comparing left edges would
        // report an ordering difference that is really a width difference.
        IJSHandle measurement = await page.WaitForFunctionAsync(
            """
            () => {
                const value = document.querySelector('.dx-select-trigger .dx-select-value');
                const caret = document.querySelector('.dx-select-trigger .dx-select-caret');
                if (!value || !caret) return null;
                const v = value.getBoundingClientRect();
                const c = caret.getBoundingClientRect();
                if (v.width === 0 || c.width === 0) return null;
                return [v.x + (v.width / 2), c.x + (c.width / 2)];
            }
            """,
            null,
            new PageWaitForFunctionOptions { Timeout = 30_000 });

        double[] centres = await measurement.JsonValueAsync<double[]>();
        string direction = await page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).direction");

        await PlaywrightFixture.CloseAsync(page);
        return (centres[0], centres[1], direction);
    }
}
