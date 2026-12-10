using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetExternalPerson;

/// <summary>
/// The page of a person as the provider of the movies and the series knows them, whether the
/// server has them or not: who they are, and the titles they made or played in with what the
/// server knows about each. The titles the account may not see are left out.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetExternalPersonQuery(string ExternalId) : IRequest<ExternalPersonDto>;

public class GetExternalPersonQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver)
    : IRequestHandler<GetExternalPersonQuery, ExternalPersonDto>
{
    public const int MaxTitles = 40;

    public async Task<ExternalPersonDto> Handle(GetExternalPersonQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        if (string.IsNullOrWhiteSpace(request.ExternalId))
            throw new NotFoundException(request.ExternalId ?? string.Empty, nameof(ExternalPerson));

        // A person of the provider plays in movies and series: the page needs one of them in Discover.
        var access = await accessService.GetAsync(cancellationToken);
        if (!access.CanDiscover(MediaType.Movie) && !access.CanDiscover(MediaType.Serie))
            throw new ForbiddenAccessException();

        var person = await catalog.GetPersonAsync(request.ExternalId, cancellationToken);
        if (person is null || person.Adult)
            throw new NotFoundException(request.ExternalId, nameof(ExternalPerson));

        var titles = (await catalog.GetPersonTitlesAsync(request.ExternalId, cancellationToken))
            .Where(title => access.CanDiscover(title.MediaType))
            .ToList();
        var allowed = await catalog.FilterAsync(titles, access.AgeGate, MaxTitles, cancellationToken);
        var catalogPersons = await context.FindCatalogPersonIdsAsync(catalog.ProviderName, [person.ExternalId], cancellationToken);

        return new ExternalPersonDto
        {
            ExternalId = person.ExternalId,
            Name = person.Name,
            PictureUrl = person.PictureUrl,
            Biography = person.Biography,
            Birthday = person.Birthday,
            Deathday = person.Deathday,
            BirthPlace = person.BirthPlace,
            CatalogPersonId = catalogPersons.TryGetValue(person.ExternalId, out var personId) ? personId : null,
            Titles = await stateResolver.ToDtosAsync(
                catalog.ProviderName, allowed, userId, currentUser.SharedProfileId, cancellationToken, requestOffers: true)
        };
    }
}
