using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;

/// <summary>
/// The page of a movie, a series, an artist or an album as the provider knows it, with what
/// the server knows about it: in the catalog or not, in the wishes of the account, requested and how far
/// the request is. An artist comes with what it released, each release with its own state; a
/// series with its seasons, each with its own state, and its follows. Refused while Discover,
/// or Discover of that kind of title, is off for the account: a wish or a request of that kind
/// stays where it is, its page waits for Discover to be on again.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetExternalTitleQuery(MediaType MediaType, string ExternalId) : IRequest<ExternalTitleDetailsDto>;

public class GetExternalTitleQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalMusicCatalogService music,
    ExternalTitleStateResolver stateResolver,
    MediaRequestQuotaService quotaService,
    MediaRequestPolicyService policyService,
    SerieRequestOptionsService serieOptions,
    MediaRequestProgressReader progressReader,
    RequestDestinationService destinations,
    AccountNameResolver accountNames)
    : IRequestHandler<GetExternalTitleQuery, ExternalTitleDetailsDto>
{
    public async Task<ExternalTitleDetailsDto> Handle(GetExternalTitleQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        if (request.MediaType is not (MediaType.Movie or MediaType.Serie or MediaType.MusicAlbum or MediaType.MusicArtist)
            || string.IsNullOrWhiteSpace(request.ExternalId))
            throw new NotFoundException(request.ExternalId ?? string.Empty, nameof(ExternalTitle));

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.CanDiscover(request.MediaType))
            throw new ForbiddenAccessException();

        var details = await catalog.GetDetailsAsync(request.MediaType, request.ExternalId, cancellationToken);
        if (details is null)
        {
            // A source that did not answer is not a title that does not exist: the page says
            // the service is away, and asking again a moment later gets the title.
            if (ExternalMusicCatalogService.IsMusic(request.MediaType) && music.CouldNotRead(request.MediaType, request.ExternalId))
                throw new HttpRequestException($"The music provider did not answer for {request.MediaType} {request.ExternalId}.");

            throw new NotFoundException(request.ExternalId, nameof(ExternalTitle));
        }

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException();

        var isArtist = request.MediaType == MediaType.MusicArtist;
        var releases = isArtist
            ? await music.GetArtistReleasesAsync(request.ExternalId, cancellationToken: cancellationToken)
            : [];

        var key = new ExternalTitleKey(request.MediaType, request.ExternalId);
        var keys = releases.Select(r => new ExternalTitleKey(r.MediaType, r.ExternalId)).Append(key).Distinct().ToList();
        var states = await stateResolver.ResolveAsync(
            catalog.GetProviderName(request.MediaType), keys, userId, currentUser.SharedProfileId, cancellationToken, requestOffers: true);
        var summary = ExternalTitleStateResolver.ToDto(details.Title, states);

        // The server having an artist does not close a request for its albums, nor forbid one.
        // A series asked for season by season is not done because the server has some of it.
        var serie = request.MediaType == MediaType.Serie && details.Seasons is { Count: > 0 }
            ? await serieOptions.BuildAsync(userId, currentUser.IsInRole(Roles.Administrator), access, details, cancellationToken)
            : null;
        var inCatalog = !isArtist && states.IsInCatalog(key);

        MediaRequestDto? requestDto = null;
        if (states.Requests.TryGetValue(key, out var mediaRequest))
        {
            var names = await accountNames.ResolveAsync(AccountNameResolver.AccountsOf(mediaRequest), cancellationToken);

            var progress = inCatalog && mediaRequest.Seasons is null ? null : await progressReader.GetAsync(mediaRequest, cancellationToken);
            var albums = isArtist
                ? (await context.CountAlbumsAsync([mediaRequest.Id], cancellationToken)).GetValueOrDefault(mediaRequest.Id)
                : default;
            // Who asked is for the administrators and the author: the others read the state only.
            requestDto = mediaRequest.ToDto(names, summary.CatalogMediaId, inCatalog, progress, albums)
                .ForViewer(userId, access.IsAdministrator);
            if (!access.IsAdministrator)
                requestDto = requestDto.WithoutFailureDetail();
        }

        // The pending requests of someone else the account may add its voice to: one for a
        // title, one per set of seasons for a series. Who asked stays hidden from a member.
        var joinable = summary.RequestAction is ExternalTitleRequestAction.Join or ExternalTitleRequestAction.QuotaReached
            ? states.JoinableBy(key, userId)
                .Select(r => r.ToDto(requestedByName: null).ForViewer(userId, access.IsAdministrator).WithoutFailureDetail())
                .ToList()
            : [];

        // The rights of the account tell which buttons the page offers: a movie and an album
        // need their own right, an artist the discography or the follow one; an album its kind
        // of release too.
        IReadOnlyList<string> rights = access.CanRequest(request.MediaType)
            ? await policyService.GetRightsAsync(userId, request.MediaType, access, cancellationToken)
            : [];
        var mayRequest = access.CanRequest(request.MediaType) && MediaRequestRights.AllowsAny(request.MediaType, rights)
            && (request.MediaType != MediaType.MusicAlbum || MediaRequestRights.AllowsReleaseKind(rights, details.Title.ReleaseKind));
        var quotaRemaining = mayRequest
            ? await quotaService.GetRemainingAsync(userId, request.MediaType, access, cancellationToken)
            : null;

        // Where it may go. Every linked library hidden from the account: it asks for nothing.
        var choice = mayRequest
            ? await destinations.GetChoiceAsync(
                userId, request.MediaType, catalog.GetProviderName(request.MediaType), request.ExternalId, details.Title.ParentExternalId, cancellationToken)
            : RequestDestinationChoice.None;

        // A title a service already fetches on its own is shown as requested: asking for it
        // again would only hand it over a second time. A series stays asked season by season.
        var canRequest = !choice.Blocked && (serie?.CanRequest
            ?? (mayRequest
                && !inCatalog
                && states.GetOpenSpecial(key) is null
                && !states.IsWantedByService(key)
                && mediaRequest is not { IsOpen: true }
                && mediaRequest is not { IsFollowing: true }
                && quotaRemaining is not 0));

        // A person the server has opens on its own page, with what the catalog holds of them.
        var credits = details.Credits ?? [];
        var catalogPersons = await context.FindCatalogPersonIdsAsync(
            catalog.GetProviderName(request.MediaType),
            credits.Select(credit => credit.PersonExternalId).Distinct().ToList(),
            cancellationToken);

        return new ExternalTitleDetailsDto
        {
            MediaType = summary.MediaType,
            ExternalId = summary.ExternalId,
            Title = summary.Title,
            ReleaseYear = summary.ReleaseYear,
            Subtitle = summary.Subtitle,
            ReleaseKind = summary.ReleaseKind,
            ArtistExternalId = summary.ArtistExternalId,
            PosterUrl = summary.PosterUrl,
            BackdropUrl = summary.BackdropUrl,
            Overview = summary.Overview,
            Rating = summary.Rating,
            CatalogMediaId = summary.CatalogMediaId,
            CatalogSpecial = summary.CatalogSpecial,
            InWishes = summary.InWishes,
            RequestStatus = summary.RequestStatus,
            InService = summary.InService,
            RequestedByYou = summary.RequestedByYou,
            RequestAction = summary.RequestAction,
            JoinableRequestId = summary.JoinableRequestId,
            JoinableRequests = joinable,
            Genres = details.Genres,
            ContentRating = details.ContentRating,
            RuntimeMinutes = details.RuntimeMinutes,
            Tagline = details.Tagline,
            Trailers = details.Trailers?.Select(trailer => trailer.ToTrailerDto()).ToList() ?? [],
            Tracks = details.Tracks?
                .Select(track => new ExternalTrackDto
                {
                    Position = track.Position,
                    Title = track.Title,
                    DurationSeconds = track.DurationSeconds
                })
                .ToList() ?? [],
            Releases = releases.Select(release => ExternalTitleStateResolver.ToDto(release, states)).ToList(),
            Credits = credits
                .Select(credit => new ExternalCreditDto
                {
                    PersonExternalId = credit.PersonExternalId,
                    Name = credit.Name,
                    Character = credit.Character,
                    Job = credit.Job,
                    PictureUrl = credit.PictureUrl,
                    CatalogPersonId = catalogPersons.TryGetValue(credit.PersonExternalId, out var personId) ? personId : null
                })
                .ToList(),
            Request = requestDto,
            CanRequest = canRequest,
            CanUnfollow = mediaRequest is { IsFollowing: true }
                && (mediaRequest.UserId == userId || currentUser.IsInRole(Roles.Administrator)),
            QuotaRemaining = quotaRemaining,
            RequestRights = rights,
            Seasons = serie?.Seasons ?? [],
            SerieFollows = serie?.Follows ?? [],
            Destinations = choice.Libraries,
            CanChooseProfile = mayRequest && choice.Libraries.Count > 0 && await policyService.MayChooseProfileAsync(userId, access, cancellationToken)
        };
    }
}
