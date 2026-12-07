using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Common.Mappings;

public static class DiscoveryMappings
{
    /// <param name="catalogMediaId">The catalog media of the title, when the viewer may open it.</param>
    /// <param name="inCatalog">The server has the title, whoever may open it.</param>
    public static MediaRequestDto ToDto(
        this MediaRequest request,
        string? requestedByName,
        Guid? catalogMediaId = null,
        bool inCatalog = false,
        MediaRequestProgressDto? progress = null) =>
        new()
        {
            Id = request.Id,
            MediaType = request.MediaType,
            ExternalId = request.ExternalId,
            Title = request.Title,
            ReleaseYear = request.ReleaseYear,
            PosterUrl = request.PosterUrl,
            Status = request.IsOpen && inCatalog ? MediaRequestStatus.Available : request.Status,
            RequestedByUserId = request.UserId,
            RequestedByName = requestedByName,
            Created = request.RequestedAt,
            DecidedAt = request.DecidedAt,
            DeclineReason = request.DeclineReason,
            FailureReason = request.FailureReason,
            Fulfiller = request.FulfillerName,
            CatalogMediaId = catalogMediaId,
            Progress = progress
        };

    public static WatchlistItemDto ToDto(
        this WatchlistItem item,
        Guid? catalogMediaId = null,
        MediaRequestStatus? requestStatus = null) =>
        new()
        {
            Id = item.Id,
            MediaType = item.MediaType,
            ExternalId = item.ExternalId,
            Title = item.Title,
            ReleaseYear = item.ReleaseYear,
            PosterUrl = item.PosterUrl,
            AddedAt = item.AddedAt,
            CatalogMediaId = catalogMediaId,
            RequestStatus = requestStatus
        };
}
