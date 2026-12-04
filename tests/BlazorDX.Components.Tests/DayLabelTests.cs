using System.Globalization;
using System.Text.RegularExpressions;
using BlazorDX.Interop;
using BlazorDX.Primitives.Scheduling;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// A day cell shows the bare day number ("1") and is named by the long date. Under the invariant culture, which a
/// server with no locale prerenders in, that long date padded the day ("Monday, 01 June 2026"), so the name did not
/// contain the visible "1": WCAG 2.5.3 (Label in Name), axe 4.14's label-content-name-mismatch. BlazorDX #32's CI
/// failed on it at /calendar.
/// </summary>
public sealed class DayLabelTests : AsyncBunitContext
{
    private static readonly Regex Padded = new(@"\b0\d\b");

    public DayLabelTests()
    {
        Services.AddScoped<IOverlayInterop, NullOverlayInterop>();
        Services.AddScoped<IAnchorInterop, NullAnchorInterop>();
        Services.AddScoped<ISchedulerInterop, NullSchedulerInterop>();
    }

    private static IReadOnlyList<string> Labels(IEnumerable<AngleSharp.Dom.IElement> cells) =>
        cells.Select(c => c.GetAttribute("aria-label") ?? string.Empty).ToList();

    private static void AssertUnpadded(IReadOnlyList<string> labels)
    {
        Assert.NotEmpty(labels);
        Assert.DoesNotContain(labels, l => Padded.IsMatch(l));
        Assert.Contains("Monday, 1 June 2026", labels);
    }

    [Fact]
    public void Calendar_day_names_keep_the_visible_day_number_under_the_invariant_culture()
    {
        using CultureScope _ = CultureScope.Invariant();
        IRenderedComponent<DxCalendar> cal = Render<DxCalendar>(p => p.Add(c => c.Month, new DateOnly(2026, 6, 1)));

        AssertUnpadded(Labels(cal.FindAll("[role='gridcell']")));
    }

    [Fact]
    public void Date_picker_day_names_keep_the_visible_day_number_under_the_invariant_culture()
    {
        using CultureScope _ = CultureScope.Invariant();
        IRenderedComponent<DxDatePicker> picker = Render<DxDatePicker>(p => p.Add(d => d.Value, new DateOnly(2026, 6, 16)));
        picker.Find(".dx-date-trigger").Click();

        AssertUnpadded(Labels(picker.FindAll("[role='gridcell']")));
    }

    [Fact]
    public void Scheduler_month_day_names_keep_the_visible_day_number_under_the_invariant_culture()
    {
        using CultureScope _ = CultureScope.Invariant();
        IRenderedComponent<DxScheduler> sched = Render<DxScheduler>(p => p
            .Add(s => s.WeekStart, new DateOnly(2026, 6, 1))
            .Add(s => s.View, SchedulerView.Month));

        AssertUnpadded(Labels(sched.FindAll("[role='gridcell'][aria-label]")));
    }

    // A culture whose long date already leaves the day unpadded reads exactly as before.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public void Other_cultures_name_the_day_as_their_long_date(string culture)
    {
        using CultureScope _ = CultureScope.For(culture);
        IRenderedComponent<DxCalendar> cal = Render<DxCalendar>(p => p.Add(c => c.Month, new DateOnly(2026, 6, 1)));

        string expected = new DateOnly(2026, 6, 1).ToString("D", CultureInfo.CurrentCulture);
        Assert.Contains(expected, Labels(cal.FindAll("[role='gridcell']")));
    }
}
