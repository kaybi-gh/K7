using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace K7.Clients.Shared.UI.Components;

public partial class K7Story
{
    private bool _contentsOpen;

    /// <summary>Number of slides.</summary>
    [Parameter, EditorRequired] public int Count { get; set; }

    /// <summary>Slide in front, from zero.</summary>
    [Parameter] public int Index { get; set; }

    [Parameter] public EventCallback<int> IndexChanged { get; set; }

    /// <summary>Renders the slide at the given index.</summary>
    [Parameter, EditorRequired] public RenderFragment<int>? SlideContent { get; set; }

    /// <summary>
    /// Name of each slide, in order. With names, the story shows the name of the slide in
    /// front and offers a table of contents.
    /// </summary>
    [Parameter] public IReadOnlyList<string>? Titles { get; set; }

    /// <summary>Name of the story, shown in the bar before the position ("Story 3 / 12 Slide").</summary>
    [Parameter] public string Label { get; set; } = "";

    /// <summary>Drawn behind the slide at the given index, edge to edge (artwork, most of the time).</summary>
    [Parameter] public RenderFragment<int>? Backdrop { get; set; }

    /// <summary>Extra buttons next to the contents button.</summary>
    [Parameter] public RenderFragment? Toolbar { get; set; }

    /// <summary>Fills the height its parent gives it instead of sizing to the slide.</summary>
    [Parameter] public bool Immersive { get; set; }

    [Parameter] public string AriaLabel { get; set; } = "";
    [Parameter] public string PreviousLabel { get; set; } = "";
    [Parameter] public string NextLabel { get; set; } = "";
    [Parameter] public string ContentsLabel { get; set; } = "";
    [Parameter] public string Class { get; set; } = "";

    private bool HasContents => Titles is { Count: > 0 };

    private string GetTitle(int index) =>
        Titles is not null && index >= 0 && index < Titles.Count ? Titles[index] : "";

    private string GetSegmentLabel(int index) =>
        string.IsNullOrEmpty(GetTitle(index)) ? $"{index + 1} / {Count}" : $"{index + 1} / {Count} - {GetTitle(index)}";

    private void ToggleContents() => _contentsOpen = !_contentsOpen;

    private Task SelectFromContentsAsync(int index)
    {
        _contentsOpen = false;
        return GoToAsync(index);
    }

    private Task PreviousAsync() => GoToAsync(Index - 1);

    private Task NextAsync() => GoToAsync(Index + 1);

    private async Task GoToAsync(int index)
    {
        if (index < 0 || index >= Count || index == Index)
            return;

        Index = index;
        await IndexChanged.InvokeAsync(index);
    }

    private void OnKeyDown(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
            _contentsOpen = false;
    }
}
