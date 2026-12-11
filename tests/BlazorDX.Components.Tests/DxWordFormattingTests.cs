using BlazorDX.Documents;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// <see cref="DxWordEditor"/>'s model commands keep every field they do not target (DI-02):
/// alignment, line spacing and indent on blocks, shading and span on cells.
/// </summary>
public sealed class DxWordFormattingTests : AsyncBunitContext
{
    public DxWordFormattingTests()
    {
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
    }

    // Every optional field set. The table comes last, so the containers before it number the same
    // whether or not covered cells count.
    private static WordDocument Formatted() => new(
    [
        new WordHeading(2, [new WordRun("Title")], WordAlignment.End, 1.5, 1),         // container 0
        new WordParagraph([new WordRun("First line")], WordAlignment.Center, 2.0, 2),  // container 1
        new WordParagraph([new WordRun("Second line")], WordAlignment.Justify, 1.5, 3), // container 2
        new WordTable(
        [
            new WordTableRow([new WordTableCell([new WordRun("AB")], "#FF0000", 2), new WordTableCell([], null, 0)]), // container 3
            new WordTableRow([new WordTableCell([new WordRun("C")], "#00FF00"), new WordTableCell([new WordRun("D")])]),
        ]),
    ]);

    // The fields no command below targets, as text.
    private static string Fields(WordDocument d) => string.Join(" | ", d.Blocks.Select(b => b switch
    {
        WordHeading h => $"h{h.Level} {h.Alignment} {h.LineSpacing} {h.IndentLevel}",
        WordParagraph p => $"p {p.Alignment} {p.LineSpacing} {p.IndentLevel}",
        WordTable t => string.Join(" / ", t.Rows.Select(r => string.Join(",", r.Cells.Select(c => $"{c.Shading}:{c.ColSpan}")))),
        _ => b.GetType().Name,
    }));

    private IRenderedComponent<DxWordEditor> Editor(string selection, Action<WordDocument> changed)
    {
        FakeRichTextInterop fake = new() { SelectionRange = selection };
        Services.AddScoped<IRichTextInterop>(_ => fake);
        return Render<DxWordEditor>(p => p
            .Add(e => e.Document, Formatted())
            .Add(e => e.DocumentChanged, EventCallback.Factory.Create<WordDocument>(this, changed)));
    }

    private static void ReplaceAll(IRenderedComponent<DxWordEditor> editor, string find, string replace)
    {
        editor.Find("[title='Find and replace']").Click();
        editor.Find(".dx-word-find-input").Input(find);
        editor.Find(".dx-word-replace-input").Input(replace);
        editor.FindAll(".dx-word-find-btn").Single(b => b.TextContent.Contains("Replace all")).Click();
    }

    [Fact]
    public void Replace_all_keeps_block_and_cell_formatting()
    {
        WordDocument? changed = null;
        IRenderedComponent<DxWordEditor> editor = Editor(string.Empty, d => changed = d);

        ReplaceAll(editor, "i", "!");

        Assert.Equal("F!rst l!ne", string.Concat(((WordParagraph)changed!.Blocks[1]).Runs.Select(r => r.Text)));
        Assert.Equal(Fields(Formatted()), Fields(changed));
    }

    [Fact]
    public void Replace_with_no_match_leaves_the_document_alone()
    {
        WordDocument? changed = null;
        IRenderedComponent<DxWordEditor> editor = Editor(string.Empty, d => changed = d);

        ReplaceAll(editor, "zzz-no-match", "x");

        Assert.Null(changed);
        Assert.False(editor.Instance.IsDirty);
        Assert.False(editor.Instance.CanUndo);
    }

    [Fact]
    public void Bold_in_a_merged_shaded_cell_keeps_its_shading_and_span()
    {
        WordDocument? changed = null;
        IRenderedComponent<DxWordEditor> editor = Editor("3,0,2", d => changed = d);

        editor.Find("[aria-label='Bold']").Click();

        Assert.True(((WordTable)changed!.Blocks[3]).Rows[0].Cells[0].Runs[0].Bold);
        Assert.Equal(Fields(Formatted()), Fields(changed));
    }

    [Fact]
    public void Bullet_list_keeps_the_other_blocks_formatting()
    {
        WordDocument? changed = null;
        IRenderedComponent<DxWordEditor> editor = Editor("2,0,0", d => changed = d);

        editor.Find("[aria-label='Bullet list']").Click();

        WordDocument before = Formatted();
        Assert.IsType<WordList>(changed!.Blocks[2]); // the target, the only block that changes
        Assert.Equal(Fields(new([before.Blocks[0], before.Blocks[1], changed.Blocks[2], before.Blocks[3]])), Fields(changed));
    }
}
