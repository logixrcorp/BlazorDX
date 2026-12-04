using System.Text.RegularExpressions;
using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Navigation;
using BlazorDX.Primitives.Overlays;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// The charts, the calendar and the roving widgets let Tab leave them (WCAG 2.1.2). Blazor's blanket
/// keydown preventDefault cancelled Tab too; the element that holds focus carries data-dx-nav-keys
/// instead, and the library's JS initializer (wwwroot/BlazorDX.Components.lib.module.js) cancels only
/// the keys they handle.
/// </summary>
public sealed class NavKeysTests : AsyncBunitContext
{
    private static readonly IReadOnlyList<ChartPoint> Points = [new(X: 0, Y: 1, Category: "A"), new(X: 1, Y: 2, Category: "B")];

    public NavKeysTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IChartZoomInterop, NullChartZoomInterop>();
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
    }

    [Fact]
    public void Arrow_key_widgets_mark_their_tab_stop_and_do_not_cancel_every_key()
    {
        AssertMarked(Render<DxBarChart>(p => p.Add(c => c.Points, Points).Add(c => c.OnPointSelected, _ => { })), ".dx-chart-svg");
        AssertMarked(Render<DxPieChart>(p => p.Add(c => c.Points, Points).Add(c => c.OnPointSelected, _ => { })), ".dx-pie-svg");
        AssertMarked(Render<DxLineChart>(p => p.Add(c => c.Points, Points).Add(c => c.Zoomable, true)), ".dx-chart-svg");
        AssertMarked(Render<DxCalendar>(p => p.Add(c => c.Month, new DateOnly(2026, 6, 1))), ".dx-cal-grid");
    }

    [Fact]
    public void Listbox_scroll_box_is_not_a_tab_stop()
    {
        // Firefox makes any scroller a Tab stop, options or not: Shift+Tab from an option stopped on the list
        // (BlazorDX #34's Firefox E2E, TabLeavesE2ETests). The options' roving tabindex is the one stop.
        IReadOnlyList<ListOption<string>> options = [new("a", "Alpha"), new("b", "Beta")];
        IRenderedComponent<DxListbox<string>> listbox = Render<DxListbox<string>>(p => p.Add(c => c.Items, options));

        Assert.Equal("-1", listbox.Find("[role=listbox]").GetAttribute("tabindex"));
    }

    [Fact]
    public void Roving_widgets_mark_every_element_that_takes_focus_and_do_not_cancel_every_key()
    {
        IReadOnlyList<ListOption<string>> options = [new("a", "Alpha"), new("b", "Beta")];
        IReadOnlyList<MenuItem> items = [new("Cut"), new("Copy")];

        AssertAllMarked(Render<DxTabs>(p => p.Add(c => c.Items, [new TabItem("One", _ => { }), new TabItem("Two", _ => { })])), "[role=tab]", 2);
        AssertAllMarked(Render<DxListbox<string>>(p => p.Add(c => c.Items, options)), "[role=option]", 2);

        IRenderedComponent<DxSelect<string>> select = Render<DxSelect<string>>(p => p.Add(c => c.Items, options));
        select.Find(".dx-select-trigger").Click();
        AssertAllMarked(select, ".dx-select-trigger, [role=option]", 3);

        AssertAllMarked(Render<DxMenu>(p => p.Add(c => c.Open, true).Add(c => c.Items, items)), "[role=menuitem]", 2);

        IRenderedComponent<DxContextMenu> context = Render<DxContextMenu>(p => p.Add(c => c.Items, items));
        context.Find(".dx-ctx-region").TriggerEvent("oncontextmenu", new MouseEventArgs());
        AssertAllMarked(context, "[role=menuitem]", 2);

        IRenderedComponent<DxDatePicker> picker = Render<DxDatePicker>();
        picker.Find(".dx-date-trigger").Click();
        AssertAllMarked(picker, ".dx-date-trigger, [role=grid]", 2);
    }

    [Fact]
    public void No_doc_says_these_widgets_still_cancel_every_keydown()
    {
        // docs/learn/slicer.md said DxListbox, DxSelect and DxDatePicker "cancel every keydown" after DX-16 stopped it.
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "BlazorDX.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        IEnumerable<string> docs = Directory.EnumerateFiles(Path.Combine(root.FullName, "docs"), "*.md", SearchOption.AllDirectories)
            .Append(Path.Combine(root.FullName, "samples", "BlazorDX.Demo", "BlazorDX.Demo", "wwwroot", "blazordx-llms.md"));
        Assert.All(docs, doc => Assert.False(Regex.IsMatch(File.ReadAllText(doc), "cancels? every keydown"), doc));
    }

    private static void AssertAllMarked<T>(IRenderedComponent<T> cut, string focusTargets, int count)
        where T : IComponent
    {
        IReadOnlyList<IElement> targets = cut.FindAll(focusTargets);
        Assert.Equal(count, targets.Count);
        Assert.All(targets, target => Assert.True(target.HasAttribute("data-dx-nav-keys"), target.OuterHtml));
        Assert.DoesNotContain("blazor:onkeydown:preventDefault", cut.Markup);
    }

    private static void AssertMarked<T>(IRenderedComponent<T> cut, string tabStop)
        where T : IComponent
    {
        IElement stop = cut.Find(tabStop);
        Assert.Equal("0", stop.GetAttribute("tabindex"));
        Assert.True(stop.HasAttribute("data-dx-nav-keys"));
        Assert.DoesNotContain("blazor:onkeydown:preventDefault", cut.Markup);
    }
}
