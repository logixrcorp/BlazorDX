using System.Linq;
using BlazorDX.Documents;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// Model-driven table-structure commands on <see cref="DxWordEditor"/>: horizontal cell merge
/// and split, resolved through the table-cell selection bridge, and the commands that address
/// text or cells after a merged cell, which the surface does not render (DI-03).
/// </summary>
public sealed class DxWordTableTests : AsyncBunitContext
{
    public DxWordTableTests()
    {
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
    }

    private static string Text(IEnumerable<WordRun> runs) => string.Concat(runs.Select(r => r.Text));

    [Fact]
    public void Merge_cell_right_spans_two_columns_and_merges_content()
    {
        FakeRichTextInterop fake = new() { TableCell = "0,0,0" }; // table 0, row 0, visual col 0
        Services.AddScoped<IRichTextInterop>(_ => fake);

        WordDocument? changed = null;
        WordDocument doc = new(
        [
            new WordTable([new WordTableRow(
                [new WordTableCell([new WordRun("X")]), new WordTableCell([new WordRun("Y")])])]),
        ]);
        IRenderedComponent<DxWordEditor> editor = Render<DxWordEditor>(p => p
            .Add(e => e.Document, doc)
            .Add(e => e.DocumentChanged, EventCallback.Factory.Create<WordDocument>(this, d => changed = d)));

        editor.Find("[title='Merge cell right']").Click();

        WordTableRow row = changed!.Blocks.OfType<WordTable>().Single().Rows[0];
        Assert.Equal(2, row.Cells[0].ColSpan);     // anchor spans both columns
        Assert.Equal(0, row.Cells[1].ColSpan);     // neighbour is now covered
        Assert.Equal("XY", Text(row.Cells[0].Runs)); // content merged into the anchor
    }

    [Fact]
    public void Split_cell_restores_the_covered_column()
    {
        FakeRichTextInterop fake = new() { TableCell = "0,0,0" };
        Services.AddScoped<IRichTextInterop>(_ => fake);

        WordDocument? changed = null;
        WordDocument doc = new(
        [
            new WordTable([new WordTableRow(
                [new WordTableCell([new WordRun("XY")], null, 2), new WordTableCell([], null, 0)])]),
        ]);
        IRenderedComponent<DxWordEditor> editor = Render<DxWordEditor>(p => p
            .Add(e => e.Document, doc)
            .Add(e => e.DocumentChanged, EventCallback.Factory.Create<WordDocument>(this, d => changed = d)));

        editor.Find("[title='Split merged cell']").Click();

        WordTableRow row = changed!.Blocks.OfType<WordTable>().Single().Rows[0];
        Assert.Equal(1, row.Cells[0].ColSpan); // anchor back to a single column
        Assert.Equal(1, row.Cells[1].ColSpan); // covered cell restored
    }

    // A merged header over two columns, then a paragraph. The surface renders 4 run containers
    // (AB, Cell1, Delta, Hello world): the covered cell is not rendered, so it is not one.
    private static WordDocument MergedThenParagraph() => new(
    [
        new WordTable(
        [
            new WordTableRow([new WordTableCell([new WordRun("AB")], null, 2), new WordTableCell([], null, 0)]),
            new WordTableRow([new WordTableCell([new WordRun("Cell1")]), new WordTableCell([new WordRun("Delta")])]),
        ]),
        new WordParagraph([new WordRun("Hello world")]),
    ]);

    private static string Cells(WordBlock table) => string.Join("|", ((WordTable)table).Rows.SelectMany(r => r.Cells)
        .Select(c => $"{Text(c.Runs)}:{c.ColSpan}:{c.Shading}:{c.Runs.Any(r => r.Bold)}"));

    private IRenderedComponent<DxWordEditor> Editor(FakeRichTextInterop fake, WordDocument doc, Action<WordDocument> changed)
    {
        Services.AddScoped<IRichTextInterop>(_ => fake);
        return Render<DxWordEditor>(p => p
            .Add(e => e.Document, doc)
            .Add(e => e.DocumentChanged, EventCallback.Factory.Create<WordDocument>(this, changed)));
    }

    [Theory]
    [InlineData("Bold")]
    [InlineData("Align center")]
    [InlineData("Heading")]
    [InlineData("Bullet list")]
    [InlineData("Increase indent")]
    public void A_command_after_a_merged_cell_edits_the_selected_paragraph(string command)
    {
        WordDocument doc = MergedThenParagraph();
        WordDocument? changed = null;
        IRenderedComponent<DxWordEditor> editor = Editor(new() { SelectionRange = "3,0,5" }, doc, d => changed = d); // "Hello"

        editor.Find($"[aria-label='{command}']").Click();

        Assert.NotEqual(doc.Blocks[1], changed!.Blocks[1]); // the paragraph took the command
        Assert.Equal(Cells(doc.Blocks[0]), Cells(changed.Blocks[0])); // the table did not
    }

    [Fact]
    public void Bold_reads_as_pressed_for_a_bold_selection_after_a_merged_cell()
    {
        FakeRichTextInterop fake = new() { SelectionRange = "3,0,5" };
        WordDocument doc = new(
        [
            MergedThenParagraph().Blocks[0],
            new WordParagraph([new WordRun("Hello", Bold: true), new WordRun(" world")]),
        ]);
        IRenderedComponent<DxWordEditor> editor = Editor(fake, doc, _ => { });

        editor.InvokeAsync(() => fake.SelectionChanged!(string.Empty));

        editor.WaitForAssertion(() =>
            Assert.Equal("true", editor.Find("[aria-label='Bold']").GetAttribute("aria-pressed")));
    }

    // H1 H2 H3 over [A spanning two columns][X]: X is the second rendered cell of its row.
    private static WordDocument MergedRow() => new(
    [
        new WordTable(
        [
            new WordTableRow([new WordTableCell([new WordRun("H1")]), new WordTableCell([new WordRun("H2")]), new WordTableCell([new WordRun("H3")])]),
            new WordTableRow([new WordTableCell([new WordRun("A")], null, 2), new WordTableCell([], null, 0), new WordTableCell([new WordRun("X")])]),
        ]),
    ]);

    [Fact]
    public void Cell_shading_after_a_merged_cell_shades_the_caret_cell()
    {
        WordDocument? changed = null;
        IRenderedComponent<DxWordEditor> editor = Editor(new() { TableCell = "0,1,1" }, MergedRow(), d => changed = d); // caret in X

        editor.Find("[aria-label='Cell shading']").Change("#ff0000");

        Assert.Equal("H1:1::False|H2:1::False|H3:1::False|A:2::False|:0::False|X:1:#ff0000:False", Cells(changed!.Blocks[0]));
    }

    [Theory]
    [InlineData("Delete table column", "H1:1::False|H2:1::False|A:2::False|:0::False")]
    [InlineData("Insert table column", "H1:1::False|H2:1::False|:1::False|H3:1::False|A:2::False|:0::False|:1::False|X:1::False")]
    public void A_column_edit_after_a_merged_cell_acts_on_the_caret_column(string command, string expected)
    {
        WordDocument? changed = null;
        IRenderedComponent<DxWordEditor> editor = Editor(new() { TableCell = "0,1,1" }, MergedRow(), d => changed = d); // caret in X

        editor.Find($"[title='{command}']").Click();

        Assert.Equal(expected, Cells(changed!.Blocks[0]));
    }
}
