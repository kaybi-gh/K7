using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Common.Interfaces;

/// <param name="Seasons">For a series: the seasons to fetch. Null for the whole series, the seasons to come included.</param>
/// <param name="MusicBrainzReleaseId">For an album: the edition to look for first. Another edition of the album is still taken.</param>
public sealed record FulfillmentTarget(
    MediaType MediaType,
    string Title,
    int? ReleaseYear,
    string? TmdbId,
    string? TvdbId,
    string? ImdbId,
    string? MusicBrainzArtistId = null,
    string? MusicBrainzReleaseGroupId = null,
    string? ArtistName = null,
    IReadOnlyList<int>? Seasons = null,
    string? MusicBrainzReleaseId = null);

/// <param name="State">One of <c>MediaRequestProgressStates</c>.</param>
/// <param name="Percent">From 0 to 100. Null when the service gives no figure.</param>
/// <param name="Seasons">For a series: where each season stands, specials aside. Null for any other title.</param>
public sealed record FulfillmentProgress(
    string State,
    double? Percent,
    DateTimeOffset? EstimatedCompletion,
    IReadOnlyList<FulfillmentSeasonProgress>? Seasons = null);

/// <summary>Where one season of a series stands at the service.</summary>
/// <param name="EpisodeCount">The episodes the service expects (aired and monitored, or already there).</param>
/// <param name="EpisodeFileCount">The episodes it has a file of.</param>
/// <param name="DownloadingCount">The episodes in its download queue.</param>
/// <param name="State">One of <c>MediaRequestProgressStates</c>.</param>
/// <param name="Percent">The share of the season there, the episodes being downloaded counted for their part.</param>
public sealed record FulfillmentSeasonProgress(
    int SeasonNumber,
    int EpisodeCount,
    int EpisodeFileCount,
    int DownloadingCount,
    string State,
    double? Percent,
    DateTimeOffset? EstimatedCompletion);

/// <summary>
/// How K7 talks to one kind of service (<see cref="MediaServiceKinds"/>). A driver holds no
/// settings: it is given the connection the administrator set up each time.
/// </summary>
public interface IMediaServiceDriver
{
    string Kind { get; }

    /// <summary>False when the connection or what the kind of title needs is not filled in.</summary>
    bool IsReady(MediaServiceDto service, MediaServiceRouteDto route);

    /// <summary>Hands the title over and returns its identifier at the service. Throws when the service refuses.</summary>
    Task<string> SubmitAsync(
        MediaServiceDto service, MediaServiceRouteDto route, FulfillmentTarget target, CancellationToken cancellationToken = default);

    /// <summary>Null when the service no longer knows the reference.</summary>
    Task<FulfillmentProgress?> GetProgressAsync(MediaServiceDto service, string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// The titles the service watches for on its own and has no file of yet, by the identifier
    /// of the metadata provider of K7. Throws when the service does not answer.
    /// </summary>
    Task<IReadOnlyList<MediaServiceTitle>> ReadWantedAsync(MediaServiceDto service, CancellationToken cancellationToken = default);
}

/// <summary>A title of the library of a service, named as K7 names it: TMDb id for a movie or a series, MusicBrainz release group for an album.</summary>
public sealed record MediaServiceTitle(MediaType MediaType, string ExternalId);

/// <summary>Gives the service the settings name for a kind of title, ready to use.</summary>
public interface IMediaRequestFulfillerSource
{
    /// <summary>
    /// The service of the destination of <paramref name="libraryId"/>, or of the default
    /// destination of the type when no library is named. A library named that has no destination
    /// (any more) gives null, never the default: the request waits for an administrator. Null
    /// too when the type has no destination or its service is not ready: the request is then
    /// handled by hand. <paramref name="qualityProfileId"/> replaces the profile of the
    /// destination of the library named.
    /// </summary>
    Task<IMediaRequestFulfiller?> FindForAsync(
        MediaType mediaType, Guid? libraryId = null, int? qualityProfileId = null, CancellationToken cancellationToken = default);

    /// <summary>The service a request was handed to, by the name stored on it. Null when it was removed.</summary>
    Task<IMediaRequestFulfiller?> FindByNameAsync(string name, CancellationToken cancellationToken = default);
}

/// <summary>
/// A service that fetches the titles of approved requests. K7 hands the request over and reads
/// its progress: it never talks to an indexer or a download client itself.
/// </summary>
public interface IMediaRequestFulfiller
{
    /// <summary>Stored on the request, so its progress is read at the same service later: the id of the service.</summary>
    string Name { get; }

    /// <summary>The library whose destination this is. Null when found by name, to read a progress.</summary>
    Guid? LibraryId => null;

    bool Supports(MediaType mediaType);

    /// <summary>Hands the title over and returns its identifier at the service. Throws when the service refuses.</summary>
    Task<string> SubmitAsync(FulfillmentTarget target, CancellationToken cancellationToken = default);

    /// <summary>Null when the service no longer knows the reference.</summary>
    Task<FulfillmentProgress?> GetProgressAsync(string reference, CancellationToken cancellationToken = default);
}
