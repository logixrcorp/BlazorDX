using AngleSharp.Dom;
using BlazorDX.Components;
using BlazorDX.Interop;
using BlazorDX.Primitives.Scheduling;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>Week layout, event positioning, and navigation for the scheduler.</summary>
public sealed class DxSchedulerTests : AsyncBunitContext
{
    private static readonly DateOnly Week = new(2026, 6, 15);

    public DxSchedulerTests()
    {
        // DxScheduler injects the drag bridge; off-browser it is the no-op implementation.
        Services.AddScoped<ISchedulerInterop, NullSchedulerInterop>();
    }

    private static SchedulerEvent At(int dayOffset, double startHour, double endHour, string title = "E") =>
        new(title,
            Week.AddDays(dayOffset).ToDateTime(TimeOnly.MinValue).AddHours(startHour),
            Week.AddDays(dayOffset).ToDateTime(TimeOnly.MinValue).AddHours(endHour));

    private IRenderedComponent<DxScheduler> Render(params SchedulerEvent[] events) =>
        Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.Events, events)
            .Add(s => s.StartHour, 8)
            .Add(s => s.EndHour, 18)
            .Add(s => s.HourHeight, 44));

    [Fact]
    public void Renders_day_headers_and_hour_axis()
    {
        IRenderedComponent<DxScheduler> sched = Render();

        Assert.Equal(7, sched.FindAll(".dx-sched-dayhead").Count);   // default 7-day week
        Assert.Equal(10, sched.FindAll(".dx-sched-hour").Count);     // 8..17
    }

    [Fact]
    public void Event_is_positioned_by_start_time_and_duration()
    {
        IRenderedComponent<DxScheduler> sched = Render(At(0, 9, 9.5));

        var ev = sched.Find(".dx-sched-event");
        string style = ev.GetAttribute("style")!;
        Assert.Contains("top:44px", style);     // (9 - 8) * 44
        Assert.Contains("height:22px", style);   // 0.5 * 44
    }

    [Fact]
    public void Overlapping_events_share_their_day_column_in_lanes()
    {
        // GR-04: every block filled its column, so the later of two overlapping events hid the earlier one.
        IRenderedComponent<DxScheduler> sched = Render(
            At(0, 9, 11, "One"),
            At(0, 10, 12, "Two"),
            At(0, 11, 12, "Three"),    // starts as One ends, so it takes One's lane
            At(0, 14, 15, "Alone"),
            At(1, 9, 10, "Same start A"),
            At(1, 9, 10, "Same start B"));

        string Style(string title) => sched.FindAll(".dx-sched-event")
            .Single(b => b.QuerySelector(".dx-sched-event-title")!.TextContent == title).GetAttribute("style")!;
        Assert.Contains("--dx-lane:0;--dx-lanes:2;", Style("One"));
        Assert.Contains("--dx-lane:1;--dx-lanes:2;", Style("Two"));
        Assert.Contains("--dx-lane:0;--dx-lanes:2;", Style("Three"));
        Assert.DoesNotContain("--dx-lane", Style("Alone"));
        Assert.Contains("--dx-lane:0;--dx-lanes:2;", Style("Same start A"));
        Assert.Contains("--dx-lane:1;--dx-lanes:2;", Style("Same start B"));
    }

    [Fact]
    public void Event_lands_in_the_correct_day_column()
    {
        IRenderedComponent<DxScheduler> sched = Render(At(2, 14, 15, "Wed event"));

        var cols = sched.FindAll(".dx-sched-col");
        Assert.Empty(cols[0].QuerySelectorAll(".dx-sched-event"));
        Assert.Single(cols[2].QuerySelectorAll(".dx-sched-event"));
        Assert.Contains("Wed event", cols[2].QuerySelectorAll(".dx-sched-event")[0].TextContent);
    }

    [Fact]
    public void Events_outside_the_visible_hours_are_dropped()
    {
        IRenderedComponent<DxScheduler> sched = Render(At(0, 5, 6));   // 5am, before StartHour 8

        Assert.Empty(sched.FindAll(".dx-sched-event"));
    }

    [Fact]
    public void Next_week_advances_the_week_start()
    {
        DateOnly changed = default;
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.WeekStartChanged, d => changed = d));

        sched.Find("[aria-label='Next week']").Click();

        Assert.Equal(Week.AddDays(7), changed);
    }

    [Fact]
    public void Clicking_an_event_raises_selection()
    {
        SchedulerEvent? selected = null;
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.StartHour, 8)
            .Add(s => s.EndHour, 18)
            .Add(s => s.Events, new[] { At(1, 10, 11, "Pick me") })
            .Add(s => s.OnEventSelected, e => selected = e));

        sched.Find(".dx-sched-event").Click();

        Assert.NotNull(selected);
        Assert.Equal("Pick me", selected!.Value.Title);
    }

    // ---- View switch ----

    [Fact]
    public void Renders_three_view_switch_tabs()
    {
        IRenderedComponent<DxScheduler> sched = Render();

        var tabs = sched.FindAll("[role='tab']");
        Assert.Equal(3, tabs.Count);
        Assert.Equal("Week", tabs[0].TextContent);
        Assert.Equal("Month", tabs[1].TextContent);
        Assert.Equal("Day", tabs[2].TextContent);
        Assert.Equal("true", tabs[0].GetAttribute("aria-selected"));   // Week default
    }

    [Fact]
    public void Clicking_month_tab_switches_to_month_view()
    {
        SchedulerView changed = SchedulerView.Week;
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.ViewChanged, v => changed = v));

        sched.Find("[role='tab']:nth-child(2)").Click();   // Month

        Assert.Equal(SchedulerView.Month, changed);
        Assert.NotEmpty(sched.FindAll(".dx-sched-month-cell"));
    }

    [Fact]
    public void Live_region_announces_the_active_view()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Month));

        var live = sched.Find(".dx-sched-sr");
        Assert.Equal("polite", live.GetAttribute("aria-live"));
        Assert.Contains("Month", live.TextContent);
    }

    // ---- Day view ----

    [Fact]
    public void Day_view_renders_a_single_day_column()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Day)
            .Add(s => s.StartHour, 8)
            .Add(s => s.EndHour, 18));

        Assert.Single(sched.FindAll(".dx-sched-dayhead"));
        Assert.Single(sched.FindAll(".dx-sched-col"));
        Assert.Equal(10, sched.FindAll(".dx-sched-hour").Count);
    }

    [Fact]
    public void Day_view_shows_only_that_days_events()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Day)
            .Add(s => s.StartHour, 8)
            .Add(s => s.EndHour, 18)
            .Add(s => s.Events, new[] { At(0, 9, 10, "Today event"), At(1, 9, 10, "Tomorrow event") }));

        var events = sched.FindAll(".dx-sched-event");
        Assert.Single(events);
        Assert.Contains("Today event", events[0].GetAttribute("aria-label"));
    }

    // ---- Month view ----

    [Fact]
    public void Month_view_renders_a_full_grid_of_cells()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)   // June 2026
            .Add(s => s.View, SchedulerView.Month));

        int cells = sched.FindAll(".dx-sched-month-cell").Count;
        Assert.True(cells % 7 == 0, "month grid is a whole number of weeks");
        Assert.InRange(cells, 28, 42);
        Assert.Equal(7, sched.FindAll(".dx-sched-month-head .dx-sched-dayhead").Count);
    }

    [Fact]
    public void Month_event_button_has_accessible_name_with_date_time_and_title()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Month)
            .Add(s => s.Events, new[] { At(0, 9, 10, "Sprint plan") }));

        var ev = sched.Find(".dx-sched-month-event");
        Assert.Equal("button", ev.TagName.ToLowerInvariant());
        string label = ev.GetAttribute("aria-label")!;
        Assert.Contains("Sprint plan", label);
        Assert.Contains("9:00", label);
        Assert.Contains("2026", label);   // date present
    }

    [Fact]
    public void Event_accessible_name_includes_category_text_not_colour_alone()
    {
        SchedulerEvent ev = new("Review",
            Week.ToDateTime(TimeOnly.MinValue).AddHours(9),
            Week.ToDateTime(TimeOnly.MinValue).AddHours(10),
            "#16a34a",
            "Confirmed");

        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.StartHour, 8)
            .Add(s => s.EndHour, 18)
            .Add(s => s.Events, new[] { ev }));

        var button = sched.Find(".dx-sched-event");
        Assert.Contains("Confirmed", button.GetAttribute("aria-label"));
        Assert.Contains("Confirmed", button.TextContent);   // visible text, not colour only
    }

    // ---- Keyboard navigation ----

    [Fact]
    public void Arrow_keys_move_the_active_cell_via_aria_activedescendant()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Month));

        var grid = sched.Find("[role='grid']");
        Assert.Null(grid.GetAttribute("aria-activedescendant"));   // none until first key

        grid.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        grid = sched.Find("[role='grid']");
        string? active = grid.GetAttribute("aria-activedescendant");
        Assert.NotNull(active);

        var cell = sched.Find($"#{active}");
        Assert.Equal("gridcell", cell.GetAttribute("role"));
    }

    [Fact]
    public void Grid_is_a_focusable_tab_stop()
    {
        IRenderedComponent<DxScheduler> sched = Render();

        // Time views (Week/Day) are a custom keyboard widget: role="application"
        // (no aria-required-children rule), still a single tab stop.
        var grid = sched.Find("[role='application']");
        Assert.Equal("0", grid.GetAttribute("tabindex"));
    }

    // ---- Multi-day / midnight-spanning events ----

    [Fact]
    public void Multiday_event_appears_in_every_spanned_month_cell()
    {
        // Jun 1–3, 2026 spans three month cells.
        SchedulerEvent span = new("Conference",
            new DateTime(2026, 6, 1, 9, 0, 0),
            new DateTime(2026, 6, 3, 17, 0, 0));

        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)   // June 2026
            .Add(s => s.View, SchedulerView.Month)
            .Add(s => s.Events, new[] { span }));

        // The event button is rendered once per spanned day (Jun 1, 2, 3).
        var events = sched.FindAll(".dx-sched-month-event");
        Assert.Equal(3, events.Count);
        Assert.All(events, e => Assert.Contains("Conference", e.GetAttribute("aria-label")));
    }

    [Fact]
    public void Single_day_month_event_still_appears_in_exactly_one_cell()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Month)
            .Add(s => s.Events, new[] { At(0, 9, 10, "Solo") }));

        Assert.Single(sched.FindAll(".dx-sched-month-event"));
    }

    [Fact]
    public void Midnight_crossing_event_appears_on_both_day_columns()
    {
        // 11pm Mon -> 1am Tue, with hours visible all day (0..24).
        SchedulerEvent overnight = new("Night shift",
            Week.ToDateTime(TimeOnly.MinValue).AddHours(23),
            Week.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(1));

        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Week)
            .Add(s => s.StartHour, 0)
            .Add(s => s.EndHour, 24)
            .Add(s => s.Events, new[] { overnight }));

        var cols = sched.FindAll(".dx-sched-col");
        Assert.Single(cols[0].QuerySelectorAll(".dx-sched-event"));   // Mon 23:00–24:00
        Assert.Single(cols[1].QuerySelectorAll(".dx-sched-event"));   // Tue 00:00–01:00
    }

    [Fact]
    public void Single_day_time_event_still_renders_one_block()
    {
        IRenderedComponent<DxScheduler> sched = Render(At(0, 9, 10, "Daytime"));

        Assert.Single(sched.FindAll(".dx-sched-event"));
    }

    // ---- Month grid ARIA dimensions ----

    [Fact]
    public void Month_grid_exposes_aria_col_and_row_count()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)   // June 2026
            .Add(s => s.View, SchedulerView.Month));

        var grid = sched.Find("[role='grid']");
        Assert.Equal("7", grid.GetAttribute("aria-colcount"));

        int weeks = sched.FindAll(".dx-sched-month-cell").Count / 7;
        Assert.Equal(weeks.ToString(), grid.GetAttribute("aria-rowcount"));
    }

    // ---- PageUp / PageDown / Home / End ----

    private static string CellId(IElement grid) => grid.GetAttribute("aria-activedescendant")!;

    [Fact]
    public void PageDown_in_month_moves_down_one_week_row_and_clamps()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Month));

        var grid = sched.Find("[role='grid']");
        grid.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // seeds at r0c0
        grid = sched.Find("[role='grid']");
        Assert.EndsWith("-r0c0", CellId(grid));

        grid.KeyDown(new KeyboardEventArgs { Key = "PageDown" });
        grid = sched.Find("[role='grid']");
        Assert.EndsWith("-r1c0", CellId(grid));   // moved one row down

        // PageDown repeatedly clamps at the last row (no wrap).
        for (int i = 0; i < 10; i++)
        {
            grid.KeyDown(new KeyboardEventArgs { Key = "PageDown" });
            grid = sched.Find("[role='grid']");
        }

        int weeks = sched.FindAll(".dx-sched-month-cell").Count / 7;
        Assert.EndsWith($"-r{weeks - 1}c0", CellId(grid));
    }

    [Fact]
    public void PageUp_in_month_moves_up_one_week_row_and_clamps_at_top()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Month));

        var grid = sched.Find("[role='grid']");
        grid.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // r0c0
        grid = sched.Find("[role='grid']");
        grid.KeyDown(new KeyboardEventArgs { Key = "PageDown" });    // r1c0
        grid = sched.Find("[role='grid']");
        grid.KeyDown(new KeyboardEventArgs { Key = "PageDown" });    // r2c0
        grid = sched.Find("[role='grid']");
        Assert.EndsWith("-r2c0", CellId(grid));

        grid.KeyDown(new KeyboardEventArgs { Key = "PageUp" });
        grid = sched.Find("[role='grid']");
        Assert.EndsWith("-r1c0", CellId(grid));

        // Clamp at the top row.
        grid.KeyDown(new KeyboardEventArgs { Key = "PageUp" });
        grid = sched.Find("[role='grid']");
        grid.KeyDown(new KeyboardEventArgs { Key = "PageUp" });
        grid = sched.Find("[role='grid']");
        Assert.EndsWith("-r0c0", CellId(grid));
    }

    [Fact]
    public void PageDown_PageUp_in_time_view_jump_to_last_and_first_hour()
    {
        IRenderedComponent<DxScheduler> sched = Render();   // Week, hours 8..18 => 10 rows

        // Time view is role="application"; aria-activedescendant drives the active slot.
        var grid = sched.Find("[role='application']");
        grid.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // r0c0
        grid = sched.Find("[role='application']");

        grid.KeyDown(new KeyboardEventArgs { Key = "PageDown" });
        grid = sched.Find("[role='application']");
        Assert.EndsWith("-r9c0", CellId(grid));   // last visible hour (row 9)

        grid.KeyDown(new KeyboardEventArgs { Key = "PageUp" });
        grid = sched.Find("[role='application']");
        Assert.EndsWith("-r0c0", CellId(grid));   // first visible hour
    }

    [Fact]
    public void Home_and_End_move_to_row_edges_and_ctrl_to_corners()
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, SchedulerView.Month));

        var grid = sched.Find("[role='grid']");
        grid.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });   // r0c0
        grid = sched.Find("[role='grid']");
        grid.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });  // r0c1
        grid = sched.Find("[role='grid']");
        grid.KeyDown(new KeyboardEventArgs { Key = "PageDown" });    // r1c1
        grid = sched.Find("[role='grid']");

        grid.KeyDown(new KeyboardEventArgs { Key = "End" });
        grid = sched.Find("[role='grid']");
        Assert.EndsWith("-r1c6", CellId(grid));   // last column, same row

        grid.KeyDown(new KeyboardEventArgs { Key = "Home" });
        grid = sched.Find("[role='grid']");
        Assert.EndsWith("-r1c0", CellId(grid));   // first column, same row

        grid.KeyDown(new KeyboardEventArgs { Key = "End", CtrlKey = true });
        grid = sched.Find("[role='grid']");
        int weeks = sched.FindAll(".dx-sched-month-cell").Count / 7;
        Assert.EndsWith($"-r{weeks - 1}c6", CellId(grid));   // bottom-right corner

        grid.KeyDown(new KeyboardEventArgs { Key = "Home", CtrlKey = true });
        grid = sched.Find("[role='grid']");
        Assert.EndsWith("-r0c0", CellId(grid));   // top-left corner
    }

    // ---- Tab leaves (WCAG 2.1.2, DX-16) ----

    [Theory]
    [InlineData(SchedulerView.Week, "[role='application']")]
    [InlineData(SchedulerView.Month, "[role='grid']")]
    public void The_tabs_and_the_grid_mark_their_nav_keys_and_do_not_cancel_every_key(SchedulerView view, string grid)
    {
        // A static @onkeydown:preventDefault cancelled Tab too, so focus could not leave the view
        // switch or the grid. They carry data-dx-nav-keys; the library's JS initializer cancels only
        // the arrows, Home, End, PageUp, PageDown, Enter and Space on them.
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, view));

        Assert.DoesNotContain("blazor:onkeydown:preventDefault", sched.Markup);
        Assert.True(sched.Find(grid).HasAttribute("data-dx-nav-keys"));
        Assert.All(sched.FindAll("[role='tab']"), tab => Assert.True(tab.HasAttribute("data-dx-nav-keys")));
        Assert.Empty(sched.FindAll(".dx-sched-event[data-dx-nav-keys], .dx-sched-month-event[data-dx-nav-keys]"));   // native buttons keep Enter and Space
    }

    [Fact]
    public void Tab_out_of_the_grid_does_not_seed_the_active_cell()
    {
        IRenderedComponent<DxScheduler> sched = Render();
        var grid = sched.Find("[role='application']");

        grid.KeyDown(new KeyboardEventArgs { Key = "Shift" });
        grid.KeyDown(new KeyboardEventArgs { Key = "Tab", ShiftKey = true });
        Assert.Null(sched.Find("[role='application']").GetAttribute("aria-activedescendant"));

        sched.Find("[role='application']").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        Assert.EndsWith("-r0c0", sched.Find("[role='application']").GetAttribute("aria-activedescendant"));
    }

    [Theory]
    [InlineData(SchedulerView.Week, ".dx-sched-event", "[role='application']")]
    [InlineData(SchedulerView.Month, ".dx-sched-month-event", "[role='grid']")]
    public void A_key_on_an_event_button_does_not_reach_the_grid(SchedulerView view, string button, string grid)
    {
        // The arrows are not cancelled on the unmarked button, so reaching the grid moved its active
        // cell out of sight and scrolled the page as well.
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, view)
            .Add(s => s.Events, [At(0, 9, 10)]));

        // bUnit bubbles as the browser does; stopped at the button, the key finds no handler at all.
        Assert.Throws<MissingEventHandlerException>(() => sched.Find(button).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" }));
        Assert.Null(sched.Find(grid).GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public void An_arrow_on_the_view_switch_moves_focus_to_the_tab_it_selects()
    {
        IRenderedComponent<DxScheduler> sched = Render();
        string monthId = sched.FindAll("[role='tab']")[1].GetAttribute("blazor:elementReference")!;   // read before a re-render blanks it

        sched.Find("[role='tab'][aria-selected='true']").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Equal("Month", sched.Find("[role='tab'][aria-selected='true']").TextContent);
        Assert.Equal(monthId, ((ElementReference)JSInterop.VerifyFocusAsyncInvoke().Arguments[0]!).Id);
    }

    // ---- Empty schedule renders cleanly in every view ----

    [Theory]
    [InlineData(SchedulerView.Week)]
    [InlineData(SchedulerView.Month)]
    [InlineData(SchedulerView.Day)]
    public void Empty_schedule_renders_each_view_without_error(SchedulerView view)
    {
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.View, view)
            .Add(s => s.Events, Array.Empty<SchedulerEvent>()));

        // Month is a true calendar grid; Week/Day are a custom role="application" widget.
        string containerRole = view == SchedulerView.Month ? "grid" : "application";
        Assert.NotEmpty(sched.FindAll($"[role='{containerRole}']"));
        Assert.Empty(sched.FindAll(".dx-sched-event"));
        Assert.Empty(sched.FindAll(".dx-sched-month-event"));
    }

    // ---- Calendar edge cases: leap February and a DST-transition month ----

    [Fact]
    public void Leap_february_2024_renders_the_right_cell_count()
    {
        // Feb 2024 is a leap month: Feb 1 2024 is a Thursday, 29 days.
        // Lead (Mon..Wed) = 3, 3 + 29 = 32 => ceil(32/7) = 5 week rows => 35 cells.
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, new DateOnly(2024, 2, 10))
            .Add(s => s.View, SchedulerView.Month));

        Assert.Equal(35, sched.FindAll(".dx-sched-month-cell").Count);
    }

    [Fact]
    public void Dst_transition_march_2026_renders_the_right_cell_count()
    {
        // Mar 2026: Mar 1 is a Sunday, 31 days. Lead (Mon..Sun) = 6, 6 + 31 = 37
        // => ceil(37/7) = 6 week rows => 42 cells. DST changes don't affect the grid.
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, new DateOnly(2026, 3, 15))
            .Add(s => s.View, SchedulerView.Month));

        Assert.Equal(42, sched.FindAll(".dx-sched-month-cell").Count);
    }

    // ---- Cross-year week range label ----

    [Fact]
    public void Week_range_label_includes_years_across_a_year_boundary()
    {
        // Week starting Mon Dec 28 2026 runs into Jan 3 2027.
        // Pinned: the range label now formats through CurrentCulture (it used to be hardcoded
        // to InvariantCulture, which is why a French user saw English dates), so the exact text
        // asserted below depends on the machine's culture unless the test fixes it.
        using CultureScope _ = CultureScope.Invariant();

        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, new DateOnly(2026, 12, 28))
            .Add(s => s.View, SchedulerView.Week));

        string range = sched.Find(".dx-sched-range").TextContent;
        Assert.Contains("2026", range);
        Assert.Contains("2027", range);
        Assert.Contains("Dec 28, 2026", range);
        Assert.Contains("Jan 3, 2027", range);
    }

    [Fact]
    public void Week_range_label_omits_year_within_a_single_year()
    {
        IRenderedComponent<DxScheduler> sched = Render();   // mid-June 2026, same year

        string range = sched.Find(".dx-sched-range").TextContent;
        Assert.DoesNotContain("2026", range);
    }

    // ---- Recurrence expansion ----

    private static SchedulerEvent Recurring(int dayOffset, double start, double end, Recurrence rule, string title = "R") =>
        At(dayOffset, start, end, title) with { Recurrence = rule };

    [Fact]
    public void Weekly_byweekday_expands_to_each_listed_day()
    {
        // Seeded Monday, repeating Mon/Wed/Fri => three occurrences this week (cols 0,2,4).
        SchedulerEvent standup = Recurring(0, 9, 9.5,
            new Recurrence(RecurrenceFrequency.Weekly,
                ByWeekday: [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday]),
            "Standup");

        IRenderedComponent<DxScheduler> sched = Render(standup);

        var cols = sched.FindAll(".dx-sched-col");
        Assert.Single(cols[0].QuerySelectorAll(".dx-sched-event"));   // Mon
        Assert.Empty(cols[1].QuerySelectorAll(".dx-sched-event"));    // Tue
        Assert.Single(cols[2].QuerySelectorAll(".dx-sched-event"));   // Wed
        Assert.Single(cols[4].QuerySelectorAll(".dx-sched-event"));   // Fri
        Assert.Equal(3, sched.FindAll(".dx-sched-event").Count);
    }

    [Fact]
    public void Daily_recurrence_fills_every_day_in_the_week()
    {
        SchedulerEvent daily = Recurring(0, 9, 10, new Recurrence(RecurrenceFrequency.Daily), "Daily");

        IRenderedComponent<DxScheduler> sched = Render(daily);

        Assert.Equal(7, sched.FindAll(".dx-sched-event").Count);   // one per day column
    }

    [Fact]
    public void Recurrence_count_caps_the_number_of_occurrences()
    {
        // Daily but only 2 occurrences total (counted from the seed): Mon + Tue.
        SchedulerEvent capped = Recurring(0, 9, 10, new Recurrence(RecurrenceFrequency.Daily, Count: 2), "Capped");

        IRenderedComponent<DxScheduler> sched = Render(capped);

        Assert.Equal(2, sched.FindAll(".dx-sched-event").Count);
    }

    [Fact]
    public void Recurrence_until_stops_at_the_end_date_inclusive()
    {
        // Daily through Wednesday inclusive => Mon, Tue, Wed = 3.
        SchedulerEvent bounded = Recurring(0, 9, 10,
            new Recurrence(RecurrenceFrequency.Daily, Until: Week.AddDays(2)), "Bounded");

        IRenderedComponent<DxScheduler> sched = Render(bounded);

        Assert.Equal(3, sched.FindAll(".dx-sched-event").Count);
    }

    [Fact]
    public void Recurrence_is_windowed_to_the_viewed_week_not_the_seed_week()
    {
        // A weekly event seeded the prior week still appears when the next week is viewed.
        SchedulerEvent weekly = Recurring(0, 9, 10, new Recurrence(RecurrenceFrequency.Weekly), "Weekly");

        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week.AddDays(7))   // the week AFTER the seed
            .Add(s => s.Events, new[] { weekly })
            .Add(s => s.StartHour, 8)
            .Add(s => s.EndHour, 18)
            .Add(s => s.HourHeight, 44));

        var cols = sched.FindAll(".dx-sched-col");
        Assert.Single(cols[0].QuerySelectorAll(".dx-sched-event"));   // Monday of the next week
    }

    [Fact]
    public void Monthly_recurrence_shows_the_occurrence_in_a_later_month()
    {
        // Seeded Jun 15, monthly => the Jul 15 occurrence is visible in the July month grid.
        SchedulerEvent monthly = new("Monthly",
            new DateTime(2026, 6, 15, 9, 0, 0),
            new DateTime(2026, 6, 15, 10, 0, 0),
            Recurrence: new Recurrence(RecurrenceFrequency.Monthly));

        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, new DateOnly(2026, 7, 15))
            .Add(s => s.View, SchedulerView.Month)
            .Add(s => s.Events, new[] { monthly }));

        var events = sched.FindAll(".dx-sched-month-event");
        Assert.Single(events);
        Assert.Contains("Monthly", events[0].GetAttribute("aria-label"));
    }

    [Fact]
    public void One_off_events_are_draggable_but_recurrence_occurrences_are_not()
    {
        // Events[0] recurs (occurrences carry no row key); Events[1] is a one-off (stamped key "1").
        SchedulerEvent daily = Recurring(0, 9, 10, new Recurrence(RecurrenceFrequency.Daily), "Daily");
        SchedulerEvent once = At(1, 14, 15, "Once");

        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, Week)
            .Add(s => s.Events, new[] { daily, once })
            .Add(s => s.StartHour, 8)
            .Add(s => s.EndHour, 18));

        var keyed = sched.FindAll(".dx-sched-event[data-dx-key]");
        Assert.Single(keyed);                                  // only the one-off
        Assert.Equal("1", keyed[0].GetAttribute("data-dx-key"));
        Assert.Contains("Once", keyed[0].GetAttribute("aria-label"));
    }

    // ---- Drag-to-move / drag-to-create result handling (the C# half of the bridge) ----

    // SchedulerPrimitive's drag appliers are protected; a tiny probe exposes them so the
    // pointer-geometry-to-model logic is testable without driving real pointer events.
    private sealed class Probe : SchedulerPrimitive
    {
        public Task MoveAsync(int sourceIndex, int dayIndex, double startHour) =>
            ApplyMoveAsync(sourceIndex, dayIndex, startHour);

        public Task CreateAsync(int dayIndex, double startHour, double endHour) =>
            ApplyCreateAsync(dayIndex, startHour, endHour);
    }

    private IRenderedComponent<Probe> RenderProbe(
        Action<SchedulerEventMove>? onMoved,
        Action<SchedulerRange>? onCreated,
        params SchedulerEvent[] events) =>
        Render<Probe>(parameters =>
        {
            parameters
                .Add(s => s.WeekStart, Week)
                .Add(s => s.StartHour, 8)
                .Add(s => s.EndHour, 18)
                .Add(s => s.Events, events);
            if (onMoved is not null)
            {
                parameters.Add(s => s.OnEventMoved, onMoved);
            }

            if (onCreated is not null)
            {
                parameters.Add(s => s.OnRangeCreated, onCreated);
            }
        });

    [Fact]
    public async Task ApplyMove_moves_to_the_new_slot_preserving_duration()
    {
        SchedulerEventMove? moved = null;
        IRenderedComponent<Probe> probe = RenderProbe(m => moved = m, null, At(0, 9, 10, "Move me"));

        await probe.InvokeAsync(() => probe.Instance.MoveAsync(sourceIndex: 0, dayIndex: 2, startHour: 13.5));

        Assert.NotNull(moved);
        Assert.Equal("Move me", moved!.Value.Original.Title);
        Assert.Equal(Week.AddDays(2).ToDateTime(new TimeOnly(13, 30)), moved.Value.NewStart);
        Assert.Equal(Week.AddDays(2).ToDateTime(new TimeOnly(14, 30)), moved.Value.NewEnd);   // 1h preserved
    }

    [Theory]
    [InlineData(5)]    // index past the end
    [InlineData(-1)]   // recurrence sentinel — not a real row
    public async Task ApplyMove_ignores_an_out_of_range_source_index(int index)
    {
        bool raised = false;
        IRenderedComponent<Probe> probe = RenderProbe(_ => raised = true, null, At(0, 9, 10));

        await probe.InvokeAsync(() => probe.Instance.MoveAsync(index, 0, 9));

        Assert.False(raised);
    }

    [Fact]
    public async Task ApplyMove_ignores_a_day_column_outside_the_view()
    {
        bool raised = false;
        IRenderedComponent<Probe> probe = RenderProbe(_ => raised = true, null, At(0, 9, 10));

        await probe.InvokeAsync(() => probe.Instance.MoveAsync(0, dayIndex: 9, startHour: 9));   // only 7 columns

        Assert.False(raised);
    }

    [Fact]
    public async Task ApplyCreate_orders_an_inverted_sweep_into_a_valid_range()
    {
        SchedulerRange? created = null;
        IRenderedComponent<Probe> probe = RenderProbe(null, r => created = r);

        await probe.InvokeAsync(() => probe.Instance.CreateAsync(dayIndex: 1, startHour: 15, endHour: 11));

        Assert.NotNull(created);
        Assert.Equal(Week.AddDays(1).ToDateTime(new TimeOnly(11, 0)), created!.Value.Start);
        Assert.Equal(Week.AddDays(1).ToDateTime(new TimeOnly(15, 0)), created.Value.End);
    }

    [Fact]
    public async Task ApplyCreate_clamps_the_range_to_the_visible_hours()
    {
        SchedulerRange? created = null;
        IRenderedComponent<Probe> probe = RenderProbe(null, r => created = r);

        await probe.InvokeAsync(() => probe.Instance.CreateAsync(0, startHour: 6, endHour: 25));

        Assert.NotNull(created);
        Assert.Equal(Week.ToDateTime(new TimeOnly(8, 0)), created!.Value.Start);    // clamped up to StartHour
        Assert.Equal(Week.ToDateTime(new TimeOnly(18, 0)), created.Value.End);      // clamped down to EndHour
    }

    [Fact]
    public async Task ApplyCreate_ignores_a_zero_length_sweep()
    {
        bool raised = false;
        IRenderedComponent<Probe> probe = RenderProbe(null, _ => raised = true);

        await probe.InvokeAsync(() => probe.Instance.CreateAsync(0, 10, 10));

        Assert.False(raised);
    }

    [Fact]
    public void Weekday_headers_and_range_label_follow_the_current_culture()
    {
        // The point of the date-formatting half of this change. Before it, the weekday row was a
        // hardcoded ["Mon".."Sun"] table (and the week view truncated the English DayOfWeek enum
        // name to three characters), while every date formatted through InvariantCulture -- so a
        // French user read "Mon" and "June 2026" no matter what.
        //
        // Nothing is translated here: .NET already carries this data per culture, so the fix was
        // to ask the framework rather than to add 7 more resource strings.
        using CultureScope _ = CultureScope.For("fr-FR");

        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(parameters => parameters
            .Add(s => s.WeekStart, new DateOnly(2026, 6, 1))
            .Add(s => s.View, SchedulerView.Month));

        string firstHeader = sched.FindAll(".dx-sched-month-head .dx-sched-dayhead")[0].TextContent;
        Assert.StartsWith("lun", firstHeader, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("juin", sched.Find(".dx-sched-range").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void View_labels_are_routed_through_the_localizer()
    {
        // SchedulerView.ToString() is the English enum member; it reads as a word but is a machine
        // identifier, and it used to be rendered straight into the tab and the live region.
        Services.AddSingleton<IStringLocalizer<DxScheduler>>(new FakeStringLocalizer<DxScheduler>());

        IRenderedComponent<DxScheduler> sched = Render();

        Assert.Contains("§§VIEWWEEK§§", sched.Markup);
        Assert.Contains("§§TODAY§§", sched.Markup);
    }

    [Fact]
    public void View_labels_fall_back_to_the_invariant_resource()
    {
        using CultureScope scope = CultureScope.Invariant();
        Services.AddLocalization();

        IRenderedComponent<DxScheduler> sched = Render();

        Assert.Contains("Week", sched.Markup);
        Assert.Contains("Today", sched.Markup);
    }
}
