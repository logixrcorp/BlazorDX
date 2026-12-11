using BlazorDX.Components;
using BlazorDX.Interop;
using BlazorDX.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Documents;

/// <summary>
/// A round-trip <c>.docx</c> editor: the editable sibling of <see cref="DxWordViewer"/>.
/// It loads a <see cref="WordDocument"/> (or raw <c>.docx</c> bytes), bridges the model
/// to clean semantic HTML with <see cref="WordHtml.ToHtml(WordDocument)"/>, seeds the
/// shared <see cref="DxRichTextEditor"/> as the editing surface, and converts the edited
/// HTML back to a model with <see cref="WordHtml.FromHtml(string)"/> so it can be written
/// out via <see cref="DocxWriter.Write(WordDocument)"/>.
/// </summary>
/// <remarks>
/// <para>
/// The editing surface is <em>entirely</em> the existing <see cref="DxRichTextEditor"/> —
/// its labeled toolbar, formatting commands, keyboard handling, <c>[JSImport]</c> interop,
/// and the injected <see cref="HtmlSanitizer"/> are all reused, not re-implemented. This
/// component is the thin model↔editor bridge layered on top: there is no new
/// <c>contentEditable</c>, no new interop, and no <c>MarkupString</c>. The two safety nets
/// for editor HTML are the sanitizer the host injects into <see cref="DxRichTextEditor"/>
/// and <see cref="WordHtml.FromHtml(string)"/>'s allow-listed tag subset, which together
/// decide what survives into the saved model.
/// </para>
/// <para>
/// On every edit the component re-derives the <see cref="WordDocument"/> from the editor's
/// HTML and raises <see cref="DocumentChanged"/> (so <c>@bind-Document</c> works) plus
/// <see cref="OnSave"/> with freshly serialized <c>.docx</c> bytes. A <see cref="IsDirty"/>
/// flag and an optional visible dirty indicator track unsaved edits; <see cref="MarkSaved"/>
/// clears it once the host has persisted the bytes.
/// </para>
/// <para>
/// As with the rest of the document stack this is zero-reflection, AOT-/trim-safe, and uses
/// constant <see cref="RenderTreeBuilder"/> sequence numbers throughout.
/// </para>
/// </remarks>
public sealed partial class DxWordEditor : ComponentBase
{
    private static readonly WordDocument Empty = new([]);

    // The HTML currently loaded into / read back from the editing surface. Held so a
    // host-driven Document change can re-seed the editor without clobbering live edits.
    private string editorHtml = string.Empty;

    // The last document we projected from editorHtml. Compared by HTML, not value, so a
    // round-trip that coalesces runs does not spuriously re-raise change callbacks.
    private string lastSeededHtml = string.Empty;

    // The HTML of the document the host last passed in (the editor's own after the @bind-Document
    // echo). A host that builds an equal copy on every render (after OnSave, say) does not re-seed.
    private string lastInputHtml = string.Empty;

    private bool dirty;

    /// <summary>
    /// The document to edit. The editor edits its own copy and takes this parameter again only
    /// when the host passes a different document (a new reference whose content differs from the
    /// one it passed last), so a one-way <c>Document</c> keeps the edits. Bind with
    /// <c>@bind-Document</c> to read each edit back (via <see cref="DocumentChanged"/>).
    /// </summary>
    [Parameter] public WordDocument? Document { get; set; }

    /// <summary>Raised with the re-parsed <see cref="WordDocument"/> after each edit.</summary>
    [Parameter] public EventCallback<WordDocument> DocumentChanged { get; set; }

    /// <summary>
    /// Optional raw <c>.docx</c> bytes to load instead of <see cref="Document"/>. They are read
    /// with <see cref="DocxReader"/> when the host passes a new array (on first render, or later
    /// to load another file), and win over <see cref="Document"/> when both are new.
    /// </summary>
    [Parameter] public byte[]? DocxBytes { get; set; }

    /// <summary>
    /// Raised after each edit with the current document serialized to <c>.docx</c> bytes
    /// (via <see cref="DocxWriter.Write(WordDocument)"/>) — ready to download or persist.
    /// </summary>
    [Parameter] public EventCallback<byte[]> OnSave { get; set; }

    /// <summary>
    /// The sanitizer applied to edited HTML by the underlying <see cref="DxRichTextEditor"/>.
    /// Defaults to the editor's inert (encode-all) policy; inject a vetted policy for real
    /// rich editing. Required for any markup to survive editing.
    /// </summary>
    [Parameter] public HtmlSanitizer? Sanitizer { get; set; }

    /// <summary>Accessible name for the editing surface. Defaults to "Document".</summary>
    [Parameter] public string? Label { get; set; }

    /// <summary>
    /// When <see langword="true"/> (the default), a small status line shows whether there
    /// are unsaved edits. Driven by <see cref="IsDirty"/> and announced via <c>aria-live</c>.
    /// </summary>
    [Parameter] public bool ShowStatus { get; set; } = true;

    /// <summary>Optional extra CSS class on the editor root.</summary>
    [Parameter] public string? Class { get; set; }

    /// <summary>
    /// Shows a document toolbar above the editor with a "Download .docx" action. On by
    /// default. (The formatting toolbar is the underlying rich-text editor's own.)
    /// </summary>
    [Parameter] public bool ShowToolbar { get; set; } = true;

    /// <summary>File name used by the toolbar's "Download .docx" action.</summary>
    [Parameter] public string DownloadFileName { get; set; } = "document.docx";

    private const string DocxMime =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    /// <summary>The client-side download bridge (browser real / SSR + tests null).</summary>
    [Inject] private IGridDomInterop Interop { get; set; } = default!;

    /// <summary>Whether there are edits not yet acknowledged via <see cref="MarkSaved"/>.</summary>
    public bool IsDirty => dirty;

    // The editor's own document: the current entry of its history, set on load and by every
    // edit, undo and redo. Commands, the stats line, Download and GetDocxBytes all read it.
    private WordDocument Current => _baseline?.Model ?? Empty;

    // The Document and DocxBytes references last passed, so a parent re-render that passes the
    // same ones again does not throw the edits away.
    private WordDocument? seenDocument;
    private byte[]? seenDocxBytes;

    /// <summary>
    /// Returns the current edited document serialized to <c>.docx</c> bytes — the same bytes
    /// passed to <see cref="OnSave"/>. Lets a host fetch the file on demand (e.g. a Save
    /// button) without subscribing to the callback.
    /// </summary>
    public byte[] GetDocxBytes() => DocxWriter.Write(Current);

    /// <summary>
    /// Clears the dirty flag. Call this once the host has persisted/downloaded the bytes so
    /// the status indicator reflects a saved state.
    /// </summary>
    public void MarkSaved()
    {
        if (!dirty)
        {
            return;
        }

        dirty = false;
        StateHasChanged();
    }

    protected override async Task OnParametersSetAsync()
    {
        // Take the host's document only when it passes a new one: a DocxBytes or Document
        // reference not seen before, other than the document this editor just raised through
        // DocumentChanged (the @bind-Document echo). DocxBytes wins when both are new.
        bool newBytes = DocxBytes is { Length: > 0 } && !ReferenceEquals(DocxBytes, seenDocxBytes);
        bool echo = !ReferenceEquals(Document, seenDocument) && ReferenceEquals(Document, Current);
        bool newDocument = !ReferenceEquals(Document, seenDocument) && !echo;
        seenDocxBytes = DocxBytes;
        seenDocument = Document;
        if (echo)
        {
            lastInputHtml = lastSeededHtml; // the host now holds the editor's own document
        }

        if (_baseline is not null && !newBytes && !newDocument)
        {
            return;
        }

        WordDocument source = newBytes ? DocxReader.Read(DocxBytes!) : Document ?? Empty;
        string html = WordHtml.ToHtml(source);
        bool sameAsLastInput = html == lastInputHtml;
        lastInputHtml = html;
        if (_baseline is not null && (html == lastSeededHtml || sameAsLastInput || _restoring))
        {
            // A copy of the editor's own state (an edit, undo or redo), or an equal copy of what the
            // host passed last (a host that rebuilds Document or DocxBytes on every render): keep it.
            // ponytail: a one-way host cannot reload an equal copy of what it passed last; @bind can.
            return;
        }

        // A new document: it becomes the history baseline and is pushed into the mounted surface
        // now. Value then matches what the surface shows, so DxRichTextEditor does not push it again.
        editorHtml = html;
        lastSeededHtml = html;
        ResetHistory(source, html);
        if (_rte is not null)
        {
            await _rte.ReseedAsync(html);
        }
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxWordEditor>? s;

    private DxStrings<DxWordEditor> S => s ??= new(Services);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", $"dx-word-editor {Class}".TrimEnd());

        if (ShowToolbar)
        {
            builder.OpenElement(2, "div");
            builder.AddAttribute(3, "class", "dx-word-toolbar");
            builder.AddAttribute(4, "role", "toolbar");
            builder.AddAttribute(5, "aria-label", S["Document", "Document"]);

            builder.OpenElement(6, "button");
            builder.AddAttribute(7, "type", "button");
            builder.AddAttribute(8, "class", "dx-word-toolbar-btn");
            builder.AddAttribute(10, "title", S["DownloadDocumentAsDocx", "Download the document as a .docx file"]);
            builder.AddAttribute(11, "onclick", EventCallback.Factory.Create(this, DownloadAsync));
            builder.AddContent(12, S["DownloadDocx", "Download .docx"]);
            builder.CloseElement();

            builder.OpenElement(13, "button");
            builder.AddAttribute(14, "type", "button");
            builder.AddAttribute(15, "class", "dx-word-toolbar-btn");
            builder.AddAttribute(17, "title", S["FindReplace", "Find and replace"]);
            builder.AddAttribute(18, "aria-expanded", showFind ? "true" : "false");
            builder.AddAttribute(19, "onclick", EventCallback.Factory.Create(this, ToggleFind));
            builder.AddContent(20, S["FindReplace2", "Find & replace"]);
            builder.CloseElement();

            ToolbarButton(builder, 30, "Undo", "Undo", UndoAsync, !CanUndo);
            ToolbarButton(builder, 40, "Redo", "Redo", RedoAsync, !CanRedo);

            // Table editing — act on the table the caret is in (a no-op elsewhere).
            ToolbarButton(builder, 50, "+ Row", "Insert table row", () => TableEditAsync(TableOp.InsertRow), false);
            ToolbarButton(builder, 60, "− Row", "Delete table row", () => TableEditAsync(TableOp.DeleteRow), false);
            ToolbarButton(builder, 70, "+ Col", "Insert table column", () => TableEditAsync(TableOp.InsertColumn), false);
            ToolbarButton(builder, 80, "− Col", "Delete table column", () => TableEditAsync(TableOp.DeleteColumn), false);

            ToolbarButton(builder, 90, "Insert image", "Insert an image", InsertImageAsync, false);
            ToolbarButton(builder, 100, "Merge →", "Merge cell right", MergeCellRightAsync, false);
            ToolbarButton(builder, 110, "Split", "Split merged cell", SplitCellAsync, false);

            builder.CloseElement();
        }

        if (showFind)
        {
            builder.OpenRegion(18);
            BuildFindBar(builder);
            builder.CloseRegion();
        }

        builder.OpenComponent<DxRichTextEditor>(20);
        // The editor mounts once and is re-seeded in place (DxRichTextEditor.ReseedAsync) for
        // every model edit — no re-mount — so the caret survives (ADR-0015, Phase C). Value
        // seeds the content; typing, ReseedAsync and a new Document from the host all leave
        // Value equal to what the editor last showed, so the editor never pushes it again.
        builder.AddComponentParameter(21, nameof(DxRichTextEditor.Value), editorHtml);
        builder.AddComponentParameter(22, nameof(DxRichTextEditor.ValueChanged),
            EventCallback.Factory.Create<string?>(this, OnEditorHtmlChangedAsync));
        builder.AddComponentParameter(23, nameof(DxRichTextEditor.Sanitizer), Sanitizer);
        builder.AddComponentParameter(24, nameof(DxRichTextEditor.AriaLabel),
            Label ?? S["Document", "Document"]);
        builder.AddComponentParameter(25, nameof(DxRichTextEditor.Class), "dx-word-editor-surface");
        // Keyboard undo/redo drive our model history (not the browser's), in both editing cores.
        builder.AddComponentParameter(26, nameof(DxRichTextEditor.OnUndo),
            EventCallback.Factory.Create(this, UndoAsync));
        builder.AddComponentParameter(27, nameof(DxRichTextEditor.OnRedo),
            EventCallback.Factory.Create(this, RedoAsync));
        if (EditingCore == EditingCore.ModelDriven)
        {
            // Intercept the formatting buttons + color inputs so they edit the model, not the DOM.
            builder.AddComponentParameter(28, nameof(DxRichTextEditor.OnCommand),
                EventCallback.Factory.Create<string>(this, HandleModelCommandAsync));
            builder.AddComponentParameter(29, nameof(DxRichTextEditor.OnColorCommand),
                EventCallback.Factory.Create<ColorCommandArgs>(this, HandleModelColorAsync));
            builder.AddComponentParameter(31, nameof(DxRichTextEditor.OnValueCommand),
                EventCallback.Factory.Create<ValueCommandArgs>(this, HandleModelValueAsync));
            // The toolbar toggles' aria-pressed comes from the model, the state the toggles edit.
            builder.AddComponentParameter(32, nameof(DxRichTextEditor.FormatState),
                (Func<Task<IReadOnlyCollection<string>>>)ModelFormatStateAsync);
        }

        builder.AddComponentReferenceCapture(30, rte => _rte = (DxRichTextEditor)rte);
        builder.CloseComponent();

        if (ShowStatus)
        {
            DocumentStats stats = ComputeStats(Current);

            builder.OpenElement(30, "p");
            builder.AddAttribute(31, "class", "dx-word-editor-status");
            builder.AddAttribute(32, "role", "status");
            builder.AddAttribute(33, "aria-live", "polite");
            builder.AddContent(34, dirty
                ? S["StatsUnsaved", "Unsaved changes · {0:N0} words · {1:N0} characters · {2:N0} paragraphs",
                    stats.Words, stats.Characters, stats.Paragraphs]
                : S["StatsSaved", "All changes saved · {0:N0} words · {1:N0} characters · {2:N0} paragraphs",
                    stats.Words, stats.Characters, stats.Paragraphs]);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private async Task DownloadAsync() =>
        await Interop.DownloadBytesAsync(DownloadFileName, DocxMime, DocxWriter.Write(Current));

    private void ToolbarButton(
        RenderTreeBuilder builder, int seq, string text, string label, Func<Task> handler, bool disabled)
    {
        builder.OpenElement(seq, "button");
        builder.AddAttribute(seq + 1, "type", "button");
        builder.AddAttribute(seq + 2, "class", "dx-word-toolbar-btn");
        builder.AddAttribute(seq + 4, "title", label);
        builder.AddAttribute(seq + 5, "disabled", disabled);
        builder.AddAttribute(seq + 6, "onclick", EventCallback.Factory.Create(this, handler));
        builder.AddContent(seq + 7, text);
        builder.CloseElement();
    }

    private readonly record struct DocumentStats(int Words, int Characters, int Paragraphs);

    // Walks the model once: words/characters span every run (headings, paragraphs, list
    // items, table cells); "paragraphs" counts the prose blocks (headings + paragraphs).
    private static DocumentStats ComputeStats(WordDocument document)
    {
        int words = 0;
        int characters = 0;
        int paragraphs = 0;

        void CountRuns(IReadOnlyList<WordRun> runs)
        {
            foreach (WordRun run in runs)
            {
                characters += run.Text.Length;
                words += CountWords(run.Text);
            }
        }

        foreach (WordBlock block in document.Blocks)
        {
            switch (block)
            {
                case WordHeading heading:
                    paragraphs++;
                    CountRuns(heading.Runs);
                    break;
                case WordParagraph paragraph:
                    paragraphs++;
                    CountRuns(paragraph.Runs);
                    break;
                case WordList list:
                    foreach (IReadOnlyList<WordRun> item in list.Items)
                    {
                        CountRuns(item);
                    }

                    break;
                case WordTable table:
                    foreach (WordTableRow row in table.Rows)
                    {
                        foreach (WordTableCell cell in row.Cells)
                        {
                            CountRuns(cell.Runs);
                        }
                    }

                    break;
            }
        }

        return new DocumentStats(words, characters, paragraphs);
    }

    private static int CountWords(string text)
    {
        int count = 0;
        bool inWord = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                inWord = true;
                count++;
            }
        }

        return count;
    }

    private async Task OnEditorHtmlChangedAsync(string? html)
    {
        string next = html ?? string.Empty;

        // The editor already sanitized this HTML. Re-parse it into the model; this is the
        // load→save bridge and the path the round-trip test exercises directly.
        WordDocument parsed = WordHtml.FromHtml(next);

        // Record the prior state so this typing edit is undoable. No owned selection is known
        // for a free-form keystroke, so undo of typing won't reposition the caret.
        CaptureHistory(parsed, next, null);

        editorHtml = next;
        // Record what the model now serializes to, so a re-render does not re-seed the
        // surface (which would reset the caret) from the document we just produced.
        lastSeededHtml = WordHtml.ToHtml(parsed);
        dirty = true;

        if (DocumentChanged.HasDelegate)
        {
            await DocumentChanged.InvokeAsync(parsed);
        }

        if (OnSave.HasDelegate)
        {
            await OnSave.InvokeAsync(DocxWriter.Write(parsed));
        }
    }
}
