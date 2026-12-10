using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Common.Mappings;

public static class DiscoveryMappings
{
    /// <param name="catalogMediaId">The catalog media of the title, when the viewer may open it.</param>
    /// <param name="inCatalog">The server has the title, whoever may open it.</param>
    /// <param name="albums">For an artist: how many albums the request asked for, and how many arrived.</param>
    public static MediaRequestDto ToDto(
        this MediaRequest request,
        string? requestedByName,
        Guid? catalogMediaId = null,
        bool inCatalog = false,
        MediaRequestProgressDto? progress = null,
        (int Total, int Available) albums = default) =>
        new()
        {
            Id = request.Id,
            MediaType = request.MediaType,
            ExternalId = request.ExternalId,
            Title = request.Title,
            ReleaseYear = request.ReleaseYear,
            PosterUrl = request.PosterUrl,
            Subtitle = request.Subtitle,
            ReleaseKind = request.ReleaseKind,
            ReleaseKinds = request.MediaType == MediaType.MusicArtist ? MusicReleaseKinds.Split(request.ReleaseKinds) : [],
            FollowNewReleases = request.FollowNewReleases,
            SkipBackCatalog = request.SkipBackCatalog,
            AlbumCount = albums.Total,
            AvailableAlbumCount = albums.Available,
            Seasons = request.MediaType == MediaType.Serie ? request.SeasonNumbers : [],
            WholeSeries = request.MediaType == MediaType.Serie && (request.WholeSeries || request.Seasons is null),
            FromFollow = request.FromFollow,

            // An artist the catalog has says nothing about a request for its albums, nor a
            // series about a request for some of its seasons.
            Status = request.IsOpen && inCatalog && request.MediaType != MediaType.MusicArtist && request.Seasons is null
                ? MediaRequestStatus.Available
                : request.Status,
            RequestedByUserId = request.UserId,
            RequestedByName = requestedByName,
            Created = request.RequestedAt,
            DecidedAt = request.DecidedAt,
            DeclineReason = request.DeclineReason,
            FailureReason = request.FailureReason,
            Fulfiller = request.FulfillerName,
            CatalogMediaId = catalogMediaId,
            Progress = progress,
            DestinationLibraryId = request.DestinationLibraryId,
            DestinationLibraryTitle = request.DestinationLibrary?.Title,
            QualityProfileId = request.QualityProfileId,
            QualityProfileName = request.QualityProfileName
        };

    public static LibraryDestinationDto ToDto(this LibraryRequestDestination destination) =>
        new()
        {
            LibraryId = destination.LibraryId,
            ServiceId = destination.ServiceId,
            RootFolderPath = destination.RootFolderPath,
            QualityProfileId = destination.QualityProfileId,
            QualityProfileName = destination.QualityProfileName,
            MetadataProfileId = destination.MetadataProfileId,
            SeriesType = destination.SeriesType,
            IsDefault = destination.IsDefault
        };

    /// <param name="canStop">The viewer may stop the follow: its author or an administrator.</param>
    public static SerieFollowDto ToDto(this SerieFollow follow, string? userName, bool canStop) =>
        new()
        {
            Id = follow.Id,
            Kind = follow.Kind,
            ExternalId = follow.ExternalId,
            Title = follow.Title,
            PosterUrl = follow.PosterUrl,
            UserId = follow.UserId,
            UserName = userName,
            IsActive = follow.IsActive,
            Created = follow.Created,
            CanStop = canStop
        };

    /// <summary>
    /// What an account that is not an administrator reads: that the service refused, not what
    /// it answered, which can name an address of the network of the server.
    /// </summary>
    public static MediaRequestDto WithoutFailureDetail(this MediaRequestDto request) =>
        request with { FailureReason = null };

    /// <summary>
    /// What <paramref name="viewerId"/> may read of a request: an administrator reads who asked,
    /// the author reads that it is theirs, anybody else only reads where it stands.
    /// </summary>
    public static MediaRequestDto ForViewer(this MediaRequestDto request, Guid viewerId, bool isAdministrator)
    {
        var own = request.RequestedByUserId == viewerId;
        return own || isAdministrator
            ? request with { IsOwn = own }
            : request with
            {
                IsOwn = false,
                RequestedByUserId = Guid.Empty,
                RequestedByName = null,

                // Where another account sent its title is its own choice, and may be a library
                // hidden from the viewer.
                DestinationLibraryId = null,
                DestinationLibraryTitle = null,
                QualityProfileId = null,
                QualityProfileName = null
            };
    }

    /// <summary>What <paramref name="viewerId"/> may read of a follow, as for a request.</summary>
    public static SerieFollowDto ForViewer(this SerieFollowDto follow, Guid viewerId, bool isAdministrator)
    {
        var own = follow.UserId == viewerId;
        return own || isAdministrator
            ? follow with { IsOwn = own }
            : follow with { IsOwn = false, UserId = Guid.Empty, UserName = null };
    }

    /// <summary>
    /// For each artist request of <paramref name="requestIds"/>: how many albums it asked for,
    /// and how many of them the server has now.
    /// </summary>
    public static async Task<Dictionary<Guid, (int Total, int Available)>> CountAlbumsAsync(
        this IApplicationDbContext context, IReadOnlyCollection<Guid> requestIds, CancellationToken cancellationToken = default)
    {
        if (requestIds.Count == 0)
            return [];

        var rows = await context.MediaRequests
            .AsNoTracking()
            .Where(r => r.ParentRequestId != null && requestIds.Contains(r.ParentRequestId.Value))
            .GroupBy(r => new { ParentRequestId = r.ParentRequestId!.Value, r.Status })
            .Select(g => new { g.Key.ParentRequestId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.ParentRequestId)
            .ToDictionary(
                g => g.Key,
                g => (g.Sum(r => r.Count), g.Where(r => r.Status == MediaRequestStatus.Available).Sum(r => r.Count)));
    }
}
