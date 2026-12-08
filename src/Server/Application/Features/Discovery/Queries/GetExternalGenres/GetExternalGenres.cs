using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetExternalGenres;

/// <summary>The genres the Browse view of Discover can narrow movies, series or albums to.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetExternalGenresQuery(MediaType MediaType) : IRequest<IReadOnlyList<ExternalGenreDto>>;

public class GetExternalGenresQueryHandler(IDiscoveryAccessService accessService, ExternalCatalogService catalog)
    : IRequestHandler<GetExternalGenresQuery, IReadOnlyList<ExternalGenreDto>>
{
    public async Task<IReadOnlyList<ExternalGenreDto>> Handle(GetExternalGenresQuery request, CancellationToken cancellationToken)
    {
        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Discover)
            throw new ForbiddenAccessException();

        if (!ExternalBrowseRules.IsBrowsable(request.MediaType) || !access.CanDiscover(request.MediaType))
            return [];

        var genres = await catalog.GetGenresAsync(request.MediaType, cancellationToken);
        return genres.Select(g => new ExternalGenreDto { Id = g.Id, Name = g.Name }).ToList();
    }
}
