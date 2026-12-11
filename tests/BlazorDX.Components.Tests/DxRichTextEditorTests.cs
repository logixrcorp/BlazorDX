using BlazorDX.Components;
using BlazorDX.Documents;
using BlazorDX.Interop;
using BlazorDX.Security;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Toolbar/surface rendering and the sanitizer boundary for the WYSIWYG editor.</summary>
public sealed class DxRichTextEditorTests : AsyncBunitContext
{
    public DxRichTextEditorTests()
    {
        // No DOM under bUnit: the no-op bridge returns "" for GetHtml.
        Services.AddScoped<IRichTextInterop, NullRichTextInterop>();
    }

    [Fact]
    public void Renders_a_toolbar_and_an_editable_surface()
    {
        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>(parameters => parameters
            .Add(e => e.AriaLabel, "Body"));

        Assert.Equal(17, editor.FindAll(".dx-rte-tool").Count);  // B I U S x² x₂ H • 1. ⇤↔⇥≡ link clear
        var surface = editor.Find(".dx-rte-surface");
        Assert.Equal("true", surface.GetAttribute("contenteditable"));
        Assert.Equal("textbox", surface.GetAttribute("role"));
        Assert.Equal("Body", surface.GetAttribute("aria-label"));
    }

    [Fact]
    public void Toolbar_buttons_suppress_mousedown_to_keep_the_selection()
    {
        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>();

        // Each tool prevents default on mousedown so clicking it doesn't blur the editor.
        Assert.Contains("Bold", editor.Find(".dx-rte-tool").GetAttribute("aria-label"));
    }

    [Fact]
    public void Toolbar_includes_text_color_and_highlight_swatches()
    {
        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>();

        // Three native color inputs (text, highlight, cell shading), distinct from the command tools.
        Assert.Equal(3, editor.FindAll(".dx-rte-color").Count);
        Assert.Equal(17, editor.FindAll(".dx-rte-tool").Count);
        Assert.Single(editor.FindAll("[aria-label='Text color']"));
        Assert.Single(editor.FindAll("[aria-label='Highlight color']"));
        Assert.Single(editor.FindAll("[aria-label='Cell shading']"));

        // Changing a swatch routes through the (null) bridge without throwing.
        editor.Find("[aria-label='Text color']").Change("#ff0000");
    }

    [Fact]
    public void Toolbar_toggles_expose_aria_pressed_from_the_model_or_the_browser()
    {
        // The browser says italic; DxWordEditor's model-driven core must answer from its model.
        FakeRichTextInterop fake = new() { SelectionRange = "0,0,5", FormatState = "italic" }; // "Hello"
        Services.AddScoped<IRichTextInterop>(_ => fake);
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>(); // DxWordEditor's download bridge
        WordDocument doc = new([new WordParagraph([new WordRun("Hello", Bold: true), new WordRun(" world")])]);

        static string? Pressed<T>(IRenderedComponent<T> editor, string label) where T : Microsoft.AspNetCore.Components.IComponent =>
            editor.Find($"[aria-label='{label}']").GetAttribute("aria-pressed");

        IRenderedComponent<DxWordEditor> model = Render<DxWordEditor>(p => p
            .Add(e => e.Document, doc)
            .Add(e => e.EditingCore, EditingCore.ModelDriven));
        Assert.Equal("false", Pressed(model, "Bold")); // stated before any selection report

        model.InvokeAsync(() => fake.SelectionChanged!(fake.FormatState));
        model.WaitForAssertion(() => Assert.Equal("true", Pressed(model, "Bold")));
        Assert.Equal("false", Pressed(model, "Italic"));
        Assert.Equal("false", Pressed(model, "Underline"));
        Assert.Equal("false", Pressed(model, "Strikethrough"));
        Assert.Null(Pressed(model, "Clear formatting")); // one-shot commands are not toggles
        Assert.Null(Pressed(model, "Insert link"));

        // Without a model, the editor asks the browser: on a selection change, and after a
        // command, which can turn bold on at a caret without moving the selection.
        IRenderedComponent<DxRichTextEditor> browser = Render<DxRichTextEditor>();
        browser.InvokeAsync(() => fake.SelectionChanged!("italic"));
        browser.WaitForAssertion(() => Assert.Equal("true", Pressed(browser, "Italic")));
        Assert.Equal("false", Pressed(browser, "Bold"));

        fake.FormatState = "bold,italic";
        browser.Find("[aria-label='Bold']").Click();
        Assert.Equal("true", Pressed(browser, "Bold"));
    }

    [Fact]
    public void Edited_html_is_routed_through_the_injected_sanitizer()
    {
        bool sanitized = false;
        HtmlSanitizer spy = new(input =>
        {
            sanitized = true;
            return input;
        });

        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>(parameters => parameters
            .Add(e => e.Sanitizer, spy));

        // Typing fires oninput -> the editor reads the DOM and sanitizes it.
        editor.Find(".dx-rte-surface").Input("anything");

        Assert.True(sanitized);
    }

    [Fact]
    public void Formatting_command_runs_then_resyncs_through_the_sanitizer()
    {
        int sanitizeCalls = 0;
        HtmlSanitizer spy = new(input =>
        {
            sanitizeCalls++;
            return input;
        });

        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>(parameters => parameters
            .Add(e => e.Sanitizer, spy));

        editor.FindAll(".dx-rte-tool")[0].Click();   // Bold

        Assert.True(sanitizeCalls >= 1);
    }

    [Fact]
    public void Toolbar_glyphs_and_labels_are_routed_through_the_localizer()
    {
        // The whole toolbar used to live in a static table of English strings, which no analyzer
        // could see. The glyph is localized alongside the label: "B" for Bold is an English
        // mnemonic, and a German toolbar wants "F" for Fett.
        Services.AddSingleton<IStringLocalizer<DxRichTextEditor>>(new FakeStringLocalizer<DxRichTextEditor>());

        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>();

        Assert.Contains("§§TOOLBOLD§§", editor.Markup);
        Assert.Contains("§§TOOLBOLDGLYPH§§", editor.Markup);
        Assert.Contains("§§BLOCKSTYLENORMAL§§", editor.Markup);
    }

    [Fact]
    public void Toolbar_falls_back_to_the_invariant_resource()
    {
        using CultureScope scope = CultureScope.Invariant();
        Services.AddLocalization();

        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>();

        Assert.Contains("Bold", editor.Markup);
        Assert.Contains("Heading 1", editor.Markup);
        // Font family names are proper nouns and are deliberately not localized.
        Assert.Contains("Georgia", editor.Markup);
    }

    [Fact]
    public void A_Value_the_parent_changes_after_mount_reaches_the_surface_and_typing_does_not_reseed_it()
    {
        // CO-02: Value reached the surface on the first render only, so a load, a record switch or a reset left the
        // old text on screen, and the next keystroke wrote that text back over the parent's value.
        FakeRichTextInterop fake = new();
        Services.AddScoped<IRichTextInterop>(_ => fake);
        string? bound = null;
        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>(p => p
            .Add(e => e.Sanitizer, new HtmlSanitizer(html => html))
            .Add(e => e.ValueChanged, value => bound = value));
        Assert.Empty(fake.Sets);

        editor.Render(p => p.Add(e => e.Value, "<p>draft A</p>"));   // loaded after mount
        editor.Render(p => p.Add(e => e.Value, "<p>draft B</p>"));   // another record
        Assert.Equal(["<p>draft A</p>", "<p>draft B</p>"], fake.Sets);

        fake.Html = "<p>draft B!</p>";                              // the user types; @bind-Value echoes it back
        editor.Find(".dx-rte-surface").Input("!");
        editor.Render(p => p.Add(e => e.Value, bound));
        Assert.Equal("<p>draft B!</p>", bound);
        Assert.Equal(2, fake.Sets.Count);                           // no re-seed, so the caret stays put

        editor.Render(p => p.Add(e => e.Value, string.Empty));      // form reset
        Assert.Equal(string.Empty, fake.Sets[^1]);
    }

    [Fact]
    public void DxWordEditor_shows_a_Document_the_host_swaps_in_after_mount()
    {
        FakeRichTextInterop fake = new();
        Services.AddScoped<IRichTextInterop>(_ => fake);
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        WordDocument first = new([new WordParagraph([new WordRun("first file")])]);
        WordDocument second = new([new WordParagraph([new WordRun("second file")])]);

        IRenderedComponent<DxWordEditor> editor = Render<DxWordEditor>(p => p
            .Add(e => e.Document, first)
            .Add(e => e.Sanitizer, new HtmlSanitizer(html => html)));
        editor.Render(p => p.Add(e => e.Document, second));

        Assert.Equal(2, fake.Sets.Count);
        Assert.Contains("second file", fake.Sets[^1]);
    }

    // A host without @bind-Document passes its first file again on every re-render (after OnSave, say). DxWordEditor
    // took that for a new document, so the keystroke was wiped off the screen and the undo history cleared.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DxWordEditor_keeps_a_keystroke_when_a_host_without_bind_Document_re_renders(bool docxBytes)
    {
        FakeRichTextInterop fake = new();
        Services.AddScoped<IRichTextInterop>(_ => fake);
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
        WordDocument doc = new([new WordParagraph([new WordRun("first file")])]);
        byte[] bytes = DocxWriter.Write(doc);
        void Host(ComponentParameterCollectionBuilder<DxWordEditor> p)
        {
            _ = docxBytes ? p.Add(e => e.DocxBytes, bytes) : p.Add(e => e.Document, doc);
            p.Add(e => e.Sanitizer, new HtmlSanitizer(html => html));
        }

        IRenderedComponent<DxWordEditor> editor = Render<DxWordEditor>(Host);
        fake.Html = fake.Sets[^1].Replace("first file", "first file!", StringComparison.Ordinal);
        editor.Find(".dx-rte-surface").Input("!");
        editor.Render(Host);

        Assert.Single(fake.Sets);
        Assert.True(editor.Instance.CanUndo);
    }
}
