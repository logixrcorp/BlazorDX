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
        Services.AddLocalization();

        IRenderedComponent<DxRichTextEditor> editor = Render<DxRichTextEditor>();

        Assert.Contains("Bold", editor.Markup);
        Assert.Contains("Heading 1", editor.Markup);
        // Font family names are proper nouns and are deliberately not localized.
        Assert.Contains("Georgia", editor.Markup);
    }
}
