using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace BlazorDX.Primitives.Grid;

/// <summary>
/// Keyboard cell navigation for <see cref="DataGridPrimitive{TRow}"/> (the ARIA
/// "grid" pattern). Kept in its own partial so the core grid file stays under the
/// 1000-line cap — this is the navigation concern, not the data concern.
///
/// The active cell is addressed by a slot position (into the full, virtualized
/// slot list, whichever mode fills it: Items, a remote window or server groups) plus a
/// display-column position. A group header is a slot too, so the arrows reach it and
/// Right/Left open and close it. Focus stays on the grid body and
/// the active cell is pointed to with <c>aria-activedescendant</c>, so navigation
/// works regardless of which rows are currently realized in the DOM. When the
/// active cell crosses the rendered window the grid scrolls it back into view.
/// </summary>
/// <typeparam name="TRow">The row type, bound through a generated accessor.</typeparam>
public partial class DataGridPrimitive<TRow>
{
    private int activeSlot = -1;
    private int activeColumn = -1;
    private bool suppressKeysRegistered;

    /// <summary>
    /// When true, the grid supports arrow-key cell navigation: arrows move the
    /// active cell, Home/End jump to the row edges, Ctrl+Home/End to the grid
    /// corners, and PageUp/PageDown move by a viewport. Up and Down also stop on
    /// group headers, where Right opens a closed group and Left closes an open one.
    /// </summary>
    [Parameter] public bool KeyboardNavigation { get; set; }

    /// <summary>The element id of the active cell, for <c>aria-activedescendant</c>.</summary>
    protected string ActiveCellId => $"{ContainerId}-active";

    /// <summary>The original data-row index of the active cell, or -1 when none.</summary>
    protected int ActiveRow => HasActiveSlot && !SlotAt(activeSlot).IsGroupHeader ? SlotAt(activeSlot).RowIndex : -1;

    /// <summary>The group index of the active group header, or -1 when the active cell is not one.</summary>
    protected int ActiveGroup => HasActiveSlot && SlotAt(activeSlot).IsGroupHeader ? SlotAt(activeSlot).GroupIndex : -1;

    /// <summary>The display-column position of the active cell, or -1 when none.</summary>
    protected int ActiveColumn => activeColumn;

    /// <summary>Whether keyboard navigation is on and an active cell (or group header) currently exists.</summary>
    protected bool HasActiveCell => KeyboardNavigation && HasActiveSlot && activeColumn >= 0;

    /// <summary>Whether the cell at (row, display column) is the active cell.</summary>
    protected bool IsActiveCell(int rowIndex, int displayColumn) =>
        KeyboardNavigation && rowIndex == ActiveRow && displayColumn == activeColumn;

    /// <summary>Whether the header of group <paramref name="groupIndex"/> is the active cell.</summary>
    protected bool IsActiveGroup(int groupIndex) => KeyboardNavigation && groupIndex == ActiveGroup;

    private bool HasActiveSlot => activeSlot >= 0 && activeSlot < SlotCount;

    // The slot at a position of the list the grid renders: Items' slots, a remote window's rows
    // (one per absolute index) or the server groups' headers and loaded rows.
    private GridRowSlot SlotAt(int position) =>
        RemoteGrouped ? remoteGroupSlots[position] : RemoteMode ? new GridRowSlot(false, -1, position) : slots[position];

    /// <summary>
    /// Re-anchors the active cell onto a real, visible data cell after the data or
    /// columns reshape (sort/filter/group/hide). Called at the end of OnParametersSet.
    /// </summary>
    private void ClampActiveCell()
    {
        if (!KeyboardNavigation)
        {
            activeSlot = -1;
            activeColumn = -1;
            return;
        }

        if (activeColumn < 0 || activeColumn >= Columns.Count || IsColumnHidden(ColumnOrder[activeColumn]))
        {
            activeColumn = FirstVisibleColumnPosition();
        }

        if (!HasActiveSlot)
        {
            activeSlot = FirstDataSlot();
        }
    }

    /// <summary>Moves the active cell in response to a navigation key.</summary>
    protected async Task OnCellNavigationAsync(KeyboardEventArgs args)
    {
        // Editing owns its own keys; navigation only runs when enabled and idle.
        if (!KeyboardNavigation || EditingRow >= 0)
        {
            return;
        }

        // On a group header, Right opens a closed group and Left closes an open one.
        if (ActiveGroup >= 0 && ((args.Key == "ArrowRight" && !GroupExpanded(ActiveGroup))
            || (args.Key == "ArrowLeft" && GroupExpanded(ActiveGroup))))
        {
            await ToggleGroup(ActiveGroup);
            return;
        }

        int page = Math.Max(1, (ViewportHeight / RowHeight) - 1);

        switch (args.Key)
        {
            case "ArrowDown": MoveActiveRow(1); break;
            case "ArrowUp": MoveActiveRow(-1); break;
            case "ArrowRight": activeColumn = NextVisibleColumnPosition(activeColumn, 1); break;
            case "ArrowLeft": activeColumn = NextVisibleColumnPosition(activeColumn, -1); break;
            case "PageDown": MoveActiveRow(page); break;
            case "PageUp": MoveActiveRow(-page); break;
            case "Home":
                activeColumn = FirstVisibleColumnPosition();
                if (args.CtrlKey)
                {
                    activeSlot = FirstDataSlot();
                }

                break;
            case "End":
                activeColumn = LastVisibleColumnPosition();
                if (args.CtrlKey)
                {
                    activeSlot = LastDataSlot();
                }

                break;
            default:
                return;   // not a navigation key
        }

        StateHasChanged();
        await EnsureActiveVisibleAsync();
    }

    /// <summary>Makes a cell the active cell (e.g. on click), if keyboard nav is on.</summary>
    protected void SetActiveCell(int rowIndex, int displayColumn)
    {
        if (!KeyboardNavigation)
        {
            return;
        }

        int slot = SlotOfRow(rowIndex);
        if (slot >= 0)
        {
            activeSlot = slot;
            activeColumn = displayColumn;
            StateHasChanged();
        }
    }

    // Every slot, group headers too, is a stop; at the top or bottom stay on the last reachable one.
    private void MoveActiveRow(int delta) =>
        activeSlot = SlotCount == 0 ? -1 : Math.Clamp(activeSlot + delta, 0, SlotCount - 1);

    // The first data slot, or the first group header when every group is closed (-1 when empty).
    private int FirstDataSlot()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (!SlotAt(i).IsGroupHeader)
            {
                return i;
            }
        }

        return SlotCount > 0 ? 0 : -1;
    }

    // The last data slot, or the last group header when no group is open (-1 when empty).
    private int LastDataSlot()
    {
        for (int i = SlotCount - 1; i >= 0; i--)
        {
            if (!SlotAt(i).IsGroupHeader)
            {
                return i;
            }
        }

        return SlotCount - 1;
    }

    private int SlotOfRow(int rowIndex)
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (!SlotAt(i).IsGroupHeader && SlotAt(i).RowIndex == rowIndex)
            {
                return i;
            }
        }

        return -1;
    }

    private int FirstVisibleColumnPosition()
    {
        for (int display = 0; display < Columns.Count; display++)
        {
            if (!IsColumnHidden(ColumnOrder[display]))
            {
                return display;
            }
        }

        return -1;
    }

    private int LastVisibleColumnPosition()
    {
        for (int display = Columns.Count - 1; display >= 0; display--)
        {
            if (!IsColumnHidden(ColumnOrder[display]))
            {
                return display;
            }
        }

        return -1;
    }

    private int NextVisibleColumnPosition(int from, int dir)
    {
        for (int display = from + dir; display >= 0 && display < Columns.Count; display += dir)
        {
            if (!IsColumnHidden(ColumnOrder[display]))
            {
                return display;
            }
        }

        return from;   // clamp at the row edge rather than wrapping
    }

    // Scrolls the container so the active slot sits inside the viewport. The
    // current scroll position is approximated from the windowing state, so no
    // extra interop round-trip is needed. Off-browser (Interactive Server) the Null
    // bridge skips the scroll and logs that it did.
    private async Task EnsureActiveVisibleAsync()
    {
        if (activeSlot < 0)
        {
            return;
        }

        int rowsInView = Math.Max(1, ViewportHeight / RowHeight);
        int topRow = firstVisibleIndex + Overscan;   // first roughly-fully-visible row
        int bottomRow = topRow + rowsInView - 1;

        double? target = null;
        if (activeSlot < topRow)
        {
            target = (double)activeSlot * RowHeight;
        }
        else if (activeSlot > bottomRow)
        {
            target = (double)(activeSlot - rowsInView + 1) * RowHeight;
        }

        if (target is double top)
        {
            await Dom.ScrollToAsync(ContainerId, Math.Max(0, top));
        }
    }

    // Registers the JS keydown guard that suppresses native arrow/page scrolling
    // (so cell navigation stays in control) without blocking text inputs. Off-browser the Null bridge logs the skip.
    private async Task EnsureArrowSuppressionAsync()
    {
        if (suppressKeysRegistered || !KeyboardNavigation)
        {
            return;
        }

        suppressKeysRegistered = true;
        await Dom.SuppressArrowKeysAsync(ContainerId);
    }
}
