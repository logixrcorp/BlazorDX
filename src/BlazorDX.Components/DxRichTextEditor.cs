using BlazorDX.Interop;
using BlazorDX.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Components;

/// <summary>A color toolbar command: <c>foreColor</c> (text) or <c>hiliteColor</c>
/// (highlight) paired with a CSS color. Passed to a model-driven host via
/// <see cref="DxRichTextEditor.OnColorCommand"/>.</summary>
public readonly record struct ColorCommandArgs(string Command, string Color);

/// <summary>A value-carrying toolbar command: <c>fontName</c> (family) or <c>fontSize</c>
/// (points) paired with the chosen value. Passed to a model-driven host via
/// <see cref="DxRichTextEditor.OnValueCommand"/>.</summary>
public readonly record struct ValueCommandArgs(string Command, string Value);

/// <summary>
/// A WYSIWYG rich-text editor over a <c>contentEditable</c> region with a
/// formatting toolbar. Edited HTML is read back from the DOM and routed through an
/// injected <see cref="HtmlSanitizer"/> before it becomes <see cref="Value"/> — so
/// the application's own vetted policy decides what HTML survives (BlazorDX ships
/// no HTML parser of its own). Without a real sanitizer the default policy renders
/// content inert; supply one for actual rich editing. Two-way bind via
/// <c>@bind-Value</c>. Styling is token-driven (see dx-richtext.css).
/// </summary>
public sealed class DxRichTextEditor : ComponentBase
{
    private static readonly HtmlSanitizer InertSanitizer = new();

    private readonly string editorId = $"dx-rte-{Guid.NewGuid():N}";
    private string lastEmitted = string.Empty;

    // The Value last pushed into the surface or reported from it; a Value that differs is pushed in (CO-02).
    private string seededValue = string.Empty;

    /// <summary>The HTML in the editor. A Value the parent changes after mount (a load, a record switch, a reset)
    /// replaces what is on screen; typing reports through <see cref="ValueChanged"/>.</summary>
    [Parameter] public string? Value { get; set; }

    [Parameter] public EventCallback<string?> ValueChanged { get; set; }

    /// <summary>The sanitizer applied to edited HTML. Defaults to an inert (encode-all) policy.</summary>
    [Parameter] public HtmlSanitizer? Sanitizer { get; set; }

    [Parameter] public string? AriaLabel { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Optional interceptor for the model-drivable toolbar commands: <c>bold</c>, <c>italic</c>,
    /// <c>underline</c>, <c>strikeThrough</c>, <c>removeFormat</c>, and the four
    /// <c>justify*</c> alignments. When set, those buttons invoke this callback instead of
    /// <c>document.execCommand</c>, so a host can apply the edit to its own model and re-seed
    /// the surface (the model-driven editing core, ADR-0015). All other tools keep their
    /// built-in behavior.
    /// </summary>
    [Parameter] public EventCallback<string> OnCommand { get; set; }

    /// <summary>Invoked for the undo keyboard shortcut (Ctrl/Cmd+Z), so a host can drive its
    /// own history instead of the browser's contentEditable undo.</summary>
    [Parameter] public EventCallback OnUndo { get; set; }

    /// <summary>Invoked for the redo keyboard shortcut (Ctrl/Cmd+Y or Shift+Ctrl/Cmd+Z).</summary>
    [Parameter] public EventCallback OnRedo { get; set; }

    /// <summary>
    /// Optional interceptor for the color inputs (<c>foreColor</c> text, <c>hiliteColor</c>
    /// highlight). When set, picking a color invokes this callback instead of applying the
    /// color through the browser, so a model-driven host owns the edit (ADR-0015).
    /// </summary>
    [Parameter] public EventCallback<ColorCommandArgs> OnColorCommand { get; set; }

    /// <summary>
    /// Optional interceptor for the value dropdowns (<c>fontName</c> family, <c>fontSize</c>
    /// points). When set, choosing a value invokes this instead of touching the DOM, so a
    /// model-driven host owns the edit (ADR-0015).
    /// </summary>
    [Parameter] public EventCallback<ValueCommandArgs> OnValueCommand { get; set; }

    /// <summary>
    /// Optional source for which toggle commands (<c>bold</c>, <c>italic</c>, <c>underline</c>,
    /// <c>strikeThrough</c>) are on at the current selection, which the toolbar renders as
    /// <c>aria-pressed</c>. Asked after each selection change and each command. A model-driven
    /// host (<see cref="OnCommand"/>) answers from its own model, so the state matches what its
    /// toggle does; without one, the browser's <c>queryCommandState</c> answers.
    /// </summary>
    [Parameter] public Func<Task<IReadOnlyCollection<string>>>? FormatState { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxRichTextEditor>? s;

    private DxStrings<DxRichTextEditor> S => s ??= new(Services);

    [Inject] private IRichTextInterop Interop { get; set; } = default!;

    private HtmlSanitizer ActiveSanitizer => Sanitizer ?? InertSanitizer;

    // The toggle commands on at the current selection (see FormatState).
    private IReadOnlyCollection<string> pressed = [];

    // Command and value are machine-facing and stay here; the glyph and label are user-facing and
    // resolve through the localizer in Tool() below. Splitting them keeps this table static (no
    // per-render allocation on an editor toolbar) while still routing every visible string through
    // a literal S["Key", "English"] pair — see docs/localization.md on text that isn't at a
    // render call site.
    private static readonly (string Command, string Value)[] Tools =
    [
        ("bold", ""),
        ("italic", ""),
        ("underline", ""),
        ("strikeThrough", ""),
        ("superscript", ""),
        ("subscript", ""),
        ("formatBlock", "<h2>"),
        ("insertUnorderedList", ""),
        ("insertOrderedList", ""),
        ("justifyLeft", ""),
        ("justifyCenter", ""),
        ("justifyRight", ""),
        ("justifyFull", ""),
        ("outdent", ""),
        ("indent", ""),
        ("createLink", ""),
        ("removeFormat", ""),
    ];

    /// <summary>The key-cap glyph and the accessible label for a toolbar command.</summary>
    /// <remarks>
    /// The letter glyphs are localized along with their labels: "B" for Bold is an English
    /// mnemonic, and a German toolbar wants "F" for <i>Fett</i>. The purely symbolic ones
    /// (• ⇤ ↔ ⇥ ≡ ⌫ and the x²/x₂ pair) carry no language and stay literal, the same rule
    /// DX1003 applies when it ignores letter-free literals. x², x₂ and 1. still read as text, so
    /// their label ends with the glyph: WCAG 2.5.3 wants visible text inside the accessible name.
    /// </remarks>
    private (string Glyph, string Label) Tool(string command) => command switch
    {
        "bold" => (S["ToolBoldGlyph", "B"], S["ToolBold", "Bold"]),
        "italic" => (S["ToolItalicGlyph", "I"], S["ToolItalic", "Italic"]),
        "underline" => (S["ToolUnderlineGlyph", "U"], S["ToolUnderline", "Underline"]),
        "strikeThrough" => (S["ToolStrikethroughGlyph", "S"], S["ToolStrikethrough", "Strikethrough"]),
        "superscript" => ("x²", $"{S["ToolSuperscript", "Superscript"]} x²"),
        "subscript" => ("x₂", $"{S["ToolSubscript", "Subscript"]} x₂"),
        "formatBlock" => (S["ToolHeadingGlyph", "H"], S["ToolHeading", "Heading"]),
        "insertUnorderedList" => ("•", S["ToolBulletList", "Bullet list"]),
        "insertOrderedList" => ("1.", $"{S["ToolNumberedList", "Numbered list"]} 1."),
        "justifyLeft" => ("⇤", S["ToolAlignLeft", "Align left"]),
        "justifyCenter" => ("↔", S["ToolAlignCenter", "Align center"]),
        "justifyRight" => ("⇥", S["ToolAlignRight", "Align right"]),
        "justifyFull" => ("≡", S["ToolJustify", "Justify"]),
        "outdent" => ("⇤|", S["ToolDecreaseIndent", "Decrease indent"]),
        "indent" => ("|⇥", S["ToolIncreaseIndent", "Increase indent"]),
        "createLink" => (string.Empty, S["ToolInsertLink", "Insert link"]),
        "removeFormat" => ("⌫", S["ToolClearFormatting", "Clear formatting"]),

        // Unreachable while Tools is the only caller, but a switch expression needs it and a
        // silent empty button is a better failure than an exception in a render tree.
        _ => (string.Empty, command),
    };

    private static readonly string[] FontFamilies =
        ["Arial", "Calibri", "Courier New", "Georgia", "Times New Roman", "Verdana"];

    private static readonly string[] FontSizes =
        ["8", "9", "10", "11", "12", "14", "16", "18", "24", "36"];

    private static readonly string[] LineSpacings = ["1.0", "1.15", "1.5", "2.0"];

    // "blockStyle" values, in display order (0 = body paragraph, N = heading level). The visible
    // text for each lives in BlockStyleText, for the same reason Tool() exists.
    private static readonly string[] BlockStyles = ["0", "1", "2", "3"];

    private string BlockStyleText(string value) => value switch
    {
        "0" => S["BlockStyleNormal", "Normal"],
        "1" => S["BlockStyleHeading1", "Heading 1"],
        "2" => S["BlockStyleHeading2", "Heading 2"],
        "3" => S["BlockStyleHeading3", "Heading 3"],
        _ => value,
    };

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-rte {Class}".TrimEnd());

        builder.OpenElement(2, "div");
        builder.AddAttribute(3, "class", "dx-rte-toolbar");
        builder.AddAttribute(4, "role", "toolbar");
        builder.AddAttribute(5, "aria-label", S["ToolbarLabel", "Formatting"]);

        foreach ((string command, string value) in Tools)
        {
            (string glyph, string label) = Tool(command);

            builder.OpenElement(6, "button");
            builder.SetKey(command);
            builder.AddAttribute(7, "type", "button");
            builder.AddAttribute(8, "class", "dx-rte-tool");
            builder.AddAttribute(9, "title", label);
            builder.AddAttribute(10, "aria-label", label);
            // Toggles state whether they are on (WCAG 4.1.2); one-shot commands get no
            // aria-pressed (a null value omits the attribute).
            builder.AddAttribute(11, "aria-pressed",
                IsToggle(command) ? (pressed.Contains(command) ? "true" : "false") : null);
            // Keep the editor's selection — don't let the button steal focus.
            builder.AddAttribute(12, "onmousedown", EventCallback.Factory.Create<MouseEventArgs>(this, () => { }));
            builder.AddEventPreventDefaultAttribute(13, "onmousedown", true);
            builder.AddAttribute(14, "onclick", EventCallback.Factory.Create(this, () => CommandAsync(command, value)));
            builder.AddContent(15, glyph);
            if (command == "createLink")
            {
                Icon.Add(builder, 16, Icon.Link);
            }

            builder.CloseElement();
        }

        // Color pickers (native <input type=color>) — not .dx-rte-tool buttons. The bridge
        // restores the editor selection before applying, so clicking the swatch is safe.
        BuildColorInput(builder, 20, "foreColor", S["TextColor", "Text color"], "#000000");
        BuildColorInput(builder, 30, "hiliteColor", S["HighlightColor", "Highlight color"], "#ffff00");
        BuildColorInput(builder, 120, "cellShading", S["CellShading", "Cell shading"], "#fff2cc");

        // Paragraph style + font family / size dropdowns (value commands).
        BuildStyleSelect(builder, 40);
        BuildFontSelect(builder, 60, "fontName", S["FontFamily", "Font family"], S["FontFamilyShort", "Font"], FontFamilies);
        BuildFontSelect(builder, 80, "fontSize", S["FontSize", "Font size"], S["FontSizeShort", "Size"], FontSizes);
        BuildFontSelect(builder, 100, "lineSpacing", S["LineSpacing", "Line spacing"], S["LineSpacingShort", "Spacing"], LineSpacings);

        builder.CloseElement();

        builder.OpenElement(15, "div");
        builder.AddAttribute(16, "id", editorId);
        builder.AddAttribute(17, "class", "dx-rte-surface");
        builder.AddAttribute(18, "contenteditable", "true");
        builder.AddAttribute(19, "role", "textbox");
        builder.AddAttribute(20, "aria-multiline", "true");
        if (!string.IsNullOrEmpty(AriaLabel))
        {
            builder.AddAttribute(21, "aria-label", AriaLabel);
        }

        builder.AddAttribute(22, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, _ => SyncFromDomAsync()));
        // The DOM inside the editable is owned by the browser; never render content
        // here after mount, or Blazor's diff would reset the caret.
        builder.CloseElement();

        builder.CloseElement();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Value reaches the surface on mount and whenever the parent changes it (a load, a record switch, a reset).
        // Typing hands back the value the editor reported, which matches, so it never resets the caret.
        if ((Value ?? string.Empty) != seededValue)
        {
            await ReseedAsync(Value ?? string.Empty);
        }

        if (!firstRender)
        {
            return;
        }

        // Ctrl/Cmd keyboard shortcuts route through the same command/history path as the
        // toolbar, with the bridge suppressing the browser's native (model-bypassing) defaults.
        await Interop.SubscribeShortcutsAsync(editorId, OnShortcut);
        await Interop.SubscribeSelectionAsync(editorId, OnSelectionChange);
    }

    // The bridge calls this on each selection change in the surface, with the browser's state.
    private void OnSelectionChange(string formats) => _ = InvokeAsync(() => RefreshPressedAsync(formats));

    // Re-reads which toggles are on: from the host when it supplies FormatState, otherwise from
    // the browser (the report it just sent, or a fresh read).
    private async Task RefreshPressedAsync(string? browserFormats = null)
    {
        pressed = FormatState is not null
            ? await FormatState()
            : (browserFormats ?? await Interop.GetFormatStateAsync())
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
        StateHasChanged();
    }

    private static bool IsToggle(string command) =>
        command is "bold" or "italic" or "underline" or "strikeThrough";

    // The bridge calls this (off the JS keydown) with a mapped command; marshal back onto the
    // renderer's context and run it through the normal command/history path.
    private void OnShortcut(string command) => _ = InvokeAsync(() => HandleShortcutAsync(command));

    private async Task HandleShortcutAsync(string command)
    {
        switch (command)
        {
            case "undo":
                if (OnUndo.HasDelegate)
                {
                    await OnUndo.InvokeAsync();
                }

                break;
            case "redo":
                if (OnRedo.HasDelegate)
                {
                    await OnRedo.InvokeAsync();
                }

                break;
            default:
                await CommandAsync(command, string.Empty);
                break;
        }
    }

    private void BuildColorInput(RenderTreeBuilder builder, int seq, string command, string label, string initial)
    {
        builder.OpenElement(seq, "input");
        builder.AddAttribute(seq + 1, "type", "color");
        builder.AddAttribute(seq + 2, "class", "dx-rte-color");
        builder.AddAttribute(seq + 3, "aria-label", label);
        builder.AddAttribute(seq + 4, "title", label);
        builder.AddAttribute(seq + 5, "value", initial);
        builder.AddAttribute(seq + 6, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(
            this, e => CommandColorAsync(command, e.Value?.ToString() ?? initial)));
        builder.CloseElement();
    }

    // The paragraph-style dropdown (Normal / Heading 1-3). Display text differs from the value,
    // so it has its own builder. Routes through CommandValueAsync as the "blockStyle" command.
    private void BuildStyleSelect(RenderTreeBuilder builder, int seq)
    {
        builder.OpenElement(seq, "select");
        builder.AddAttribute(seq + 1, "class", "dx-rte-select");
        builder.AddAttribute(seq + 2, "aria-label", S["ParagraphStyle", "Paragraph style"]);
        builder.AddAttribute(seq + 3, "title", S["ParagraphStyle", "Paragraph style"]);
        builder.AddAttribute(seq + 4, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(
            this, e => CommandValueAsync("blockStyle", e.Value?.ToString() ?? string.Empty)));

        builder.OpenElement(seq + 5, "option");
        builder.AddAttribute(seq + 6, "value", string.Empty);
        builder.AddContent(seq + 7, S["ParagraphStyleShort", "Style"]);
        builder.CloseElement();

        foreach (string value in BlockStyles)
        {
            builder.OpenElement(seq + 8, "option");
            builder.SetKey(value);
            builder.AddAttribute(seq + 9, "value", value);
            builder.AddContent(seq + 10, BlockStyleText(value));
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    // A labeled <select> of values; the first (empty) option is a placeholder. Choosing a value
    // routes through CommandValueAsync (model-driven host or, as a fallback, execCommand).
    private void BuildFontSelect(
        RenderTreeBuilder builder, int seq, string command, string label, string placeholder, string[] values)
    {
        builder.OpenElement(seq, "select");
        builder.AddAttribute(seq + 1, "class", "dx-rte-select");
        builder.AddAttribute(seq + 2, "aria-label", label);
        builder.AddAttribute(seq + 3, "title", label);
        builder.AddAttribute(seq + 4, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(
            this, e => CommandValueAsync(command, e.Value?.ToString() ?? string.Empty)));

        builder.OpenElement(seq + 5, "option");
        builder.AddAttribute(seq + 6, "value", string.Empty);
        builder.AddContent(seq + 7, placeholder);
        builder.CloseElement();

        foreach (string value in values)
        {
            builder.OpenElement(seq + 8, "option");
            builder.SetKey(value);
            builder.AddAttribute(seq + 9, "value", value);
            builder.AddContent(seq + 10, value);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private async Task CommandAsync(string command, string value)
    {
        // Model-driven host owns the basic inline formats: hand off and let it edit + re-seed.
        if (OnCommand.HasDelegate && IsModelCommand(command))
        {
            await OnCommand.InvokeAsync(command);
            return;
        }

        // createLink needs a URL prompt + scheme validation, which lives in the bridge.
        if (command == "createLink")
        {
            await Interop.CreateLinkAsync();
        }
        else
        {
            await Interop.ExecAsync(command, value);
        }

        await SyncFromDomAsync();

        // execCommand can change the state without moving the selection (bold at a caret), so
        // no selectionchange follows: read it here. A model host's re-seed moves the selection.
        await RefreshPressedAsync();
    }

    private static bool IsModelCommand(string command) =>
        command is "bold" or "italic" or "underline" or "strikeThrough" or "removeFormat"
            or "superscript" or "subscript"
            or "formatBlock" or "insertUnorderedList" or "insertOrderedList" or "createLink"
            or "indent" or "outdent"
            or "justifyLeft" or "justifyCenter" or "justifyRight" or "justifyFull";

    /// <summary>Prompts for a URL (http/https/mailto only) and returns it, or empty on cancel —
    /// the model-driven host then sets the link itself.</summary>
    public ValueTask<string> PromptLinkAsync() => Interop.PromptLinkAsync();

    /// <summary>Opens an image file picker and returns <c>"mimeType|base64"</c>, or empty on
    /// cancel — the host turns it into a model image block.</summary>
    public ValueTask<string> PickImageAsync() => Interop.PickImageAsync();

    /// <summary>The current owned selection as <c>"containerIndex,start,end"</c> (see
    /// <see cref="IRichTextInterop.GetSelectionRangeAsync"/>), or empty if unaddressable.</summary>
    public ValueTask<string> GetSelectionRangeAsync() => Interop.GetSelectionRangeAsync(editorId);

    /// <summary>Restores a selection by run-container index and character offsets, refocusing
    /// the editor — used after a model edit re-renders the surface.</summary>
    public ValueTask SetSelectionRangeAsync(int containerIndex, int start, int end) =>
        Interop.SetSelectionRangeAsync(editorId, containerIndex, start, end);

    /// <summary>
    /// Replaces the editing surface's HTML in place (no re-mount), so a model-driven host can
    /// push a freshly rendered model into the DOM and then restore the caret with
    /// <see cref="SetSelectionRangeAsync"/>. The HTML is sanitized like the initial seed.
    /// </summary>
    public async Task ReseedAsync(string html)
    {
        seededValue = html ?? string.Empty;
        lastEmitted = ActiveSanitizer.Sanitize(seededValue).Value;
        await Interop.SetHtmlAsync(editorId, lastEmitted);
    }

    private async Task CommandColorAsync(string command, string color)
    {
        if (OnColorCommand.HasDelegate)
        {
            await OnColorCommand.InvokeAsync(new ColorCommandArgs(command, color));
            return; // host owns the edit + re-seed + selection
        }

        await Interop.ApplyColorAsync(command, color);
        await SyncFromDomAsync();
    }

    private async Task CommandValueAsync(string command, string value)
    {
        if (OnValueCommand.HasDelegate)
        {
            await OnValueCommand.InvokeAsync(new ValueCommandArgs(command, value));
            return; // model-driven host owns the edit
        }

        // Legacy fallback: execCommand (fontName works; fontSize uses a 1-7 scale, best-effort).
        if (value.Length > 0)
        {
            await Interop.ExecAsync(command, value);
        }

        await SyncFromDomAsync();
    }

    /// <summary>
    /// Selects and scrolls to the next (or previous) occurrence of <paramref name="query"/>
    /// in the editing surface, wrapping at the ends. Returns the 1-based match index, or 0
    /// if there are no matches. The selection is owned via the bridge (no model mapping).
    /// </summary>
    public ValueTask<int> FindNextAsync(string query, bool forward, bool caseSensitive) =>
        Interop.FindInEditorAsync(editorId, query, forward, caseSensitive);

    /// <summary>
    /// Reports the caret's table position as <c>"tableIndex,rowIndex,colIndex"</c> (0-based,
    /// table index in document order), or an empty string when the caret is not in a table.
    /// </summary>
    public ValueTask<string> GetTableCellAsync() => Interop.GetTableCellAsync(editorId);

    private async Task SyncFromDomAsync()
    {
        string raw = await Interop.GetHtmlAsync(editorId);
        string clean = ActiveSanitizer.Sanitize(raw).Value;
        if (clean == lastEmitted)
        {
            return;
        }

        lastEmitted = clean;
        seededValue = clean;
        Value = clean;
        if (ValueChanged.HasDelegate)
        {
            await ValueChanged.InvokeAsync(clean);
        }
    }
}
