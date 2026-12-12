using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;

namespace K7.Server.Application.Features.Discovery.Queries.GetSerieLinkedMovies;

/// <summary>
/// The movies of a series, as TheTVDB lists them among its specials, each with where it stands
/// for the account: in a library of movies, among the specials of the series, asked for, or
/// not on the server. One the account may not open is listed only when Discover of movies is
/// on for it, so that the card leads somewhere: the page of the movie, where it can be asked for.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetSerieLinkedMoviesQuery(Guid SerieId) : IRequest<IReadOnlyList<ExternalTitleDto>>;

public class GetSerieLinkedMoviesQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MediaAccessFilter mediaAccessFilter,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver,
    IPlaybackBookmarkService bookmarkService)
    : IRequestHandler<GetSerieLinkedMoviesQuery, IReadOnlyList<ExternalTitleDto>>
{
    public async Task<IReadOnlyList<ExternalTitleDto>> Handle(GetSerieLinkedMoviesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var serie = await mediaAccessFilter.ApplyAllAsync(
            context.Medias.AsNoTracking().Where(m => m.Id == request.SerieId && m is Serie),
            userId,
            currentUser.SharedProfileId,
            cancellationToken);
        if (!await serie.AnyAsync(cancellationToken))
            throw new NotFoundException(request.SerieId.ToString(), nameof(Serie));

        var linked = await context.SerieLinkedMovies
            .AsNoTracking()
            .Where(m => m.SerieId == request.SerieId)
            .OrderBy(m => m.SpecialEpisodeNumber)
            .ToListAsync(cancellationToken);
        if (linked.Count == 0)
            return [];

        var access = await accessService.GetAsync(cancellationToken);
        var titles = new List<ExternalTitle>(linked.Count);
        foreach (var movie in linked)
        {
            // The answer of the provider is kept a day: a series page does not ask it each time.
            var details = await catalog.GetDetailsAsync(MediaType.Movie, movie.TmdbMovieId, cancellationToken);
            if (details is not null && !catalog.IsAllowed(details, access.AgeGate))
                continue;

            titles.Add(details?.Title ?? new ExternalTitle(
                MediaType.Movie,
                movie.TmdbMovieId,
                movie.Title ?? movie.TmdbMovieId,
                ReleaseYear: null,
                PosterUrl: null,
                BackdropUrl: null,
                Overview: null,
                Rating: null));
        }

        var canDiscover = access.CanDiscover(MediaType.Movie);
        var dtos = await stateResolver.ToDtosAsync(
            catalog.GetProviderName(MediaType.Movie),
            titles,
            userId,
            currentUser.SharedProfileId,
            cancellationToken,
            requestOffers: canDiscover);

        var listed = canDiscover ? dtos : dtos.Where(d => d.CatalogMediaId is not null).ToList();
        var states = await ReadWatchStatesAsync(
            listed.Where(d => d.CatalogMediaId is not null).Select(d => d.CatalogMediaId!.Value).Distinct().ToList(),
            userId,
            currentUser.SharedProfileId,
            cancellationToken);

        return listed
            .Select(d => d.CatalogMediaId is { } mediaId && states.TryGetValue(mediaId, out var state)
                ? d with { CatalogUserState = state }
                : d)
            .ToList();
    }

    // Watched and progress of the movies (or specials) the server has, for the account or the
    // shared profile in use, as the page of each would show them.
    private async Task<Dictionary<Guid, UserMediaStateDto>> ReadWatchStatesAsync(
        IReadOnlyList<Guid> mediaIds,
        Guid userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, UserMediaStateDto>();
        if (mediaIds.Count == 0)
            return result;

        // A shared profile has its own bookmarks, not those of the account that opened it.
        var bookmarks = await bookmarkService.GetItemBookmarksAsync(
            sharedProfileId is null ? userId : null, sharedProfileId, mediaIds, cancellationToken);
        if (sharedProfileId is { } profileId)
        {
            var shared = await context.SharedProfileMediaStates
                .AsNoTracking()
                .Where(s => s.SharedProfileId == profileId && mediaIds.Contains(s.MediaId))
                .ToListAsync(cancellationToken);
            foreach (var state in shared)
                result[state.MediaId] = state.ToUserMediaStateDto(bookmarks.GetValueOrDefault(state.MediaId));
        }
        else
        {
            var own = await context.UserMediaStates
                .AsNoTracking()
                .Where(s => s.UserId == userId && mediaIds.Contains(s.MediaId))
                .ToListAsync(cancellationToken);
            foreach (var state in own)
                result[state.MediaId] = state.ToUserMediaStateDto(bookmarks.GetValueOrDefault(state.MediaId));
        }

        foreach (var (mediaId, bookmark) in bookmarks)
            result.TryAdd(mediaId, bookmark.ToUserMediaStateDto());

        return result;
    }
}
