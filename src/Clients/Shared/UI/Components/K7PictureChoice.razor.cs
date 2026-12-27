using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// A few options picked by their picture, with their name under it. The pictures are sketches
/// of a few large shapes: a small copy of the real page cannot be read at this size.
/// </summary>
public partial class K7PictureChoice<TValue>
{
    [Parameter, EditorRequired] public IReadOnlyList<PictureChoiceOption<TValue>> Options { get; set; } = [];
    [Parameter] public TValue? Value { get; set; }
    [Parameter] public EventCallback<TValue> ValueChanged { get; set; }
    [Parameter] public string? AriaLabel { get; set; }

    private async Task PickAsync(TValue value)
    {
        if (EqualityComparer<TValue>.Default.Equals(value, Value))
            return;

        await ValueChanged.InvokeAsync(value);
    }
}

/// <summary>
/// One option of a <see cref="K7PictureChoice{TValue}"/>. There is no disabled one: choices that
/// exclude each other belong in the same row.
/// </summary>
public sealed record PictureChoiceOption<TValue>(TValue Value, string Label, RenderFragment Picture);
