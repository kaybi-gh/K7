using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Common.Interfaces;

public sealed record FulfillmentTarget(
    MediaType MediaType,
    string Title,
    int? ReleaseYear,
    string? TmdbId,
    string? TvdbId,
    string? ImdbId,
    string? MusicBrainzArtistId = null,
    string? MusicBrainzReleaseGroupId = null,
    string? ArtistName = null);

/// <param name="State">One of <c>MediaRequestProgressStates</c>.</param>
/// <param name="Percent">From 0 to 100. Null when the service gives no figure.</param>
public sealed record FulfillmentProgress(string State, double? Percent, DateTimeOffset? EstimatedCompletion);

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
}

/// <summary>Gives the service the settings name for a kind of title, ready to use.</summary>
public interface IMediaRequestFulfillerSource
{
    /// <summary>The service chosen for <paramref name="mediaType"/>. Null when none is chosen or it is not ready.</summary>
    Task<IMediaRequestFulfiller?> FindForAsync(MediaType mediaType, CancellationToken cancellationToken = default);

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

    bool Supports(MediaType mediaType);

    /// <summary>False when the administrator did not set the service up: nothing is sent.</summary>
    Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default);

    /// <summary>Hands the title over and returns its identifier at the service. Throws when the service refuses.</summary>
    Task<string> SubmitAsync(FulfillmentTarget target, CancellationToken cancellationToken = default);

    /// <summary>Null when the service no longer knows the reference.</summary>
    Task<FulfillmentProgress?> GetProgressAsync(string reference, CancellationToken cancellationToken = default);
}
