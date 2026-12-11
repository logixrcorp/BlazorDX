using BlazorDX.Components;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Grid;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// Server-side grouping: when the data source implements <see cref="IGridGroupDataSource{TRow}"/>
/// and a group column is set, the grid fetches group summaries (key + count + aggregates) up
/// front, renders collapsed headers, and lazily fetches each group's rows — scoped by the group
/// key — only on expand. So grouping and subtotals scale past memory.
/// </summary>
public sealed class RemoteGroupGridTests : AsyncBunitContext
{
    public RemoteGroupGridTests()
    {
        Services.AddScoped<IGridCompute, ManagedGridCompute>();
        Services.AddScoped<IGridDomInterop, NullGridDomInterop>();
    }

    // An in-memory dataset answering both group-summary and per-group row queries like a server.
    private sealed class FakeGroupSource(IEnumerable<WidgetRow> rows) : IGridGroupDataSource<WidgetRow>
    {
        private readonly List<WidgetRow> data = rows.ToList();

        public int GroupCalls { get; private set; }
        public int RowCalls { get; private set; }
        public GridGroupRequest? LastGroupRequest { get; private set; }
        public GridDataRequest? LastRowRequest { get; private set; }
        public TaskCompletionSource? Gate { get; set; }   // when set, the next row fetch answers once it completes

        public Task<GridGroupPage> GetGroupsAsync(GridGroupRequest request, CancellationToken ct)
        {
            GroupCalls++;
            LastGroupRequest = request;
            List<GridGroupSummary> groups = Filter(data, request.Filters)
                .GroupBy(r => Text(r, request.GroupColumn), StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new GridGroupSummary(
                    g.Key,
                    g.Count(),
                    request.Aggregations
                        .Select(a => new GridGroupAggregateResult(a.Column, a.Kind, Aggregate(g, a)))
                        .ToList()))
                .ToList();
            return Task.FromResult(new GridGroupPage(groups));
        }

        public async Task<GridDataPage<WidgetRow>> GetRowsAsync(GridDataRequest request, CancellationToken ct)
        {
            RowCalls++;
            LastRowRequest = request;
            List<WidgetRow> all = Filter(data, request.Filters).ToList();
            if (request.Sort is [GridSortKey sort, ..])
            {
                all = sort.Descending ? [.. all.OrderByDescending(r => Text(r, sort.Column))] : [.. all.OrderBy(r => Text(r, sort.Column))];
            }

            List<WidgetRow> window = all.Skip(request.Skip).Take(request.Take).ToList();
            TaskCompletionSource? gate = Gate;
            Gate = null;
            if (gate is not null)
            {
                await gate.Task;   // a slow server: the answer is for the request as it was
            }

            return new GridDataPage<WidgetRow>(window, all.Count);
        }

        private static IEnumerable<WidgetRow> Filter(IEnumerable<WidgetRow> rows, IReadOnlyList<GridColumnFilter> filters)
        {
            foreach (GridColumnFilter f in filters)
            {
                rows = rows.Where(r => f.Exact
                    ? string.Equals(Text(r, f.Column), f.Text, StringComparison.OrdinalIgnoreCase)
                    : Text(r, f.Column).Contains(f.Text, StringComparison.OrdinalIgnoreCase));
            }

            return rows;
        }

        private static double Aggregate(IEnumerable<WidgetRow> group, GridAggregateRequest a)
        {
            IEnumerable<double> values = group.Select(r => (double)r.Quantity);
            return a.Kind switch
            {
                GridAggregateKind.Sum => values.Sum(),
                GridAggregateKind.Mean => values.Average(),
                GridAggregateKind.Min => values.Min(),
                GridAggregateKind.Max => values.Max(),
                _ => values.Count(),
            };
        }

        private static string Text(WidgetRow r, int col) =>
            col == 0 ? r.Name : r.Quantity.ToString();
    }

    private static IEnumerable<WidgetRow> Sample() =>
    [
        new() { Name = "Alpha", Quantity = 1 },
        new() { Name = "Alpha", Quantity = 2 },
        new() { Name = "Alpha", Quantity = 3 },
        new() { Name = "Beta", Quantity = 10 },
        new() { Name = "Beta", Quantity = 20 },
    ];

    private IRenderedComponent<DxDataGrid<WidgetRow>> Render(
        FakeGroupSource source, Dictionary<int, GridAggregateKind>? aggregations = null) =>
        Render<DxDataGrid<WidgetRow>>(parameters => parameters
            .Add(g => g.Accessor, new WidgetRowGridAccessor())
            .Add(g => g.GroupByColumn, 0)
            .Add(g => g.Aggregations, aggregations)
            .Add(g => g.Filterable, true)
            .Add(g => g.KeyboardNavigation, true)
            .Add(g => g.DataSource, source));

    private static WidgetRow W(string name, int quantity) => new() { Name = name, Quantity = quantity };

    private static string[] Shown(IRenderedComponent<DxDataGrid<WidgetRow>> grid) =>
        [.. grid.FindAll(".dx-grid-row").Select(row => string.Join("/", row.QuerySelectorAll(".dx-grid-cell").Select(cell => cell.TextContent)))];

    [Fact]
    public void Fetches_group_summaries_and_renders_collapsed_headers()
    {
        FakeGroupSource source = new(Sample());
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render(source);

        grid.WaitForAssertion(() =>
        {
            Assert.Equal(1, source.GroupCalls);   // one GROUP BY round-trip
            Assert.Equal(0, source.RowCalls);      // collapsed: no row fetches yet
            Assert.Equal(2, grid.FindAll(".dx-grid-group").Count);
            Assert.Contains("Alpha", grid.Markup);
            Assert.Contains("(3)", grid.Markup);   // server-reported count
            Assert.Contains("(2)", grid.Markup);
            Assert.Empty(grid.FindAll(".dx-grid-row"));   // no data rows while collapsed
            Assert.Equal("5", grid.Find("[role=grid]").GetAttribute("aria-rowcount"));   // sum of counts
        });
    }

    [Fact]
    public void Expanding_a_group_lazily_loads_its_rows_scoped_by_key()
    {
        FakeGroupSource source = new(Sample());
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render(source);

        grid.WaitForState(() => grid.FindAll(".dx-grid-group").Count == 2);
        grid.FindAll(".dx-grid-group")[0].Click();   // expand Alpha

        grid.WaitForAssertion(() =>
        {
            Assert.Equal(1, source.RowCalls);
            // The grid pinned the request to the group: an exact filter on the grouped column = key.
            Assert.Contains(source.LastRowRequest!.Filters, f => f.Column == 0 && f.Text == "Alpha" && f.Exact);
            Assert.Equal(3, grid.FindAll(".dx-grid-row").Count);   // Alpha's three rows
        });
    }

    [Fact]
    public void Collapsing_then_reexpanding_does_not_refetch()
    {
        FakeGroupSource source = new(Sample());
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render(source);
        grid.WaitForState(() => grid.FindAll(".dx-grid-group").Count == 2);

        grid.FindAll(".dx-grid-group")[0].Click();   // expand → fetch
        grid.WaitForState(() => grid.FindAll(".dx-grid-row").Count == 3);
        Assert.Equal(1, source.RowCalls);

        grid.FindAll(".dx-grid-group")[0].Click();   // collapse → rows gone
        grid.WaitForState(() => grid.FindAll(".dx-grid-row").Count == 0);

        grid.FindAll(".dx-grid-group")[0].Click();   // re-expand → served from cache
        grid.WaitForState(() => grid.FindAll(".dx-grid-row").Count == 3);
        Assert.Equal(1, source.RowCalls);             // still one fetch
    }

    [Fact]
    public void Server_aggregates_render_in_the_group_header()
    {
        FakeGroupSource source = new(Sample());
        IRenderedComponent<DxDataGrid<WidgetRow>> grid =
            Render(source, new Dictionary<int, GridAggregateKind> { [1] = GridAggregateKind.Sum });

        grid.WaitForAssertion(() =>
        {
            // The grid asked the server to compute the subtotal.
            Assert.Contains(source.LastGroupRequest!.Aggregations,
                a => a.Column == 1 && a.Kind == GridAggregateKind.Sum);
            // And the server-computed sums render in the headers (Alpha 1+2+3=6, Beta 10+20=30).
            Assert.Contains("Σ 6", grid.Markup);
            Assert.Contains("Σ 30", grid.Markup);
        });
    }

    [Fact]
    public void Sorting_resummarizes_the_groups_server_side()
    {
        FakeGroupSource source = new(Sample());
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render(source);
        grid.WaitForState(() => source.GroupCalls == 1);

        grid.FindAll(".dx-grid-th-label")[1].Click();   // sort by Quantity

        // A sort change re-summarizes the groups server-side (the new order can change rows
        // per group / aggregates), rather than re-sorting an in-memory cache.
        grid.WaitForAssertion(() => Assert.Equal(2, source.GroupCalls));
    }

    // GR-01: a group's rows are asked for by an exact match on its key, so a key inside another key
    // ("Alpha" in "Alphabet", the blank key in every name) gets only its own rows.
    [Fact]
    public void A_group_whose_key_is_inside_another_shows_only_its_own_rows()
    {
        FakeGroupSource source = new([W("Alphabet", 2), W("Alpha", 1), W("Beta", 3), W(string.Empty, 4)]);
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render(source);
        grid.WaitForState(() => grid.FindAll(".dx-grid-group").Count == 4);

        grid.FindAll(".dx-grid-group")[1].Click();   // Name: Alpha (1)
        grid.WaitForAssertion(() => Assert.Equal(["Alpha/1"], Shown(grid)));
        grid.FindAll(".dx-grid-group")[1].Click();   // collapse
        grid.FindAll(".dx-grid-group")[0].Click();   // the blank group (1)
        grid.WaitForAssertion(() => Assert.Equal(["/4"], Shown(grid)));
    }

    // GR-08: a sort or a filter re-summarizes the groups and fetches the rows of the groups still open.
    [Fact]
    public void Sorting_or_filtering_refetches_the_rows_of_the_open_groups()
    {
        FakeGroupSource source = new([W("Alpha", 1), W("Beta", 20), W("Beta", 10), W("Beta", 3)]);
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render(source);
        grid.WaitForState(() => grid.FindAll(".dx-grid-group").Count == 2);
        grid.FindAll(".dx-grid-group")[1].Click();   // open Beta
        grid.WaitForAssertion(() => Assert.Equal(["Beta/20", "Beta/10", "Beta/3"], Shown(grid)));

        grid.FindAll(".dx-grid-th-label")[1].Click();   // sort by Quantity's text, then descending
        grid.FindAll(".dx-grid-th-label")[1].Click();
        grid.WaitForAssertion(() => Assert.Equal(["Beta/3", "Beta/20", "Beta/10"], Shown(grid)));
        Assert.Equal("true", grid.FindAll(".dx-grid-group-cell")[1].GetAttribute("aria-expanded"));

        grid.FindAll(".dx-grid-filter-input")[1].Input("0");
        grid.WaitForAssertion(() => Assert.Equal(["Beta/20", "Beta/10"], Shown(grid)));
        Assert.Equal("(2)", grid.Find(".dx-grid-group-count").TextContent);
    }

    // GR-08: rows a slow fetch brings back after a sort overtook it are dropped, not shown in the old order.
    [Fact]
    public void A_row_fetch_that_a_sort_overtook_is_dropped()
    {
        FakeGroupSource source = new([W("Alpha", 1), W("Beta", 20), W("Beta", 10)]);
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render(source);
        grid.WaitForState(() => grid.FindAll(".dx-grid-group").Count == 2);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        source.Gate = gate;

        grid.FindAll(".dx-grid-group")[1].Click();      // open Beta; its unsorted fetch is slow
        grid.FindAll(".dx-grid-th-label")[1].Click();   // sort by Quantity's text while it is out
        grid.WaitForState(() => source.GroupCalls == 2);
        gate.SetResult();

        grid.WaitForAssertion(() => Assert.Equal(["Beta/10", "Beta/20"], Shown(grid)));
    }

    // GR-06: the keyboard reaches a server group: Right on its header opens it, and the arrows move into its rows.
    [Fact]
    public void The_keyboard_opens_a_server_group_and_moves_through_its_rows()
    {
        FakeGroupSource source = new(Sample());
        IRenderedComponent<DxDataGrid<WidgetRow>> grid = Render(source);
        grid.WaitForState(() => grid.FindAll(".dx-grid-group").Count == 2);
        void Press(string key) =>
            grid.Find("[role=grid]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = key });

        // Every group starts closed, so its header is the active cell.
        Assert.Equal(grid.FindAll(".dx-grid-group-cell")[0].Id, grid.Find("[role=grid]").GetAttribute("aria-activedescendant"));
        Press("ArrowDown");
        Press("ArrowRight");   // opens Beta
        grid.WaitForAssertion(() => Assert.Equal(["Beta/10", "Beta/20"], Shown(grid)));
        Assert.Equal("true", grid.FindAll(".dx-grid-group-cell")[1].GetAttribute("aria-expanded"));

        Press("ArrowDown");
        Assert.Equal("Beta", grid.Find(".dx-grid-cell-active").TextContent);
        Assert.Equal(grid.Find(".dx-grid-cell-active").Id, grid.Find("[role=grid]").GetAttribute("aria-activedescendant"));
        Press("ArrowUp");
        Press("ArrowLeft");   // closes it again
        grid.WaitForAssertion(() => Assert.Empty(Shown(grid)));
    }
}
