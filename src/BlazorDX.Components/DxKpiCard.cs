using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

/// <summary>
/// A dashboard KPI tile built on <see cref="DxCard"/>: a label, a value formatted for the current
/// culture, the change against a previous value (direction by icon and text; good or bad by a
/// visible "favorable"/"unfavorable" word, with colour as an extra cue, decided by
/// <see cref="HigherIsBetter"/>), an optional target with a
/// <see cref="DxProgress"/> bar and an optional <see cref="DxSparkline"/>. Set
/// <see cref="OnClick"/> for drill-down: the label becomes a real button whose hit area covers the
/// card. Styling via dx-kpi.css.
/// </summary>
public sealed class DxKpiCard : ComponentBase
{
    // Localization is optional: with no IStringLocalizer registered, the English text at each
    // call site renders. See DxStrings<T> and docs/localization.md.
    [Inject] private IServiceProvider Services { get; set; } = default!;

    private DxStrings<DxKpiCard>? s;

    private DxStrings<DxKpiCard> S => s ??= new(Services);

    /// <summary>What the number measures, e.g. "Revenue". It is also the drill button's name.</summary>
    [Parameter, EditorRequired] public string Label { get; set; } = "";

    /// <summary>The current value.</summary>
    [Parameter] public double Value { get; set; }

    /// <summary>
    /// A .NET numeric format string ("C0", "N1", "P1", ...) applied with the current culture to the
    /// value, the target and an absolute change.
    /// </summary>
    [Parameter] public string Format { get; set; } = "#,##0.##";

    /// <summary>The value to compare against. When set, the card shows the change.</summary>
    [Parameter] public double? Previous { get; set; }

    /// <summary>Text that follows the change, e.g. "vs last month".</summary>
    [Parameter] public string? ComparisonLabel { get; set; }

    /// <summary>
    /// Whether an increase is good (the default) or bad (cost, churn, response time). It decides
    /// the change's colour and its "favorable"/"unfavorable" word.
    /// </summary>
    [Parameter] public bool HigherIsBetter { get; set; } = true;

    /// <summary>
    /// A positive target. When set, the card shows the value as a percentage of it with a progress bar.
    /// </summary>
    [Parameter] public double? Target { get; set; }

    /// <summary>Optional trend points, drawn as a sparkline.</summary>
    [Parameter] public IReadOnlyList<ChartPoint>? Trend { get; set; }

    /// <summary>Drill-down handler. When it is set, the label renders as a button.</summary>
    [Parameter] public EventCallback OnClick { get; set; }

    /// <summary>Extra CSS classes appended to the card.</summary>
    [Parameter] public string? Class { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<DxCard>(0);
        builder.AddComponentParameter(1, nameof(DxCard.Class), $"dx-kpi {Class}".TrimEnd());
        builder.AddComponentParameter(2, nameof(DxCard.ChildContent), (RenderFragment)BuildBody);
        builder.CloseComponent();
    }

    private void BuildBody(RenderTreeBuilder builder)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;

        // One polite, atomic region: when the caller pushes a new value, a screen reader hears the
        // label, value and change together rather than a bare number.
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "dx-kpi-main");
        builder.AddAttribute(2, "aria-live", "polite");
        builder.AddAttribute(3, "aria-atomic", "true");

        builder.OpenElement(4, "p");
        builder.AddAttribute(5, "class", "dx-kpi-label");
        if (OnClick.HasDelegate)
        {
            // A real button named by the visible label (WCAG 2.5.3); dx-kpi.css stretches its hit
            // area and focus ring over the whole card.
            builder.OpenElement(6, "button");
            builder.AddAttribute(7, "type", "button");
            builder.AddAttribute(8, "class", "dx-kpi-drill");
            builder.AddAttribute(9, "onclick", OnClick);
            builder.AddContent(10, Label);
            builder.CloseElement();
        }
        else
        {
            builder.AddContent(11, Label);
        }

        builder.CloseElement();

        builder.OpenElement(12, "p");
        builder.AddAttribute(13, "class", "dx-kpi-value");
        builder.AddContent(14, Value.ToString(Format, culture));
        builder.CloseElement();

        // NaN or infinity (no data, a 0/0 rate) has no comparable change, so none is shown.
        if (Previous is double previous && double.IsFinite(Value - previous))
        {
            BuildChange(builder, previous, culture);
        }

        builder.CloseElement(); // .dx-kpi-main

        // ponytail: a zero or negative target has no meaningful ratio, so it is not drawn; add a
        // text-only target if a caller needs one.
        if (Target is double target && target > 0)
        {
            double ratio = Value / target;
            builder.OpenElement(40, "div");
            builder.AddAttribute(41, "class", "dx-kpi-target");

            builder.OpenElement(42, "p");
            builder.AddAttribute(43, "class", "dx-kpi-target-text");
            builder.AddContent(44, S["TargetText", "{0} of {1} target", ratio.ToString("P0", culture), target.ToString(Format, culture)]);
            builder.CloseElement();

            builder.OpenComponent<DxProgress>(45);
            builder.AddComponentParameter(46, nameof(DxProgress.Value), ratio * 100);
            builder.AddComponentParameter(47, nameof(DxProgress.AriaLabel), S["TargetProgress", "{0}: progress to target", Label]);
            builder.CloseComponent();

            builder.CloseElement();
        }

        if (Trend is { Count: > 0 } trend)
        {
            builder.OpenComponent<DxSparkline>(50);
            builder.AddComponentParameter(51, nameof(DxSparkline.Points), trend);
            builder.AddComponentParameter(52, nameof(DxSparkline.Class), "dx-kpi-trend");
            builder.CloseComponent();
        }
    }

    private void BuildChange(RenderTreeBuilder builder, double previous, CultureInfo culture)
    {
        double delta = Value - previous;

        // A percentage of the previous value; from zero there is none, so the absolute change.
        string amount = previous == 0
            ? Math.Abs(delta).ToString(Format, culture)
            : Math.Abs(delta / previous).ToString("P1", culture);

        int direction = Math.Sign(delta);
        (string glyph, string text) = direction switch
        {
            > 0 => ("▲", S["ChangeUp", "Up {0}", amount]),
            < 0 => ("▼", S["ChangeDown", "Down {0}", amount]),
            _ => ("=", S["ChangeFlat", "No change"]),
        };
        string tone = direction == 0 ? "neutral" : (direction > 0) == HigherIsBetter ? "good" : "bad";

        builder.OpenElement(20, "p");
        builder.AddAttribute(21, "class", $"dx-kpi-change dx-kpi-{tone}");

        builder.OpenElement(22, "span");
        builder.AddAttribute(23, "class", "dx-kpi-icon");
        builder.AddAttribute(24, "aria-hidden", "true");
        builder.AddContent(25, glyph);
        builder.CloseElement();

        builder.AddContent(26, string.IsNullOrEmpty(ComparisonLabel) ? text : $"{text} {ComparisonLabel}");

        // The judgement in visible words, so good and bad never differ by colour alone (WCAG 1.4.1).
        if (direction != 0)
        {
            builder.OpenElement(27, "span");
            builder.AddAttribute(28, "class", "dx-kpi-judgement");
            builder.AddContent(29, ", ");
            builder.AddContent(30, tone == "good" ? S["Favorable", "favorable"] : S["Unfavorable", "unfavorable"]);
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
