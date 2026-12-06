using K7.Shared.Dtos;

namespace K7.Server.Application.Common.Interfaces;

/// <summary>
/// One affinity of a user. <paramref name="Weight"/> is signed: negative when the user rated the
/// supporting titles low. <paramref name="Key"/> is the tag, person or artist id, or the decade.
/// <paramref name="Domain"/> keeps video and music apart: the same genre or decade is one
/// affinity in each.
/// </summary>
public sealed record TasteAffinity(
    TasteAffinityKind Kind,
    Guid? EntityId,
    string Key,
    string DisplayName,
    double Weight,
    int ItemCount,
    TasteDomain Domain = TasteDomain.Video);

/// <summary>
/// The taste of a user. <paramref name="ConsumedMediaIds"/> holds the movies, series and albums
/// the user already played, so that recommendations can leave them out.
/// </summary>
public sealed record TasteProfile(
    IReadOnlyList<TasteAffinity> Affinities,
    IReadOnlySet<Guid> ConsumedMediaIds,
    int SampleSize,
    DateTimeOffset GeneratedAt)
{
    public static TasteProfile Empty { get; } = new([], new HashSet<Guid>(), 0, DateTimeOffset.MinValue);

    /// <summary>Movies and series among <see cref="SampleSize"/>.</summary>
    public int VideoSampleSize { get; init; }

    /// <summary>Albums among <see cref="SampleSize"/>.</summary>
    public int MusicSampleSize { get; init; }

    /// <summary>Track plays behind the albums of <see cref="MusicSampleSize"/>.</summary>
    public int MusicPlayCount { get; init; }
}

public interface ITasteProfileService
{
    /// <summary>
    /// Builds the taste profile of a user from playback state and ratings. The result is cached
    /// for a short time, so it can be read from several places in one request.
    /// </summary>
    Task<TasteProfile> GetAsync(Guid userId, CancellationToken cancellationToken = default);
}
