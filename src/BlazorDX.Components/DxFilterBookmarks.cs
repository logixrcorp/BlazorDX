using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>A named snapshot of a <see cref="FilterState"/>: its <see cref="FilterState.ToQuery"/> text.</summary>
public sealed record FilterBookmark(string Name, string Query);

/// <summary>
/// Bookmarks for the enclosing <see cref="DxFilterScope"/>: a name box and Save bookmark keep the
/// current filters under that name (the same name replaces it), each bookmark's button restores
/// them, and its × deletes it. A status line says what happened. A fieldset with the legend
/// "Bookmarks"; native buttons and a text input only. Renders nothing outside a scope. Styling:
/// dx-slicer.css (it is laid out as a slicer panel) with dx-input.css and dx-display.css's buttons.
/// </summary>
public sealed class DxFilterBookmarks : ComponentBase
{
    private string name = string.Empty;
    private string status = string.Empty;
    private ElementReference nameInput;

    [CascadingParameter] private FilterState? State { get; set; }

    /// <summary>
    /// The bookmarks, in the order saved. By default this component's own list, gone with it; pass
    /// a list the app keeps (in a scoped service it lasts the session) or one it persists from
    /// <see cref="BookmarksChanged"/>.
    /// </summary>
    [Parameter] public IList<FilterBookmark> Bookmarks { get; set; } = new List<FilterBookmark>();

    /// <summary>Raised with <see cref="Bookmarks"/> after a save or a delete.</summary>
    [Parameter] public EventCallback<IList<FilterBookmark>> BookmarksChanged { get; set; }

    [Parameter] public string? Class { get; set; }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxFilterBookmarks>? s;

    private DxStrings<DxFilterBookmarks> S => s ??= new(Services);

    private async Task SaveAsync()
    {
        string label = name.Trim() is { Length: > 0 } typed
            ? typed
            : Enumerable.Range(Bookmarks.Count + 1, Bookmarks.Count + 1).Select(n => S["Untitled", "Bookmark {0}", n]).First(n => Bookmarks.All(b => b.Name != n));
        FilterBookmark bookmark = new(label, State!.ToQuery());
        if (Bookmarks.FirstOrDefault(b => b.Name == label) is { } old)
        {
            Bookmarks[Bookmarks.IndexOf(old)] = bookmark;
        }
        else
        {
            Bookmarks.Add(bookmark);
        }

        name = string.Empty;
        status = S["Saved", "Saved bookmark {0}", label];
        await BookmarksChanged.InvokeAsync(Bookmarks);
    }

    private void Restore(FilterBookmark bookmark)
    {
        State!.LoadQuery(bookmark.Query);
        status = S["Applied", "Applied bookmark {0}", bookmark.Name];
    }

    // Its button goes with it, so focus moves to the name box rather than to the page.
    private async Task DeleteAsync(FilterBookmark bookmark)
    {
        Bookmarks.Remove(bookmark);
        status = S["Deleted", "Deleted bookmark {0}", bookmark.Name];
        await nameInput.FocusAsync();
        await BookmarksChanged.InvokeAsync(Bookmarks);
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (State is null)
        {
            return;
        }

        builder.OpenElement(0, "fieldset");
        builder.AddAttribute(1, "class", $"dx-slicer dx-filterbookmarks {Class}".TrimEnd());

        builder.OpenElement(2, "legend");
        builder.AddAttribute(3, "class", "dx-slicer-label");
        builder.AddContent(4, S["Legend", "Bookmarks"]);
        builder.CloseElement();

        builder.OpenElement(5, "label");
        builder.AddAttribute(6, "class", "dx-slicer-bound");
        builder.AddContent(7, S["Name", "Bookmark name"]);
        builder.OpenElement(8, "input");
        builder.AddAttribute(9, "type", "text");
        builder.AddAttribute(10, "class", "dx-input");
        builder.AddAttribute(11, "maxlength", "64");
        builder.AddAttribute(12, "value", name);
        builder.AddAttribute(13, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, e => name = e.Value?.ToString() ?? string.Empty));
        builder.SetUpdatesAttributeName("value");
        builder.AddElementReferenceCapture(14, element => nameInput = element);
        builder.CloseElement();
        builder.CloseElement();

        builder.OpenElement(15, "div");
        builder.AddAttribute(16, "class", "dx-slicer-bar");
        builder.OpenElement(17, "button");
        builder.AddAttribute(18, "type", "button");
        builder.AddAttribute(19, "class", "dx-btn dx-btn-secondary dx-filterbookmarks-save");
        builder.AddAttribute(20, "onclick", EventCallback.Factory.Create(this, SaveAsync));
        builder.AddContent(21, S["Save", "Save bookmark"]);
        builder.CloseElement();
        builder.CloseElement();

        if (Bookmarks.Count == 0)
        {
            builder.OpenElement(22, "p");
            builder.AddAttribute(23, "class", "dx-slicer-empty");
            builder.AddContent(24, S["None", "No bookmarks yet"]);
            builder.CloseElement();
        }
        else
        {
            builder.OpenElement(25, "ul");
            builder.AddAttribute(26, "class", "dx-slicer-items");
            foreach (FilterBookmark bookmark in Bookmarks)
            {
                builder.OpenElement(27, "li");
                builder.AddAttribute(28, "class", "dx-slicer-bar");

                builder.OpenElement(29, "button");
                builder.AddAttribute(30, "type", "button");
                builder.AddAttribute(31, "class", "dx-btn dx-btn-secondary dx-filterbookmarks-apply");
                builder.AddAttribute(32, "onclick", EventCallback.Factory.Create(this, () => Restore(bookmark)));
                builder.AddContent(33, bookmark.Name);
                builder.CloseElement();

                builder.OpenElement(34, "button");
                builder.AddAttribute(35, "type", "button");
                builder.AddAttribute(36, "class", "dx-btn dx-btn-ghost dx-filterbookmarks-delete");
                builder.AddAttribute(37, "aria-label", S["Delete", "Delete bookmark {0}", bookmark.Name]);
                builder.AddAttribute(38, "onclick", EventCallback.Factory.Create(this, () => DeleteAsync(bookmark)));
                builder.AddContent(39, "×");
                builder.CloseElement();

                builder.CloseElement();
            }

            builder.CloseElement();
        }

        // Always in the document, so the first message is announced.
        builder.OpenElement(40, "p");
        builder.AddAttribute(41, "class", "dx-slicer-empty");
        builder.AddAttribute(42, "role", "status");
        builder.AddContent(43, status);
        builder.CloseElement();

        builder.CloseElement();
    }
}
