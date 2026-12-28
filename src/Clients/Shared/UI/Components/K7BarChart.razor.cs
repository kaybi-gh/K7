using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Bars drawn in HTML and CSS, with no script: the highest one in the accent colour, the others
/// quiet, a thin mark where there is nothing. The value of a bar shows on hover and on focus: the
/// arrow keys and a remote control go from one bar to the next, Tab stops once per chart.
/// </summary>
public partial class K7BarChart
{
    private const int MaxAxisLabels = 5;

    // Past that, a bar can be narrower than its label.
    private const int MaxCenteredBars = 14;

    private List<BarView> _bars = [];
    private List<string?> _axis = [];

    [Parameter, EditorRequired] public IReadOnlyList<ChartBar> Bars { get; set; } = [];

    /// <summary>What the chart shows, for a screen reader.</summary>
    [Parameter, EditorRequired] public string AriaLabel { get; set; } = "";

    /// <summary>A label under each bar (a few bars) instead of some along the axis.</summary>
    [Parameter] public bool LabelEachBar { get; set; }

    /// <summary>Taller, for the first chart of a page.</summary>
    [Parameter] public bool Large { get; set; }

    [Parameter] public string Class { get; set; } = "";

    private string RootClass => string.Join(' ', new[]
    {
        "k7-chart",
        "k7-bar-chart",
        Large ? "k7-bar-chart--large" : null,
        LabelEachBar ? "k7-bar-chart--labelled" : null,
        Class
    }.Where(c => !string.IsNullOrEmpty(c)));

    protected override void OnParametersSet()
    {
        var max = Bars.Count == 0 ? 0 : Bars.Max(b => b.Value);
        var highest = max > 0 ? Bars.ToList().FindIndex(b => b.Value >= max) : -1;

        _bars = Bars
            .Select((b, i) => new BarView(
                b.Label,
                b.Text,
                b.Caption ?? b.Label,
                (i + 0.5) / Bars.Count,
                b.Value <= 0 ? null : i == highest ? 0 : -1,
                b.Value > 0 ? (b.Value / max * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%" : "0%",
                "k7-bar-chart__slot k7-chart-hit"
                    + (i == highest ? " k7-bar-chart__slot--highest" : "")
                    + (b.Value > 0 ? " focusable" : " k7-bar-chart__slot--empty")))
            .ToList();
        _axis = AxisLabels(Bars);
    }

    /// <summary>
    /// One entry per bar, so that a label sits right under its bar: the first and the last one, a
    /// few evenly spread in between, nothing for the others.
    /// </summary>
    private static List<string?> AxisLabels(IReadOnlyList<ChartBar> bars)
    {
        if (bars.Count <= MaxAxisLabels)
            return bars.Select(b => (string?)b.Label).ToList();

        var shown = Enumerable.Range(0, MaxAxisLabels)
            .Select(i => (int)Math.Round(i * (bars.Count - 1) / (double)(MaxAxisLabels - 1)))
            .ToHashSet();
        return bars.Select((b, i) => shown.Contains(i) ? b.Label : null).ToList();
    }

    private sealed record BarView(
        string Label,
        string? Text,
        string Caption,
        double Position,
        int? TabIndex,
        string Size,
        string Class)
    {
        public string AriaLabel => Text is null ? Caption : $"{Caption}: {Text}";
    }
}
