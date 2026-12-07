using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.SearchExternalTitles;

/// <summary>
/// Searches movies and series at their provider, or artists and albums at the music one when
/// <paramref name="Music"/> is set. The titles the server has are included.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record SearchExternalTitlesQuery(string Query, bool Music = false) : IRequest<IReadOnlyList<ExternalTitleDto>>;

public class SearchExternalTitlesQueryHandler(
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalMusicCatalogService music,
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

        // A kind of title is searched when it is suggested or can be asked for.
        bool Searches(MediaType mediaType) => access.CanDiscover(mediaType) || access.CanRequest(mediaType);
        if (request.Music ? !Searches(MediaType.MusicAlbum) : !Searches(MediaType.Movie) && !Searches(MediaType.Serie))
            return [];

        var found = request.Music
            ? await music.SearchAsync(query, cancellationToken)
            : await catalog.SearchAsync(query, cancellationToken);
        found = [.. found.Where(title => Searches(title.MediaType))];
        var allowed = await catalog.FilterAsync(found, access.AgeGate, MaxResults, cancellationToken);
        return await stateResolver.ToDtosAsync(
            request.Music ? music.ProviderName : catalog.ProviderName,
            allowed,
            userId,
            currentUser.SharedProfileId,
            cancellationToken);
    }
}
