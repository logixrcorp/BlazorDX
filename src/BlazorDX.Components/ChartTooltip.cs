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
/// mark's own label.
/// </summary>
internal sealed class ChartTip<T>(ChartSelectionPrimitive selection, string id)
{
    private T point = default!;
    private string label = string.Empty;
    private bool found;
    private int seen;
    private int count;

    /// <summary>
    /// At an interactive mark: remembers its point and label when the tooltip is for it, and points the
    /// mark at a template's panel (a default tooltip says what the mark's name says, so it is not read twice).
    /// Returns whether the mark keeps its SVG <c>title</c>: not while a rich tooltip stands in for it,
    /// or the browser's own tooltip would show the same thing again.
    /// </summary>
    public bool Mark(RenderTreeBuilder builder, int sequence, int index, T mark, string text, bool templated)
    {
        seen++;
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
    public void Focus(RenderTreeBuilder builder, int sequence, object receiver)
    {
        if (selection.HasActive)
        {
            builder.AddAttribute(sequence, "onfocus", EventCallback.Factory.Create(receiver, selection.ShowActiveTip));
            builder.AddAttribute(sequence + 1, "onblur", EventCallback.Factory.Create(receiver, Blur));
        }
    }

    /// <summary>
    /// On the focus target of a chart whose only interaction is its tooltip (line, area, combo, box
    /// plot, histogram): a tab stop whose arrow keys move the active mark (<see cref="Point"/>), Escape
    /// closing the tooltip. <paramref name="count"/> and <paramref name="markId"/> as <see cref="Active"/> takes them.
    /// </summary>
    public void Keys(RenderTreeBuilder builder, int sequence, object receiver, int count, Func<int, string> markId)
    {
        builder.AddAttribute(sequence, "tabindex", "0");
        Active(builder, sequence + 1, count, markId);
        builder.AddAttribute(sequence + 2, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(receiver, e => Key(e)));
        builder.AddAttribute(sequence + 3, "data-dx-nav-keys", string.Empty);
        Focus(builder, sequence + 4, receiver);
    }

    /// <summary>
    /// The focus target's <c>aria-activedescendant</c>, once a mark is active, after the active mark is
    /// clamped to the <paramref name="count"/> marks this render draws: new data or a hidden series never
    /// leaves it naming a mark that is gone (WCAG 4.1.2), and focus shows the tooltip of the one it moved to.
    /// </summary>
    public void Active(RenderTreeBuilder builder, int sequence, int count, Func<int, string> markId)
    {
        selection.ClampTo(count);
        if (selection.HasActive)
        {
            builder.AddAttribute(sequence, "aria-activedescendant", markId(selection.ActiveIndex));
        }
    }

    /// <summary>A key on such a chart: Escape, or an arrow / Home / End over the marks drawn last.</summary>
    public bool Key(KeyboardEventArgs args) => Escape(args) || selection.MoveActive(args.Key, count);

    /// <summary>
    /// A mark of such a chart: its id, its name (a <c>role="img"</c>: it does nothing but describe), the
    /// pointer's hover, and <see cref="Mark"/>. Marks are numbered in drawing order from 0.
    /// </summary>
    public bool Point(RenderTreeBuilder builder, int sequence, object receiver, int index, string markId, T mark, string text, bool templated)
    {
        builder.AddAttribute(sequence, "id", markId);
        builder.AddAttribute(sequence + 1, "role", "img");
        builder.AddAttribute(sequence + 2, "aria-label", text);
        Own(builder, sequence + 3, receiver, index, focusable: false);
        return Mark(builder, sequence + 5, index, mark, text, templated);
    }

    /// <summary>
    /// The pointer's hover on a mark, and with <paramref name="focusable"/> (a chart whose marks are each
    /// a tab stop: treemap, sunburst, Sankey, chord, network, parallel coordinates, word cloud) its focus,
    /// which shows its tooltip, and blur, which closes one a key opened.
    /// </summary>
    public void Own(RenderTreeBuilder builder, int sequence, object receiver, int index, bool focusable = true)
    {
        builder.AddAttribute(sequence, "onmouseover", EventCallback.Factory.Create(receiver, () => selection.SetHovered(index)));
        builder.AddAttribute(sequence + 1, "onmouseout", EventCallback.Factory.Create(receiver, () => selection.SetHovered(-1)));
        if (focusable)
        {
            builder.AddAttribute(sequence + 2, "onfocus", EventCallback.Factory.Create(receiver, () => selection.ShowTip(index)));
            builder.AddAttribute(sequence + 3, "onblur", EventCallback.Factory.Create(receiver, Blur));
        }
    }

    /// <summary>The active and hovered classes a mark of a chart with <see cref="Keys"/> takes.</summary>
    public string State(int index) =>
        (selection.IsActive(index) ? " dx-chart-mark-active" : string.Empty) +
        (selection.IsHovered(index) ? " dx-chart-mark-hovered" : string.Empty);

    /// <summary>Escape on the chart closes its tooltip; returns whether the key was Escape.</summary>
    public bool Escape(KeyboardEventArgs args)
    {
        bool escape = args.Key == "Escape";
        if (escape)
        {
            selection.CloseTip();
        }

        return escape;
    }

    /// <summary>The panel, after the chart's <c>svg</c>, anchored to <paramref name="anchorId"/>, while a mark has one.</summary>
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
        builder.AddAttribute(4, "onmouseenter", EventCallback.Factory.Create(this, () => onPanel = true));
        builder.AddAttribute(5, "onmouseleave", EventCallback.Factory.Create(this, () =>
        {
            onPanel = false;
            Linger();
        }));
        // A chart in the template reads it and draws as an image (a legend's buttons no tab stop), so
        // the panel holds no tab stop Tab from the chart would land on.
        // ponytail: a chart given its own callback or template there stays a tab stop; read InTooltip in its Interactive if one ever is.
        builder.OpenComponent<CascadingValue<ChartTooltip>>(6);
        builder.AddComponentParameter(7, nameof(CascadingValue<ChartTooltip>.Value), this);
        builder.AddComponentParameter(8, nameof(CascadingValue<ChartTooltip>.IsFixed), true);
        builder.AddComponentParameter(9, nameof(CascadingValue<ChartTooltip>.ChildContent), ChildContent);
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
            await anchor.AttachAsync(Id, AnchorId, "top", "center", 8);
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
