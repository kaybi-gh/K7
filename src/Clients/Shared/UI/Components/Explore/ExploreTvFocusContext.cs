using K7.Clients.Shared.Models;

namespace K7.Clients.Shared.UI.Components.Explore;

public sealed class ExploreTvFocusContext
{
    public required Action<MediaCardViewModel> OnItemFocused { get; init; }

    /// <summary>The first title of the first shelf: the hero opens on it.</summary>
    public required Action<MediaCardViewModel> TrySetInitialItem { get; init; }

    /// <summary>
    /// The first title of another shelf, for a first shelf without any title. A shelf can load
    /// before the first one: its title waits, or the hero would show it then switch.
    /// </summary>
    public required Action<MediaCardViewModel> SetFallbackItem { get; init; }

    /// <summary>The first shelf has no title: the hero can open on the fallback.</summary>
    public required Action NotifyFirstShelfEmpty { get; init; }

    public bool UseDetailedFeed { get; init; }
}
