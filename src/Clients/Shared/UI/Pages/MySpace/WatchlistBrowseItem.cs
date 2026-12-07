using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Clients.Shared.UI.Pages.MySpace;

/// <summary>One card of the watchlist page: a title kept in the watchlist, or a request.</summary>
public sealed record WatchlistBrowseItem
{
    public required Guid Id { get; init; }
    public required MediaType MediaType { get; init; }
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? ReleaseYear { get; init; }

    /// <summary>The artist of an album.</summary>
    public string? Subtitle { get; init; }
    public string? PosterUrl { get; init; }
    public Guid? CatalogMediaId { get; init; }
    public MediaRequestStatus? RequestStatus { get; init; }

    /// <summary>Set on the card of a request.</summary>
    public MediaRequestDto? Request { get; init; }

    public static WatchlistBrowseItem From(WatchlistItemDto item) => new()
    {
        Id = item.Id,
        MediaType = item.MediaType,
        ExternalId = item.ExternalId,
        Title = item.Title,
        ReleaseYear = item.ReleaseYear,
        Subtitle = item.Subtitle,
        PosterUrl = item.PosterUrl,
        CatalogMediaId = item.CatalogMediaId,
        RequestStatus = IsThere(item.MediaType, item.CatalogMediaId) ? MediaRequestStatus.Available : item.RequestStatus
    };

    public static WatchlistBrowseItem From(MediaRequestDto request) => new()
    {
        Id = request.Id,
        MediaType = request.MediaType,
        ExternalId = request.ExternalId,
        Title = request.Title,
        ReleaseYear = request.ReleaseYear,
        Subtitle = request.Subtitle,
        PosterUrl = request.PosterUrl,
        CatalogMediaId = request.CatalogMediaId,
        RequestStatus = IsThere(request.MediaType, request.CatalogMediaId) ? MediaRequestStatus.Available : request.Status,
        Request = request
    };

    // The server having an artist says nothing of the albums that were asked for: the state
    // of the request stays the one to show.
    private static bool IsThere(MediaType mediaType, Guid? catalogMediaId) =>
        catalogMediaId is not null && mediaType != MediaType.MusicArtist;
}
