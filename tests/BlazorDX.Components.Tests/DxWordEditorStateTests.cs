using BlazorDX.Documents;
using BlazorDX.Interop;
using BlazorDX.Security;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// <see cref="DxWordEditor"/> keeps its own document (DI-01): a host that loads
/// <c>DocxBytes</c>, or passes <c>Document</c> one way and re-renders on <c>OnSave</c>,
/// keeps every edit, and a new document from the host replaces it.
/// </summary>
public sealed class DxWordEditorStateTests : AsyncBunitContext
{
    private readonly FakeRichTextInterop fake = new() { SelectionRange = "0,0,5" }; // "Hello"

    public DxWordEditorStateTests()
    {
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        Services.AddScoped<IRichTextInterop>(_ => fake);
    }

    // A host written without @bind-Document: it passes Document or DocxBytes one way and keeps the
    // OnSave bytes, which re-renders it and so sets the editor's parameters again.
    private sealed class Host : ComponentBase
    {
        [Parameter] public WordDocument? Document { get; set; }

        [Parameter] public byte[]? DocxBytes { get; set; }

        // Pass an equal copy on every render, as Document="@WordHtml.FromHtml(stored)" or
        // DocxBytes="@Convert.FromBase64String(b64)" does.
        [Parameter] public bool Fresh { get; set; }

        public WordDocument? Saved { get; private set; }

        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<DxWordEditor>(0);
            b.AddComponentParameter(1, nameof(DxWordEditor.Document),
                Fresh && Document is not null ? WordHtml.FromHtml(WordHtml.ToHtml(Document)) : Document);
            b.AddComponentParameter(2, nameof(DxWordEditor.DocxBytes), Fresh ? DocxBytes?.ToArray() : DocxBytes);
            b.AddComponentParameter(3, nameof(DxWordEditor.OnSave),
                EventCallback.Factory.Create<byte[]>(this, bytes => Saved = DocxReader.Read(bytes)));
            b.AddComponentParameter(4, nameof(DxWordEditor.Sanitizer), new HtmlSanitizer(h => h));
            b.CloseComponent();
        }
    }

    private static WordDocument Doc(string text) => new([new WordParagraph([new WordRun(text)])]);

    private static WordParagraph Para(WordDocument? d) => Assert.IsType<WordParagraph>(Assert.Single(d!.Blocks));

    private static string Text(WordParagraph p) => string.Concat(p.Runs.Select(r => r.Text));

    [Fact]
    public void A_DocxBytes_host_edits_and_saves_the_loaded_document()
    {
        IRenderedComponent<Host> host = Render<Host>(p => p.Add(h => h.DocxBytes, DocxWriter.Write(Doc("Hello world"))));
        DxWordEditor editor = host.FindComponent<DxWordEditor>().Instance;

        Assert.Contains("2 words", host.Find(".dx-word-editor-status").TextContent);
        Assert.Equal("Hello world", Text(Para(DocxReader.Read(editor.GetDocxBytes()))));

        host.Find("[aria-label='Bold']").Click();

        WordParagraph saved = Para(host.Instance.Saved);
        Assert.Equal("Hello world", Text(saved));
        Assert.True(saved.Runs[0].Bold);
        Assert.Contains("Hello", fake.Sets[^1]); // the surface is re-seeded with the document, not emptied
        Assert.Equal("Hello world", Text(Para(DocxReader.Read(editor.GetDocxBytes()))));
    }

    [Fact]
    public void A_one_way_Document_host_keeps_typing_and_each_command()
    {
        IRenderedComponent<Host> host = Render<Host>(p => p.Add(h => h.Document, Doc("Hello world")));
        DxRichTextEditor rte = host.FindComponent<DxRichTextEditor>().Instance;

        host.InvokeAsync(() => rte.ValueChanged.InvokeAsync("<p>Hello world, typed</p>"));
        host.Find("[aria-label='Bold']").Click();
        host.Find("[aria-label='Italic']").Click();

        WordParagraph saved = Para(host.Instance.Saved);
        Assert.Equal("Hello world, typed", Text(saved));
        Assert.True(saved.Runs[0].Bold);
        Assert.True(saved.Runs[0].Italic);
    }

    [Fact]
    public void A_new_Document_from_the_host_replaces_the_edited_one()
    {
        IRenderedComponent<Host> host = Render<Host>(p => p.Add(h => h.Document, Doc("Hello world")));
        host.Find("[aria-label='Bold']").Click();

        host.Render(p => p.Add(h => h.Document, Doc("Other")));

        DxWordEditor editor = host.FindComponent<DxWordEditor>().Instance;
        Assert.Equal("Other", Text(Para(DocxReader.Read(editor.GetDocxBytes()))));
        Assert.False(editor.CanUndo);
        Assert.Contains("Other", fake.Sets[^1]); // the surface shows it too
    }

    // The copy a host builds on each render is a new reference, but not a new document: re-seeding it put
    // the original back on the surface after every keystroke and cleared the undo history.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_host_passing_an_equal_copy_on_each_render_keeps_a_keystroke_and_the_history(bool docxBytes)
    {
        IRenderedComponent<Host> host = Render<Host>(p =>
            (docxBytes ? p.Add(h => h.DocxBytes, DocxWriter.Write(Doc("Hello world"))) : p.Add(h => h.Document, Doc("Hello world")))
            .Add(h => h.Fresh, true));
        fake.Html = fake.Sets[^1].Replace("Hello world", "Hello world!", StringComparison.Ordinal);

        host.Find(".dx-rte-surface").Input("!");

        Assert.Single(fake.Sets); // not re-seeded with the original: the keystroke stays on screen
        Assert.True(host.FindComponent<DxWordEditor>().Instance.CanUndo);
        Assert.Equal("Hello world!", Text(Para(host.Instance.Saved)));
    }

    // After the @bind-Document echo the host holds the typed document, so passing the original again reloads it.
    [Fact]
    public void A_bind_host_that_passes_the_original_again_after_typing_reloads_it()
    {
        WordDocument? raised = null;
        IRenderedComponent<DxWordEditor> editor = Render<DxWordEditor>(p => p
            .Add(e => e.Document, Doc("Hello world"))
            .Add(e => e.DocumentChanged, d => raised = d)
            .Add(e => e.Sanitizer, new HtmlSanitizer(h => h)));
        fake.Html = fake.Sets[^1].Replace("Hello world", "Hello world!", StringComparison.Ordinal);
        editor.Find(".dx-rte-surface").Input("!");

        editor.Render(p => p.Add(e => e.Document, raised));
        editor.Render(p => p.Add(e => e.Document, Doc("Hello world")));

        Assert.Equal(2, fake.Sets.Count);
        Assert.DoesNotContain("!", fake.Sets[^1]);
        Assert.False(editor.Instance.CanUndo);
    }
}
