using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Common.Mappings;

public static class DiscoveryMappings
{
    /// <param name="catalogMediaId">The catalog media of the title, when the viewer may open it.</param>
    /// <param name="inCatalog">The server has the title, whoever may open it.</param>
    /// <param name="albums">For an artist: how many albums the request asked for, and how many arrived.</param>
    /// <param name="decidedByName">The name of the account that decided, for the administrators.</param>
    /// <param name="names">
    /// The names of the accounts of the request (<see cref="Services.AccountNameResolver"/>), for the
    /// accounts waiting for it; without it, their display name.
    /// </param>
    /// <remarks>
    /// The accounts waiting for it are read from <see cref="MediaRequest.Participants"/> as
    /// loaded: a query that lists requests includes them.
    /// </remarks>
    public static MediaRequestDto ToDto(
        this MediaRequest request,
        string? requestedByName,
        Guid? catalogMediaId = null,
        bool inCatalog = false,
        MediaRequestProgressDto? progress = null,
        (int Total, int Available) albums = default,
        string? decidedByName = null,
        IReadOnlyDictionary<Guid, string>? names = null)
    {
        var requesters = RequestersOf(request, requestedByName, names);
        return new()
        {
            Id = request.Id,
            MediaType = request.MediaType,
            ExternalId = request.ExternalId,
            Title = request.Title,
            ReleaseYear = request.ReleaseYear,
            PosterUrl = MediaRequestPoster.DisplayUrlOf(request),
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
            RequesterCount = requesters.Count,
            Requesters = requesters,
            Created = request.RequestedAt,
            DecidedAt = request.DecidedAt,
            Approval = request.Status is MediaRequestStatus.Approved or MediaRequestStatus.Available or MediaRequestStatus.Failed
                ? request.Approval
                : null,
            DecidedByName = decidedByName,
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
    }

    /// <summary>
    /// The request with the names <paramref name="names"/> gives its accounts (author, accounts
    /// waiting, the one that decided), as <see cref="Services.AccountNameResolver.AccountsOf"/> lists them.
    /// </summary>
    public static MediaRequestDto ToDto(
        this MediaRequest request,
        IReadOnlyDictionary<Guid, string> names,
        Guid? catalogMediaId = null,
        bool inCatalog = false,
        MediaRequestProgressDto? progress = null,
        (int Total, int Available) albums = default) =>
        request.ToDto(
            names.GetValueOrDefault(request.UserId),
            catalogMediaId,
            inCatalog,
            progress,
            albums,
            request.DecidedByUserId is { } deciderId ? names.GetValueOrDefault(deciderId) : null,
            names);

    // The lead first (it may predate its own row), then the others as they joined.
    private static List<MediaRequestRequesterDto> RequestersOf(
        MediaRequest request, string? requestedByName, IReadOnlyDictionary<Guid, string>? names)
    {
        string? NameOf(MediaRequestParticipant participant) =>
            names?.GetValueOrDefault(participant.UserId)
            ?? (string.IsNullOrWhiteSpace(participant.User?.DisplayName) ? null : participant.User.DisplayName);

        var lead = request.Participants.FirstOrDefault(p => p.UserId == request.UserId);
        var requesters = new List<MediaRequestRequesterDto>
        {
            new()
            {
                UserId = request.UserId,
                Name = requestedByName ?? (lead is null ? null : NameOf(lead)),
                JoinedAt = lead?.JoinedAt ?? request.RequestedAt
            }
        };
        requesters.AddRange(request.Participants
            .Where(p => p.UserId != request.UserId)
            .OrderBy(p => p.JoinedAt)
            .Select(p => new MediaRequestRequesterDto { UserId = p.UserId, Name = NameOf(p), JoinedAt = p.JoinedAt }));
        return requesters;
    }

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
    /// the accounts waiting for it read that it is theirs too, anybody else only reads where it
    /// stands and how many accounts wait. Nobody but an administrator reads the name or the id
    /// of another account, nor what accepted the request.
    /// </summary>
    public static MediaRequestDto ForViewer(this MediaRequestDto request, Guid viewerId, bool isAdministrator)
    {
        var author = request.RequestedByUserId == viewerId;
        var own = author || request.Requesters.Any(r => r.UserId == viewerId);
        if (isAdministrator)
            return request with { IsOwn = own };

        return author
            ? request with { IsOwn = true, Requesters = [], Approval = null, DecidedByName = null }
            : request with
            {
                IsOwn = own,
                RequestedByUserId = own ? viewerId : Guid.Empty,
                RequestedByName = null,
                Requesters = [],
                Approval = null,
                DecidedByName = null,

                // Where another account sent its title is its own choice, and may be a library
                // hidden from the viewer, even when the viewer added its voice.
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
