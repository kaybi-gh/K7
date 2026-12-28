using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>A curve over time, drawn in SVG with no script. The caller writes the current value next to it, the others show on hover.</summary>
public partial class K7AreaChart
{
    private string _line = "";
    private string _partLine = "";
    private List<HitView> _hits = [];

    [Parameter, EditorRequired] public IReadOnlyList<double> Values { get; set; } = [];

    /// <summary>What the chart shows, for a screen reader.</summary>
    [Parameter, EditorRequired] public string AriaLabel { get; set; } = "";

    /// <summary>What a part of the whole takes, drawn inside its curve, in the order of <see cref="Values"/>.</summary>
    [Parameter] public IReadOnlyList<double> Part { get; set; } = [];

    /// <summary>How the value of the part reads on hover, after the one of the whole.</summary>
    [Parameter] public Func<double, string>? PartText { get; set; }

    /// <summary>Top of the scale. The highest value when there is none.</summary>
    [Parameter] public double? Max { get; set; }

    /// <summary>How a value reads on hover. Nothing shows without it.</summary>
    [Parameter] public Func<double, string>? ValueText { get; set; }

    /// <summary>When each value was taken, in the order of <see cref="Values"/>.</summary>
    [Parameter] public IReadOnlyList<string> Captions { get; set; } = [];

    [Parameter] public string Class { get; set; } = "";

    protected override void OnParametersSet()
    {
        var top = Max ?? (Values.Count == 0 ? 0 : Values.Max());
        if (top <= 0)
            top = 1;

        _line = BuildLine(Values, top);
        _partLine = Part.Count == Values.Count ? BuildLine(Part, top) : "";
        _hits = ValueText is null || Values.Count < 2 ? [] : Values.Select((value, i) => BuildHit(value, i, top)).ToList();
    }

    private HitView BuildHit(double value, int index, double top)
    {
        var position = index / (double)(Values.Count - 1);
        var width = 100d / (Values.Count - 1);
        return new HitView(
            string.Create(CultureInfo.InvariantCulture, $"left: {position * 100:0.##}%; width: {width:0.##}%; --chart-y: {Math.Clamp(value / top, 0, 1) * 100:0.##}%"),
            _partLine.Length > 0 && PartText is not null ? $"{ValueText!(value)}, {PartText(Part[index])}" : ValueText!(value),
            index < Captions.Count ? Captions[index] : null,
            position);
    }

    private static string BuildLine(IReadOnlyList<double> values, double top)
    {
        if (values.Count == 0)
            return "";

        // One value alone draws a flat line.
        var points = values.Count == 1 ? [values[0], values[0]] : values;
        var line = new StringBuilder();
        for (var i = 0; i < points.Count; i++)
        {
            var x = i * 100d / (points.Count - 1);
            var y = 100 - (Math.Clamp(points[i] / top, 0, 1) * 100);
            line.Append(i == 0 ? 'M' : 'L').Append(CultureInfo.InvariantCulture, $"{x:0.##} {y:0.##}");
        }

        return line.ToString();
    }

    private sealed record HitView(string Style, string Text, string? Caption, double Position);
}
