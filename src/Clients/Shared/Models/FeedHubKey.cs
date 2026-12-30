namespace K7.Clients.Shared.Models;

public enum FeedHubKind
{
    Home,

    /// <summary>The cards of Explore (<c>/explore</c>).</summary>
    Explore,

    LibraryGroup,
    ExploreGroup,

    /// <summary>The Discover page (<c>/discover</c>), its tabs and its search in the query.</summary>
    Discover,

    /// <summary>The Browse view of Discover (<c>/discover/browse</c>), its filters in the query.</summary>
    DiscoverBrowse,

    /// <summary>The page of an artist outside the catalog (<c>/discover/artists/{id}</c>).</summary>
    DiscoverArtist
}

/// <summary>
/// A page kept mounted across navigation. <see cref="GroupId"/> names the group of a library
/// page, or the MusicBrainz identifier of an artist.
/// </summary>
public readonly record struct FeedHubKey(FeedHubKind Kind, Guid? GroupId = null)
{
    public static FeedHubKey Home { get; } = new(FeedHubKind.Home);

    public static FeedHubKey Explore { get; } = new(FeedHubKind.Explore);

    public static FeedHubKey Discover { get; } = new(FeedHubKind.Discover);

    public static FeedHubKey DiscoverBrowse { get; } = new(FeedHubKind.DiscoverBrowse);

    public static FeedHubKey ForLibraryGroup(Guid groupId) => new(FeedHubKind.LibraryGroup, groupId);

    public static FeedHubKey ForExploreGroup(Guid groupId) => new(FeedHubKind.ExploreGroup, groupId);

    public static FeedHubKey ForDiscoverArtist(Guid artistId) => new(FeedHubKind.DiscoverArtist, artistId);
}
