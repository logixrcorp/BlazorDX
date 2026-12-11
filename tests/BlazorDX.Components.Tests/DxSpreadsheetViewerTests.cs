using AngleSharp.Dom;
using BlazorDX.Documents;
using BlazorDX.Interop;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// The read-only spreadsheet viewer: a tab per sheet, tab switching, and a grid whose
/// header/data cells carry the right ARIA roles with aria-rowcount/colcount reflecting
/// the full sheet under virtualization. Editable, it keeps the active sheet and each
/// sheet's edits across host re-renders and tab switches (DI-06).
/// </summary>
public sealed class DxSpreadsheetViewerTests : AsyncBunitContext
{
    public DxSpreadsheetViewerTests()
    {
        // DxVirtualize injects the DOM bridge; off-browser the null bridge stands in.
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
    }

    private static Workbook SampleWorkbook() =>
        new(
        [
            new Worksheet("People",
            [
                ["Name", "Age"],
                ["Alice", "30"],
                ["Bob", "25"],
            ], 2),
            new Worksheet("Cities",
            [
                ["City", "Pop"],
                ["Austin", "1000000"],
            ], 2),
        ]);

    private IRenderedComponent<DxSpreadsheetViewer> Render(Workbook workbook) =>
        Render<DxSpreadsheetViewer>(p => p
            .Add(v => v.Workbook, workbook)
            .Add(v => v.ViewportHeight, 600)
            .Add(v => v.RowHeight, 29));

    [Fact]
    public void Renders_a_tab_per_sheet()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = Render(SampleWorkbook());

        IElement tablist = viewer.Find("[role=tablist]");
        Assert.Equal("Worksheets", tablist.GetAttribute("aria-label"));

        IReadOnlyList<IElement> tabs = viewer.FindAll("[role=tab]");
        Assert.Equal(2, tabs.Count);
        Assert.Equal("People", tabs[0].TextContent);
        Assert.Equal("Cities", tabs[1].TextContent);

        // First tab selected by default.
        Assert.Equal("true", tabs[0].GetAttribute("aria-selected"));
        Assert.Equal("false", tabs[1].GetAttribute("aria-selected"));
    }

    [Fact]
    public void Switching_tabs_shows_that_sheet()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = Render(SampleWorkbook());

        // Sheet 1 (People) is showing: its header "Name" is present, "City" is not.
        Assert.Contains("Name", viewer.Markup);
        Assert.DoesNotContain("Austin", viewer.Markup);

        viewer.FindAll("[role=tab]")[1].Click();

        Assert.Equal("true", viewer.FindAll("[role=tab]")[1].GetAttribute("aria-selected"));
        Assert.Contains("City", viewer.Markup);
        Assert.Contains("Austin", viewer.Markup);
    }

    [Fact]
    public void Sheet_tabs_mark_their_nav_keys_and_the_cell_editor_keeps_every_key()
    {
        // A static @onkeydown:preventDefault on the tablist cancelled Tab too, so focus could not
        // leave the sheet tabs (WCAG 2.1.2). Each tab carries data-dx-nav-keys instead; the cell
        // editor's input does not, so printable and editing keys still reach it.
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());

        Assert.DoesNotContain("blazor:onkeydown:preventDefault", viewer.Markup);
        Assert.All(viewer.FindAll("[role=tab]"), tab => Assert.True(tab.HasAttribute("data-dx-nav-keys")));

        viewer.FindAll("[role=tab]")[0].KeyDown("ArrowRight");   // the arrows still switch sheets
        Assert.Equal("true", viewer.FindAll("[role=tab]")[1].GetAttribute("aria-selected"));

        // Type-to-edit seeds the editor with the character, so the browser's own copy is cancelled
        // on the grid and its cells (the JS initializer again), never on the editor's input.
        Assert.True(viewer.Find("[role=grid]").HasAttribute("data-dx-type-to-edit"));
        Assert.True(viewer.Find(".dx-sheet-cell-active").HasAttribute("data-dx-type-to-edit"));
        viewer.Find("[role=grid]").KeyDown("x");
        IElement input = viewer.Find(".dx-sheet-cell-input");
        Assert.False(input.HasAttribute("data-dx-nav-keys") || input.HasAttribute("data-dx-type-to-edit"));
    }

    [Fact]
    public void Header_row_uses_columnheader_roles()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = Render(SampleWorkbook());

        IElement grid = viewer.Find("[role=grid]");
        IElement headRow = grid.QuerySelector(".dx-sheet-headrow")!;
        Assert.Equal("row", headRow.GetAttribute("role"));

        IHtmlCollection<IElement> headers = headRow.QuerySelectorAll("[role=columnheader]");
        // One corner gutter header + 2 data column headers.
        Assert.Equal(3, headers.Length);
        Assert.Contains(headers, h => h.TextContent == "Name");
        Assert.Contains(headers, h => h.TextContent == "Age");
    }

    [Fact]
    public void Data_rows_render_with_row_and_gridcell_roles()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = Render(SampleWorkbook());

        // Data rows live in the virtualized window; each is role="row" of gridcells.
        IReadOnlyList<IElement> dataRows = viewer.FindAll(".dx-sheet-row[role=row]");
        Assert.Equal(2, dataRows.Count); // Alice + Bob (header is a separate headrow)

        IElement alice = dataRows[0];
        Assert.Contains(alice.QuerySelectorAll("[role=gridcell]"), c => c.TextContent == "Alice");
        Assert.Contains(alice.QuerySelectorAll("[role=gridcell]"), c => c.TextContent == "30");
        // Row gutter label is a rowheader, not a gridcell.
        Assert.Equal("rowheader", alice.QuerySelector(".dx-sheet-rowlabel")!.GetAttribute("role"));
    }

    [Fact]
    public void Grid_reports_full_size_via_aria_row_and_col_count()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = Render(SampleWorkbook());

        IElement grid = viewer.Find("[role=grid]");
        // People: 3 rows total (header + 2 data); 2 data cols + 1 gutter col = 3.
        Assert.Equal("3", grid.GetAttribute("aria-rowcount"));
        Assert.Equal("3", grid.GetAttribute("aria-colcount"));
        Assert.Equal("true", grid.GetAttribute("aria-readonly"));
    }

    [Fact]
    public void Empty_sheet_shows_a_message_not_a_grid()
    {
        Workbook workbook = new([new Worksheet("Blank", [], 0)]);
        IRenderedComponent<DxSpreadsheetViewer> viewer = Render(workbook);

        Assert.Single(viewer.FindAll("[role=tab]"));
        Assert.Empty(viewer.FindAll("[role=grid]"));
        Assert.Contains("empty", viewer.Markup, StringComparison.OrdinalIgnoreCase);
    }

    private IRenderedComponent<DxSpreadsheetViewer> RenderEditable(Workbook workbook) =>
        Render<DxSpreadsheetViewer>(p => p
            .Add(v => v.Workbook, workbook)
            .Add(v => v.Editable, true)
            .Add(v => v.ViewportHeight, 600)
            .Add(v => v.RowHeight, 29));

    [Fact]
    public void Editable_grid_moving_the_active_cell_re_renders_without_corrupting_the_tree()
    {
        // Regression: the active cell's ElementReferenceCapture used to be emitted only
        // when the cell was active. Moving the active cell then removed that frame in
        // place, and Blazor's differ threw "Unexpected frame type during RemoveOldFrame:
        // ElementReferenceCapture" (followed by cascade NullReference / missing-event-id
        // errors). Clicking from one cell to another must re-render cleanly, leaving
        // exactly one active cell.
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());

        IReadOnlyList<IElement> cells = viewer.FindAll(".dx-sheet-editcell");
        Assert.NotEmpty(cells);

        cells[0].Click();                                  // (0,0) — already the default active cell
        viewer.FindAll(".dx-sheet-editcell")[1].Click();   // move active → the diff path that crashed

        Assert.Single(viewer.FindAll(".dx-sheet-cell-active"));
    }

    [Fact]
    public void Editable_grid_virtualizes_columns_to_a_window()
    {
        // A wide sheet: 1 header + 2 data rows × 40 columns.
        var rows = new List<IReadOnlyList<string>>();
        for (int r = 0; r < 3; r++)
        {
            var row = new string[40];
            for (int c = 0; c < 40; c++)
            {
                row[c] = $"r{r}c{c}";
            }

            rows.Add(row);
        }

        Workbook wide = new([new Worksheet("Wide", rows, 40)]);

        IRenderedComponent<DxSpreadsheetViewer> viewer = Render<DxSpreadsheetViewer>(p => p
            .Add(v => v.Workbook, wide)
            .Add(v => v.Editable, true)
            .Add(v => v.ViewportHeight, 600)
            .Add(v => v.ViewportWidth, 600)); // ~ceil(600/152)+6 ≈ 10 columns windowed

        // aria-colcount reports the FULL sheet (40 data columns + the row-label gutter).
        Assert.Equal(41, int.Parse(viewer.Find("[role=grid]").GetAttribute("aria-colcount")!));

        // A data row renders only the column window, not all 40 columns — and includes column 0.
        IElement firstDataRow = viewer.FindAll(".dx-sheet-row[role=row]")[0];
        int cellsInRow = firstDataRow.QuerySelectorAll(".dx-sheet-editcell").Length;
        Assert.InRange(cellsInRow, 1, 39); // windowed: fewer than the full 40
        Assert.NotNull(firstDataRow.QuerySelector(".dx-sheet-editcell[aria-colindex='2']")); // column 0
    }

    [Fact]
    public void Editable_grid_edits_a_cell_and_raises_workbook_changed()
    {
        // Entering/leaving edit mode swaps a cell's content for an <input> subtree (which
        // carries its own reference capture) and back — the other render path that touches
        // reference captures. Double-click to edit, type, commit, and confirm the change
        // surfaces without a render-tree fault.
        Workbook? changed = null;
        IRenderedComponent<DxSpreadsheetViewer> viewer = Render<DxSpreadsheetViewer>(p => p
            .Add(v => v.Workbook, SampleWorkbook())
            .Add(v => v.Editable, true)
            .Add(v => v.ViewportHeight, 600)
            .Add(v => v.RowHeight, 29)
            .Add(v => v.WorkbookChanged, wb => changed = wb));

        // Double-click a data cell to open the editor, type a new value, commit with Enter.
        viewer.FindAll(".dx-sheet-row .dx-sheet-editcell")[0].DoubleClick();
        IElement input = viewer.Find(".dx-sheet-cell-input");
        input.Input("Carol");
        input.KeyDown("Enter");

        Assert.NotNull(changed);
        Assert.True(viewer.Instance.IsDirty);
    }

    private static int AriaRowCount(IRenderedComponent<DxSpreadsheetViewer> v) =>
        int.Parse(v.Find("[role=grid]").GetAttribute("aria-rowcount")!);

    // aria-colcount includes the +1 row-label gutter column.
    private static int AriaColCount(IRenderedComponent<DxSpreadsheetViewer> v) =>
        int.Parse(v.Find("[role=grid]").GetAttribute("aria-colcount")!);

    [Fact]
    public void Editable_grid_shows_a_toolbar_and_formula_bar()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());

        Assert.Single(viewer.FindAll("[role=toolbar]"));
        Assert.Single(viewer.FindAll(".dx-sheet-formulabar-input"));
        Assert.True(viewer.FindAll(".dx-sheet-toolbar-btn").Count >= 5); // 4 structural + download
    }

    [Fact]
    public void Toolbar_insert_and_delete_row_change_the_row_count()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());
        int before = AriaRowCount(viewer); // header + 2 data = 3

        viewer.Find("[title='Insert row above the active cell']").Click();
        Assert.Equal(before + 1, AriaRowCount(viewer));

        viewer.Find("[title='Delete the active row']").Click();
        Assert.Equal(before, AriaRowCount(viewer));
    }

    [Fact]
    public void Toolbar_insert_and_delete_column_change_the_column_count()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());
        int before = AriaColCount(viewer); // 2 data + 1 gutter = 3

        viewer.Find("[title='Insert column before the active cell']").Click();
        Assert.Equal(before + 1, AriaColCount(viewer));

        viewer.Find("[title='Delete the active column']").Click();
        Assert.Equal(before, AriaColCount(viewer));
    }

    [Fact]
    public void Typing_a_character_opens_the_editor_seeded_with_it()
    {
        // The active cell defaults to (0,0). A printable keydown on the grid opens the
        // in-cell editor pre-filled with that character (Excel type-to-edit).
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());

        viewer.Find("[role=grid]").KeyDown("x");

        Assert.Equal("x", viewer.Find(".dx-sheet-cell-input").GetAttribute("value"));
    }

    [Fact]
    public void Delete_clears_the_active_cell()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());

        viewer.Find("[role=grid]").KeyDown("Delete");

        // (0,0) was "Name"; the formula bar reflects the now-empty active cell.
        Assert.Equal(string.Empty, viewer.Find(".dx-sheet-formulabar-input").GetAttribute("value"));
    }

    [Fact]
    public void Editing_in_the_formula_bar_commits_to_the_active_cell()
    {
        Workbook? changed = null;
        IRenderedComponent<DxSpreadsheetViewer> viewer = Render<DxSpreadsheetViewer>(p => p
            .Add(v => v.Workbook, SampleWorkbook())
            .Add(v => v.Editable, true)
            .Add(v => v.ViewportHeight, 600)
            .Add(v => v.WorkbookChanged, wb => changed = wb));

        IElement bar = viewer.Find(".dx-sheet-formulabar-input");
        bar.Input("Renamed");
        bar.KeyDown("Enter");

        Assert.NotNull(changed);
        Assert.True(viewer.Instance.IsDirty);
    }

    [Fact]
    public void Download_button_serializes_the_workbook_without_error()
    {
        // The null interop makes the actual file save a no-op; this asserts the click
        // path (build edited workbook -> XlsxWorkbookWriter -> bridge) doesn't throw.
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());

        viewer.Find("[title='Download the workbook as an .xlsx file']").Click();
    }

    // A host like the /excel-edit demo: it keeps each WorkbookChanged workbook, which re-renders it,
    // and never binds ActiveSheetIndex. With FeedBack it also passes that workbook back as Workbook.
    private sealed class SheetHost : ComponentBase
    {
        [Parameter] public Workbook Source { get; set; } = default!;

        [Parameter] public bool FeedBack { get; set; }

        public Workbook? Edited { get; private set; }

        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<DxSpreadsheetViewer>(0);
            b.AddComponentParameter(1, nameof(DxSpreadsheetViewer.Workbook), FeedBack && Edited is not null ? Edited : Source);
            b.AddComponentParameter(2, nameof(DxSpreadsheetViewer.Editable), true);
            b.AddComponentParameter(3, nameof(DxSpreadsheetViewer.ViewportHeight), 600);
            b.AddComponentParameter(4, nameof(DxSpreadsheetViewer.WorkbookChanged),
                EventCallback.Factory.Create<Workbook>(this, w => Edited = w));
            b.CloseComponent();
        }
    }

    private static void EditFirstDataCell<T>(IRenderedComponent<T> rendered, string value)
        where T : IComponent
    {
        rendered.FindAll(".dx-sheet-row .dx-sheet-editcell")[0].DoubleClick();
        IElement input = rendered.Find(".dx-sheet-cell-input");
        input.Input(value);
        input.KeyDown("Enter");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_host_that_does_not_bind_the_sheet_keeps_the_sheet_and_every_sheets_edits(bool feedBack)
    {
        IRenderedComponent<SheetHost> host = Render<SheetHost>(p => p
            .Add(h => h.Source, SampleWorkbook())
            .Add(h => h.FeedBack, feedBack));
        IReadOnlyList<IElement> Tabs() => host.FindAll("[role=tab]");

        Tabs()[1].Click();
        EditFirstDataCell(host, "Boston");
        Assert.Equal("true", Tabs()[1].GetAttribute("aria-selected")); // the host's re-render keeps the sheet
        Assert.Contains("Boston", host.Markup);

        Tabs()[0].Click();
        EditFirstDataCell(host, "Carol");
        Tabs()[1].Click();
        Assert.Contains("Boston", host.Markup); // each sheet keeps its edits across tab switches
        Tabs()[0].Click();
        Assert.Contains("Carol", host.Markup);

        foreach (Workbook saved in new[] { host.FindComponent<DxSpreadsheetViewer>().Instance.BuildEditedWorkbook(), host.Instance.Edited! })
        {
            Assert.Equal("Carol", saved.Sheets[0].Rows[1][0]);
            Assert.Equal("Boston", saved.Sheets[1].Rows[1][0]);
        }
    }

    [Fact]
    public void A_new_workbook_from_the_host_replaces_the_edited_sheets()
    {
        IRenderedComponent<DxSpreadsheetViewer> viewer = RenderEditable(SampleWorkbook());
        EditFirstDataCell(viewer, "Carol");

        viewer.Render(p => p.Add(v => v.Workbook, new Workbook([new Worksheet("People", [["Name"], ["Zed"]], 1)])));

        Assert.Contains("Zed", viewer.Markup);
        Assert.DoesNotContain("Carol", viewer.Markup);
        Assert.False(viewer.Instance.IsDirty); // no edits since this workbook was loaded
    }
}
