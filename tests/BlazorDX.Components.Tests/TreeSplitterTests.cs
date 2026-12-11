using BlazorDX.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>TreeView (expand/collapse/select) and Splitter (resizable panes).</summary>
public sealed class TreeSplitterTests : AsyncBunitContext
{
    private static List<TreeNode> SampleTree() =>
    [
        new("src", new List<TreeNode> { new("App.cs"), new("Program.cs") }),
        new("docs", new List<TreeNode> { new("README.md") }),
    ];

    [Fact]
    public void TreeView_collapsed_shows_only_roots_then_expands_on_twisty_click()
    {
        IRenderedComponent<DxTreeView> tree = Render<DxTreeView>(p => p
            .Add(t => t.Items, SampleTree()));

        Assert.Equal(2, tree.FindAll("[role=treeitem]").Count);   // src, docs
        Assert.Equal("tree", tree.Find("[role=tree]").GetAttribute("role"));

        tree.FindAll(".dx-tree-twisty")[0].Click();   // expand "src"
        Assert.Equal(4, tree.FindAll("[role=treeitem]").Count);   // src, App.cs, Program.cs, docs
    }

    [Fact]
    public void TreeView_initially_expanded_shows_every_node()
    {
        IRenderedComponent<DxTreeView> tree = Render<DxTreeView>(p => p
            .Add(t => t.Items, SampleTree())
            .Add(t => t.InitiallyExpanded, true));

        Assert.Equal(5, tree.FindAll("[role=treeitem]").Count);
    }

    [Fact]
    public void TreeView_clicking_a_row_selects_it()
    {
        TreeNode? selected = null;
        IRenderedComponent<DxTreeView> tree = Render<DxTreeView>(p => p
            .Add(t => t.Items, SampleTree())
            .Add(t => t.SelectedChanged, EventCallback.Factory.Create<TreeNode>(this, n => selected = n)));

        tree.FindAll(".dx-tree-row")[0].Click();   // "src"

        Assert.Equal("src", selected?.Text);

        // Selected is a controlled parameter (consumers use @bind-Selected); push the
        // bound value back, as the framework would, and the row shows as selected.
        tree.Render(p => p.Add(t => t.Selected, selected));
        Assert.Single(tree.FindAll(".dx-tree-selected"));
    }

    // Children that throw once read 1,000 times, so a walk that goes round a cycle fails the test
    // instead of overflowing the stack, which kills the test host (and a server).
    private sealed class BoundedChildren : IReadOnlyList<TreeNode>
    {
        private readonly List<TreeNode> items = [];
        private int reads;

        public TreeNode this[int index] => Read()[index];

        public int Count => Read().Count;

        public void Add(TreeNode node) => items.Add(node);

        public IEnumerator<TreeNode> GetEnumerator() => Read().GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        private List<TreeNode> Read() =>
            ++reads < 1_000 ? items : throw new InvalidOperationException("The walk went round the cycle.");
    }

    private static List<TreeNode> CyclicTree()   // A -> B -> A
    {
        BoundedChildren childrenOfA = new();
        TreeNode a = new("A", childrenOfA);
        childrenOfA.Add(new TreeNode("B", [a]));
        return [a];
    }

    [Fact]
    public void TreeView_with_cyclic_data_expanded_on_load_leaves_out_a_node_under_itself()
    {
        IRenderedComponent<DxTreeView> tree = Render<DxTreeView>(p => p
            .Add(t => t.Items, CyclicTree())
            .Add(t => t.InitiallyExpanded, true));

        Assert.Equal(["A", "B"], tree.FindAll(".dx-tree-label").Select(l => l.TextContent));
    }

    [Fact]
    public void TreeView_expanding_into_cyclic_data_leaves_out_a_node_under_itself()
    {
        IRenderedComponent<DxTreeView> tree = Render<DxTreeView>(p => p.Add(t => t.Items, CyclicTree()));

        tree.FindAll(".dx-tree-twisty")[0].Click();   // A: A, B
        tree.FindAll(".dx-tree-twisty")[1].Click();   // B opens; its child A is B's ancestor
        tree.Find("[role=tree]").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // the keys walk the rows too

        Assert.Equal(["A", "B"], tree.FindAll(".dx-tree-label").Select(l => l.TextContent));
        Assert.Equal("true", tree.FindAll("[role=treeitem]")[1].GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Splitter_sizes_the_first_pane_and_exposes_a_separator()
    {
        IRenderedComponent<DxSplitter> splitter = Render<DxSplitter>(p => p
            .Add(s => s.InitialSize, 200.0)
            .Add(s => s.First, "left")
            .Add(s => s.Second, "right"));

        Assert.Contains("200px", splitter.Find(".dx-splitter-pane").GetAttribute("style")!);
        var divider = splitter.Find(".dx-splitter-divider");
        Assert.Equal("separator", divider.GetAttribute("role"));
        Assert.Equal("vertical", divider.GetAttribute("aria-orientation"));   // horizontal layout → vertical divider
    }

    [Fact]
    public void Splitter_arrow_keys_resize_and_drag_shows_the_overlay()
    {
        IRenderedComponent<DxSplitter> splitter = Render<DxSplitter>(p => p
            .Add(s => s.InitialSize, 200.0)
            .Add(s => s.Step, 16.0)
            .Add(s => s.First, "left")
            .Add(s => s.Second, "right"));

        splitter.Find(".dx-splitter-divider").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        Assert.Contains("216px", splitter.Find(".dx-splitter-pane").GetAttribute("style")!);

        Assert.Empty(splitter.FindAll(".dx-splitter-resize-overlay"));
        splitter.Find(".dx-splitter-divider").PointerDown(new PointerEventArgs());
        Assert.Single(splitter.FindAll(".dx-splitter-resize-overlay"));
    }
}
