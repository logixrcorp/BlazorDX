using BlazorDX.Interop;
using BlazorDX.Primitives.Charts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorDX.Components;

/// <summary>
/// One chart's tooltip (DX-20), held by every chart beside its <see cref="ChartSelectionPrimitive"/>:
/// the panel for the mark the pointer is on, or a key made active or focused
/// (<see cref="ChartSelectionPrimitive.TipIndex"/>), showing the chart's <c>TooltipTemplate</c> over the
/// mark's <typeparamref name="T"/> (a <see cref="ChartPoint"/>, or the chart's own mark type), else the
/// mark's own label. Every chart follows Power BI's model (docs/adr/0022-chart-keyboard-tooltips.md): it calls
/// <see cref="Target"/> on its focus target, <see cref="Point"/> on each mark and <see cref="Render"/> last.
/// </summary>
internal sealed class ChartTip<T>(ChartSelectionPrimitive selection, string id)
{
    private T point = default!;
    private string label = string.Empty;
    private bool found;
    private int seen;
    private int count;

    // This render's settings, from Target: the chart's ShowTooltips, whether it is inert (drawn in another chart's
    // tooltip, or on a page that is not interactive), and what selecting and hovering a mark raise.
    private bool show = true;
    private bool inert;
    private Func<int, bool, Task>? select;
    private Func<int, Task>? hover;

    /// <summary>Whether selecting a mark does something, so its marks are buttons that take <c>aria-pressed</c>.</summary>
    public bool Selects => select is not null;

    /// <summary>
    /// The chart's focus target, before its marks: one tab stop per chart, as in Power BI, whatever the chart has
    /// wired. A <c>role="application"</c> whose arrow keys, Home and End move the active mark (<see cref="Active"/>),
    /// Ctrl+H shows or hides its tooltip, Escape leaves the marks (it closes the tooltip and no mark stays active, so
    /// Enter and Space are the page's again; focus stays on the chart), and Enter or Space select it where
    /// <paramref name="select"/> is given, Ctrl+Enter and Ctrl+Space multi-select (<see cref="KeyDownAsync"/>). While the page is not interactive
    /// (<paramref name="rendererInfo"/>, the component's <c>() =&gt; RendererInfo</c>: static rendering, or before
    /// hydration), where no key would do anything, and inside another chart's tooltip (<paramref name="inTooltip"/>),
    /// which never takes focus, it is a <c>role="img"</c> and nothing more, and its marks keep only their titles.
    /// <paramref name="show"/> is the chart's <c>ShowTooltips</c>. <paramref name="select"/> raises the chart's
    /// selection callback for a mark, and whether Ctrl (or Cmd on a click) was held, Power BI's multi-select; null when the
    /// chart has none. <paramref name="hover"/> its hover callback (-1 when the
    /// pointer leaves a mark). <paramref name="onKey"/> stands in for <see cref="KeyDownAsync"/> on a chart with keys
    /// of its own (a zoom's).
    /// </summary>
    public void Target(
        RenderTreeBuilder builder, int sequence, object receiver, Func<RendererInfo> rendererInfo, ChartTooltip? inTooltip, bool show,
        int count, Func<int, string> markId, Func<int, bool, Task>? select = null, Func<int, Task>? hover = null,
        Func<KeyboardEventArgs, Task>? onKey = null)
    {
        (this.show, inert) = (show, inTooltip is not null || !Interactive(rendererInfo));
        (this.select, this.hover) = inert ? (null, null) : (select, hover);
        builder.AddAttribute(sequence, "role", inert ? "img" : "application");
        if (inert)
        {
            return;
        }

        builder.AddAttribute(sequence + 1, "tabindex", "0");
        Active(builder, sequence + 2, count, markId);
        builder.AddAttribute(sequence + 3, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(receiver, onKey ?? KeyDownAsync));
        // The keys the module cancels here, and no others (the page keeps PageUp, PageDown and the rest): "chart" the
        // arrows, Home and End; "select" Enter and Space, with or without Ctrl, once a mark is active for them to select
        // (Active above clamps it first, and the arrow key, Ctrl+H or click that makes one active renders the new value);
        // "tip" Ctrl+H, which would open the browser's history. A chart with no marks (no data, or every series hidden) uses none of them,
        // only a zoom's keys where it has its own; with neither it writes no attribute, as a value without "chart" would
        // cancel the full set.
        // ponytail: under Blazor Server a Space pressed before the arrow key's render arrives selects and scrolls the page
        // too; if that bites, the module can take "select" as on from the arrow key itself until the render comes.
        builder.AddAttribute(sequence + 4, "data-dx-nav-keys", count > 0
            ? "chart" + (Selects && selection.HasActive ? " select" : string.Empty) + (show ? " tip" : string.Empty)
            : onKey is null ? null : "chart");
        Focus(builder, sequence + 5, receiver);
    }

    /// <summary>
    /// Whether the page is interactive. A renderer that sets no <c>RendererInfo</c> counts as interactive: an app's own
    /// bUnit test that never calls <c>SetRendererInfo</c> (bUnit throws its <c>MissingRendererInfoException</c>), or a
    /// renderer that leaves the base class's null (<c>RenderHandle</c> throws <see cref="InvalidOperationException"/>).
    /// </summary>
    private static bool Interactive(Func<RendererInfo> rendererInfo)
    {
        try
        {
            return rendererInfo().IsInteractive;
        }
        // ponytail: bUnit's type matched by name, as this library cannot reference bUnit; add another renderer's here if one throws its own.
        catch (Exception e) when (e is InvalidOperationException || e.GetType().FullName == "Bunit.Rendering.MissingRendererInfoException")
        {
            return true;
        }
    }

    /// <summary>
    /// The keys on a chart's <see cref="Target"/>: Ctrl+H (<see cref="Toggle"/>), Escape and the arrow keys
    /// (<see cref="Key"/>), and Enter or Space, which select the active mark where the chart selects. Ctrl+Enter and
    /// Ctrl+Space select it as Power BI's multi-select: the chart's callback hears that Ctrl was held.
    /// </summary>
    public Task KeyDownAsync(KeyboardEventArgs args)
    {
        if (Toggle(args) || Key(args) || args.Key is not ("Enter" or " ") || select is not { } chosen || !selection.HasActive)
        {
            return Task.CompletedTask;
        }

        return Choose(selection.ActiveIndex, chosen, byPointer: false, multi: args.CtrlKey);
    }

    /// <summary>
    /// Ctrl+H, Power BI's key: shows the active mark's tooltip, or hides it, making the first mark active when none
    /// is. Returns whether it did; never with tooltips off.
    /// </summary>
    // ponytail: matches the key's letter, so a non-Latin layout's Ctrl+H (Ctrl+р) is not it; also read args.Code ("KeyH") if one asks.
    public bool Toggle(KeyboardEventArgs args) =>
        show && args is { CtrlKey: true, AltKey: false, MetaKey: false, ShiftKey: false, Key: "h" or "H" } && selection.ToggleTip(count);

    /// <summary>
    /// At a mark that can show a tooltip (<see cref="Point"/> calls it on a chart that is a tab stop): remembers its
    /// point and label when the tooltip is for it, and points the mark at a template's panel (a default tooltip says
    /// what the mark's name says, so it is not read twice). Returns whether the mark keeps its SVG <c>title</c>: not
    /// while a rich tooltip stands in for it, or the browser's own tooltip would show the same thing again, and never
    /// with tooltips off.
    /// </summary>
    private bool Mark(RenderTreeBuilder builder, int sequence, int index, T mark, string text, bool templated)
    {
        seen++;
        if (!show)
        {
            return false;   // tooltips off: no rich tooltip, and no title either
        }

        if (index != selection.TipIndex)
        {
            return !templated;
        }

        (point, label, found) = (mark, text, true);
        if (templated)
        {
            builder.AddAttribute(sequence, "aria-describedby", id);
        }

        return false;
    }

    /// <summary>
    /// On the chart's focus target, once a mark is active: focus shows the active mark's tooltip, blur
    /// closes one a key opened. Absent before that, so a chart nobody has used renders as it did.
    /// </summary>
    private void Focus(RenderTreeBuilder builder, int sequence, object receiver)
    {
        if (selection.HasActive)
        {
            builder.AddAttribute(sequence, "onfocus", EventCallback.Factory.Create(receiver, selection.ShowActiveTip));
            builder.AddAttribute(sequence + 1, "onblur", EventCallback.Factory.Create(receiver, Blur));
        }
    }

    /// <summary>
    /// The focus target's <c>aria-activedescendant</c>, once a mark is active, after the active mark is
    /// clamped to the <paramref name="count"/> marks this render draws: new data or a hidden series never
    /// leaves it naming a mark that is gone (WCAG 4.1.2), and focus shows the tooltip of the one it moved to.
    /// </summary>
    private void Active(RenderTreeBuilder builder, int sequence, int count, Func<int, string> markId)
    {
        selection.ClampTo(count);
        if (selection.HasActive)
        {
            builder.AddAttribute(sequence, "aria-activedescendant", markId(selection.ActiveIndex));
        }
    }

    /// <summary>
    /// On a zoomed chart, after a key made a mark active: pans <paramref name="axis"/> so the active mark is in view where
    /// the zoom had left it outside, as <c>MapFrame</c> does for a map, so its ring and tooltip show beside it. A pan also
    /// opens the active mark's tooltip, so Ctrl+H on a mark a pan left outside brings it back with its tooltip showing.
    /// <paramref name="at"/> gives a mark's place in the axis's units as the viewBox reads them. Returns whether it panned.
    /// </summary>
    public bool Reveal(ChartZoomPrimitive axis, Func<int, double> at)
    {
        if (!selection.HasActive || !axis.Reveal(at(selection.ActiveIndex)))
        {
            return false;
        }

        selection.ShowActiveTip();
        return true;
    }

    /// <summary>Escape, or an arrow / Home / End over the marks drawn last: what a chart's own key handler (a zoom's) gives the tip first.</summary>
    public bool Key(KeyboardEventArgs args) => Escape(args) || selection.MoveActive(args.Key, count);

    /// <summary>
    /// A mark: its id, its name, the pointer's hover, and what <see cref="Mark"/> adds. A <c>role="button"</c> that a click
    /// selects where the chart selects (Ctrl+click or Cmd+click multi-selects; the chart adds <c>aria-pressed</c> when
    /// <see cref="Selects"/>), else a
    /// <c>role="img"</c>, which only describes. Marks are numbered in drawing order from 0. Where <see cref="Target"/>
    /// drew an image (in another chart's tooltip, or on a page that is not interactive) a mark takes none of this.
    /// Returns whether the mark keeps its SVG <c>title</c>.
    /// </summary>
    public bool Point(RenderTreeBuilder builder, int sequence, object receiver, int index, string markId, T mark, string text, bool templated)
    {
        if (inert)
        {
            return show;
        }

        builder.AddAttribute(sequence, "id", markId);
        builder.AddAttribute(sequence + 1, "role", select is null ? "img" : "button");
        builder.AddAttribute(sequence + 2, "aria-label", text);
        builder.AddAttribute(sequence + 3, "onmouseover", EventCallback.Factory.Create(receiver, () => Hover(index)));
        builder.AddAttribute(sequence + 4, "onmouseout", EventCallback.Factory.Create(receiver, () => Hover(-1)));
        bool titled = Mark(builder, sequence + 5, index, mark, text, templated);   // before +7: the diff takes them in rising order
        if (select is { } chosen)
        {
            builder.AddAttribute(sequence + 7, "onclick", EventCallback.Factory.Create<MouseEventArgs>(receiver, e => Choose(index, chosen, multi: e.CtrlKey || e.MetaKey)));
        }

        return titled;
    }

    /// <summary>The active and hovered classes a mark takes.</summary>
    public string State(int index) =>
        (selection.IsActive(index) ? " dx-chart-mark-active" : string.Empty) +
        (selection.IsHovered(index) ? " dx-chart-mark-hovered" : string.Empty);

    /// <summary>
    /// Escape on the chart closes its tooltip and leaves the marks, as Power BI's Esc leaves the visual: no mark stays
    /// active. Returns whether the key was Escape.
    /// </summary>
    public bool Escape(KeyboardEventArgs args)
    {
        bool escape = args.Key == "Escape";
        if (escape)
        {
            selection.CloseTip();
            selection.ClearActive();
        }

        return escape;
    }

    /// <summary>
    /// The panel, after the chart's <c>svg</c>, anchored to <paramref name="anchorId"/>, while a mark has one.
    /// </summary>
    public void Render(RenderTreeBuilder builder, int sequence, object receiver, string anchorId, RenderFragment<T>? template)
    {
        (count, seen) = (seen, 0);
        if (!found || selection.TipIndex < 0)
        {
            return;
        }

        found = false;
        string text = label;
        builder.OpenComponent<ChartTooltip>(sequence);
        builder.AddComponentParameter(sequence + 1, nameof(ChartTooltip.Id), id);
        builder.AddComponentParameter(sequence + 2, nameof(ChartTooltip.AnchorId), anchorId);
        builder.AddComponentParameter(sequence + 3, nameof(ChartTooltip.Lingering), selection.TipByPointer && selection.HoveredIndex != selection.TipIndex);
        builder.AddComponentParameter(sequence + 4, nameof(ChartTooltip.ChildContent), template?.Invoke(point) ?? (b => b.AddContent(0, text)));
        builder.AddComponentParameter(sequence + 5, nameof(ChartTooltip.OnClose), EventCallback.Factory.Create(receiver, selection.CloseTip));
        builder.AddComponentParameter(sequence + 6, nameof(ChartTooltip.OnSettle), EventCallback.Factory.Create(receiver, selection.SettleTip));
        builder.CloseComponent();
    }

    private Task Hover(int index)
    {
        selection.SetHovered(index);
        return hover?.Invoke(index) ?? Task.CompletedTask;
    }

    // A click (byPointer) or Enter and Space: the mark becomes the active one, then the chart's callback, told whether
    // Ctrl (or Cmd on a click, as Ctrl+click is a Mac's right click) was held.
    private Task Choose(int index, Func<int, bool, Task> chosen, bool byPointer = true, bool multi = false)
    {
        selection.SetActive(index, count, byPointer);
        return chosen(index, multi);
    }

    private void Blur()
    {
        if (!selection.TipByPointer)
        {
            selection.CloseTip();
        }
    }
}

/// <summary>
/// The tooltip panel itself (WCAG 1.4.13): anchored to its mark by the positioning bridge, never
/// focused, kept while the pointer is on it, closed by Escape wherever focus is (the overlay bridge's
/// one Escape listener, which takes the topmost overlay only, without its focus return) and a moment
/// after the pointer leaves both mark and panel; a pointer crossing another mark on its way moves it
/// only once it rests there.
/// </summary>
internal sealed class ChartTooltip : ComponentBase, IAsyncDisposable
{
    // Time to cross from a mark to its panel (over any mark between) before the panel closes or moves.
    private const int GraceMs = 300;

    private string? attached;
    private bool onPanel;
    private int ticket;

    [Parameter] public string Id { get; set; } = string.Empty;

    [Parameter] public string AnchorId { get; set; } = string.Empty;

    /// <summary>
    /// The pointer opened it and is off its mark (on no mark, or crossing another): after
    /// <see cref="GraceMs"/> off the panel too, <see cref="OnSettle"/> moves it to the mark the pointer is on or closes it.
    /// </summary>
    [Parameter] public bool Lingering { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>Escape: closes it.</summary>
    [Parameter] public EventCallback OnClose { get; set; }

    [Parameter] public EventCallback OnSettle { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    // Optional, as the charts never needed them: a host without the browser bridges still gets the panel.
    private IAnchorInterop? Anchor { get; set; }

    private IOverlayInterop? Overlay { get; set; }

    protected override void OnInitialized()
    {
        Anchor = Services.GetService<IAnchorInterop>();
        Overlay = Services.GetService<IOverlayInterop>();
    }

    protected override void OnParametersSet() => Linger();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", Id);
        // Hidden until it is in place and Escape closes it: a page's first tooltip loads the scripts for both.
        builder.AddAttribute(2, "class", attached is null ? "dx-chart-tip dx-chart-tip-pending" : "dx-chart-tip");
        builder.AddAttribute(3, "role", "tooltip");
        // The positioning bridge hides it while its mark is out of sight: scrolled away, or panned out of the chart.
        builder.AddAttribute(4, "data-dx-hide-away", true);
        builder.AddAttribute(5, "onmouseenter", EventCallback.Factory.Create(this, () => onPanel = true));
        builder.AddAttribute(6, "onmouseleave", EventCallback.Factory.Create(this, () =>
        {
            onPanel = false;
            Linger();
        }));
        // A chart in the template reads it (ChartTip.Target) and draws as an image, its legend's buttons neither a tab
        // stop nor a target for the pointer, so the panel holds nothing that takes focus.
        builder.OpenComponent<CascadingValue<ChartTooltip>>(7);
        builder.AddComponentParameter(8, nameof(CascadingValue<ChartTooltip>.Value), this);
        builder.AddComponentParameter(9, nameof(CascadingValue<ChartTooltip>.IsFixed), true);
        builder.AddComponentParameter(10, nameof(CascadingValue<ChartTooltip>.ChildContent), ChildContent);
        builder.CloseComponent();
        builder.CloseElement();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (attached == AnchorId)
        {
            return;
        }

        if (Anchor is { } anchor)
        {
            // While the script loads (a page's first tooltip), two quick keys' placements can land in either order: the
            // one that lands after a newer render places the panel again, on the mark that render shows.
            string at;
            do
            {
                at = AnchorId;
                await anchor.AttachAsync(Id, at, "top", "center", 8);
            }
            while (at != AnchorId);
        }

        if (attached is null && Overlay is { } overlay)
        {
            // Never focused, so its close leaves focus where it is (a click on the page put it on the body).
            await overlay.OpenAsync(Id, string.Empty, trapFocus: false, lockScroll: false, closeOnEscape: true,
                closeOnOutsideClick: false, () => _ = InvokeAsync(() => OnClose.InvokeAsync()), returnFocus: false);
        }

        bool first = attached is null;
        attached = AnchorId;
        if (first)
        {
            StateHasChanged();
        }
    }

    private void Linger()
    {
        int mine = ++ticket;
        if (Lingering && !onPanel)
        {
            _ = CloseLaterAsync(mine);
        }
    }

    private async Task CloseLaterAsync(int mine)
    {
        await Task.Delay(GraceMs);
        if (mine == ticket && Lingering && !onPanel)
        {
            await InvokeAsync(() => OnSettle.InvokeAsync());
        }
    }

    public async ValueTask DisposeAsync()
    {
        ticket++;
        if (attached is not null)
        {
            if (Overlay is { } overlay)
            {
                await overlay.CloseAsync(Id);
            }

            if (Anchor is { } anchor)
            {
                await anchor.DetachAsync(Id);
            }
        }
    }
}
