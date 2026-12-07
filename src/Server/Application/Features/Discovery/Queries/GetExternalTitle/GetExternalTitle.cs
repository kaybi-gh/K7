using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;

/// <summary>
/// The page of a movie or a series as the provider knows it, with what the server knows about
/// it: in the catalog or not, in the watchlist, requested and how far the request is.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetExternalTitleQuery(MediaType MediaType, string ExternalId) : IRequest<ExternalTitleDetailsDto>;

public class GetExternalTitleQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver,
    MediaRequestQuotaService quotaService,
    MediaRequestProgressReader progressReader)
    : IRequestHandler<GetExternalTitleQuery, ExternalTitleDetailsDto>
{
    public async Task<ExternalTitleDetailsDto> Handle(GetExternalTitleQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        if (request.MediaType is not (MediaType.Movie or MediaType.Serie) || string.IsNullOrWhiteSpace(request.ExternalId))
            throw new NotFoundException(request.ExternalId ?? string.Empty, nameof(ExternalTitle));

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.CanBrowse)
            throw new ForbiddenAccessException();

        var details = await catalog.GetDetailsAsync(request.MediaType, request.ExternalId, cancellationToken)
            ?? throw new NotFoundException(request.ExternalId, nameof(ExternalTitle));

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException();

        var key = new ExternalTitleKey(request.MediaType, request.ExternalId);
        var states = await stateResolver.ResolveAsync(
            catalog.ProviderName, [key], userId, currentUser.SharedProfileId, cancellationToken);
        var summary = ExternalTitleStateResolver.ToDto(details.Title, states);
        var inCatalog = states.IsInCatalog(key);

        MediaRequestDto? requestDto = null;
        if (states.Requests.TryGetValue(key, out var mediaRequest))
        {
            var requesterName = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == mediaRequest.UserId)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(cancellationToken);

            var progress = inCatalog ? null : await progressReader.GetAsync(mediaRequest, cancellationToken);
            requestDto = mediaRequest.ToDto(requesterName, summary.CatalogMediaId, inCatalog, progress);
        }

        var quotaRemaining = access.Requests
            ? await quotaService.GetRemainingAsync(userId, request.MediaType, access, cancellationToken)
            : null;

        var canRequest = access.Requests
            && !inCatalog
            && mediaRequest is not { IsOpen: true }
            && quotaRemaining is not 0;

        return new ExternalTitleDetailsDto
        {
            MediaType = summary.MediaType,
            ExternalId = summary.ExternalId,
            Title = summary.Title,
            ReleaseYear = summary.ReleaseYear,
            PosterUrl = summary.PosterUrl,
            BackdropUrl = summary.BackdropUrl,
            Overview = summary.Overview,
            Rating = summary.Rating,
            CatalogMediaId = summary.CatalogMediaId,
            InWatchlist = summary.InWatchlist,
            RequestStatus = summary.RequestStatus,
            Genres = details.Genres,
            ContentRating = details.ContentRating,
            RuntimeMinutes = details.RuntimeMinutes,
            Tagline = details.Tagline,
            Trailers = details.Trailers?.Select(trailer => trailer.ToTrailerDto()).ToList() ?? [],
            Request = requestDto,
            CanRequest = canRequest,
            QuotaRemaining = quotaRemaining
        };
    }
}
