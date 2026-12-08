# Discovery, wishes and media requests

K7 shows titles the server does not have, lets a user keep them in a wish collection and ask for them, and hands approved requests to Radarr, Sonarr or Lidarr. This page explains how the pieces fit. User and admin views: [user guide](../user/guide.md#discover-wishes-and-requests), [operating](../admin/operating.md#discover-wishes-and-media-requests).

## No ghost media

A title outside the catalog is never a `BaseMedia`. It is read at the metadata provider (`IExternalCatalogProvider`, implemented on TMDb by `TmdbExternalCatalogProvider`) and identified by `(MediaType, ExternalId)`. Movies and series come from that provider; artists and albums come from a second one, described under [Music](#music).

Two tables hold what users did with those titles:

| Table | Row | Notes |
|---|---|---|
| `CollectionItems` of a wish collection | one title kept by one user | see [Wish collections](#wish-collections): the entry holds the reference of the provider and a snapshot of the title until the catalog has it |
| `MediaRequests` | one request of one user | `Status` is `Pending`, `Approved`, `Declined`, `Available` or `Failed`. `FulfillerName` and `FulfillerReference` name the service that took it and its id there. `ParentRequestId` links an album to the artist request that brought it. The unique filtered index `IX_MediaRequests_OpenTitle` allows one pending, approved or failed request per title |

`ExternalCatalogService` wraps the provider: it keeps answers in `IBoundedMemoryCache` (lists for `DiscoverySettingsDto.CatalogCacheHours`, one of `DiscoveryCacheRules.Choices` and 12 hours by default; details and genres for the longer of that and 24 hours; searches 10 minutes, failures 5 minutes) and filters what a viewer may see. `ExternalTitleStateResolver` tells, for a set of titles and one account, which ones the catalog has (matched on `ExternalIds`, with a playable file), which are in the default wish collection of the account (`InWishes`) and which have a request.

## Cast and persons

A person outside the catalog is never a `Person` either. `TmdbExternalCatalogProvider.GetDetailsAsync` reads the credits of a movie or a series in the same call as its details (`ExternalTitleDetails.Credits`): the directors of a movie or the creators of a series first (`ExternalCreditJobs`), then the first twenty of the cast, a person listed once. `GetExternalTitleQuery` returns them as `ExternalTitleDetailsDto.Credits`, each with `CatalogPersonId` when the catalog has a person with that identifier (`CatalogPersonLookup`, matched on `ExternalIds` of persons only: a movie and a person can share a number).

`GET /api/discovery/persons/{id}` (`GetExternalPersonQuery`) is the page of a person: `IExternalCatalogProvider.GetPersonAsync` for the name, the portrait and the biography (asked again in English when the language of the server has none), kept like the details of a title, and `GetPersonTitlesAsync` for their titles (a show the person only visits as themselves is left out, or talk shows would come first: `IsAppearanceAsSelf`), which go through `FilterAsync` (the age gate, as for a search) and `ExternalTitleStateResolver`. A person the provider marks as adult is answered 404. On the client, `ExternalTitleRoutes.PersonHref` leads to `/persons/{guid}` when the catalog has the person and to `/discover/persons/{id}` (`ExternalPersonPage`) otherwise.

## Access

`IDiscoveryAccessService.GetAsync` gives a `DiscoveryAccess` for the signed-in account:

- Settings (`ServerSettingKeys.Discovery`, `DiscoverySettingsDto`): `DiscoverEnabled` (on by default) and `RequestsEnabled` (off by default). Wishes have no switch: they are collections, kept by every account that has `CanCreatePlaylist`.
- Under the last two, one switch per kind of media, all on by default: `MovieDiscoverEnabled`, `SerieDiscoverEnabled`, `MusicDiscoverEnabled` (read through `DiscoverySettingsDto.Discovers(mediaType)` by the rows, the search, the Browse view and the page of a title) and `MovieRequestsEnabled`, `SerieRequestsEnabled`, `MusicRequestsEnabled` (`Requests(mediaType)`, read by `CreateMediaRequestCommand` and by `ArtistFollowService`, which asks for nothing while music requests are off). `GET /api/discovery/availability` gives the client the result for the account.
- Capabilities: `CanDiscover` for the Discover page, `CanRequestMedia` for requests. Both are in the default set of User and Administrator. Guests get nothing.
- An **age restriction** filters titles by the certification of the provider, with the same rule as the catalog (`ContentRatingAgeMap`, `HideUnratedTitles`). Adult titles are always dropped.
- A **restriction profile** is made of rules on catalog fields that cannot be checked on a title the server does not have. An account under a profile with rules is kept out of the Discover page, the page of a title and requests. It still reads its wish collections.

## Discover rows

`DiscoveryRowsService.GetRowsAsync` builds the carousels of `GET /api/discovery/rows`. Each row has a kind (`DiscoveryRowKinds`) and the subject it is about:

| Kind | Source |
|---|---|
| `BecauseYouWatched` | seeds of `RecommendationSeedProvider` (liked first, then most recent), asked to the provider as recommendations of that title |
| `MoreFromPerson` | highest positive Director or Actor affinities of the taste profile whose person has an identifier at the provider |
| `BecauseYouLike` | highest positive video Genre affinities |
| `Trending` | trending list of the provider |
| `Upcoming` | first page of the upcoming movies and of the upcoming series of the Browse view, alternated |
| `Trakt` | what Trakt recommends to the account (`ITraktRecommendationReader`), only with a linked account |

Rows are interleaved by kind, titles the catalog has are removed, a title shows in one row only, the age gate applies, and a row with fewer than three titles is dropped.

## Requests

`CreateMediaRequestCommand` refuses with 422 and a code in the problem detail (`MediaRequestErrorCodes`): `AlreadyInCatalog`, `AlreadyRequested`, `QuotaExceeded`, `NotAllowed`. A quota is a number of requests per media type over a number of days (`MediaRequestQuotaService`): movies, series, albums and artists each have their own. Declined requests do not count, a limit of 0 means no limit, and administrators have none.

### Rights and per-account policy

A right is a string value of a family (`MediaRequestRights`, in `K7.Shared`). Music has three: `music.discography`, `music.album` and `music.follow`; movies and series have none yet, so they ask for nothing. `MediaRequestRights.Required(mediaType, options)` gives every value a request needs: an album needs `music.album`; an artist needs `music.discography` unless it only follows what comes next (`FollowNewReleases` with `SkipBackCatalog`), plus `music.follow` when it follows. `AllowsAny` tells whether some request of the kind fits, so a page can offer its button. A family for series later is a new list in `MediaRequestRights`, a branch in `FamilyOf` and `Required`, and a list in `MediaRequestRightsDto` and `UserMediaRequestPolicyDto`.

The server default is `DiscoverySettingsDto.DefaultRequestRights` (every right by default; an empty list means no request of that family). One account may have its own policy, `UserMediaRequestPolicyDto`, stored as the per-user setting `UserSettingKeys.MediaRequestPolicy` (JSON) through `IUserSettingsService`, like the other per-account policies: no table, no migration. Only the admin endpoints write it. It holds:

- `MusicRights`: null follows the server default, a list (possibly empty) replaces it.
- `Quotas`: one `MediaRequestQuotaOverrideDto` per kind of `MediaRequestQuotaKinds` (`movie`, `serie`, `album`, `artist`). `Server` follows the server, `Custom` has its own `Limit` and `Days` (even when the server has no limit), `Unlimited` lifts it. Only `Custom` and `Unlimited` entries are kept.

`MediaRequestPolicyService` reads and writes it (`Normalize` drops unknown kinds and rights; a policy that follows the server in everything removes the setting). `GetRightsAsync` and `AllowsAsync` answer every right of the family for an administrator. `GetQuotaAsync` answers the quota that applies, or null for no limit; `MediaRequestQuotaService.GetRemainingAsync` reads it, so `QuotaRemaining` everywhere follows the override. `CreateMediaRequestCommand` refuses a request outside the rights with `NotAllowed`. `GetExternalTitle` returns the rights of the account in `ExternalTitleDetailsDto.RequestRights` and leaves `CanRequest` false when none fits; `ExternalTitlePage` hides the album button, and on an artist offers the follow switches only with both `music.discography` and `music.follow` (with `music.follow` alone, the request follows what comes next only).

| Endpoint | Role |
|---|---|
| `GET /api/admin/media-requests/users/{userId}` | `AdminUserMediaRequestsDto`: whether requests are on, the number of parent-less requests of the account, its policy, the quotas and the default rights of the server (administrators) |
| `PUT /api/admin/media-requests/users/{userId}` | Saves `UserMediaRequestPolicyDto` (`UpdateUserMediaRequestPolicyCommandValidator`: known kinds, a custom limit 1 to 1000 over 1 to 365 days, known rights) |

Per-account overrides are kept when the role of the account changes; they only apply while it is not an administrator. `ArtistFollowService` does not check the rights again: removing `music.follow` from an account leaves the follows it already has.

Creating and approving read before they write (the open request of a title, the quota, the albums of an artist), so both run inside `MediaRequestGate.EnterAsync`, one caller at a time. The unique index on open requests is the second guard: the database refuses the second request of a title whatever the code did.

A request is approved at once when `AutoApproveRequests` is on or the requester is an administrator. Otherwise it waits in `GET /api/admin/media-requests`, which also returns the wish demand (`WishDemandDto`: titles outside the catalog by number of distinct accounts that keep them in any wish collection), so the list is useful with no service configured. It holds the `GetAdminMediaRequestsQueryHandler.MaxRequests` latest requests and sets `AdminMediaRequestsDto.RequestsTruncated` when there are more.

Approving is two steps, so a request is never known to a service and unknown to K7. `MediaRequestProcessor.ApproveAsync` marks the request approved and the command saves it. Then `MediaRequestProcessor.SubmitAsync` asks `IMediaRequestFulfillerSource.FindForAsync` for the service that takes the media type, hands the title over and stores `FulfillerName` and `FulfillerReference`. With no service, the request stays `Approved` for the administrator to handle by hand. A failure of the service sets `Failed` with `FailureReason`; approving again retries, and a declined request can be approved too.

A single title is handed over by the command that approved it. The albums of an artist are many: the command answers first and wakes `MediaRequestSubmissionService` (a `BackgroundService`) through `MediaRequestSubmissionSignal`. That service calls `MediaRequestSubmitter.SubmitWaitingAsync` when it is woken and every 15 minutes: it hands over every approved request without a `FulfillerReference` (child albums at once, a title approved on its own after `MediaRequestSubmitter.HandOverGrace`, five minutes), which also covers a hand-over the server stopped in the middle of and a request approved before a service was set up. Each request is saved as soon as its service answered.

### Music

Music titles are `MediaType.MusicArtist` and `MediaType.MusicAlbum`, under the provider name `musicbrainz`: the external id of an artist is its MusicBrainz id, the one of an album is the id of its release group. They are the identifiers the catalog stores, so `ExternalTitleStateResolver` matches them like the others.

`IExternalMusicCatalogProvider` is the provider side (`MusicBrainzExternalCatalogProvider`: MusicBrainz for names and discographies, ListenBrainz for trends, fresh releases and similar artists, the Cover Art Archive and Wikidata for pictures). A search, an artist, its discography and an album are asked first to `LidarrMetadataMirror`, the metadata server Lidarr itself uses (`api.lidarr.audio`): a copy of MusicBrainz with the same identifiers that answers in a tenth of a second and brings the pictures of fanart.tv. When it does not know or does not answer, MusicBrainz is asked. `LidarrMirrorHealth` (one for the server) leaves the copy alone after `FailuresBeforeRest` failures in a row, for five minutes or for what its `Retry-After` asks, fifteen minutes at most, and remembers for ten minutes the artists it just answered, since a page asks for the same artist several times. The calls to the metadata services and to Deezer run under `ProviderHttp.WithDeadlineAsync`, which holds the time limit of the `HttpClient` over the whole call, body included. Calls to MusicBrainz made for a page go through `OutboundRateLimiter.WaitAsync(host, interactive: true)`, which lets them pass before the calls queued by the library. The list of fresh releases of ListenBrainz carries no listen count: the "new releases" row keeps the releases of the thousand artists listened to the most over a month (`GetPopularArtistsAsync`). `ExternalMusicCatalogService` caches it, gives an answer that got old at once while it reads a new one behind (kept seven days), shares one read between callers that ask the same thing, goes on reading when the caller left, and tells a source that failed (`CouldNotRead`, answered 502 by the page of a title) from a title that does not exist (404). `MusicDiscoveryRowsService` asks the sources of all its rows at once. `MusicDiscoveryWarmupService` reads the lists that are the same for everybody twenty seconds after the server started and every hour, so the page does not wait for them. The pictures of the artists of a list come from the copy too, a few artists at a time, and from Wikidata only for the ones it has none for (Wikidata often answers 429). `ExternalCatalogService` sends music types to that service, so the queries of the page of a title, of the search and of the wishes are the same for every kind. Music has no certification: the age gate lets it through.

**Names in another writing.** MusicBrainz and ListenBrainz name an artist as the artist writes it (Japanese, Korean, Cyrillic). `WithReadableNamesAsync` replaces those names, and the artist under an album, by the English label Wikidata has for the MusicBrainz identifier: one SPARQL call per 50 artists, 200 artists at most per list, nothing asked when every name is in Latin letters. The title of an album stays as it is, and so do the fresh releases (the list is too long to look up). A failure keeps the names as they came.

- **Pages.** `ExternalTitlePage` draws two layouts with the views the catalog pages use (see [Shared page views](#shared-page-views)): `MediaHeroPageView` for a movie, a series and an artist, `AlbumPageView` for an album. The lines about the quota and the request are one fragment, `RequestState`, shown by both. The page of an album scrolls as a whole and has no hero zones.
- **Previews.** `GET /api/discovery/albums/{id}/previews` (`GetExternalAlbumPreviewsQuery`) gives thirty seconds of each track of an album. They are an extra grafted on the page, never a source of the catalog: `IMusicPreviewProvider` (`DeezerPreviewProvider`, the public API of Deezer, no key) finds the album by the names of the artist and of the album, since Deezer knows no MusicBrainz identifier, and keeps only an album whose two names match (`ChooseAlbum`). `MusicPreviewMatcher` then gives each track of the provider the preview of the same title, and leaves a track it is not sure of without one. A service that fails, an album it does not have and `DiscoverySettingsDto.MusicPreviewsEnabled` off all answer an empty list, never an error. The addresses are signed for fifteen minutes: the server caches which Deezer album an album is, never the addresses, and `ExternalTitlePage` asks again before it plays one older than `PreviewFreshness`. The page plays them with `trackPreview.js` (one audio element), pauses `IAudioPlayerService` first and stops when that player starts. `media-src` of the CSP allows `*.dzcdn.net` for them.
- **Album.** One `MediaRequest`, with `Subtitle` (the artist), `ReleaseKind` (`MusicReleaseKinds`) and `ArtistExternalId`, which is all `LidarrFulfiller` needs: the provider is not asked again when the request is handed over.
- **Artist.** `MediaRequestOptions` (body of `POST /api/media-requests/MusicArtist/{id}`) carries `ReleaseKinds`, `FollowNewReleases` and `SkipBackCatalog`. The request is a parent: `MediaRequestProcessor.ApproveAsync` lists what the artist released and adds one child album request per release of the wanted kinds that is out, not in the catalog and not requested yet (`MediaRequestProcessor.MaxArtistAlbums` at most), each handed over on its own. The parent turns `Available` with its first child. Lists return parent-less requests with `AlbumCount` and `AvailableAlbumCount`; the music quota counts parent-less requests. An artist in the catalog neither blocks nor closes a request for it, and its cards always lead to `/discover/artists/{id}`.
- **Follow.** There is no table of followed artists: an artist request with `FollowNewReleases` whose status is `Approved`, `Available` or `Failed` is the follow (`MediaRequest.IsFollowing`). `CreateMediaRequestCommand` never approves one automatically, and refuses a new request for an artist that is followed. With `SkipBackCatalog` the approval adds no album and marks the request available at once. `ArtistFollowSchedulerService` (a `BackgroundService`, ten minutes after the start then every 24 hours) calls `ArtistFollowService.CheckAsync`: for each follow, `MediaRequestProcessor.AddNewReleasesAsync(request, since)` with `since` the day the request was decided, which adds child requests marked `FromFollow`. Nothing remembers the last check: an album already requested or in the catalog is skipped, so the check can run any number of times. The same service hands over again the album requests that failed in the last `ArtistFollowService.RetryWindow` (48 hours). `DELETE /api/media-requests/{id}/follow` (`UnfollowArtistCommand`, the author or an administrator) clears `FollowNewReleases`; `ExternalTitleDetailsDto.CanUnfollow` tells the page whether to offer it.
- **Rows.** `MusicDiscoveryRowsService` builds `GET /api/discovery/music-rows` (kinds `DiscoveryRowKinds.Music`): `MusicFromYourArtists`, `MusicSimilarArtists` and `MusicGaps` start from the Music Artist affinities of the taste profile (`MusicGaps` only for artists with at least `MinOwnedAlbums` albums on the server), `MusicNewReleases`, `MusicTrendingAlbums` and `MusicTrendingArtists` come from the provider. The page asks for them after it showed, because MusicBrainz is slow. They share `DiscoveryPreferencesDto` with the video rows.

### Media services

The settings separate the connection from its use. `DiscoverySettingsDto.Services` lists the services, each set up once (`MediaServiceDto`: `Id`, `Kind`, `Name`, `BaseUrl`, `ApiKey`, `HasApiKey`). `MovieRoute`, `SerieRoute` and `MusicRoute` (`MediaServiceRouteDto`) each name the service that receives that kind of title, with the quality profile and the root folder to send (and the metadata profile for music). A route without a service sends nothing. Several services may have the same kind; a route names one of them.

`MediaServiceKinds` holds what is known of each kind: the media types it can fetch (`Supports`), its product name, an example address, and `NewId`, which gives a new service a short readable id (`radarr`, then `radarr-2`). That id is what a request stores in `FulfillerName`, so it never changes once given.

`IMediaServiceDriver` talks to one kind of service: `Kind`, `IsReady(service, route)`, `SubmitAsync(service, route, target)` (returns the reference of the title at the service) and `GetProgressAsync(service, reference)`. A driver holds no settings: it is given the service and the route on each call.

| Driver | Service | Identifier | Notes |
|---|---|---|---|
| `RadarrFulfiller` | Radarr API v3 | TMDb id | adds the movie with the chosen quality profile and root folder and starts a search. A movie Radarr already follows is searched again |
| `SonarrFulfiller` | Sonarr API v3 | TVDB id | adds the whole series, all seasons monitored. A series without a TVDB id fails |
| `LidarrFulfiller` | Lidarr API v1 | MusicBrainz release group id (and artist id) | one album at a time: adds the album, and its artist when Lidarr does not know it, with that album alone monitored, then searches. Needs a metadata profile. An album Lidarr already lists is monitored and searched again |

`ConfiguredFulfillerSource` joins the two. `FindForAsync(mediaType)` reads the route of the type, finds its service, checks that the kind supports the type and that a driver of that kind says it is ready, and returns an `IMediaRequestFulfiller` bound to that service and route. `FindByNameAsync(id)` finds the service that took a request, to read its progress, even when no route names it anymore.

To add a kind of service: write an `IMediaServiceDriver`, register it in `DependencyInjection.cs`, and add the kind to `MediaServiceKinds` (`All`, `Supports`, `DisplayName`, `ExampleUrl`). The settings, the validator and both admin pages follow from `MediaServiceKinds`. `POST /api/admin/discovery/arr-options`, which lists the quality profiles and root folders for a route, speaks the API shared by Radarr, Sonarr and Lidarr: a service with another API needs its own way to list them.

`UpdateDiscoverySettingsCommandValidator` refuses a service without a valid id, a known kind, an http(s) address or a key, two services with the same id, and a route that names a missing service, a service of a kind that cannot fetch that type, or no profile or folder.

The keys stay on the server. `DiscoverySettingsService.SetAsync` encrypts each key with `ISecretProtector` (`SecretProtector`, ASP.NET Core data protection, purpose `K7.Secrets.v1`) before the setting is written, and `GetAsync`, which only server code calls, gives them back in clear; a value written before the encryption is read as it is and encrypted by the next save. `GetDiscoverySettingsQuery` answers `DiscoverySettingsService.WithoutKeys`: `ApiKey` empty and `HasApiKey` set. A service that comes back with an empty key gets the kept one from `WithKeptKey`, unless its address changed: a key belongs to an address, and the administrator types it again. `POST /api/admin/discovery/arr-options` follows the same rule when it tests a service that is not saved yet.

The three drivers go through `ArrApiClient` (named `HttpClient` `MediaRequests`, `X-Api-Key` header). That client does not follow redirections, so a key is never sent to where a service points, and an answer that is a web page instead of JSON is reported as "not the API" (an address without its URL base, or the one of a reverse proxy) rather than read as a title the service does not know. Progress is read on demand from `queue/details` and cached 10 seconds by `MediaRequestProgressReader`: state (`MediaRequestProgressStates`), percent from size and size left, and the latest estimated completion time.

### Reaching the catalog

A request becomes `Available` when its title is in the catalog with a playable file. `MediaRequestAvailabilityService.SyncAsync` runs on `MediaMetadataRefreshedEvent` and `LibraryScanCompletedEvent`, and DTOs already read an open request as available as soon as the catalog has the title.

`POST /api/media-requests/import-notifications` is the target of the "On Import" webhook of Radarr and Sonarr and of the "On Release Import" webhook of Lidarr (administrator API key in `X-Api-Key`). `ArrImportPayload.ReadImportedPaths` reads the imported paths, and `NotifyMediaImportedCommand` queues an `IndexLibraryPathsCommand` for each library whose root holds one. Other events are accepted and ignored so the connection test of the service passes. The service and K7 must see files under the same path.

Status changes are pushed to the requester with `IMediaRequestClient.ReceiveMediaRequestUpdated` (SignalR). Progress is not pushed: the page of the title reads it again every 15 seconds while the request is approved.

## Client

### Row preferences

`DiscoveryPreferencesDto` lists the kinds of rows in the order to show them, each on or off. `DiscoveryPreferencesService.GetEffectiveAsync` gives the choice of the account (`UserSettingKeys.DiscoveryPreferences`), else the default of the server (`ServerSettingKeys.DiscoveryPreferences`), else every kind in the built-in order. `DiscoveryPreferencesRules.Normalize` lists every kind once: it drops a kind it does not know and adds a missing one last, shown, so a kind added later appears without a migration.

`GetDiscoveryRowsQueryHandler` hands the effective preferences to `DiscoveryRowsService`, which does not ask the provider for a kind that is off and interleaves the rows in the chosen order.

| Endpoint | Role |
|---|---|
| `GET`, `PUT`, `DELETE /api/discovery/preferences` | The effective rows of the account, its own choice, and back to the default |
| `GET`, `PUT`, `DELETE /api/admin/discovery/preferences` | The default of the server (administrators) |

`DiscoveryRowsEditor` edits the list for both `SettingsDiscoverPage` (`/settings/interface/discover`, saves on its own) and `AdminDiscoverRowsPanel` (`/admin/interface/discover`, saved with the action bar). Both sit in `InterfaceSettingsSplit`, so the link between the personal page and the server default comes from `SettingsMirror`.

The Discover entry of the personal Interface settings shows only when `DiscoverEnabled` is true for the account; the admin side always has it, so the default can be prepared first.

### Notifications

The steps of a request and the arrivals of the wishes reach the notification rules through `MediaRequestEventPublisher`. The create, approve and decline commands call `PublishAsync(request)` after the save: it maps the status to `MediaRequestPendingEvent`, `MediaRequestApprovedEvent`, `MediaRequestDeclinedEvent`, `MediaRequestFailedEvent` or `MediaRequestAvailableEvent` and publishes through `IDomainEventPublisher`. `MediaRequestAvailabilityEventHandler` publishes the requests `CloseArrivedAsync` closed, then calls `WishArrivalService.CheckAsync` (see [Wish collections](#wish-collections)), which raises `WatchlistTitleAvailableEvent` once per account. At a metadata refresh it passes the movie or the series, and only the entries about that title are read; the end of a library scan checks every wish collection once. A delivery that fails is logged and never fails the request. `PublishAsync` says nothing for a child album request, unless it is `FromFollow`: the request for the artist speaks for the albums it brought, an album a follow asked for later speaks for itself. `MediaRequestEvent` carries `ArtistName` and `FromFollow` for the rules.

The properties of an event are flat, so `NotificationEventDataSerializer` exposes them as rule parameters. A new event needs a descriptor, its registration and the one of its `OutboundNotificationEventHandler<T>` in `DependencyInjection.cs`, and the `Event...` keys in the texts of `EditNotificationRuleDialog`.

### Statistics

`GetDiscoveryStatsQuery` (`Features/Stats/Queries/GetDiscoveryStats`) feeds `GET /api/stats/discovery` (own figures) and `GET /api/admin/stats/discovery` (whole server or one account, administrators only). It reads `MediaRequests` and the entries of wish collections with `AsNoTracking()`, aggregates in memory so both database providers behave the same, and tells what the catalog has with `ExternalTitleStateResolver`. `RequestsShown` follows `IDiscoveryAccessService` and stays shown when the feature is off but some requests exist; `WishesShown` is set when some title is wished. `WishTitles` counts the titles wished over the period and `WishesInCatalog` those of them the server now has, an arrived entry included. Child album requests are left out unless they are `FromFollow`, so an artist counts once; `FollowedArtists` is the number of follows now, whatever the period. `DiscoveryStatsSection` renders them in `AdminStatsPanel` and `WatchStats`.

### Suggested titles

`DiscoveryPreferencesDto` also carries what the suggestions keep, stored and resolved with the rows (the choice of the account, else the default of the server): `Languages` (original languages, ISO 639-1, empty for all), `Region` (ISO 3166-1), `HideAvailable` and `HideRequested`. `DiscoveryPreferencesRules.Normalize` cleans them.

- `DiscoveryRowsService` drops the candidates in another original language (`ExternalTitle.OriginalLanguage`; a title without one is kept) from the `Trending`, `Upcoming`, `BecauseYouWatched` and `BecauseYouLike` rows. The person rows, the Trakt row and the search are left alone. `ExternalCatalogService.GetTrendingAsync` completes a trending list that the languages left under 20 titles with the most popular movies and series in those languages, read through `BrowseAsync`. `HideRequested` drops the titles the account already sees a request for.
- `BrowseExternalTitlesQueryHandler` passes the preferences to `ExternalCatalogService.BrowseAsync`, which sends them to the provider in an `ExternalBrowseScope` (they are part of the cache key). TMDb takes the languages as `with_original_language` and, for a movie with a period, reads the release dates of the region. The handler then applies `HideAvailable` and `HideRequested` to the page, and says in `ExternalBrowsePageDto.Hidden` how many titles of the provider page it left out (the age gate included).

`DiscoveryContentEditor` edits them in `SettingsDiscoverPage` and `AdminDiscoverRowsPanel`, under the rows. The languages are one `K7Select` in `Multiple` mode and the country a plain one, each entry with its flag (`flag-icons`). Both lists are fixed (`Languages`, `Regions`), each with a name in its texts; a saved code outside the list stays shown, without a flag, so it can be taken out.

### Browse view

`GET /api/discovery/browse/{mediaType}` (`BrowseExternalTitlesQuery`) serves one page of the movies or of the series of the provider. `ExternalBrowseRequest` carries the filters: a genre of the provider (`GET /api/discovery/genres/{mediaType}`, the two kinds have their own list), a period (`Any`, `Upcoming`, `Released`), a year, a sort (`Popularity`, `Rating`, `ReleaseDate`) and its direction (one list on the page, `DiscoverBrowseSortChoice.All`). `BrowseExternalTitlesQueryHandler.Normalize` brings every value in range and refuses a page after `ExternalBrowseRules.MaxPage`, the last one the provider serves.

`IExternalCatalogProvider.BrowseAsync` and `GetGenresAsync` are the provider side; `TmdbExternalCatalogProvider` maps them to the discover endpoints of TMDb and asks for a minimum number of votes when ordering by rating. `ExternalCatalogService.BrowseAsync` keeps each page like the other lists, with the day in the key when the period depends on it.

**Albums.** `MediaType.MusicAlbum` is the third kind of the view (`ExternalBrowseRules.IsBrowsable`), shown by `DiscoverBrowsePage` only when `DiscoveryAvailabilityDto.MusicDiscoverEnabled` is true; the handler refuses it otherwise (`CanDiscover`) and resolves the states under the music provider name (`ExternalCatalogService.GetProviderName`). Its filters are `ExternalBrowseRequest.ReleaseKind` (one of `MusicReleaseKinds.Requestable`, null for the three) and `Decade` (first year, from `ExternalBrowseRules.MinDecade`); its genres are the fixed list `MusicBrowseGenres` (MusicBrainz tags, named in French or English after the language of the server, since MusicBrainz has no short genre list suited to a select), answered by `GET /api/discovery/genres/MusicAlbum` without a call. `Normalize` keeps only the filters of the kind: for albums it drops the period and the year, forces `Sort = ReleaseDate` (MusicBrainz has no popularity and no rating), and caps the page at `ExternalBrowseRules.MaxMusicPage` (MusicBrainz refuses a search past its 500th result with a 400, whatever `count` says); for movies and series it drops the kind and the decade. `ExternalCatalogService.BrowseAsync` hands albums to `ExternalMusicCatalogService.BrowseAlbumsAsync`, which caches each page like its other lists (genre, kind, decade and page in the key, not the direction) and orders it by date with `OrderByDate`. `MusicBrainzExternalCatalogProvider.BrowseAlbumsAsync` makes one release-group search per page, a hundred results (`limit`, `offset`), in the interactive lane of `OutboundRateLimiter`: `primarytype:(...)`, `tag:"..."`, `firstreleasedate:[1990 TO 1999-12-31]` (dates are text there, partial or full) and `NOT secondarytype:(compilation OR live ...)`. The Lidarr copy has no search by genre and is not asked; covers are the Cover Art Archive address by release group, with no call per album. The search has no order by date, so the order holds within a page only. On the page, albums show the release kind and decade selects in place of the period and the year, the sort list is `DiscoverBrowseSortChoice.Music`, the grid uses square covers, and one page is read at first (two make-up pages at most) instead of three. The address carries `type=albums`, `kind` and `decade` (`DiscoverBrowseRoutes`); the music rows of `DiscoverPage` have no **See all**, since none of them is a genre, a kind or a decade.

Unlike the rows, a page keeps the titles the server has: `ExternalTitleDto.CatalogMediaId` is set and the card leads to the catalog. The age gate and the hidden titles filter each page, so a page can be shorter than the provider sent it; `HasMore` still follows the provider.

`DiscoverBrowsePage` (`/discover/browse`) is a `BrowseView` of `ExternalTitleDto`. It reads three pages at first, so the grid scrolls on a wide window, then one more each time the grid says its end is near (`OnLoadMore`). When pages come back with `Hidden` titles, it reads up to five more pages in the same go to make up for them, so hidden titles do not leave the grid too short to scroll. `DiscoverBrowseRoutes` writes the filters in the query string and reads them back, so a filtered view can be linked: `DiscoverPage` uses it for the **See all** link of the `Trending`, `Upcoming` and `BecauseYouLike` rows (`Carousel.HeaderActions`) and for its **Browse** button. A link that only knows the name of a genre passes `genreName`, which the page looks up in the genres of the provider.

`Person` shows its Known for row with `ExternalTitleCard` when one of the three features is on for the account, which is when `GetExternalTitle` answers. `GetPersonKnownFor` fills `InWishes` and `RequestStatus` of each item with `ExternalTitleStateResolver`.

The kind selector of `DiscoverPage` (a `K7ButtonGroup` next to the search) filters what the server sent, on the client: a filtered row with fewer than three titles is left out.

`IDiscoveryService` (`K7ServerService.Discovery.cs`) is the client side of every endpoint.

| Page | Route |
|---|---|
| `DiscoverPage` | `/discover` |
| `DiscoverBrowsePage` | `/discover/browse` |
| `ExternalTitlePage` | `/discover/{movies, series, artists or albums}/{externalId}` |
| `ExternalPersonPage` | `/discover/persons/{externalId}` |
| `MySpaceRequestsPage` | `/my-space/requests/{ItemKey}` |
| `MySpaceWishesRedirect` | `/my-space/wishes` and the former `/my-space/watchlist`: lead to the default wish collection |
| `AdminMediaRequestsPanel` | `/admin/requests/{ItemKey}` (`/admin/media-requests/{ItemKey}` redirects there) |
| `AdminRequestSettingsPanel` | `/admin/requests/settings/{Section}` |
| `AdminDiscoveryPanel` | `/admin/discovery` (`/admin/discovery/{Section}` redirects) |
| `AdminMediaServicesPanel` | `/admin/media-services/{ItemKey}` |

`DiscoverySettingsDto` is one server setting edited by three pages, each saving the whole DTO. So each page reads the latest settings again just before it saves and writes only its own fields over them (`AdminDiscoveryPanel.Merge`, `AdminRequestSettingsPanel.Merge`; `AdminMediaServicesPanel` already did the same with the services and the routes): a save on one page never brings back an old value of another.

`AdminDiscoveryPanel` is one form: `DiscoverEnabled` and the three `...DiscoverEnabled` switches, `CatalogCacheHours` and `MusicPreviewsEnabled`, with the action bar and a `NavigationLock`. Its header links to the request settings. A former address `/admin/discovery/{Section}` is replaced (`MovedTo`): `quotas`, `movies`, `series` and `music` lead to the same section of the request settings, any other to `/admin/discovery`.

`AdminRequestSettingsPanel` is one page behind `/admin/requests/settings/{Section}` (`general`, `quotas`, `rights`, `movies`, `series`, `music`) in a `K7SettingsSplit`: every section edits the same `DiscoverySettingsDto`, tracked by one `SettingsFormTracker` and saved together by the action bar. A `NavigationLock` asks before the page is left with unsaved changes; moving between its sections does not ask. `general` holds `RequestsEnabled`, the three `...RequestsEnabled` switches and `AutoApproveRequests`; `rights` is a `K7Select` in `Multiple` mode on `DefaultRequestRights.Music`. The `movies`, `series` and `music` sections are a `MediaRouteSettings` each: a select of the services whose kind supports the type, then the profile and the folder, read from the chosen service when it is chosen. `AdminMediaServicesPanel`, in the Integrations group, lists `DiscoverySettingsDto.Services` in the shell of the libraries: the sheet edits a copy of the selected service (`new` in the address opens an empty one), tests the connection, shows the address of the import webhook, and saves the whole settings with the list changed. Deleting a service also empties the routes that named it. `AdminMediaRequestsPanel` uses the same shell as the libraries: it merges `AdminMediaRequestsDto.Requests` and `Demand` into one list of entries (a demand entry for a requested title becomes the wish count of that request, the others are "wishes only" lines), with search, filters and sort applied on the client. It also takes `AdminMediaRequestsDto.Issues` as entries of their own (keys `issue-{id:N}`), and a kind filter (`RequestEntryKind`: request, problem, wish) narrows the statuses offered; the status values of a problem are prefixed with `issue:` so they never meet a request status. The sheet on the right carries the decisions. Its header links to `/my-space/requests` and to the request settings. `?requester=<user id>` (`AdminMediaRequestsPanel.RequesterHref`) opens the list filtered on one account. With `AdminMediaRequestsDto.RequestsEnabled` and `IssuesEnabled` both false and an empty list, the page shows a disabled state whose button opens `/admin/requests/settings/general`.

`AdminUserRequestsSection` (`Pages/Admin/Components`) is the **Requests** section of the sheet of an account in `AdminUsersPanel`, for every account but guests. It reads `GET /api/admin/media-requests/users/{userId}` and shows nothing while requests and problem reports are both off or when the call fails. A `K7SheetAction` with a `K7Chip` count (`RequestCount + IssueCount`) opens the filtered list; the quotas and rights below it need requests on: then one mode per quota kind (server, custom with limit and days, unlimited) and the music rights (server default or custom). Each change is saved at once with `PUT` and undone if the save fails. An administrator gets a line saying it has no limit.

`ExternalTitleCard`, `MediaRequestStatusChip` and `MediaRequestProgress` (`Components/Discovery`) are demoed in the DesignSystem under Media -> Outside the catalog. `ExternalTitleRoutes.Href` sends a card to the catalog page when the account can open the title there.

`MediaPageRoutes.KindOf` maps `/discover/movies/...` to `Movie`, `/discover/series/...` to `Series` and `/discover/persons/...` to `Person`, so the appearance settings of media pages apply to the pages outside the catalog. The trailers of the provider come in `ExternalTitleDetailsDto.Trailers` (`TmdbExternalCatalogProvider` reads the videos in the language of the viewer, then in English when there is none) and open with `TrailerDialogHelper`, like on a catalog page.

The context menu of `ExternalTitleCard` goes through `MediaCard.ContextMenuContent`, which replaces the items of a catalog media. With `WishesMenuEnabled` (the account has `CanCreatePlaylist`), the card offers **Add to my wishes** or **Remove from my wishes** in one click (`ICollectionService.AddWishAsync` / `RemoveWishAsync`, on the default wish collection) and **Add to a collection**, which opens `AddToCollectionDialog` with `ExternalId` and `MediaType`: only the wish collections that take the type are offered, the default first, and a new collection made from there is a wish collection. It raises `OnWishesChanged`; a page adds its own items with `MenuContent`. `ExternalTitlePage` has the same two actions.

`MySpaceRequestsPage` is built like `AdminMediaRequestsPanel`, in the shell of the libraries: one list of the requests (`GetMyMediaRequestsAsync`) and the problems (`GetMyMediaIssuesAsync`), keyed `request-{id:N}` and `issue-{id:N}`, newest first, with search, a kind filter (`?kind=request|problem`) and a status filter, and the sheet of the selected entry beside it. `MediaRequestUpdated` and `MediaIssueUpdated` from the hub reload it. The rows and chips are shared with the admin list: `RequestListRow`, `RequestKindChip`, `MediaRequestStatusChip`, `MediaIssueStatusChip` and `MediaIssueDetails` (`Components/Discovery`), each demoed in the DesignSystem under Media. The My Space entry shows when `DiscoveryAvailabilityDto` has requests or issues on. Wishes are not listed there: they live in the wish collections. `CustomNavRoutes.TryNormalize` maps a saved `/my-space/watchlist` to `/my-space/collections`.

## Wish collections

The former watchlist is a kind of collection. `Collection.Kind` is `CollectionKind.Standard` or `CollectionKind.Wishes`.

- **Model.** A `CollectionItem` holds either a media of the catalog (`MediaId`, now nullable) or, in a wish collection only, a title of the provider: `ProviderName`, `ExternalId`, `ExternalMediaType` and a snapshot (`ExternalTitle`, `ExternalYear`, `ExternalPosterUrl`, `ExternalSubtitle`) so the list reads without the provider. `AddedAt` is when the entry was made, `AnnouncedAt` when the rules were told it arrived. Filtered unique indexes keep one entry per media (`IX_CollectionItems_CollectionId_MediaId`) and one per title (`IX_CollectionItems_CollectionId_Title`) in a collection; `IX_CollectionItems_Title` serves the arrival check.
- **The default.** `Collection.IsDefault` marks the wish collection the one-click entries use; `IX_Collections_DefaultWishes` keeps one per account. `DefaultWishCollection.GetOrCreateAsync` makes it ("My wishes", private, newest first) the first time it is asked for: by `GetWishes`, by a one-click add, or by `GetCollections` for an account that may keep collections. It cannot be deleted (`DeleteCollectionCommand` refuses with a validation error); `SetCollectionHiddenCommand` hides it from the lists (`IsHidden`, `GetCollections` leaves it out unless `IncludeHidden`). `SetDefaultWishCollectionCommand` moves the mark to another wish collection of the account and shows it. The client shows the default with the localized title (`CollectionDisplay.Title`, `CustomNavHrefHelper.DefaultWishesTitleKey`) as long as its stored title is still `WishesDto.DefaultTitle`.
- **Rules.** A title outside the catalog goes only to a wish collection whose `MediaType` is empty or the same (`AddCollectionTitleCommand`, `POST /api/collections/{id}/titles`). `WishCollectionService` does the one-click add and remove (`/api/users/me/wishes/{mediaType}/{externalId}` and `/api/users/me/wishes/medias/{mediaId}`): it checks the title at the provider through the same filters as a page (age gate, restriction profile), points the entry at the media when the catalog already has it, and dedupes. Removing takes the title out of the default only. A wish collection has no visibility scope: it is private.
- **Arrival.** `WishArrivalService.CheckAsync` looks for entries of a title the catalog now has: the entry stays and becomes the media (`MediaId` set, the reference kept), an account with the same media twice in a collection keeps one entry, and `WatchlistTitleAvailableEvent` is raised once per account and title. `AnnouncedAt` is saved before the rules hear about it, so a failing rule or a second check never tells twice. The event keeps its former name: notification rules store it.
- **Reading.** `GetCollectionItemsWithPaginationQuery` returns `CollectionItemDto.Media` for a media and `CollectionItemDto.External` (an `ExternalTitleDto` with its state from `ExternalTitleStateResolver`) for a title, to the owner only. `CollectionDetailPage` mixes `ExternalTitleCard` (grid) or `ExternalTitleListItem` (list) with the media cards in their order. Every other reader of collection items skips entries without a media: the federation collections and the social profile previews and counts, the cover previews, the edit dialog.
- **Menus.** `CollectionMenuSection` is the own section of the menu of a catalog media page: `MediaWishMenuItem` (one click on the default, `/api/users/me/wishes/medias/{mediaId}`) and **Add to a collection** (`AddToCollectionDialog`, every collection that takes the type). It shows only with `CanCreatePlaylist`.
- **Migration `WatchlistToWishCollections`** (Postgres and Sqlite) adds the columns and indexes, removes duplicate media entries of a collection first (the lowest `Order` stays), makes one default wish collection per account that had a watchlist (created at its oldest entry), copies each `WatchlistItems` row into it (same id, order by `AddedAt`, `AnnouncedAt` kept) and drops `WatchlistItems`. `Down` recreates `WatchlistItems` from the entries of wish collections that point at a title (one row per account and title, the earliest), deletes the entries without a media, and drops the new columns: the wish collections stay as plain collections.

## Problem reports

A member reports a problem on a media of the catalog; an administrator closes it. The switch is `DiscoverySettingsDto.IssuesEnabled` (off by default, apart from `RequestsEnabled`); the capability is `Capability.CanReportIssues` (in `DefaultCapabilities` for User and Administrator). `IDiscoveryAccessService` gives `Issues` when both hold, and `DiscoveryAvailabilityDto.IssuesEnabled` tells the client.

- **Entity:** `MediaIssue` (`Domain/Entities/Discovery`, table `MediaIssues`): reporter, `MediaId` (nullable, set null when the media goes), `MediaType`, a snapshot of `Title` and `Subtitle` (`MediaIssueSnapshot`: the series and `S01E02` for an episode, the artist for an album or a track), `Category`, `Problem`, `TrackIndex`, `TrackLabel`, `Comment`, `ClientReportId`, `Status` (`MediaIssueStatus`: `Open`, `Resolved`, `Dismissed`), `ReportedAt`, `ResolutionNote`, `ResolvedByUserId`, `ResolvedAt`. A filtered unique index `IX_MediaIssues_OpenProblem` on `(UserId, MediaId, Problem)` where the status is open keeps one open report of a problem per account; the handler checks first and maps a unique violation to the same answer. Migrations `AddMediaIssues` for Postgres and Sqlite.
- **Catalog:** `MediaIssueCatalog` (`K7.Shared/Dtos/Discovery`) is the matrix the client and the server share: `For(mediaType)` gives the categories in order with their problems, `IsAllowed`, `PicksTrack` (sound or subtitles of a movie or an episode only), `RequiresComment` (`other.something-else`) and the bounds of the texts.

| Media | video | audio | subtitles | metadata | other |
|---|---|---|---|---|---|
| Movie | wrong-media, damaged, stutter, low-quality | wrong-language, out-of-sync, no-sound | missing, out-of-sync, wrong-language | wrong-title, wrong-poster | remove, something-else |
| SerieEpisode | as a movie | as a movie | as a movie | wrong-title, wrong-poster, wrong-episode | remove, something-else |
| Serie, SerieSeason | - | - | - | wrong-title, wrong-poster, wrong-episode | remove, something-else |
| MusicTrack | - | wrong-track, no-sound, damaged | - | wrong-title, wrong-poster | remove, something-else |
| MusicAlbum | - | no-sound, damaged | - | wrong-title, wrong-poster | remove, something-else |
| MusicArtist | - | - | - | wrong-title, wrong-poster | remove, something-else |

- **Commands and queries** (`Features/MediaIssues`): `CreateMediaIssue` (user; the media must pass `MediaAccessFilter.ApplyAllAsync`, else 404; the matrix is checked once the media is read, a second open report gives 422 `AlreadyReported`), `CancelMediaIssue` (the reporter, while open), `ResolveMediaIssue` and `DismissMediaIssue` (administrator, open only, 422 `NotOpen`), `ReopenMediaIssue` (422 `AlreadyOpen`, or `AlreadyReported` when the reporter opened the same problem again meanwhile), `DeleteMediaIssue`, `GetMyMediaIssues`, `GetAdminMediaIssues`. `MediaIssueReader` maps to `MediaIssueDto` with the names and what the address of the media needs (`ParentMediaId`, season and episode numbers). `GetAdminMediaRequests` also returns the problems, so the queue reads one call.

| Route | Policy |
|---|---|
| `POST /api/media-issues` | UserOrAbove |
| `DELETE /api/media-issues/{id}` | UserOrAbove |
| `GET /api/users/me/media-issues` | UserOrAbove |
| `GET /api/admin/media-issues` | AdminOnly |
| `POST /api/admin/media-issues/{id}/resolve`, `/dismiss`, `/reopen` | AdminOnly |
| `DELETE /api/admin/media-issues/{id}` | AdminOnly |

- **Notifications:** `MediaIssueEventPublisher` publishes `MediaIssueOpenedEvent` on create and `MediaIssueClosedEvent` on resolve or dismiss (descriptors and `OutboundNotificationEventHandler<T>` registered in `DependencyInjection.cs`; flat properties, `Issue...` parameters in `NotificationParams`). Rules are server-wide, so "tell the administrators" is a rule on the opened event. The reporter hears of a close or a reopen through `IMediaRequestNotifier.NotifyMediaIssueUpdatedAsync`, pushed by SignalR as `ReceiveMediaIssueUpdated` (`K7HubClient.MediaIssueUpdated`). A delivery that fails never fails the command.
- **Report link:** the dialog stores the logs of the device first with `IClientDiagnosticReportBuilder.StoreAsync`, which posts the same payload as the device settings page to `POST /api/diagnostics/client-reports/receipt` and gets `ClientDiagnosticReportReceiptDto.Id`. That id goes in `CreateMediaIssueRequest.ClientReportId`; the server keeps it only when the archive belongs to the reporter. An upload that fails sends the problem without it. The admin sheet links to `/admin/reports` and downloads the archive through `IDiagnosticsService.DownloadDiagnosticReportAsync`.
- **Client:** `ReportIssueMenuSection` is the menu entry (pages of movie, series, season, episode, artist, album; `MediaCardContextMenu`; `TrackContextMenu`), shown when `IMediaIssueAccess.CanReportAsync` is true (availability cached one minute). It opens `ReportMediaIssueDialog`: categories and problems from the catalog in `K7OptionList`, a track `K7Select` read from the first video file when `PicksTrack`, the comment, and **Send a playback report to the server** ticked by default. `MediaIssueLabels` (`Helpers`) gives the texts of a category, a problem or a status from their code (`video.wrong-media` -> `ProblemVideoWrongMedia`); `MediaIssueRoutes.CatalogHref` gives the page of the media. `CloseMediaIssueDialog` asks the note when an administrator closes a problem.

### Shared page views

A page of the catalog and the page of the same kind of title outside it are drawn by one component, so they look the same and change together. The view knows nothing of where the title comes from: each page reads its own data and fills the slots.

| View | Filled by | Slots |
|---|---|---|
| `PersonPageView` | `Person`, `ExternalPersonPage` | `NameActions`, `HeroActions`, `ChildContent` (the rows), `MissingContent` |
| `MediaHeroPageView` | `MusicArtistDetail`, `ExternalTitlePage` (movie, series, artist) | `Facts`, `Actions`, `AfterActions`, `ChildContent` (the rows under the hero), `MissingContent` |
| `AlbumPageView` | `MusicAlbumDetail`, `ExternalTitlePage` (album) | `Artists`, `Facts`, `Details`, `Actions`, `ChildContent` (the tracks) |

- The views own the skeleton, the backdrop, the first focus (`[data-initial-focus]`, else the first focusable action) and, for the hero, the scroll zones of `TvDetailScrollJs`. `MediaHeroPageView` adds no veil of its own behind the text (the scrims of `MediaPageBackdrop` darken the picture, as on the page of a movie of the catalog), shows the overview cut short and opens it whole in `OverviewDialog`.
- What a page writes in a slot carries the CSS scope of the page, not of the view. The stylesheet of a view reaches it with `::deep` under a wrapper the view owns, and the shared class names are `media-hero-name`, `media-hero-overview`, `media-hero-note`, `media-hero-fact`, `media-hero-action`.
- The rules of the album page are not scoped: they live in `wwwroot/css/album-detail.css`, every one under `.album-detail-page`, because two pages and a view share them.
- A slot cannot be named after an HTML void element (`Meta`): Razor refuses it.
- `Movie` and `Serie` still draw their own hero; they are the next candidates for `MediaHeroPageView`.

### Failures and stale answers

- A page tells a server that failed from a feature that is off: `DiscoverPage`, `DiscoverBrowsePage`, `MySpaceRequestsPage`, `ExternalTitlePage`, `MusicArtistDetail` and `AdminMediaRequestsPanel` keep a `_loadFailed` state, shown with the shared texts `LoadFailedTitle` and `LoadFailedSubtitle` and a **Try again** button (`data-testid="load-retry"`).
- A page that can be asked for another title while it reads one (`ExternalTitlePage`, `ExternalPersonPage`, `MusicArtistDetail`) counts its reads (`_loadVersion`) and drops an answer that is no longer the latest.
- `DiscoverPage` keeps its search in the address (`?q=`, replaced in place), so the back button and a shared link bring the results back, and says "no result" only once the text on screen was searched.

## Not covered

- A driver for a service that is not Radarr, Sonarr or Lidarr (the seam is `IMediaServiceDriver`).
- Requesting one track, or choosing one edition of an album.
