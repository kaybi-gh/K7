using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// A small whole number changed one step at a time, easier with a finger or a remote than a field to
/// type in. For a wide range, use <see cref="K7Slider{TValue}"/> or a number field.
/// </summary>
public partial class K7NumberStepper
{
    [Parameter] public int Value { get; set; }
    [Parameter] public EventCallback<int> ValueChanged { get; set; }
    [Parameter] public int Min { get; set; }
    [Parameter] public int Max { get; set; } = 100;

    /// <summary>Accessible name: the visible label lives outside, as in a setting row.</summary>
    [Parameter, EditorRequired] public string AriaLabel { get; set; } = "";

    [Parameter] public bool Disabled { get; set; }
    [Parameter] public string Class { get; set; } = "";

    private string StepLabel(string action) => $"{action}: {AriaLabel}";

    // At an end the button keeps the focus: a disabled one would drop it, and a remote with it.
    private static string StepClass(bool atEnd) => atEnd
        ? "k7-number-stepper__button k7-number-stepper__button--end"
        : "k7-number-stepper__button";

    private async Task StepAsync(int step)
    {
        var next = Math.Clamp(Value + step, Min, Max);
        if (next != Value)
        {
            await ValueChanged.InvokeAsync(next);
        }
    }
}
