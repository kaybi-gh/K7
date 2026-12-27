using K7.Clients.Shared.Models;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class TopTracks
{
    private const int CardCount = 3;

    /// <summary>Three cards, then two columns of four lines: a full block.</summary>
    public const int MaxCount = 11;

    /// <summary>What fits in the height of a shelf of a TV feed.</summary>
    private const int ShelfCount = 7;

    private IReadOnlyList<TopTrackViewModel> _shown = [];

    /// <summary>The ranking, best first. What does not fill the block is left out.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<TopTrackViewModel> Tracks { get; set; } = [];

    /// <summary>Names the album under the title instead of the artist: the page is the one of the artist.</summary>
    [Parameter] public bool AlbumNames { get; set; }

    /// <summary>
    /// A shelf of a TV feed: two lines per column, and no button. The first card plays the same
    /// thing, and the remote lands on it.
    /// </summary>
    [Parameter] public bool Shelf { get; set; }

    /// <summary>The ranking is the page: every track shows, even when the last one stands alone, and the
    /// title and the play button are those of the page.</summary>
    [Parameter] public bool Whole { get; set; }

    [Parameter] public string? Class { get; set; }

    /// <summary>Plays the ranking from this track.</summary>
    [Parameter] public EventCallback<TopTrackViewModel> OnPlay { get; set; }

    protected override void OnParametersSet() =>
        _shown = Whole ? Tracks : Tracks.Take(FullCount(Tracks.Count, Shelf ? ShelfCount : MaxCount)).ToList();

    /// <summary>The most tracks that fill the cards, then both columns to the same height.</summary>
    internal static int FullCount(int available, int max = MaxCount)
    {
        var count = Math.Min(available, max);
        return count <= CardCount ? count : count - (count - CardCount) % 2;
    }
}
