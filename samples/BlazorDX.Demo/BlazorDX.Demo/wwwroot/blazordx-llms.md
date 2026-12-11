# BlazorDX LLM context and usage guide

> A single-file reference for AI assistants writing applications with **BlazorDX**, a
> headless Blazor component library for **.NET 10** with 150+ components. Grid and form binding
> are source-generated, so the library's own code uses no reflection, and the library projects
> build with the trim and AOT analyzers as errors. MIT-licensed. Beta, not for production.
>
> Source: https://github.com/logixrcorp/BlazorDX · Docs/demo: https://blazordx.com

When generating BlazorDX code, follow the **Hard rules** below. The optional
`BlazorDX.Analyzers` package checks parts of rules 1, 2, 4 and 6 in `.cs` files. It does not
read `.razor` markup. Rules 3 and 5 have no BlazorDX analyzer, so treat them as guidance.

---

## 1. Hard rules

1. **No raw `MarkupString`** for untrusted/dynamic HTML. Render text normally, or route HTML
   through `BlazorDX.Security` sanitization. Prefer `DxMarkdown`. Analyzer **DX1001** (an
   error) flags `new MarkupString(x)` and `(MarkupString)x` in a `.cs` file when `x` is not
   constant. It misses a target-typed `new(x)` and `@((MarkupString)html)` in `.razor` markup.
2. **No Singleton holding UI/user state.** App/data services that back components must be
   registered **`Scoped`**, never `Singleton`. Analyzer **DX1002** flags `AddSingleton<T>()`
   when the name of `T` ends in State or Store. It goes by the name and the first type argument
   only, so it misses `AddSingleton<IFoo, FooState>()` and `AddSingleton(typeof(FooState))`.
   It is a warning, so it fails the build only under `TreatWarningsAsErrors`.
3. **Zero runtime reflection on binding/serialization.** Never use `PropertyInfo`/reflection
   to read or write model values. Use the **source generators** (`[GridRow]`, `[DxFormModel]`).
   No analyzer checks this.
4. **1000-line file cap** per source file. Analyzer **DX1000** (an error) counts the lines of
   each `.cs` file. It skips `.razor` files. The BlazorDX repository also caps `.css` files
   with an MSBuild target, which the package does not ship.
5. Everything must compile under **`TreatWarningsAsErrors`** and stay **trim/AOT-clean**. The
   .NET SDK's trim and AOT analyzers check this when a project sets `IsTrimmable` or
   `IsAotCompatible`.
6. **User-facing text in a hand-written render tree goes through a localizer.** Analyzer
   **DX1003** (an error) flags a string literal with letters passed to
   `RenderTreeBuilder.AddContent`, or to `AddAttribute` for `aria-label`, `alt`, `placeholder`,
   `title` and 3 other `aria-*` text attributes, and a defaulted `[Parameter]` string whose name
   ends in a text word such as Label, Text or Title. Assemblies whose names end in `.Tests` are
   skipped.

`DateTime.Now`, `Math.Random`, LINQ, generics, etc. are all fine in application code.

---

## 2. Setup

### Packages
```bash
dotnet add package BlazorDX.Components   # styled components (pulls Primitives, Compute, Interop, SourceGen)
```

### Services: register in BOTH Program.cs files (server host + WASM client), so prerender works
```csharp
using BlazorDX.Compute;

builder.Services.AddBlazorDXCompute();                        // grid compute (Rust in browser / managed fallback) + DOM interop
builder.Services.AddScoped<BlazorDX.Components.ToastService>(); // only if you use DxToast
// Your own data services: ALWAYS Scoped (never Singleton, DX1002)
builder.Services.AddScoped<MyAppStore>();
```

### Styles: link the sheets you use (App.razor `<head>`)
```html
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-theme.css" />
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-datagrid.css" />
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-overlay.css" />
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-input.css" />
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-form.css" />
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-chart.css" />
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-display.css" />
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-scheduler.css" />   <!-- DxScheduler / DxGantt -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-filemanager.css" /> <!-- DxFileManager -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-kpi.css" />         <!-- DxKpiCard (also needs dx-display, dx-layout, dx-chart) -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-editorial.css" />   <!-- DxEditorial* core layout -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-editorial-extras.css" /> <!-- reading-experience/discovery add-ons; split out at the 1000-line file cap -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-map.css" />         <!-- DxMap / DxTileMap -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-conditional-format.css" /> <!-- ConditionalFormat on DxDataGrid / DxPivotGrid -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-export.css" />      <!-- DxChartExport / DxPrintRegion (print CSS) -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-slicer.css" />      <!-- DxSlicer (also dx-input, dx-display; Dropdown mode dx-multiselect, dx-overlay) -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-drilldown.css" />   <!-- DxDrillDown (also needs dx-structure, dx-chart) -->
<link rel="stylesheet" href="_content/BlazorDX.Components/dx-small-multiples.css" /> <!-- DxSmallMultiples (also needs dx-chart) -->
<script type="module" src="_content/BlazorDX.Components/dx-editorial-scrollytelling.js"></script> <!-- DxEditorialScrollytelling reveal; required, not optional -->
```

### Render modes & usings
Interactive pages start with `@rendermode InteractiveWebAssembly` and `@using BlazorDX.Components`.
Static-SSR content pages need no render mode. BlazorDX components need Interactive WebAssembly
(`InteractiveAuto` works once the page runs on WebAssembly). Do not generate `InteractiveServer`
pages for them: there the browser bridges do nothing and each logs a warning once. On Interactive
Server `DxDataGrid`, `DxTreeGrid`, `DxVirtualize` and the editable `DxSpreadsheetViewer` show only
their first window of rows; exports, downloads and printing save nothing and the grid's Copy reports
a failure; overlays get no focus trap, focus return, scroll lock or outside-click close (`DxDialog`,
popovers and the command palette ignore Escape) and popups are not positioned; `DxHotkeys`, drag
(`DxScheduler`, `DxFileManager`, chart pan), `DxImageEditor`, `DxPowerBiReport` and
`DxRichTextEditor` do nothing (typing there never reaches its bound value and empties one it was given).

---

## 3. Source generators (this is how you bind data, with no reflection)

### `[GridRow]` → a `<TypeName>GridAccessor` for `DxDataGrid`
Decorate a **flat** row type (simple types: `string`, `int`, `double`, `bool`) with
`[GridRow]` and each column with `[GridColumn]`. The generator emits a zero-reflection
accessor named `<TypeName>GridAccessor`.

```csharp
using BlazorDX.Primitives.Grid;

[GridRow]
public sealed class PersonRow
{
    [GridColumn("ID", Order = 0)] public int Id { get; set; }
    [GridColumn("Name", Order = 1)] public string Name { get; set; } = "";
    [GridColumn("City", Order = 2)] public string City { get; set; } = "";
    [GridColumn("Score", Order = 3, Format = "N2")] public double Score { get; set; }
}
// usage: private readonly PersonRowGridAccessor accessor = new();
```
`Format` is a .NET format string for what a cell shows, in the current culture. Sorting, CSV, Excel
and the clipboard keep the value. The PDF prints what the cells show, or a column's values where its fonts
lack a character. The text filter finds a number in either form and a date as it shows.
`Align` is `GridColumnAlign.Auto` (numbers at the end, the rest at the start), `Start` or `End`.

For rich domain objects, project them to a flat `[GridRow]` row (string/int columns) and
keep the domain model separate.

### `[DxFormModel]` + DataAnnotations → a `<TypeName>FormModel` descriptor for `DxForm`
One model becomes a rendered form, a validation contract, **and** an MCP/AI tool. **Enum
fields render as `<select>` dropdowns automatically.** Validation comes from standard
`System.ComponentModel.DataAnnotations`.

```csharp
using System.ComponentModel.DataAnnotations;
using BlazorDX.Primitives.Forms;

public enum Priority { Low, Medium, High }

[DxFormModel(Name = "create_ticket", Description = "Open a ticket.")]
public sealed class NewTicket
{
    [Required, StringLength(80, MinimumLength = 4)]
    [Display(Name = "Title", Order = 0, Prompt = "Short summary")]
    public string Title { get; set; } = "";

    [Required, StringLength(2000, MinimumLength = 10)]
    [Display(Name = "Description", Order = 1)]
    public string Description { get; set; } = "";

    [Display(Name = "Priority", Order = 2)]
    public Priority Priority { get; set; } = Priority.Medium;   // -> dropdown
}
// usage: private readonly NewTicketFormModel descriptor = new();
```

---

## 4. Key components: exact usage

### DxDataGrid<TRow>
```razor
@using BlazorDX.Primitives.Grid
<DxDataGrid TRow="PersonRow"
            Items="rows"
            Accessor="accessor"
            Selectable="true" Filterable="true"
            ShowColumnChooser="true" ShowFilterMenu="true"
            ShowExport="true" ExportFileName="rows.csv"
            ShowExcelExport="true" ExcelFileName="rows.xlsx"
            ShowPdfExport="true" PdfFileName="rows.pdf"
            ShowClipboard="true" KeyboardNavigation="true"
            PinnedColumns="1"
            SelectionChanged="OnSel"
            RowHeight="34" ViewportHeight="540">
    <DetailTemplate Context="r"><div>@r.Name, @r.City</div></DetailTemplate>
</DxDataGrid>
@code {
    private readonly PersonRowGridAccessor accessor = new();
    private IReadOnlyList<PersonRow> rows = Load();
    // open a row on selection:
    private void OnSel(IReadOnlyList<PersonRow> sel) { if (sel.Count > 0) Nav.NavigateTo($"/item/{sel[^1].Id}"); }
}
```
Related: `DxTreeGrid<TRow>` (hierarchy), `DxPivotGrid<TRow>` (cross-tab). Optional:
`GroupByColumn` (int), `Aggregations` (`Dictionary<int, GridAggregateKind>`), `Editable="true"`
with `RowEdited`, `@ref` + `CaptureState()`/`ApplyStateAsync()` for saved layouts.

### DxPivotGrid<TRow> (cross-tab / matrix)
```razor
@using BlazorDX.Compute
<DxPivotGrid TRow="Sale" Items="sales" Accessor="accessor"
             RowFields="@(new[] { 0, 1, 2 })" ColumnFields="@(new[] { 3, 4 })" ValueField="5"
             Aggregate="GridAggregateKind.Sum" />
@code { private readonly SaleGridAccessor accessor = new(); }   // [GridRow] Region, Country, City, Year, Quarter, Amount
```
Indices are `[GridColumn]` orders. `RowFields` (outermost first) nests the rows: each parent row is
its level's subtotal, with a twisty, Expand all / Collapse all, and treegrid keys (Up/Down/Home/End,
Right/Left expand-collapse or step levels). `ColumnFields` nests the columns: nested header rows, a
button in each parent's header collapses it to its subtotal column, a "{0} Total" column follows
each expanded parent, plus Expand all columns / Collapse all columns. One field each:
`RowField="0" ColumnField="3"` gives the flat cross-tab. Needs `IGridCompute` registered (`AddBlazorDXCompute()` does it).

### ConditionalFormat (data bars, colour scales, icon sets, thresholds)
```razor
<DxDataGrid TRow="Rep" Items="reps" Accessor="accessor" ConditionalFormats="formats" />
<DxPivotGrid TRow="Sale" ... ConditionalFormat="@(new ConditionalFormat { ColorScale = ["#f8696b", "#ffeb84", "#63be7b"], IconSet = true })" />
@code {
    private readonly Dictionary<int, ConditionalFormat> formats = new()   // key = [GridColumn] order
    {
        [1] = new() { DataBar = true },                                   // bar under the value, from zero
        [2] = new() { ColorScale = ["#f8696b", "#63be7b"], Min = 0, Max = 100 },
        [3] = new() { IconSet = true },                                   // ▲ ● ▼ = top / middle / bottom third, read High/Medium/Low
        [4] = new() { Thresholds = [new(ThresholdOperator.GreaterThan, 6) { Color = "#f4b6b6", Label = "high returns" },
                                    new(ThresholdOperator.Between, 2, 4) { CssClass = "ok" }] },
    };
}
```
Colours are `#rrggbb`/`#rgb` only (anything else throws). A coloured cell's text is black or white,
whichever contrasts more (never below 4.58:1). A matched threshold turns bold and is read after the
value (`Label`, or "above 6"). The range is the column's min..max over `Items` (set `Min`/`Max` in
remote mode); on the pivot it is the innermost level's cells, and subtotals and totals stay plain.
Link `dx-conditional-format.css`.

### DxForm<TModel>
```razor
<DxForm TModel="NewTicket" Model="model" Descriptor="descriptor"
        ValidateOnChange="true" OnValidSubmit="Submit" SubmitText="Create">
    <DxFormSection Title="Details">
        <DxFormGrid Columns="2">
            <DxFormField Name="Title" />
            <DxFormField Name="Priority" />
        </DxFormGrid>
        <DxFormField Name="Description" />
    </DxFormSection>
</DxForm>
@code {
    private readonly NewTicket model = new();
    private readonly NewTicketFormModel descriptor = new();
    private void Submit(NewTicket form) { /* model is populated & validated */ }
}
```

### DxKanban (drag/drop board)
`KanbanColumn(title, cards)`, `KanbanCard(title, tag?)`. Cards are reference types, so map
each card back to your entity by identity. `OnChange` fires (parameterless) after any move;
read the columns to persist.
```razor
<DxKanban Columns="columns" OnChange="OnChange" />
@code {
    private readonly List<KanbanColumn> columns = new();
    private readonly Dictionary<KanbanCard, int> cardToId = new();
    // build columns + cardToId in OnInitialized; in OnChange, for each column i and card,
    // store.SetStatus(cardToId[card], statusForColumn[i]);
}
```

### DxGraph: one component, a runtime chart-type switch
`DxGraph` wraps 18 chart kinds (`GraphKind`) behind a single dynamic entry point. Rebind `Kind`
alone (no other parameter change) to swap the underlying chart, e.g. a toolbar toggling the same
`Points` between Bar/Line/Area/Pie/Scatter/Funnel. It's a thin facade: each `Kind` case opens the
real `Dx*Chart` component and forwards typed parameters, with no reflection and no boxing. Covers the
13 `ChartPoint` kinds (see below) + Treemap/Sunburst (`Root: ChartTreeNode`) + the 2 gauges +
Histogram (`Value`/`RawValues`, plain scalars, no new type). The other 7 chart types
(Bullet/BoxPlot/Sankey/NetworkGraph/ParallelCoordinates/WordCloud/ChordDiagram) each need their own
dedicated data record with no cross-kind reuse, so they're **not** in `DxGraph`. Use them directly.
```razor
<DxGraph Kind="kind" Points="points" Width="720" Height="280"
         OnPointSelected="OnSelected" />   @* kind: GraphKind field, e.g. bound to a toolbar *@
@code { private GraphKind kind = GraphKind.Bar; }
```
For a known, fixed chart type, prefer the named component directly (`DxBarChart`, etc.). `DxGraph`
is additive, for the dynamic-kind case, not a replacement.

### Charts (SVG, Rust-downsampled where relevant)
Every chart accepts one shared, generic data shape, `IReadOnlyList<ChartPoint>`, instead of a
bespoke type per chart (`ChartPoint(X, Y, Category, Y2, Y3, Y4, Series, Color)`; unused fields are
simply ignored). A bar/pie/funnel/sparkline reads `Category` + `Y`; a line/area/scatter chart reads
`X` + `Y`; a stacked-bar/radar chart also reads `Series`; a candlestick reads `Y`..`Y4` as
Open/High/Low/Close; a waterfall reads `Y` as a delta unless `Y2` is set (an absolute total that
resets the running total); a bubble chart reads `Y2` as radius; a heatmap reads `Series` as the row
key and `Category` as the column key. Every mark animates in (staggered fade/rise; line/area wipe
in left-to-right), and `DxBarChart`/`DxWaterfallChart` take an opt-in `Gradient` bool. A one-series `DxBarChart` prints
its values; `DxWaterfallChart` (each change, signed) and `DxStackedBarChart` (each column's total, or each
bar's value when grouped) print theirs with `ShowValues="true"`.
```razor
<DxBarChart Points="bars" Width="420" Height="220" Gradient="true" />   @* new ChartPoint(Category: "Label", Y: 18) *@
<DxPieChart Points="bars" Donut="true" />
<DxLineChart Points="series" Threshold="400" Width="720" Height="240" />   @* new ChartPoint(X: i, Y: v) *@
<DxRadialGauge Value="72" Label="CPU %" Size="120" Color="#16a34a" Format="0" />
<DxStackedBarChart Categories="quarters" Points="points" ShowValues="true" />   @* new ChartPoint(Category: "Q1", Y: 18, Series: "Direct") *@
<DxSparkline Points="@(new[]{ new ChartPoint(Y: 4), new ChartPoint(Y: 7) })" />
<DxWaterfallChart Points="points" ShowValues="true" />   @* new ChartPoint(Category: "Start", Y2: 100) then new ChartPoint(Category: "Gain", Y: 30) *@
<DxBubbleChart Points="points" MinRadius="6" MaxRadius="32" />   @* new ChartPoint(X: 1, Y: 2, Y2: 40); Y2 sizes the bubble *@
<DxHeatmap Points="points" ShowValues="true" />   @* new ChartPoint(Category: "Mon", Series: "Team A", Y: 3) *@
<DxBulletChart Points="rows" />   @* new BulletPoint("Revenue", Value: 84, Target: 90, Max: 100, Ranges: [40, 75]), not a ChartPoint *@
```

4 more don't fit the flat `ChartPoint` shape at all. A tree, a raw-sample group, and a node/link
graph each get their own type, but reuse `OnPointSelected`-style opt-in selection where it applies:
```razor
<DxTreemap Root="tree" Width="640" Height="280" OnNodeSelected="OnNode" />
<DxSunburst Root="tree" Size="320" />
@* tree: new ChartTreeNode("All", Children: [new("Web", Children: [new("Search", Value: 40)]), new("Mobile", Value: 30)]) *@

<DxBoxPlot Groups="groups" Width="640" Height="280" Violin="true" />
@* groups: new BoxPlotGroup("Control", rawSamples); Q1/median/Q3/outliers computed from raw values, not pre-aggregated *@

<DxSankeyChart Nodes="nodes" Links="links" Width="640" Height="280" />
@* nodes: new SankeyNode("a", "Visited"); links: new SankeyLink("a", "b", Value: 1000); layered layout, longest-path-from-source *@

<DxNetworkGraph Nodes="graphNodes" Edges="graphEdges" Width="640" Height="360" OnNodeSelected="OnNode" />
@* graphNodes: new GraphNode("api", "API"); graphEdges: new GraphEdge("api", "auth"); force-directed, plain C#, no Rust *@

<DxParallelCoordinates Axes="@(new[]{"Speed","Power"})" Rows="rows" Width="640" Height="280" />
@* rows: new ParallelCoordinateRow("Model A", [80, 55]); per-axis min/max normalized *@

<DxWordCloud Words="words" Width="640" Height="300" />
@* words: new WordCloudEntry("Blazor", Weight: 100); spiral-packed, largest first *@

<DxChordDiagram Nodes="chordNodes" Links="chordLinks" Size="380" />
@* chordNodes: new ChordNode("US"); chordLinks: new ChordLink(From: 0, To: 1, Value: 40); indices into Nodes, not ids *@
```

### Multi-series bar/line charts and DxComboChart
Two or more distinct `Series` names turn `DxBarChart` into clustered bars (one band per `Category`)
and `DxLineChart` into one line per series, each downsampled on its own; one series renders as
before. `DxComboChart` draws the series named in `LineSeries` as lines and the rest as bars over the
same categories; `SecondaryAxis="true"` puts the lines on a second value axis at the inline-end side
(the left under `dir="rtl"`). Value axes are signed: a negative value grows its bar down from a zero
line (in `DxBarChart` too), and when a value is negative a second axis shares the primary's zero line
and gridlines (otherwise each axis keeps its own steps). Every
legend entry is a toggle button; `OnLegendToggled` reports
`ChartLegendToggledEventArgs(Key, Visible)`.
```razor
<DxBarChart Points="sales" />   @* new ChartPoint(Category: "Q1", Y: 40, Series: "North") *@
<DxLineChart Points="readings" Threshold="200" />   @* new ChartPoint(X: t, Y: v, Series: "Sensor A") *@
<DxComboChart Points="points" LineSeries="@(new[] { "Margin %" })" SecondaryAxis="true" OnLegendToggled="OnToggled" />
```

### DxFilterScope + DxFilterBar (linked filtering / cross-filtering)
A `FilterState` holds field -> selected values (values of one field OR, fields AND) and raises
`Changed`. `DxFilterScope` cascades it and re-renders its content on every change; `DxFilterBar`
inside it shows one dismissible chip per field, Clear all, and a polite live region. Charts are
unchanged: feed each one `filters.Apply(rows, keys, except: "<its own field>")`, so it keeps every
value of its own field while the other fields narrow it. `Toggle(field, ChartPointEventArgs)` takes a
string `Tag` over `Category` and selects as Power BI does: a plain selection selects that bar alone,
selecting the only selected bar again clears it, and Ctrl adds a bar or takes it out
(`Toggle(field, value, e.MultiSelect)` for a map's id or a tree node's label). `SetMatch(field, label,
predicate)` filters a field by a predicate (a range) under one chip label. Demo: `/dashboard`.
```razor
<DxFilterScope State="filters">
    <DxFilterBar />
    <DxBarChart Points="RegionBars" OnPointSelected='e => filters.Toggle("Region", e)' />
    <DxDataGrid TRow="OrderRow" Items='filters.Apply(orders, keys, except: "Order")' Accessor="accessor"
                Selectable="true" SelectionChanged='rows => filters.Set("Order", rows.Select(o => o.Order))' />
</DxFilterScope>
@code {
    private readonly FilterState filters = new();
    private static readonly Dictionary<string, Func<OrderRow, string>> keys = new()
        { ["Region"] = o => o.Region, ["Order"] = o => o.Order };
    private IReadOnlyList<ChartPoint> RegionBars => [.. filters.Apply(orders, keys, except: "Region")
        .GroupBy(o => o.Region).Select(g => new ChartPoint(Category: g.Key, Y: g.Sum(o => o.Amount)))];
}
```
DxDataGrid sorts and filters each new `Items` list as it did the last, and drops the ticks of rows the
new list no longer holds, raising `SelectionChanged`. It has no parameter for its ticks, so change its
`@key` when its field stops matching the rows it last sent (a chip removed, Clear all; the
`/dashboard` page shows how), or it keeps them ticked and sends them back on the next tick.

### DxSlicer (Power BI-style slicer on a FilterState field)
Inside a `DxFilterScope`, `DxSlicer` shows the scope's selection of `Field` and writes the user's
choice back, so a chart click, a `DxFilterBar` chip or another slicer on the same field updates it.
`Items` are the field's values (strings, as `FilterState` holds them). `Mode`: `List` (default;
native checkboxes with a search box, Select all adds the values the search shows), `Dropdown`
(`DxMultiSelect`), `DateRange` (native date inputs; values ISO `yyyy-MM-dd`) or `NumberRange`
(native number inputs; values in the invariant culture). A range filters by the range itself
(`FilterState.SetRange`, chip "Amount: 420–700"), so a value its `Items` lack (cross-filtered or
refreshed `Items`) still matches. Every mode shows an
"n of m selected" count; `Label` is the legend (default `Field`). Demo: `/slicers`.
```razor
<DxFilterScope State="filters">
    <DxFilterBar />
    <DxSlicer Field="Region" Items="regions" />
    <DxSlicer Field="Product" Items="products" Mode="SlicerMode.Dropdown" />
    <DxSlicer Field="Date" Label="Order date" Items="dates" Mode="SlicerMode.DateRange" />
    <DxSlicer Field="Amount" Items="amounts" Mode="SlicerMode.NumberRange" />
    <DxDataGrid TRow="SaleRow" Items="filters.Apply(orders, keys)" Accessor="accessor" />
</DxFilterScope>
@* keys: ["Date"] = o => o.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
         ["Amount"] = o => o.Amount.ToString(CultureInfo.InvariantCulture) *@
```

### DxKpiCard (dashboard KPI tile)
`Label` + `Value` (a `double`, shown through `Format`, a .NET numeric format string, in the current
culture). `Previous` adds the change ("▲ Up 12.4% vs last month": icon and words, never colour alone;
a percentage of `Previous`, or the absolute change when it is 0), `ComparisonLabel` the text after it,
and `HigherIsBetter="false"` makes an increase bad (red) for cost, churn or response time. A positive
`Target` adds "82% of $1,500,000 target" and a progress bar; `Trend` (`IReadOnlyList<ChartPoint>`, only
`Y` read) a sparkline. `OnClick` turns the label into a real `<button>` whose hit area covers the card.
```razor
<DxKpiCard Label="Revenue" Value="1284000" Format="C0" Previous="1142000" ComparisonLabel="vs last month"
           Target="1500000" Trend="trend" OnClick="@(() => Nav.NavigateTo("/revenue"))" />
<DxKpiCard Label="Churn rate" Value="0.042" Format="P1" Previous="0.038" HigherIsBetter="false" />
```

### Overlays, inputs, feedback
```razor
<DxDialog @bind-Open="open" AriaLabel="Confirm">…</DxDialog>
<DxSelect TValue="string" @bind-Value="choice" />
<DxTabs Items="tabs" @bind-SelectedIndex="tab" />   @* tabs: IReadOnlyList<TabItem>, each new TabItem(title, content) *@
@inject ToastService Toasts            @* Toasts.Show("Saved.", "success" | "error" | "warning"); *@
<DxToastHost />                          @* place once per page that shows toasts *@
<DxAlert Severity="warning">Heads up.</DxAlert>
<DxSpinner /> <DxProgress Value="65" /> <DxSkeleton Width="70%" Height="1rem" />
<DxErrorBoundary>@ChildContent</DxErrorBoundary>   @* retryable fallback; reports to IDxDiagnostics *@
```

### DxMultiSelect (multi-select dropdown with chips)
An editable combobox over a multiselectable listbox. The chosen values show as dismissible chips (past
`MaxVisibleChips`, default 3, they collapse into "+N"); typing filters the options; "Select all" (the first
option) toggles every visible, enabled option; Clear empties the selection. `Values` keeps the order the
values were chosen in. Keys: Down/Up move, Enter toggles, Space toggles while the filter is empty or after an
arrow key, Backspace in an empty filter removes the last chip, Esc and Tab close.
```razor
@using BlazorDX.Primitives.Overlays
<DxMultiSelect TValue="string" Items="regions" @bind-Values="chosen" AriaLabel="Regions" />
@code {
    private IReadOnlyCollection<string> chosen = ["EMEA"];
    private readonly IReadOnlyList<ListOption<string>> regions =
        [new("NA", "North America"), new("EMEA", "Europe, Middle East and Africa"), new("APAC", "Asia Pacific")];
}
```

### Buttons, display & misc inputs
```razor
<DxButton Variant="primary" @onclick="Save">Save</DxButton>
<DxButtonGroup> <DxButton>A</DxButton> <DxButton>B</DxButton> </DxButtonGroup>
<DxBadge Variant="success">Active</DxBadge>
<DxChip Dismissible="true" OnDismiss="Remove">tag</DxChip>
<DxAvatar Initials="AL" AltText="Ada Lovelace" ImageUrl="@url" />
<DxCard> <Header>Summary</Header> <ChildContent>…</ChildContent> </DxCard>
<DxSlider @bind-Value="volume" Min="0" Max="100" />
<DxRangeSlider @bind-Low="lo" @bind-High="hi" Min="0" Max="100" />
<DxColorPicker @bind-Value="color" Presets="palette" />
<DxMaskedTextBox @bind-Value="phone" Mask="(000) 000-0000" />
<DxFileUpload OnFilesSelected="OnFiles" Accept="image/*" />
<DxTimePicker @bind-Value="time" />
<DxDateRangePicker @bind-Start="from" @bind-End="to" />
<DxTreeView Items="tree" @bind-Selected="node" />   @* tree: IReadOnlyList<TreeNode>, each new TreeNode(text, children) *@
<DxSplitter> <First>Left</First> <Second>Right</Second> </DxSplitter>
<DxKanban Columns="columns" OnChange="OnChange" />
```

### Registering shortcuts + skip link
```razor
@* Place once, e.g. in the layout. Renders nothing itself. *@
<DxHotkeys Bindings="@(new[]{ new Hotkey("Ctrl+K", EventCallback.Factory.Create(this, OpenPalette), "Open command palette") })" />
<DxKeyboardShortcuts />   @* cheat-sheet overlay; press ? *@

@* First focusable element in the layout; give <main> a matching id + tabindex="-1". *@
<DxSkipLink TargetId="main-content" />
<main id="main-content" tabindex="-1">@Body</main>
```

### DxCalendar (inline month calendar)
A standalone, always-visible month calendar (distinct from `DxDatePicker`, which is a popup input).
`SelectionMode` is `Single` (`@bind-Value`) or `Range` (`@bind-RangeStart` / `@bind-RangeEnd`). Optional
`Min`/`Max`, an `IsDateDisabled` predicate, a `MarkedDates` set (dot decoration), and a `DayTemplate`
fragment. Week starts on the culture's first day; full ARIA-grid keyboard nav.
```razor
@using BlazorDX.Primitives.Inputs
<DxCalendar @bind-Value="picked" MarkedDates="marked" />

<DxCalendar SelectionMode="CalendarSelectionMode.Range"
            @bind-RangeStart="from" @bind-RangeEnd="to"
            Min="@DateOnly.FromDateTime(DateTime.Today)"
            IsDateDisabled="@(d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)"
            OnRangeSelected="r => { /* r.Start, r.End */ }" />
@code {
    private DateOnly? picked = DateOnly.FromDateTime(DateTime.Today);
    private DateOnly? from, to;
    private readonly IReadOnlyCollection<DateOnly> marked = new[] { DateOnly.FromDateTime(DateTime.Today) };
}
```

### DxScheduler (Week / Month / Day calendar)
`SchedulerEvent(Title, Start, End, Color?, Category?, Recurrence?)`. Bind `WeekStart` and `View`.
Set a `Recurrence` to repeat an event; the scheduler expands it for the visible window. On the
time grid, drag an event to move it and drag empty grid to create. Handle the results and mutate
your own event list (a recurrence occurrence is not directly draggable). Category renders as text,
never colour alone.
```razor
@using BlazorDX.Primitives.Scheduling
<DxScheduler Events="events" @bind-WeekStart="weekStart" @bind-View="view"
             StartHour="8" EndHour="18"
             OnEventMoved="OnMoved" OnRangeCreated="OnCreated" OnEventSelected="OnSel" />
@code {
    private DateOnly weekStart = DateOnly.FromDateTime(DateTime.Today);
    private SchedulerView view = SchedulerView.Week;
    // The seed's time-of-day + duration anchor every occurrence; ByWeekday picks the days.
    private readonly List<SchedulerEvent> events = new()
    {
        new SchedulerEvent("Standup",
            DateTime.Today.AddHours(9), DateTime.Today.AddHours(9.5), Category: "Meeting",
            Recurrence: new Recurrence(RecurrenceFrequency.Weekly,
                ByWeekday: new[] { DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday })),
    };
    private void OnMoved(SchedulerEventMove m)   // move an existing (non-recurring) event
    {
        int i = events.IndexOf(m.Original);
        if (i >= 0) events[i] = m.Original with { Start = m.NewStart, End = m.NewEnd };
    }
    private void OnCreated(SchedulerRange r) => events.Add(new SchedulerEvent("New", r.Start, r.End));
    private void OnSel(SchedulerEvent e) { /* open/edit */ }
}
```

### DxFileManager (two-pane tree + upload, optional integrity)
Drag-and-drop is a hybrid enhancement with keyboard-equivalent paths. `OnUpload` gives real
`IBrowserFile` streams. Set `VerifyIntegrity="true"` to hash each upload in the browser (Web
Crypto, SHA-256 default) and re-hash it server-side, reporting a per-file `FileIntegrityResult`
through `OnUploadVerified`. Refuse to write a file whose `Verified` is false.
```razor
<DxFileManager Roots="roots" VerifyIntegrity="true"
               OnUpload="OnUpload" OnUploadVerified="OnVerified" OnItemMove="OnMove" />
@code {
    private void OnVerified(IReadOnlyList<FileIntegrityResult> results)
    {
        foreach (var r in results.Where(x => !x.Verified)) { /* reject r.Name; do not persist */ }
    }
}
```
Server-side, re-hash any stream with the same primitive: `BlazorDX.Primitives.Files.FileHasher`
(`ComputeHexAsync` / `VerifyAsync`), with streaming `IncrementalHash`, constant-time compare.

### DxEditorial* (magazine-style long-form layout)
`DxEditorialLayout` is the shell (hero + byline + a content slot; wraps `DxEditorialFooter` on
automatically). Inside it, compose `DxEditorialFigure` (full-bleed image), `DxEditorialSpread`
(two-column photo + copy with a labeled spec card), `DxEditorialPullQuote`,
`DxEditorialSidebar` (an inset marginal note), and `DxEditorialScrollytelling` /
`DxEditorialScrollyStage` (scroll-revealed sequence). All plain markup composition, styled by
`--dx-ed-*` tokens scoped to `.dx-editorial`: its own Fraunces + Source Serif 4 type pairing, but
colors (`--dx-ed-paper`/`--dx-ed-ink`/`--dx-ed-rule`/`--dx-ed-accent`) are `var(...)` over the
matching shared `dx-theme.css` token, so it matches the rest of the app's palette rather than
inventing a competing one.
```razor
<DxEditorialLayout Kicker="Article" Title="..." Published="new DateOnly(2026, 7, 17)"
                    ReadingMinutes="7" HeroImageSrc="hero.jpg" HeroImageAlt="...">
    <DxEditorialFigure Caption="...">
        <img src="figure.jpg" alt="..." loading="lazy" />
    </DxEditorialFigure>
    <div class="dx-editorial-body"><p>Body copy.</p></div>
    <DxEditorialPullQuote Attribution="...">A quote.</DxEditorialPullQuote>
</DxEditorialLayout>
```
`DxEditorialScrollytelling`'s reveal needs its companion script tag (see Styles above). It is
required, not optional; omitting it leaves stages hidden (a `(scripting: none)` CSS guard only
covers scripting genuinely disabled, not "script tag forgotten").

Reading-experience add-ons: `DxEditorialTableOfContents` (plain jump links, no scrollspy;
`Entries: IReadOnlyList<DxEditorialTableOfContents.TocEntry>` of `(Label, TargetId)`, targets are
caller-supplied `id`s on your own section wrappers), `DxEditorialReadingProgress` (a fixed top
bar, pure CSS via `animation-timeline: scroll(root)`, no companion script needed; place it once
near the top of the page), `DxEditorialDropCap` (wrap the opening paragraph; pure
`::first-letter` CSS, don't try to split the string yourself), `DxEditorialAuthorBio` (composes
`DxAvatar`; `Initials` auto-derives from `Name` if omitted).
```razor
<DxEditorialReadingProgress />
<DxEditorialLayout ...>
    <div class="dx-editorial-body">
        <DxEditorialDropCap>Opening paragraph text.</DxEditorialDropCap>
    </div>
    <DxEditorialTableOfContents Heading="On this page" Entries="toc" />
    <div id="a-section"> ... </div>
    <DxEditorialAuthorBio Name="..." Role="..." ProfileUrl="...">Bio text.</DxEditorialAuthorBio>
</DxEditorialLayout>
@code { private static readonly IReadOnlyList<DxEditorialTableOfContents.TocEntry> toc = [new("A section", "a-section")]; }
```

Discovery/navigation add-ons: `DxEditorialTagList` (topic pills, each a real `<a>`, unlike `DxChip`,
which has no href), `DxEditorialRelated` (a "more like this" card row; renders nothing when
`Entries` is empty, so it's safe to always include), `DxEditorialSeriesNav` (prev/next for a
multi-part piece; either side may be omitted, renders nothing if both are).
```razor
<DxEditorialTagList Tags="@([new("Security", "/insights/articles?tag=security")])" />
<DxEditorialRelated Heading="More from Insights" Entries="related" />
<DxEditorialSeriesNav NextTitle="Part Two" NextRoute="/insights/articles/part-two" />
```

Text-flow devices: `DxEditorialInsetFigure` (small floated image, `shape-outside` text wrap;
`Right` bool to float the other way), `DxEditorialStatRow` (oversized numeric callouts,
`Stats: IReadOnlyList<DxEditorialStatRow.Stat>` of `(Value, Label, Detail?)`),
`DxEditorialFootnoteRef` + `DxEditorialFootnotes` (superscript marker + back-linked list, matched
by `Number`), `DxEditorialGlossaryTerm` (`Term`/`Definition`, composes `DxTooltip` and needs
`IAnchorInterop` registered, same as any other overlay-positioned component).
```razor
<p>ECDH<DxEditorialFootnoteRef Number="1" /> agrees on a shared secret.</p>
<DxEditorialGlossaryTerm Term="ECDH" Definition="Elliptic-Curve Diffie-Hellman." />
<DxEditorialStatRow Stats="@([new("256-bit", "Key size")])" />
<DxEditorialFootnotes Entries="@([new(1, "Elliptic-Curve Diffie-Hellman.")])" />
```

End-of-piece add-ons: `DxEditorialShareBar` (real share-intent links to X/LinkedIn/email;
`Url`/`Title`, no clipboard "copy link" button since that needs JS interop this family avoids),
`DxEditorialNewsletterSignup` (composes `DxTextBox` + `DxButton`; ships no backend; `OnSubscribe`
hands the host app a raw email string), `DxEditorialListen` (wraps a real narration file in native
`<audio controls>`, no custom player, no TTS engine).
```razor
@inject NavigationManager Nav
<DxEditorialShareBar Url="@Nav.Uri" Title="The piece's headline" />
<DxEditorialNewsletterSignup OnSubscribe="EmailCaptureService.SubscribeAsync" />
<DxEditorialListen AudioSrc="narration.mp3" />
```

### DxMap / DxTileMap (geographic maps)
`DxMap` draws a GeoJSON FeatureCollection (Polygon, MultiPolygon, Point) as SVG: regions shaded by
`Values` (keyed by feature `Id` = GeoJSON `id`, else its `name`/`NAME` property) with a five-class
legend, plus a bubble layer of `MapPoint(Name, Latitude, Longitude, Value)` (area ∝ value).
`Projection` is `GeoProjectionKind.Equirectangular` (default), `WebMercator`, `Albers`, or `AlbersUsa`
(the lower 48 in Albers, Alaska and Hawaii moved into framed insets at the lower left;
`GeoProjection.Insets` gives the frames). Pass the
text as `GeoJson` or pre-parsed `Features` (`GeoJsonReader.Read(json)`, source-generated, AOT-safe;
throws `JsonException` on bad input); fetch and parse a file once and pass `Features` (it is
projected again only when a feature, the points, the projection or the size changes). No boundary
data ships with BlazorDX: load your own (e.g. Natural Earth, public domain) from `wwwroot`, as the
`/maps` demo does from its trimmed `wwwroot/geo` copies (fetched by its static page on the server
and passed to the interactive maps as parameters, so the browser never fetches them); see
docs/learn/maps.md. `DxTileMap` needs no data: 50 states + DC as equal tiles, `Values` keyed by
postal code. Both: one tab stop, arrows/Home/End move (DxMap in list order, so sort `Features` by
name for alphabetical; DxTileMap's arrows go to the nearest tile on that side of the grid, never
mirrored), a letter jumps to the next mark whose name starts with it (again cycles),
Enter/Space/click raise `OnSelected(MapSelectionEventArgs(Id, Name, Value?))` (Ctrl+Enter, Ctrl+Space
and Ctrl+click set its `MultiSelect`; with `OnSelected` the marks are buttons, with `aria-pressed` once `Selected` is passed), a
tooltip on hover and from the keys (`TooltipTemplate` over `MapSelectionEventArgs`; Ctrl+H shows or
hides it, Escape closes it and leaves the marks), a polite status line, and a `<details>` data table.
Link `dx-map.css`.
`DxMap Zoomable` (off by default; DxTileMap has none) adds zoom and pan over the viewBox: wheel
(preventDefault, so only when opted in), +/- (or =/_) and Ctrl+Up/Down zoom, Shift+arrows and a drag
pan (plain arrows still move between marks), 0 / Ctrl+Home / "Reset zoom" show the whole map, and
"Zoom to <name>" fits the focused region or point; buttons in a `role="group"` "Zoom" under the map,
the level ("Zoom 135%") in a polite status; up to 50x; bubbles and lines keep their screen size. A
new projection, size or set of shapes resets the zoom; new values keep it.
```razor
@using BlazorDX.Primitives.Geo
<DxTileMap Values="byState" Label="Subscriptions by state" OnSelected="e => picked = e.Id" />
<DxMap GeoJson="@territoriesJson" Values="salesById" Points="offices"
       Projection="GeoProjectionKind.Albers" Label="Sales by territory" OnSelected="e => picked = e.Name" />
@code {
    private string? picked;
    private readonly Dictionary<string, double> byState = new() { ["CA"] = 594, ["TX"] = 576 };
    private readonly Dictionary<string, double> salesById = new() { ["north"] = 182_000 };
    private readonly MapPoint[] offices = [new("Dunmore", Latitude: 35, Longitude: -90, Value: 12)];
}
```

### DxChartExport / DxPrintRegion (chart to SVG/PNG, dashboard to PDF)
`DxChartExport` wraps a chart and adds Download SVG and Download PNG buttons; it exports the first
`svg` inside it, with the HTML legend of a pie, stacked bar, radar, multi-series bar or line, or
combo chart drawn under it (a line series keyed by its colour and dash pattern; at the right, each
key right of its text, under RTL) and a combo chart's
HTML axis and category labels drawn where the page shows them, in LTR and RTL. `FileName` is
the name without extension. The SVG has the chart's computed styles inline, so it renders outside
the page, and embeds the self-hosted fonts its text uses (fonts from another origin's CSS, or a host
`connect-src` blocks, fall back to a system font); the PNG is drawn at the device pixel ratio.
`DxPrintRegion` adds a "Print or save as PDF" button that prints only its own content (print CSS in
`dx-export.css`, attribute selectors only, so browsers without `:has()` print the region alone too;
the browser's print dialog makes the PDF). Needs `dx-export.css`; WebAssembly render mode for the
buttons to work; a CSP needs `img-src blob:`.
```razor
<DxPrintRegion>
    <DxChartExport FileName="tickets-per-day">
        <DxBarChart Points="tickets" />
    </DxChartExport>
</DxPrintRegion>
```
Pass the chart's `Points` too and the buttons become one "More options" menu, as on a Power BI
visual: Download CSV and Download Excel (`{FileName}.csv` / `.xlsx`, written by DxDataGrid's
`CsvWriter` and `XlsxWriter`: invariant numbers, numeric workbook cells, formula-like text
neutralized in the CSV), Show as table / Hide table (a table under the chart: `Caption`, default
"Chart data"; a row per point; columns Series and Category, or X when no point has a category, as
`th scope="row"`, then X when a categorised point's X is not 0 (a labelled scatter), Value and any of Y2..Y4 a point sets, numbers in the current culture and
`dir="ltr"`), then Download SVG and Download PNG. `ColumnLabels` renames columns by `ChartField`.
Uses the grid, overlay and anchor bridges `AddBlazorDXInterop` registers; each action is announced.
```razor
<DxChartExport FileName="backlog-change" Points="backlog" Caption="Change in open tickets per day"
               ColumnLabels="@(new Dictionary<ChartField, string> { [ChartField.Category] = "Day", [ChartField.Y] = "Change" })">
    <DxBarChart Points="backlog" />
</DxChartExport>
```

### DxDrillDown<TRow> (chart drill-down: Year > Quarter > Month and back)
`Levels` is a list of `DrillLevel<TRow>(Name, Key)`, top first; `Key` gives a row's value at that
level as a string. The child content gets a `DrillDownContext` (`context.Points`: one `ChartPoint`
per value of the current level, `Category` = the value, `Y` = `Aggregate` (sum by default) over
`Value`; `context.OnPointSelected`: drills into the selected `Category`; `context.Level`: the level's
name). Values keep first-seen order, so pass `Rows` sorted. A breadcrumb trail (`RootLabel`, default
"All") climbs back; the last level does not drill; each level change is announced politely. Inside a
`DxFilterScope` it writes `Set(levelName, [value])` per drilled level and clears what it wrote as it
climbs, so other visuals filter through `filters.Apply(rows, keys)`; removing a level's chip climbs
it. A `DxSlicer` can use the same field: its filter stays until the drill-down drills into that level.
`DxBreadcrumbs.OnItemSelected` (new) is what climbs: an item without `Href` becomes a button raising
its index. Demo: `/drilldown`.
```razor
<DxDrillDown TRow="Sale" Rows="sales" Levels="levels" Value="s => s.Amount" RootLabel="All years">
    <DxBarChart Points="context.Points" OnPointSelected="context.OnPointSelected" />
</DxDrillDown>
@code {
    private static readonly DrillLevel<Sale>[] levels =
    [
        new("Year", s => s.Year.ToString(CultureInfo.InvariantCulture)),
        new("Quarter", s => "Q" + ((s.Month + 2) / 3).ToString(CultureInfo.InvariantCulture)),
        new("Month", s => DateTimeFormatInfo.InvariantInfo.GetAbbreviatedMonthName(s.Month)),
    ];
}
```

### Highlight / Selected (cross-highlighting and selected marks on every discrete-mark chart)
Every chart with discrete marks (bar, stacked bar, combo, pie, scatter, bubble, funnel, waterfall,
candlestick, heatmap, radar, bullet, treemap, sunburst, Sankey, chord, network, parallel coordinates,
word cloud, box plot; `DxGraph` passes both to its kind; `DxMap` and `DxTileMap` too) takes `Highlight`
(`IReadOnlySet<string>?`): marks it leaves out fade (a word turns the muted text colour), marks it
holds are outlined, and a polite status says "Highlighted: …". Every one but the combo takes
`Selected` too: outlined, `aria-pressed` on the marks a click selects (with no selection callback,
as on a box plot, the marks are images inside the chart's one tab stop, so only the status says
it), and the status says "Selected: North" / "Nothing selected" first,
naming each key as its mark shows it (a `Tag`'s point by `Category`, a Sankey or network `Id` by
`Label`, a map id by its name). Keys: a `ChartPoint`'s string `Tag`, else its `Category`, or its
`Series`; a bullet row's `Tag`/`Label`; a tree node's label or an ancestor's; a Sankey or network
node's `Id`; a map region's or point's id (a tile map's postal code); a box plot's group `Label` (a
faded box's whiskers, median, outliers and violin fade with it); a chord node's, parallel row's
or word's text; a radar series by name or a vertex by its axis (fades no series; the vertices off it
fade, its label is underlined). Not the histogram: no row holds a bin's name, a range the chart works
out from the lowest and highest value, so a caller would have to repeat the binning; nor the line and
area charts, which draw each series as one shape. Null (the
default) changes nothing. `FilterState.Highlighting` switches a scope to highlight mode (raises
`Changed`; `DxFilterBar` then says "Highlighting …"), and `FilterState.Highlight(rows, keys, field)` is
the field's values among the rows matching every filter, or null when all match. Pass every row in
highlight mode and `Apply(rows, keys, except: field)` in filter mode; grids stay filtered. Demo: `/dashboard`.
```razor
<DxBarChart Points="RegionBars" Highlight='filters.Highlight(Rows("Region"), keys, "Region")'
            Selected='filters.Values("Region")' OnPointSelected='e => filters.Toggle("Region", e)' />
@code {
    private IReadOnlyList<OrderRow> Rows(string field) =>
        filters.Highlighting ? orders : filters.Apply(orders, keys, except: field);
}
```

### DxFilterUrl, DxFilterBookmarks, drill-through, synced slicers (filters beyond one page)
`FilterState.ToQuery()` writes the selection as one string (`Product:Gizmos;Region:East,North;Amount~420–700`;
`%`, `:`, `;`, `,`, `~` inside a value are percent-encoded) and `LoadQuery(text, fields)` replaces the
selection with it, raising `Changed` once. `LoadQuery` is a trust boundary: at most 4096 characters, 32
fields, 200 values a field, 200 characters a name or value, no control or bidi-override characters, only
the `fields` given; a `~` label must be a range. `SetRange(field, from, to)` is the range `SetMatch` that
survives the text ("from–to", invariant numbers or ISO dates; `DxSlicer`'s ranges use it).
Inside a `DxFilterScope`: `DxFilterUrl` (renders nothing) loads the `Name` query parameter (default
`filter`) on load, replaces the URL on every change (`NavigateTo(..., replace: true)`, no history entry),
and reads it again on a navigation to the same path; a URL without it keeps the state. `Fields` drops
undeclared fields. `DxFilterUrl.Link(page, filters, field?, value?)` builds a drill-through link that a
`DxFilterUrl` on that page reads back. `DxFilterBookmarks` saves named snapshots (`FilterBookmark(Name,
Query)`) into `Bookmarks` (an `IList<FilterBookmark>`, its own by default), restores and deletes them,
and raises `BookmarksChanged`; styled by dx-slicer.css. Register `AddScoped<FilterState>()` and inject it
on several pages: their slicers share one state. Demo: `/filter-url`, `/filter-url/orders`.
```razor
@inject FilterState filters
<DxFilterScope State="filters">
    <DxFilterUrl Fields="keys.Keys" />
    <DxFilterBar />
    <DxSlicer Field="Region" Items="regions" />
    <DxFilterBookmarks Bookmarks="bookmarks" />
    <a href="@DxFilterUrl.Link("/orders", filters, "Region", "East")">East orders</a>
</DxFilterScope>
```

### DxSmallMultiples<TRow> (one chart per facet on one shared scale)
`Facet` gives a row's facet (the multiple it belongs to), `Point` turns a row into a `ChartPoint`;
facets and points keep first-seen order, so pass `Rows` sorted. The child content runs once per facet
with a `SmallMultipleContext` (`context.Facet`, `context.Points`, and `context.Min`/`context.Max`: the
lowest and highest `Y` across every facet). Pass `Min` and `Max` on to the chart: `DxBarChart` and
`DxLineChart` take them (optional; unset, a chart fits its own data; a bar chart's scale still holds
zero). Each facet is a `role="group"` named by its heading (`HeadingLevel`, `h3` by default); a note
says the charts share one scale. The grid fills a row before the next (right to left under RTL), so
reading and Tab order follow it; set `--dx-small-multiple-size` (240px by default) to the charts'
`Width`. Demo: `/small-multiples`.
```razor
<DxSmallMultiples TRow="Sale" Rows="sales" Facet="s => s.Region" Point="s => new ChartPoint(Category: s.Quarter, Y: s.Amount)">
    <DxBarChart Points="context.Points" Min="context.Min" Max="context.Max" Width="240" Height="160" />
</DxSmallMultiples>
```

### Chart keys and tooltips (TooltipTemplate, FieldNames, ShowTooltips, multi-select)
On an interactive page every chart and map is one tab stop (`role="application"`), as a Power BI
visual is, whatever it has wired; its legend's buttons come after it (and a map's zoom buttons and
data table, a zoomed chart's Reset zoom). The arrow keys, Home and End
move the active mark and open its tooltip; Ctrl+H shows or hides the tooltip; Escape closes it and
leaves the marks, with focus kept on the chart. Where a selection callback is wired, a click, Enter
or Space selects the active mark, and Ctrl+click, Ctrl+Enter or Ctrl+Space (Cmd+click on a Mac)
raise the same callback with `MultiSelect` true (on `ChartPointEventArgs`, `BulletPointEventArgs`,
`ChartTreeNodeEventArgs` and `MapSelectionEventArgs`), so the app adds the mark or takes it out;
the Sankey, chord, network, parallel-coordinates and word-cloud callbacks pass your own record, and
their `OnSelected` passes `ChartItemEventArgs<T>` (`Item`, `MultiSelect`) after it. A mark is a `role="button"` with `aria-pressed` only where a click selects
it, else a named `role="img"`. A chart cancels only the keys it uses, so PageUp and PageDown scroll
the page. Before hydration, under static rendering and inside another chart's tooltip, a chart is a
`role="img"` with no tab stop and its marks keep their SVG titles. Not the gauges, the KPI card, the
sparkline or the Gantt chart.

Every chart and map but the gauges, the KPI card, the sparkline and the Gantt chart takes
`TooltipTemplate`: any markup or component over the mark's data, a chart included (Power BI's report-page tooltip). `DxBarChart`, `DxStackedBarChart`, `DxPieChart`, `DxScatterChart`,
`DxBubbleChart`, `DxFunnelChart`, `DxWaterfallChart`, `DxCandlestickChart`, `DxHeatmap`,
`DxRadarChart`, `DxLineChart`, `DxAreaChart`, `DxComboChart` and `DxHistogram` take a
`RenderFragment<ChartPoint>` (put your own record in `ChartPoint.Tag` to draw from it; the radar's
`context` is the vertex, a line or area chart's a drawn point, a histogram's its bin: `X` start, `Y`
count, `Category` range). The rest take their own mark: `DxBulletChart` a `BulletPoint`, `DxBoxPlot`
a `BoxPlotGroup`, `DxTreemap` and `DxSunburst` a `ChartTreeNodeEventArgs` (`Node`, `Path`),
`DxSankeyChart` a `SankeyNode`, `DxChordDiagram` a `ChordNode`, `DxNetworkGraph` a `GraphNode`,
`DxParallelCoordinates` a `ParallelCoordinateRow`, `DxWordCloud` a `WordCloudEntry`, `DxMap` and
`DxTileMap` a `MapSelectionEventArgs`. Unset, the tooltip shows the mark's label (a line or area
chart has a target on each drawn point). `FieldNames` (`IReadOnlyDictionary<ChartField, string>`)
names each value in a mark's label, title and accessible name, as Power BI's default tooltip does:
`[ChartField.Category] = "Region", [ChartField.Y] = "Sales"` reads "Region: East, Sales: 10" where
null keeps "East: 10". `ShowTooltips="false"` shows no tooltip and no SVG title; the chart stays a tab
stop over named marks. `DxGraph` passes all three to its kind (`TreeTooltipTemplate` for a treemap or
sunburst). A zoomable line or area chart pans with Shift+arrows and resets with Shift+Home or 0. The tooltip (`div.dx-chart-tip role="tooltip"`, styled in dx-chart.css) sits above the mark (below if there is no
room), stays while the pointer is on it (crossing another mark on the way does not move it; a click there selects the mark behind it), closes
on Escape anywhere, on blur and 300 ms after the pointer leaves mark and panel, and never takes or
moves focus. A template's panel is the mark's `aria-describedby`. Demo: `/chart-tooltips`.
```razor
<DxBarChart Points="regionBars" OnPointSelected="Select">
    <TooltipTemplate>
        @if (context.Tag is Region region)
        {
            <strong>@region.Name</strong>
            <DxBarChart Points="Quarters(region)" Width="220" Height="110" />
        }
    </TooltipTemplate>
</DxBarChart>
```

### 100% stacked bars and stacked areas
`DxStackedBarChart` with `Percent="true"` stacks each category's visible series to 100% (whatever
`Stacked` says): a bar's label reads its share ("North, Q1: 25.0%") and a 0–100% axis runs before the
bars, both in the current culture; hiding a series spreads the rest over 100%. `DxAreaChart` with two
or more `Series` names stacks them: the series are aligned by `X` (laid out evenly by the index of each
distinct X, ascending; a series with no point at an X adds 0 there, no interpolation), each band's top
edge has its own colour and dash, and a legend toggles a series (`OnLegendToggled`). `Percent="true"`
stacks each X to 100%. One series (or none) draws as before. Each band's top edge carries the tooltip
targets (`TooltipTemplate` gets the series' point at that X; the default reads its value, or its share
under `Percent`). Demo: `/charts-stacked`.
```razor
<DxStackedBarChart Categories="quarters" Points="points" Percent="true" />   @* new ChartPoint(Category: "Q1", Y: 18, Series: "Online") *@
<DxAreaChart Points="visits" Percent="true" />   @* new ChartPoint(X: day, Y: 420, Series: "Mobile") *@
```

---

## 5. Full component catalog

- **Overlays:** DxDialog, DxSheet, DxPopover, DxTooltip, DxMenu, DxContextMenu, DxCommandPalette,
  DxHotkeys (registers global shortcuts, renders nothing), DxKeyboardShortcuts (cheat-sheet
  overlay for DxHotkeys)
- **Forms:** DxForm<TModel> (source-generated from `[DxFormModel]`), DxFormSection (collapsible
  field group), DxFormGrid (multi-column layout), DxFormField (render one field by name)
- **Inputs:** DxSelect<T>, DxListbox<T>, DxComboBox<T>, DxMultiSelect<T>, DxTransferList, DxCheckbox, DxSwitch,
  DxRadioGroup<T>, DxTextBox, DxTextArea, DxPassword, DxNumeric<T>, DxRating, DxDatePicker,
  DxTimePicker, DxDateRangePicker, DxColorPicker, DxMaskedTextBox, DxRangeSlider, DxFileUpload,
  DxVirtualKeyboard
- **Buttons & display:** DxButton, DxButtonGroup, DxToolbar, DxSplitButton, DxBadge, DxKbd,
  DxChip, DxAvatar, DxCard, DxSlider
- **Nav/layout:** DxTabs, DxAccordion, DxBreadcrumbs, DxDivider, DxDrawer, DxTimeline,
  DxCarousel, DxPager, DxStepper, DxTileLayout, DxKanban, DxSortableList, DxVirtualize<T>,
  DxTreeView, DxSplitter, DxThemeProvider, DxSkipLink (WCAG 2.4.1 bypass-blocks link)
- **Grids:** DxDataGrid<TRow>, DxTreeGrid<TRow>, DxPivotGrid<TRow>; ConditionalFormat (data bars,
  colour scales, icon sets, thresholds) on the grid's columns and the pivot's measure
- **Charts:** DxGraph (dynamic Kind switch over the 18 below marked *), DxLineChart*, DxAreaChart*,
  DxBarChart*, DxPieChart*, DxHistogram*, DxSparkline*, DxRadialGauge*, DxLinearGauge*,
  DxStackedBarChart*, DxScatterChart*, DxRadarChart*, DxFunnelChart*, DxCandlestickChart*,
  DxWaterfallChart*, DxBubbleChart*, DxHeatmap*, DxTreemap*, DxSunburst*, DxBulletChart,
  DxBoxPlot, DxSankeyChart, DxNetworkGraph, DxParallelCoordinates, DxWordCloud, DxChordDiagram,
  DxComboChart
- **Linked filtering:** DxFilterScope (+ FilterState), DxFilterBar
- **Slicers:** DxSlicer (checkbox list with search, multi-select dropdown, date range, number range)
- **KPI tiles:** DxKpiCard (value, change, target progress, sparkline, drill-down)
- **Maps:** DxMap (GeoJSON choropleth + lat/lon bubbles), DxTileMap (US states tile grid, no data needed)
- **Export & print:** DxChartExport (SVG/PNG download of a wrapped chart), DxPrintRegion (prints one region; Save as PDF)
- **Drill-down:** DxDrillDown<TRow> (Year > Quarter > Month on a child chart, breadcrumb climb, writes the path to a filter scope)
- **Filters beyond one page:** DxFilterUrl (a filter scope in the URL; `Link` for drill-through), DxFilterBookmarks (named snapshots); an app-level FilterState syncs slicers across pages
- **Small multiples:** DxSmallMultiples<TRow> (one chart per facet on a shared Min/Max scale, responsive grid in reading order)
- **Chart keys and tooltips:** every chart and map but the gauges, the KPI card and the sparkline is one tab stop (arrow keys, Ctrl+H for the tooltip, Escape leaves the marks, Ctrl+Enter or Ctrl+click multi-select); `TooltipTemplate` (any component over the mark's data, a chart included), `FieldNames`, `ShowTooltips`
- **Stacked charts:** DxStackedBarChart `Percent` (100% stacked bars, percent axis), DxAreaChart with several series (stacked, `Percent` for 100%)
- **Scheduling:** DxCalendar, DxScheduler, DxGantt
- **Editors/files/AI:** DxMarkdown, DxMarkdownEditor, DxRichTextEditor, DxChat, DxFileManager,
  DxQueryBuilder (nestable AND/OR predicate tree), DxImageEditor (canvas adjust/filter/rotate)
- **Documents & reporting:** DxDocumentViewer (core; PDF/embed), DxSpreadsheetViewer (Excel
  viewer/editor, `BlazorDX.Documents`), DxWordViewer/DxWordEditor (`BlazorDX.Documents`),
  DxReportViewer (SSRS over HTMX, `BlazorDX.Integrations.Reporting`), DxPowerBiReport
  (`BlazorDX.Integrations.PowerBI`), DxHtmxDocumentViewer (static-SSR, `BlazorDX.Htmx`)
- **Feedback:** DxToastHost, DxAlert, DxSpinner, DxProgress, DxSkeleton, DxErrorBoundary
- **Editorial & long-form:** DxEditorialLayout, DxEditorialFigure, DxEditorialSpread,
  DxEditorialPullQuote, DxEditorialSidebar, DxEditorialScrollytelling, DxEditorialScrollyStage,
  DxEditorialDissipation, DxEditorialFooter, DxEditorialTableOfContents,
  DxEditorialReadingProgress, DxEditorialDropCap, DxEditorialAuthorBio, DxEditorialTagList,
  DxEditorialRelated, DxEditorialSeriesNav, DxEditorialInsetFigure, DxEditorialStatRow,
  DxEditorialFootnoteRef, DxEditorialFootnotes, DxEditorialGlossaryTerm, DxEditorialShareBar,
  DxEditorialNewsletterSignup, DxEditorialListen
- **Barcodes & QR:** DxQrCode, DxBarcode, DxEan13

---

## 6. Patterns & gotchas (write code that compiles & behaves)

- **State store = Scoped service**, injected with `@inject`. Never `Singleton` (DX1002).
- **Grid rows are flat projections.** Don't put enums/objects in `[GridColumn]`s. Expose
  `string`/`int`. Keep the rich model separate and `.ToRow()` into the grid row.
- **DxForm enum fields → dropdowns** automatically; don't build manual selects for enums.
- **Open a record from the grid** via `SelectionChanged` → `NavigationManager.NavigateTo`.
- **DxKanban** mutates the column/card lists in place and raises parameterless `OnChange`;
  reconcile state by mapping cards to ids via reference identity.
- **`<DxToastHost />`** must be present on the page for `ToastService.Show(...)` to render.
- **Derive, don't store, computed values** (e.g. a priority from impact×urgency) as `=>` props.
- **Prefer `DxMarkdown`** over `MarkupString` for any rich text (DX1001).
- Reference a record route as a clickable id; the grid/accessor reads cells with no reflection.

---

## 7. Minimal end-to-end example

```razor
@page "/people"
@rendermode InteractiveWebAssembly
@using BlazorDX.Components
@using BlazorDX.Primitives.Grid
@inject NavigationManager Nav

<DxDataGrid TRow="PersonRow" Items="rows" Accessor="accessor"
            Selectable="true" Filterable="true" ShowExport="true"
            SelectionChanged="OnSel" ViewportHeight="480" />

@code {
    private readonly PersonRowGridAccessor accessor = new();
    private IReadOnlyList<PersonRow> rows = Seed();
    private void OnSel(IReadOnlyList<PersonRow> s) { if (s.Count > 0) Nav.NavigateTo($"/person/{s[^1].Id}"); }
    private static IReadOnlyList<PersonRow> Seed() =>
        new List<PersonRow> { new() { Id = 1, Name = "Ada", City = "London", Score = 9.5 } };
}
```

For a full real-world example, see the **TicketDesk** ITIL service-desk app under
`samples/BlazorDX.Demo/BlazorDX.Demo.Client/TicketDesk` (DataGrid, Kanban, charts, source-gen
forms, an in-memory Scoped store), live at `/app`.
