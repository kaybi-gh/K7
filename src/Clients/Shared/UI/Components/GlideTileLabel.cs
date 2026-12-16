using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// A tile of the glide of <see cref="K7VirtualGrid{TItem}"/> (held D-pad key): the title shown
/// on it and the initial of its sort title, the letter shown while the list is sorted by title.
/// </summary>
public sealed class GlideTileLabel
{
    public string? Title { get; set; }
    public string? Initial { get; set; }

    public static GlideTileLabel For(string? title, string? sortTitle) => new()
    {
        Title = title,
        Initial = BrowseAlphabetJump.InitialOf(BrowseAlphabetJump.GetSortTitle(sortTitle, title))
    };
}
