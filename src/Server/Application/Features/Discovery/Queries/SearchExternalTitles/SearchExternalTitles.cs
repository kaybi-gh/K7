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
/// <paramref name="Music"/> is set. The titles the server has are included. A query that is an
/// <see cref="ExternalIdentifierReference"/> gives the title it names instead.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record SearchExternalTitlesQuery(string Query, bool Music = false) : IRequest<IReadOnlyList<ExternalTitleDto>>;

public class SearchExternalTitlesQueryHandler(
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalMusicCatalogService music,
    ExternalIdentifierLookup identifiers,
    ExternalTitleStateResolver stateResolver)
    : IRequestHandler<SearchExternalTitlesQuery, IReadOnlyList<ExternalTitleDto>>
{
    public const int MinQueryLength = 2;
    public const int MaxQueryLength = 200;
    private const int MaxResults = 30;

    private static readonly MediaType[] _mediaTypes =
        [MediaType.Movie, MediaType.Serie, MediaType.MusicArtist, MediaType.MusicAlbum];

    public async Task<IReadOnlyList<ExternalTitleDto>> Handle(SearchExternalTitlesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Discover)
            throw new ForbiddenAccessException();

        var query = request.Query?.Trim() ?? string.Empty;
        if (query.Length < MinQueryLength)
            return [];

        // A kind of title is searched when it is suggested: the page of what is found needs it.
        bool Searches(MediaType mediaType) => access.CanDiscover(mediaType);
        if (request.Music ? !Searches(MediaType.MusicAlbum) : !Searches(MediaType.Movie) && !Searches(MediaType.Serie))
            return [];

        var found = await FindAsync(query, request.Music, [.. _mediaTypes.Where(Searches)], cancellationToken);
        found = [.. found.Where(title => Searches(title.MediaType))];
        var allowed = await catalog.FilterAsync(found, access.AgeGate, MaxResults, cancellationToken);
        return await stateResolver.ToDtosAsync(
            request.Music ? music.ProviderName : catalog.ProviderName,
            allowed,
            userId,
            currentUser.SharedProfileId,
            cancellationToken,
            requestOffers: true);
    }

    private async Task<IReadOnlyList<ExternalTitle>> FindAsync(
        string query, bool searchesMusic, IReadOnlyCollection<MediaType> mediaTypes, CancellationToken cancellationToken)
    {
        // The page asks for movies and series, and for music, with the same text: an identifier
        // belongs to one of the two, and the other has nothing to search.
        if (ExternalIdentifierReference.TryParse(query, out var reference))
            return reference.IsMusic == searchesMusic
                ? await identifiers.FindAsync(reference, mediaTypes, cancellationToken)
                : [];

        // Only a name is cut: the address of a page can be long.
        if (query.Length > MaxQueryLength)
            query = query[..MaxQueryLength];

        return searchesMusic
            ? await music.SearchAsync(query, cancellationToken)
            : await catalog.SearchAsync(query, cancellationToken);
    }
}
