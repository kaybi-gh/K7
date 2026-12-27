using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class K7Slider<TValue>
{
    [Parameter] public TValue? Value { get; set; }
    [Parameter] public EventCallback<TValue> ValueChanged { get; set; }
    [Parameter] public TValue? Min { get; set; }
    [Parameter] public TValue? Max { get; set; }
    [Parameter] public TValue? Step { get; set; }

    /// <summary>
    /// The value the fill starts from, for a range with a middle (gain, balance).
    /// Without it the bar fills from <see cref="Min" />.
    /// </summary>
    [Parameter] public double? Origin { get; set; }

    [Parameter] public bool Immediate { get; set; }
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public bool Vertical { get; set; }
    [Parameter] public string Class { get; set; } = "";
    [Parameter] public string FieldClass { get; set; } = "";
    [Parameter] public string? Label { get; set; }
    [Parameter] public string? Hint { get; set; }

    /// <summary>A volume that is cut off: the bar keeps its place and loses its color.</summary>
    [Parameter] public bool Muted { get; set; }

    [Parameter] public Func<TValue, string>? FormatValue { get; set; }

    private TValue? _currentValue;
    private TValue? _lastParameterValue;

    private bool HasChrome => Label is not null || Hint is not null;

    private TValue? EffectiveValue => _currentValue ?? Value;

    private string? FormattedValue =>
        FormatValue is null || EffectiveValue is null
            ? null
            : FormatValue(EffectiveValue);

    protected override void OnParametersSet()
    {
        if (!EqualityComparer<TValue>.Default.Equals(Value, _lastParameterValue))
        {
            _currentValue = Value;
            _lastParameterValue = Value;
        }
    }

    private static string? Fmt(TValue? v) => v is IFormattable f
        ? f.ToString(null, CultureInfo.InvariantCulture)
        : v?.ToString();

    private string? MinString => Fmt(Min);
    private string? MaxString => Fmt(Max);
    private string? StepString => Fmt(Step);
    private string? CurrentValueString => Fmt(_currentValue);

    private double ValueFraction => Fraction(ToDouble(_currentValue));
    private double OriginFraction => Origin is { } origin ? Fraction(origin) : 0;

    private string TrackStyle => string.Create(
        CultureInfo.InvariantCulture,
        $"--slider-value: {ValueFraction:0.####}; --slider-origin: {OriginFraction:0.####}");

    private string TrackClass
    {
        get
        {
            var end = ValueFraction switch
            {
                <= 0 => "k7-slider--empty",
                >= 1 => "k7-slider--full",
                _ => null
            };
            if (Origin is null)
                return end ?? "";

            var side = ValueFraction.CompareTo(OriginFraction) switch
            {
                < 0 => "k7-slider--below",
                > 0 => null,
                _ => "k7-slider--at-origin"
            };
            return $"k7-slider--origin {side} {end}";
        }
    }

    private double Fraction(double value)
    {
        var min = ToDouble(Min);
        var max = ToDouble(Max);
        return max > min ? Math.Clamp((value - min) / (max - min), 0, 1) : 0;
    }

    private static double ToDouble(TValue? value) => Convert.ToDouble(value, CultureInfo.InvariantCulture);

    private async Task OnInput(ChangeEventArgs e)
    {
        var val = Parse(e);
        if (val is null)
            return;

        _currentValue = val;
        if (Immediate)
            await ValueChanged.InvokeAsync(val);
    }

    private async Task OnChange(ChangeEventArgs e)
    {
        var val = Parse(e);
        if (val is null)
            return;

        _currentValue = val;
        await ValueChanged.InvokeAsync(val);
    }

    private static TValue? Parse(ChangeEventArgs e)
    {
        var raw = e.Value?.ToString();
        if (string.IsNullOrEmpty(raw))
            return default;

        try
        {
            return (TValue)Convert.ChangeType(raw, typeof(TValue), CultureInfo.InvariantCulture);
        }
        catch
        {
            return default;
        }
    }
}
