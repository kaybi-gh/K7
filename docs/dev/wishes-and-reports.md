# Wishes and problem reports

Two features built on the pages of [Discovery](discovery.md): titles kept for later, and problems reported on titles of the catalog.

## Wish collections

Wishes are a kind of collection. `Collection.Kind` is `CollectionKind.Standard` or `CollectionKind.Wishes`.

- **Model.** A `CollectionItem` holds either a media of the catalog (`MediaId`, now nullable) or, in a wish collection only, a title of the provider: `ProviderName`, `ExternalId`, `ExternalMediaType` and a snapshot (`ExternalTitle`, `ExternalYear`, `ExternalPosterUrl`, `ExternalSubtitle`) so the list reads without the provider. `AddedAt` is when the entry was made, `AnnouncedAt` when the rules were told it arrived. Filtered unique indexes keep one entry per media (`IX_CollectionItems_CollectionId_MediaId`) and one per title (`IX_CollectionItems_CollectionId_Title`) in a collection; `IX_CollectionItems_Title` serves the arrival check.
- **The default.** `Collection.IsDefault` marks the wish collection the one-click entries use; `IX_Collections_DefaultWishes` keeps one per account. `DefaultWishCollection.GetOrCreateAsync` makes it ("My wishes", private, newest first) the first time it is asked for: by `GetWishes`, by a one-click add, or by `GetCollections` for an account that may keep collections. It cannot be deleted (`DeleteCollectionCommand` refuses with a validation error); `SetCollectionHiddenCommand` hides it from the lists (`IsHidden`, `GetCollections` leaves it out unless `IncludeHidden`). `SetDefaultWishCollectionCommand` moves the mark to another wish collection of the account and shows it. The client shows the default with the localized title (`CollectionDisplay.Title`, `CustomNavHrefHelper.DefaultWishesTitleKey`) as long as its stored title is still `WishesDto.DefaultTitle`.
- **Rules.** A title outside the catalog goes only to a wish collection whose `MediaType` is empty or the same (`AddCollectionTitleCommand`, `POST /api/collections/{id}/titles`). `WishCollectionService` does the one-click add and remove (`/api/users/me/wishes/{mediaType}/{externalId}` and `/api/users/me/wishes/medias/{mediaId}`): it checks the title at the provider through the same filters as a page (age gate, restriction profile), points the entry at the media when the catalog already has it, and dedupes. Removing takes the title out of the default only. A wish collection has no visibility scope: it is private.
- **Arrival.** `WishArrivalService.CheckAsync` looks for entries of a title the catalog now has: the entry stays and becomes the media (`MediaId` set, the reference kept), an account with the same media twice in a collection keeps one entry, and `WishTitleAvailableEvent` is raised once per account and title. `AnnouncedAt` is saved before the rules hear about it, so a failing rule or a second check never tells twice. Notification rules store the name of the event.
- **Reading.** `GetCollectionItemsWithPaginationQuery` returns `CollectionItemDto.Media` for a media and `CollectionItemDto.External` (an `ExternalTitleDto` with its state from `ExternalTitleStateResolver`) for a title, to the owner only. `CollectionDetailPage` mixes `ExternalTitleCard` (grid) or `ExternalTitleListItem` (list) with the media cards in their order. Every other reader of collection items skips entries without a media: the federation collections and the social profile previews and counts, the cover previews, the edit dialog.
- **Menus.** `MediaAddToMenu` is the **Add to** line of the menu of a media: every wish list of the account that takes the type (`GetMediaWishListsQuery`, `/api/users/me/wishes/medias/{mediaId}/lists`: default first, hidden and dynamic lists left out), ticked in place, then the pickers of a playlist and of a collection. An account without a default list gets an entry without an id: ticking it adds through the one-click route, which makes the list. It shows only with `CanCreatePlaylist`.
- **Migration `WatchlistToWishCollections`** (Postgres and Sqlite) creates the wish collections: `Collection.Kind`, `IsDefault`, the entry columns of a title and their indexes.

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
- **Client:** `MediaMoreMenu` holds the menu entry, under **More** (pages of movie, series, season, episode, artist, album; `MediaCardContextMenu`; `TrackContextMenu`), shown when `IMediaIssueAccess.CanReportAsync` is true (availability cached one minute). It opens `ReportMediaIssueDialog`: categories and problems from the catalog in `K7OptionList`, a track `K7Select` read from the first video file when `PicksTrack`, the comment, and **Send a playback report to the server** ticked by default. `MediaIssueLabels` (`Helpers`) gives the texts of a category, a problem or a status from their code (`video.wrong-media` -> `ProblemVideoWrongMedia`); `MediaIssueRoutes.CatalogHref` gives the page of the media. `CloseMediaIssueDialog` asks the note when an administrator closes a problem.

### Shared page views

A page of the catalog and the page of the same kind of title outside it are drawn by one component, so they look the same and change together. The view knows nothing of where the title comes from: each page reads its own data and fills the slots.

| View | Filled by | Slots |
|---|---|---|
| `PersonPageView` | `Person`, `ExternalPersonPage` | `NameActions`, `HeroActions`, `ChildContent` (the rows), `MissingContent` |
| `MediaHeroPageView` | `MusicArtistDetail`, `ExternalTitlePage` (movie, series, artist) | `Facts`, `Actions`, `AfterActions`, `ChildContent` (the rows under the hero), `MissingContent` |
| `ListPageView` | `MusicAlbumDetail`, `PlaylistDetail`, `DynamicPlaylistDetail`, `CollectionDetailPage`, `SerieSeason` (off TV), `ExternalTitlePage` (album) | `Cover`, `TitleContent` (in place of the heading), `Subtitle`, `Facts`, `Details`, `PrimaryActions`, `SecondaryActions`, `BarActions` (the reduced bar), `ChildContent` (the tracks or titles) |

- The views own the skeleton, the backdrop, the first focus (`[data-initial-focus]`, else the first focusable action) and, for the hero, the scroll zones of `TvDetailScrollJs`. `MediaHeroPageView` adds no veil of its own behind the text (the scrims of `MediaPageBackdrop` darken the picture, as on the page of a movie of the catalog), shows the overview cut short and opens it whole in `OverviewDialog`.
- What a page writes in a slot carries the CSS scope of the page, not of the view. The stylesheet of a view reaches it with `::deep` under a wrapper the view owns, and the shared class names are `media-hero-name`, `media-hero-overview`, `media-hero-note`, `media-hero-fact`, `media-hero-action`.
- The rules of `ListPageView`, `MediaListRow` and `TopTracks` are not scoped: they live in `wwwroot/css/list-page.css`, because several pages share them.
- A slot cannot be named after an HTML void element (`Meta`): Razor refuses it.
- `Movie` and `Serie` still draw their own hero; they are the next candidates for `MediaHeroPageView`.

### Failures and stale answers

- A page tells a server that failed from a feature that is off: `DiscoverPage`, `DiscoverBrowsePage`, `MySpaceRequestsPage`, `ExternalTitlePage`, `MusicArtistDetail` and `AdminMediaRequestsPanel` keep a `_loadFailed` state, shown with the shared texts `LoadFailedTitle` and `LoadFailedSubtitle` and a **Try again** button (`data-testid="load-retry"`).
- A page that can be asked for another title while it reads one (`ExternalTitlePage`, `ExternalPersonPage`, `MusicArtistDetail`) counts its reads (`_loadVersion`) and drops an answer that is no longer the latest.
- `DiscoverPage` keeps its search in the address (`?q=`, replaced in place), so the back button and a shared link bring the results back, and says "no result" only once the text on screen was searched.
