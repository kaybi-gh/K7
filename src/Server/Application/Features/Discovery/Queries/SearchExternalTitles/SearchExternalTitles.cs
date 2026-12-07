using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.SearchExternalTitles;

/// <summary>Searches movies and series at the provider, the ones the server has included.</summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record SearchExternalTitlesQuery(string Query) : IRequest<IReadOnlyList<ExternalTitleDto>>;

public class SearchExternalTitlesQueryHandler(
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver)
    : IRequestHandler<SearchExternalTitlesQuery, IReadOnlyList<ExternalTitleDto>>
{
    public const int MinQueryLength = 2;
    public const int MaxQueryLength = 200;
    private const int MaxResults = 30;

    public async Task<IReadOnlyList<ExternalTitleDto>> Handle(SearchExternalTitlesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Discover && !access.Requests)
            throw new ForbiddenAccessException();

        var query = request.Query?.Trim() ?? string.Empty;
        if (query.Length < MinQueryLength)
            return [];

        if (query.Length > MaxQueryLength)
            query = query[..MaxQueryLength];

        var found = await catalog.SearchAsync(query, cancellationToken);
        var allowed = await catalog.FilterAsync(found, access.AgeGate, MaxResults, cancellationToken);
        return await stateResolver.ToDtosAsync(
            catalog.ProviderName, allowed, userId, currentUser.SharedProfileId, cancellationToken);
    }
}
