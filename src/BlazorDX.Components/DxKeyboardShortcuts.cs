using BlazorDX.Interop;
using BlazorDX.Primitives.Motion;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>
/// A "press ? for shortcuts" cheat-sheet overlay. Pass it the same
/// <see cref="Hotkey"/> list you register with <see cref="DxHotkeys"/> and it
/// renders a labelled table of each shortcut (description + a <see cref="DxKbd"/>
/// rendering of its combo). Controlled via <see cref="Open"/>/<see cref="OpenChanged"/>;
/// closes on backdrop click, the close button, or Escape. Styling is CSS-variable
/// driven (see dx-overlay.css).
/// </summary>
public sealed class DxKeyboardShortcuts : ComponentBase, IAsyncDisposable
{
    /// <summary>The shortcuts to list (typically the same list given to <see cref="DxHotkeys"/>).</summary>
    [Parameter] public IReadOnlyList<Hotkey> Bindings { get; set; } = [];

    /// <summary>Whether the overlay is shown. It is controlled, so pair it with <see cref="OpenChanged"/>.</summary>
    [Parameter] public bool Open { get; set; }

    /// <summary>Raised when the overlay requests to open or close (backdrop, button, Escape).</summary>
    [Parameter] public EventCallback<bool> OpenChanged { get; set; }

    /// <summary>Heading shown at the top of the panel.</summary>
    [Parameter] public string? Title { get; set; }

    /// <summary>Exit animation duration in milliseconds.</summary>
    [Parameter] public int ExitDurationMs { get; set; } = 150;

    /// <summary>Extra CSS classes appended to the panel.</summary>
    [Parameter] public string? Class { get; set; }

    private Task CloseAsync() => OpenChanged.InvokeAsync(false);

    private Task OnKeyDownAsync(KeyboardEventArgs e) =>
        e.Key == "Escape" ? CloseAsync() : Task.CompletedTask;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    [Inject] private IOverlayInterop Overlay { get; set; } = default!;

    private string PanelId { get; } = $"dx-keys-{Guid.NewGuid():N}";

    private bool behaviorsActive;

    private DxStrings<DxKeyboardShortcuts>? s;

    private DxStrings<DxKeyboardShortcuts> S => s ??= new(Services);

    // A modal, as DialogPrimitive's: focus moves into the panel and stays there, Escape closes it from anywhere
    // and focus goes back to what opened it. The backdrop's own click and Escape handlers still close it under
    // Interactive Server, where the bridge is a no-op; a backdrop click is not "outside", so focus returns then too.
    // With no trigger to name, the opener is what had focus, or else the element the opening press or key came
    // from (WebKit focuses no button on a click), which the bridge sees only once loaded: so it loads up front.
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await Overlay.EnsureLoadedAsync();
        }

        if (Open != behaviorsActive)
        {
            behaviorsActive = Open;
            await (Open
                ? Overlay.OpenAsync(PanelId, "", trapFocus: true, lockScroll: true, closeOnEscape: true, closeOnOutsideClick: false, OnDismiss)
                : Overlay.CloseAsync(PanelId));
        }
    }

    private void OnDismiss() => _ = InvokeAsync(CloseAsync);

    public async ValueTask DisposeAsync()
    {
        if (behaviorsActive)
        {
            await Overlay.CloseAsync(PanelId);
        }
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<PresenceBoundary>(0);
        builder.AddComponentParameter(1, nameof(PresenceBoundary.Visible), Open);
        builder.AddComponentParameter(2, nameof(PresenceBoundary.ExitDurationMs), ExitDurationMs);
        builder.AddComponentParameter(3, nameof(PresenceBoundary.EnterClass), "dx-keys dx-dialog-enter");
        builder.AddComponentParameter(4, nameof(PresenceBoundary.LeaveClass), "dx-keys dx-dialog-leave");
        builder.AddComponentParameter(5, nameof(PresenceBoundary.ChildContent), (RenderFragment)RenderShell);
        builder.CloseComponent();
    }

    private void RenderShell(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "dx-keys-backdrop");
        builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, CloseAsync));
        builder.AddAttribute(3, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnKeyDownAsync));

        builder.OpenElement(4, "div");
        builder.AddAttribute(5, "id", PanelId);
        builder.AddAttribute(6, "class", $"dx-keys-panel {Class}".TrimEnd());
        builder.AddAttribute(7, "role", "dialog");
        builder.AddAttribute(8, "aria-modal", "true");
        builder.AddAttribute(9, "aria-label", Title ?? S["ShortcutsTitle", "Keyboard shortcuts"]);
        builder.AddEventStopPropagationAttribute(10, "onclick", true);

        // Header: title + close button.
        builder.OpenElement(11, "div");
        builder.AddAttribute(12, "class", "dx-keys-header");
        builder.OpenElement(13, "span");
        builder.AddContent(14, Title ?? S["ShortcutsTitle", "Keyboard shortcuts"]);
        builder.CloseElement();
        builder.OpenElement(15, "button");
        builder.AddAttribute(16, "type", "button");
        builder.AddAttribute(17, "class", "dx-keys-close");
        builder.AddAttribute(18, "aria-label", S["Close", "Close"]);
        builder.AddAttribute(19, "autofocus", true);
        builder.AddAttribute(20, "onclick", EventCallback.Factory.Create(this, CloseAsync));
        builder.AddContent(21, "✕");
        builder.CloseElement();
        builder.CloseElement();

        // The shortcut rows (only those with an actual combo).
        builder.OpenElement(22, "dl");
        builder.AddAttribute(23, "class", "dx-keys-list");

        int seq = 24;
        bool any = false;
        foreach (Hotkey binding in Bindings)
        {
            if (string.IsNullOrWhiteSpace(binding.Combo))
            {
                continue;
            }

            any = true;
            builder.OpenElement(seq++, "div");
            builder.AddAttribute(seq++, "class", "dx-keys-row");

            builder.OpenElement(seq++, "dt");
            builder.AddAttribute(seq++, "class", "dx-keys-label");
            builder.AddContent(seq++, string.IsNullOrWhiteSpace(binding.Description) ? binding.Combo : binding.Description);
            builder.CloseElement();

            builder.OpenElement(seq++, "dd");
            builder.AddAttribute(seq++, "class", "dx-keys-combo");
            builder.OpenComponent<DxKbd>(seq++);
            builder.AddComponentParameter(seq++, nameof(DxKbd.Combo), binding.Combo);
            builder.CloseComponent();
            builder.CloseElement();

            builder.CloseElement();
        }

        if (!any)
        {
            builder.OpenElement(seq++, "div");
            builder.AddAttribute(seq++, "class", "dx-keys-empty");
            builder.AddContent(seq++, S["NoShortcuts", "No shortcuts"]);
            builder.CloseElement();
        }

        builder.CloseElement();   // dl
        builder.CloseElement();   // panel
        builder.CloseElement();   // backdrop
    }
}
