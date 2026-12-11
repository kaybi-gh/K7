using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetSerieRequestOptions;

/// <summary>
/// What the page of a series of the catalog needs to ask for the seasons the server misses and
/// to show its follows: the series as the provider knows it, found by the identifier the
/// catalog stores. Answered 404 when the series is not in the catalog, has no identifier of
/// the provider, or the provider does not know it; 403 when the account may not ask for series.
/// Completing a series the server has is an action of the catalog: it needs the requests of
/// series, not Discover (<see cref="DiscoveryAccess.CanCompleteSerie"/>).
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetSerieRequestOptionsQuery(Guid SerieId) : IRequest<SerieRequestOptionsDto>;

public class GetSerieRequestOptionsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    IMediaAccessGuard accessGuard,
    ExternalCatalogService catalog,
    SerieRequestOptionsService serieOptions,
    RequestDestinationService destinations,
    MediaRequestPolicyService policyService)
    : IRequestHandler<GetSerieRequestOptionsQuery, SerieRequestOptionsDto>
{
    public async Task<SerieRequestOptionsDto> Handle(GetSerieRequestOptionsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        // A series of the catalog is completed from the catalog: Discover need not be on.
        if (!access.CanCompleteSerie)
            throw new ForbiddenAccessException();

        await accessGuard.EnsureAccessAsync(request.SerieId, cancellationToken);

        var providerName = catalog.GetProviderName(MediaType.Serie);
        var externalId = await context.Medias
            .OfType<Serie>()
            .AsNoTracking()
            .Where(s => s.Id == request.SerieId)
            .SelectMany(s => s.ExternalIds)
            .Where(e => e.ProviderName == providerName)
            .Select(e => e.Value)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(request.SerieId.ToString(), nameof(Serie));

        var details = await catalog.GetDetailsAsync(MediaType.Serie, externalId, cancellationToken)
            ?? throw new NotFoundException(externalId, nameof(ExternalTitle));

        var options = await serieOptions.BuildAsync(
            userId, currentUser.IsInRole(Roles.Administrator), access, details, cancellationToken);

        var choice = await destinations.GetChoiceAsync(userId, MediaType.Serie, providerName, externalId, cancellationToken: cancellationToken);

        return new SerieRequestOptionsDto
        {
            ExternalId = externalId,
            Title = details.Title.Title,
            Seasons = options.Seasons,
            Follows = options.Follows,
            RequestRights = options.Rights,
            QuotaRemaining = options.QuotaRemaining,
            CanRequest = options.CanRequest && !choice.Blocked,
            Destinations = choice.Libraries,
            CanChooseProfile = choice.Libraries.Count > 0 && await policyService.MayChooseProfileAsync(userId, access, cancellationToken)
        };
    }
}
