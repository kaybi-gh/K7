# Architecture

K7 follows Clean Architecture with a strict dependency direction:

```text
Domain -> Application -> Infrastructure -> Web (host)
                              ^
Shared (DTOs) ----------------+
Clients (Blazor) consume Shared + HTTP/SignalR from Web
```

Setup, style, and PRs: [CONTRIBUTING.md](../../CONTRIBUTING.md). Day-to-day: [developing.md](developing.md). UI constraints: [design.md](design.md). Releases: [releasing.md](releasing.md). Agents: [AGENTS.md](../../AGENTS.md).

## Layer responsibilities

| Project | Namespace | Role | May reference |
|---|---|---|---|
| `Server/Domain` | `K7.Server.Domain` | Entities, value objects, enums, events, interfaces | Nothing |
| `Server/Application` | `K7.Server.Application` | CQRS use cases (MediatR), validators, mappings | Domain |
| `Server/Infrastructure/*` | `K7.Server.Infrastructure.*` | EF Core, filesystem, ffmpeg, external HTTP | Domain, Application |
| `Server/Web` | `K7.Server.Web` | ASP.NET Core host, Minimal APIs, SignalR, setup UI | All server layers |
| `Shared/K7.Shared` | `K7.Shared` | DTOs and constants shared with clients | Domain enums + `nameof` only |
| `Clients/Shared` | `K7.Clients.Shared` | Client services, models, interfaces | K7.Shared |
| `Clients/Shared/UI` | `K7.Clients.Shared.UI` | Blazor pages, layouts, K7 component library | Clients.Shared |
| `Clients/Web` / `Clients/MAUI` | ... | WASM and MAUI hosts | Clients.Shared + Shared.UI |
| `Clients/DesignSystem` | `K7.Clients.DesignSystem` | Component catalog (Blazor Server showcase) | Shared.UI |

## Request flow

```mermaid
sequenceDiagram
    participant Client
    participant Endpoint as Minimal API endpoint
    participant MediatR as ISender
    participant Handler as Command/Query handler
    participant Db as IApplicationDbContext

    Client->>Endpoint: HTTP
    Endpoint->>MediatR: Send(request)
    MediatR->>Handler: Handle
    Handler->>Db: EF Core
    Db-->>Handler: data
    Handler-->>Endpoint: response / exception
    Endpoint-->>Client: JSON or ProblemDetails
```

Pipeline behaviors (order): Validation -> Authorization -> UnhandledException -> Performance.

Response compression: `ResponseCompressionExtensions` applies Brotli/gzip (fastest level) to `application/json` reads under `/api/` (`GET`, `HEAD`, `QUERY`). Writes and credential-bearing routes (API keys, app passwords, authentication, ephemeral tokens) stay uncompressed. Socket-based MAUI heads set `AutomaticDecompression`.

Exceptions map via `CustomExceptionHandler` (`ValidationException` 400, `ForbiddenAccessException` 403, `NotFoundException` 404). Handlers throw typed exceptions; no `Result<T>` wrapper.

Paged lists: a list route that gains filters or paging sends the total in the `X-Total-Count` header (`PagingHeaders`). Its presence tells a client that the server knows the filters. Without it (older server), the client reads everything and filters itself, as `DeviceListLoader` and `DeviceListFilter` do. Array routes keep an array body, so older clients still work: `PagedArray` on the server answers a page only when `pageNumber` or `pageSize` is given, and `K7ServerService.GetArrayPageAsync` reads it. A page with a list and a sheet inherits `PagedSheetPage`, which handles the address, the remembered filters, the loading on scroll and the selection. Keep the server and client filters in step.

CQRS layout: `Features/{Feature}/Commands|Queries/{Name}/{Name}.cs` (request + handler same file), validators alongside, domain event handlers under `EventHandlers/`. DTO mapping via extension methods in `Application/Common/Mappings/` (no AutoMapper). Endpoints in `Server/Web/Endpoints/` stay thin and delegate to `ISender`.

## OpenSubsonic compatibility layer

K7 exposes an OpenSubsonic-compatible facade under `/rest`, alongside the native `/api` used by first-party clients. Outbound Music intelligence calls go to AudioMuse's own HTTP API. When AudioMuse is configured as the mediaserver for K7, it reaches K7 through `/rest` with an OpenSubsonic `apiKey`.

| Concern | Behavior |
|---|---|
| IDs | Same Guid strings as `/api/medias/{id}` (no prefix) |
| Auth | `apiKey` query (extension `apiKeyAuthentication`) for admin/automation, or username + **app password** via `u`+`p` or Subsonic `t`+`s` (not the account password). API keys are not assigned to another user. Client name (`c`) registers an **External** device for admin devices, active streams, and history. |
| Implementation | `Application/Features/OpenSubsonic` + `Web/OpenSubsonic` |
| Streaming | Direct file when possible. Progressive ffmpeg transcode when `format` / `maxBitRate` requires it (`timeOffset` via `transcodeOffset`). History is written on `scrobble` / `reportPlayback`, not on `stream` alone. `reportPlayback` stopped uses the real position. Completion follows the effective K7 audio playback policy. Classic `scrobble(submission=true)` remains client-driven (full end). When a client starts another track without ending the previous one, K7 ends only the latest open session on that device at its known progress (no wall-clock backfill of older abandoned plays). Finished listens under 30s watched are flagged `IsSkipped` in playback history and increment `UserMediaState.SkipCount` (music player and Most skipped in watch stats). |
| Extensions | `apiKeyAuthentication`, `songLyrics`, `formPost`, `playbackReport`, `transcodeOffset`, `playQueueByIndex` |
| Starred | Mapped to `UserRating` with value `> 5` (same store as star ratings in the K7 UI) |
| Play queue | `getPlayQueue` / `savePlayQueue` and the ByIndex variants read and write an ad-hoc `DeviceMusicSession` on the External device for client name `c`. Cap 100. Two client names do not share a row. K7 does not auto-load that queue. |
| Admin progress | External clients hide the active-stream progress bar until `reportPlayback` provides a timeline (`HasPlaybackProgress`). |
| Scrobble scope | `scrobble` and `reportPlayback` record the user who owns the app password. App passwords are user-scoped and these requests are not a shared-profile session, so member fan-out does not run. |

Out of scope for the facade: video, podcasts, internet radio, public shares, chat, jukebox, user admin via Subsonic, bookmarks, sonic-path OS extensions. Backlog: richer OS `transcoding` endpoints (`getTranscodeDecision` / `getTranscodeStream`).

## Infrastructure split

Under `src/Server/Infrastructure/`:

| Project | Responsibility |
|---|---|
| `Configuration` | Options types (`Database`, `Authentication`, `Security`, `Paths`) |
| `Database/Context` | EF Core, Identity, OpenIddict, interceptors, DI entry |
| `Database/Providers/Postgres` | Postgres migrations assembly |
| `Database/Providers/Sqlite` | Sqlite migrations assembly |
| `ExternalServices` | Outbound integrations (including federation HTTP client) |
| `FileSystem` | Ensure config/metadata/log/transcode directories exist |
| `MediaProcessing` | ffmpeg, metadata providers (TMDb, TVDB, MusicBrainz, ...), lyrics provider (LRCLIB, behind `ILyricsProvider`) |

Migrations: always add for **both** providers - commands in [CONTRIBUTING.md](../../CONTRIBUTING.md#migrations).

## SignalR and transcoding

The Web host exposes a SignalR hub for remote control, synced playback (`SyncPlay` in code), and live UI updates (playback progress, user ratings, library changes, appearance preferences: a save sends `ReceiveAppearancePreferencesUpdated` to the group of the user, every open device applies it with `ThemeService.ApplyRemote`, which ignores the echo of a state the device already showed). A saved home layout sends `ReceiveHomeLayoutUpdated` the same way and `HomeFeedStore` loads the home again; arranged cards of Explore or My Space send `ReceiveCardPagesUpdated` and the open page reads its arrangement again. The defaults of the server are not pushed: an open device takes them at its next load. Proxies must allow WebSockets.

User ratings: `RateMedia` (and review upsert) broadcast `ReceiveUserRatingUpdated` to the acting user's hub group. Clients keep a session overlay (`IUserRatingSync`) so playlist/album/player `RatingStars` instances update immediately, including the originating session before the hub echo arrives.

Playback: client requests a stream decision -> remux vs transcode -> encoder selection (software or hardware) -> temp files under `Paths:Transcoding`. Details: [Operating - Transcoding](../admin/operating.md#transcoding).

## Federation (high level)

```mermaid
sequenceDiagram
    participant A as Server A admin
    participant SA as K7 A
    participant SB as K7 B
    participant B as Server B admin

    A->>SA: Request peer(remote BaseUrl)
    SA->>SB: POST peer-request
    B->>SB: Accept
    SB->>SA: Confirm + credentials
    SA->>SB: Discover remote libraries
```

Operator guide: [Operating - Federation](../admin/operating.md#federation). Social playback history is a live query of `MediaPlaybackSession` rows where the profile owner is the acting `UserId` (co-viewers are not federated), gated by `FederationContentType.PlaybackHistory` and the owner's Share privacy. Peers do not store a replica, so a personal delete (or last-participant shared delete) disappears on the next fetch. An actor opt-out that transfers `UserId` moves the federated row to the new actor. A co-viewer opt-out does not change federated history. Inbound peer stream logs (`GetFederationPlaybackHistory` / `StreamSessions`) are a separate surface. The taste profile is shared the same way, computed on demand and never replicated (`FederationContentType.TasteProfile`, see [Recommendations](recommendations.md#sharing-the-taste-profile)).

## Domain events

Entities inherit `BaseEntity` and raise `BaseEvent` via `AddDomainEvent()`. EF Core interceptors dispatch events after save. Non-EF paths (e.g. transcode failures, AudioMuse health) use `IDomainEventPublisher`.

## Inherited settings

The video player, music player, playback policy and track selection settings have a default on the server that accounts override one setting at a time (`InheritedSettingsSections`, `IInheritedSettingsService` in `Server/Application/Common/Settings`). The effective set is a stack: built-in values, server, server for the library, account, account for the library. Each layer holds only what it decides.

- The JSON stored for an account (or a shared profile, for the playback policies) names its choices and nothing else. No row means no choice. Never deserialize it alone: missing settings would show the built-in values instead of the ones of the server. Go through the service.
- A choice is recorded because the account made it, not because it differs from the server. It stays when the server default becomes equal to it, until `FollowServer` or a reset.
- `PATCH /api/users/me/preferences/{section}` takes the changed settings (`SettingsPatchDto`). Client pages build it with `SettingsPatchBuilder` from the last saved form (`Save...Async` in `UserPreferencesServiceExtensions`). The `PUT` with a complete set stays for older apps: what differs from the effective set counts as chosen.
- `GET /api/users/me/preferences/overrides` lists the choices with what each one replaces, `GET /api/users/{id}/preferences/overrides` the same for an administrator (no write counterpart, on purpose). Pages cascade `SettingOverrides`; a `K7SettingRow` or `K7SettingBlock` with a `SettingId` then shows its mark.
- The interface settings (`InterfaceSettingNames`: language, theme, corners, media pages, players, cards, navigation, home) are saved by their own endpoints, most of them as a whole. The `interface` section only lists them with the others (`InterfaceChoicesReader`, `AppearanceChoices`) and gives them back: its `PATCH` takes `followServer` and refuses values. A row names its choice with `OverrideId`; a page that is personal as a whole shows a `SettingPageOverride`, and its choice carries in `Details` each setting that differs (`AppearanceDifferences`, `CustomNavDifferences`, `HomeLayoutDifferences`). Names an account gave are left out for administrators.
- `LinkedProperties` are recorded together (equalizer preset and bands).
- `InheritedSettingsMigrator` ran once on the complete copies of older versions (`ServerSettingKeys.UserSettingsStoreChoicesOnly`).
- To add a setting, add it to the DTO and to `InheritedSettingTexts` (name, page and format in the list of customized settings; a test fails without it). To add a section, add it to `InheritedSettingsSections.All`.

Music settings reach the player of a device at sign-in (`AudioPlayerSettingsApplier`, called by `MusicSessionPersistenceService`). The device keeps the last ones for offline starts. A change made on another device is not pushed: it is heard at the next start.

The equalizer, the preamp and the limiter are chosen per device (`DeviceSoundSettings`, stored under `PreferenceKeys.DEVICE_SOUND`), for every account of the device. They lie over the effective settings, so the server default, or what an account chose in an older version, stays the starting point until the device chooses. The music settings page writes them on the device and never sends them to the server.

Appearance has its own rule, by group (`MediaPagesOwn`, `AudioPlayerOwn`, ...).

## Shared profiles

`SharedProfile` is a membership hat over real `User` accounts (not a fake user). When active (client sends `X-Shared-Profile-Id`, validated server-side against membership), continue watching uses profile-scoped `PlaybackBookmarks` (and durable watched flags on `SharedProfileMediaStates`), and history/stats queries for that session are scoped to sessions tagged with the profile. Personal mid-progress is not written to personal bookmarks or `UserMediaState` (so personal continue watching stays clean) - any member (host or co-viewer) can resolve and drive a shared session. Resume position and series next-up live in `PlaybackBookmarks` owned by the shared profile, not as fake 0% media states. Detail: [playback-bookmarks.md](playback-bookmarks.md). `MediaPlaybackSession` rows still record the acting `UserId` with `SharedProfileId` set and list the other members as co-viewers; personal history and watch stats include those sessions for every member. When a shared session newly completes, each member's personal `UserMediaState` is marked watched for that media (completed only - no personal CW pollution). A member with the `CanReassignHistory` capability (default on for Admin only, off for User/Guest. Admin overrides via `UserCapabilityOverride`) can later reassign a history item (`PUT /api/stats/history/{referenceId}/assignment`) between personal and a shared profile they belong to (host can also reassign another member's play on a hosted profile): the command retags `MediaPlaybackSessions`, maintains co-viewers, and updates `SharedProfileMediaStates` / personal continue-watching to match. A member can also delete a history item (`DELETE /api/stats/history/{referenceId}`) when they have the `CanDeleteHistory` capability (same defaults): a personal play removes the sessions and decrements that user's play/skip counts. A shared-profile play only opts the current user out (drop co-viewer or transfer the acting `UserId` to a remaining co-viewer) without changing other members' personal counts or the profile's `SharedProfileMediaState`. If nobody remains on that play, the sessions are removed and only the shared profile counts are adjusted. The host can still remove a shared play they did not join, without un-watching other members. An administrator can do the same for any row from Admin -> Playback history (`DELETE /api/admin/stats/history/{referenceId}`): personal plays are fully deleted (counts of that user only). Shared-profile plays remove the group sessions without decrementing members' personal counts. Admin reassign (`PUT /api/admin/stats/history/{referenceId}/assignment`) can target any shared profile and still requires `CanReassignHistory`. When a shared profile is deleted (including leave that removes the last viable membership), shared media states are merged into each member's personal `UserMediaState` before cascade delete. Playback policy settings (`SharedProfileSettings`), the optional content restriction profile (`SharedProfile.ContentRestrictionProfileId`), optional age restriction (`SharedProfile.AgeRestrictionEnabled` plus `ViewerDateOfBirth` and `HideUnratedTitles`, default hide unrated), and shared playlists (`SharedProfilePlaylists`) are owned by the profile itself, not the host personally: `MediaAccessGuard` and the playback policy provider prefer the active shared profile's own settings over the acting member's personal ones, and a shared profile with no restriction profile assigned means unrestricted for that session (no fallback to a member's personal profile). Age restriction is the same: it runs only when the flag is on and a date of birth is set. Person `GetPersonKnownFor` follows the same resolution and returns no external posters when a restriction profile or age restriction is in effect, because those TMDB images are not in the library and cannot be evaluated against restriction rules. An optional profile avatar is stored as `MetadataPicture` (`SharedProfileAvatar`) linked via `SharedProfileId`; when set, clients show a single `K7Avatar` instead of the stacked member `K7AvatarGroup`. Native clients keep a device-wide shared-profile cache merged by id across sign-ins, so a profile pinned with **Show on this device** stays on the profile selection screen even after a local user who is not a member signs in.

## Guest sign-in

The native clients sign in as guest with a K7 grant of the token endpoint: `POST /connect/token` with `grant_type=urn:k7:params:oauth:grant-type:guest` (`K7GrantTypes.Guest`) and `client_id=k7-native`, no credential. The server issues the tokens of the Guest account while that account is active, and answers `access_denied` otherwise. It is a grant, not an API route, because OpenIddict signs in only from its own endpoints. The web client signs guests in on the server-rendered welcome page (cookie) instead.

## Managed accounts (guardians)

`UserGuardian` links a managed `User` to a guardian `User` (many to many, unique per pair, both foreign keys cascade). There is no flag and no role: an account is managed when it has at least one row. Only `UpdateUserGuardiansCommand` (Administrator) writes the links, and it replaces the whole list (`PUT /api/users/{id}/guardians`). The managed account must be a local account with the User role and never an Administrator. `UpdateUserRoleCommand` refuses the Administrator role while links exist.

The only thing a link grants is in the device authorization flow. `POST /connect/verify` still authenticates the browser cookie of the person on the device-link page, then accepts two extra form fields: `target_user_id` (domain user id, empty for the signed-in user) and `pin`. `GetGuardianSessionTargetQuery` checks the link and rechecks the state of both accounts (active, local, roles) at that moment. The PIN is verified with `VerifyUserPinCommand`, never carried by a request that can throw, because `UnhandledExceptionBehaviour` logs a failing request whole. On success the endpoint signs in the OpenIddict principal of the managed account, so the token carries no trace of the guardian and `/connect/token` treats it as any other session. On refusal it redirects to `/link` with `error` (`access_denied` or `invalid_pin`), the `user_code` and the `target_user_id`, and the user code stays usable. `GET /api/users/me/managed-accounts` feeds the account picker of the page with the same rules. End to end coverage: `GuardianDeviceLinkTests` in `tests/Web.SmokeTests`.

## UI layout

| Area | Path |
|---|---|
| Pages | `src/Clients/Shared/UI/Pages/` |
| Layouts | `src/Clients/Shared/UI/Layout/` |
| K7 components | `src/Clients/Shared/UI/Components/` |
| Client services | `src/Clients/Shared/Services/` |
| Tokens / themes | `src/Clients/Shared/UI/wwwroot/` |
| DesignSystem catalog | `src/Clients/DesignSystem/` |

**Triad:** `.razor` + `.razor.cs` + optional `.razor.css`. Put logic in `.razor.cs`; keep `@code` only for tiny leaves (about 15 lines or fewer of parameters/no methods). Never leave both a non-trivial `@code` block and a `.razor.cs` on the same component. No third-party UI frameworks in pages. Theming and visual rules: [design.md](design.md). Localization and DesignSystem workflow: [developing.md](developing.md).

Native clients keep Home mounted across navigation (`FeedHub`). The same host keeps the Discover page (`/discover`), its Browse view (`/discover/browse`) and the page of an artist outside the catalog (`/discover/artists/{mbid}`): `DiscoverRoute` holds their addresses and draws nothing while `FeedHubPageHost` keeps the page, so the back button from a title finds the rows, the pages and the scroll as they were. A page brought back by a link with another tab, search or filters in its address follows it (`FollowAddressAsync`). `HomeFeedStore` is a process singleton scoped by identity user id plus the optional active shared profile id. Switching a local user (or shared profile) on MAUI reloads the home rows and continue-watching cache instead of reusing the previous feed. The SignalR hub reconnects so playback-progress events follow the new identity.

TV Home and Explore keep MediaCards mounted in a shown shelf. TV vertical shelves grow a mounted row range and do not re-render on D-pad until a new shelf must mount. Explore row components stay mounted so genre/home feeds prefetch while their carousel DOM is parked. TV Home updates the hero via `HomeTvHero.ApplyFocusedItem` so D-pad moves do not re-render every carousel. Title and meta follow focus immediately. Backdrop JPEG decode waits until focus has settled (`TvHeroFocusSettle`, about 200 ms) so skipped cards are not fetched. TV Home and Explore wire MediaCard `OnFocused` through `SuppressRenderEventHandler` so a D-pad move does not `StateHasChanged` the feed. Delayed `focusFirst` retries keep the card the user already reached instead of jumping back to the first MediaCard. TV SerieSeason does the same with `SerieSeasonTvHero.ApplyFocusedEpisode` and `MediaPageBackdrop.ApplyFocusedImage` (Medium stills, decode then fade, same settle window). Explore TV hero cancels in-flight `GetMediaAsync` when focus moves on. Hero backdrops decode then fade in at Medium so Movie/Serie can reuse the Home bitmap. `MediaPageBackdrop` keeps the CSS viewport width of its last pick, so from the second media page on it picks the backdrop in its first render and the request leaves with the page. Person backdrops rotate on a timer. Filmography focus does not change them. MusicArtist uses a static portrait color wash. TV library browse (`LibraryGroupView`) keeps D-pad focus off the parent render and lets `K7VirtualGrid` own scroll so Virtualize does not jump to the top. On TV the poster grid is capped at eight columns so tiles stay larger. Virtualize overscan is four rows. JPEG warmup is the mounted window plus a short lookahead, not whole cached pages. Grid D-pad walks the logical catalog (row index). Virtualize only mounts a window and fetches that range in the background, same as mouse-wheel on desktop. D-pad also prefetches ahead of focus because it can outrun Virtualize scroll. Unloaded slots are empty tiles until their page arrives. Android WebView drops the repeat count of a held key (every keydown has `repeat` false, one keyup at the end), so `navigation.js` marks a keydown of a key that has not come up again as a repeat, in a window capture listener that runs before the others. A held D-pad key glides: from the first key repeat, `browseView.js` covers the grid with a drawn stand-in (tiles at the grid's cell positions, titles, focus ring, and its own scrollbar thumb, sized and placed like the grid's at that scroll position, over the grid's scrollbar) and moves it with transforms only, so no row mounts while the key is held (a row of MediaCards takes about 300 ms on a TV box). Its speed ramps like the seekbar: one row every other repeat for the first second, then one row per repeat, then two after three seconds (`GLIDE_SLOW_MS`, `GLIDE_FAST_MS`); a new press restarts the ramp. The stand-in asks `K7VirtualGrid.OnGlideRangeAsync` for the tiles of its range (`GlideTileLabel`: title and the jump-index initial of the sort title) at most every 200 ms; the stand-in stops short of the jump index, whose letter of the focused title lights up (`aria-current`, set by `browseView.js`) and stays on the last one known while the glide runs ahead of the pages. Out of a glide the same letter follows focus: with `GlideLetters` each grid cell carries the initial in `data-initial` (from `GlideItemLabel`, which provider grids get too), read on `focusin` without a .NET render. A letter picked on the index lights itself, since focus stays on the index. On collection and playlist pages the index stays hidden until the header has folded on scroll, and a glide does not scroll the grid: from the top of such a list the held key first moves row by row until the index shows (`GLIDE_INDEX_WAIT_MS`, 800 ms at most), then glides. Titles are asked for ahead of the glide in its direction (above the focused row when going up). The eased scroll of the stand-in is held so the focused row stays on screen: at full speed it trailed that row by more than a screen on a TV box. `LibraryGroupView` answers from its page cache (`BrowseView.GridGlideLabels`) and fetches the pages of that range meanwhile, dropping the fetches far behind. Grids with `Items` use `GridGlideItemLabel` (collections). `GlideLetters` turns the letter on. 250 ms after the last repeat the grid scrolls once to where the stand-in shows the row, and the stand-in fades out once that row has focus (2 s at most). The stand-in lives in a shadow root styled through `::part()` in app.css: in the document, each title change re-ran the page's `:has()` rules. Those rules are kept off hot paths: a `:has()` whose subject contains common elements made every DOM change on a page cost about 75 ms on a TV box. The CSS image spinner sits after its image and hides through a sibling selector, carousel loop-back variants key off an earlier `.carousel-item`, and `BrowseView` marks itself `browse-view--jump-index`. Fast scroll does not cancel in-flight pages (that left empty tiles stuck). Jumping a letter cancels out-of-range fetches and only loads that window. Title order is the database order of `SortTitle` (ordinal on both providers), so a sort title is stored normalized: `MediaSortTitleHelper.Compute` moves a leading article to the end ("Aventures de Pinocchio, Les"), and `BaseMedia.SortTitle` itself strips accents and upper-cases the first letter (`SortTitleText`) whatever writes it (providers, MusicBrainz sort names, peers, a manual edit). Sort titles saved before that kept accents and lower-case letters and sorted after "Z"; `MediaSortTitleRepairService` rewrites them a minute after start (`NormalizeMediaSortTitlesCommand`, locked values included, only values that change). The jump index, its letter search and the glide letter read the same initial (`BrowseAlphabetJump.InitialOf`: the base letter, "#" outside A to Z). When a page arrives, mounted placeholder slots become MediaCards in place without rebuilding the virtualize window. It only exits to the toolbar / navbar at scroll top. Filter and sort overlays (`K7Menu`, `K7Select`) stay hidden until placed, skip re-anchor while open, and on TV open under the toolbar control.

Movie and series trailers (TMDb / TVDB YouTube ids) play in a fullscreen opaque overlay by default. The overlay has no `backdrop-filter` or ancestor `transform`, so the browser can hardware-decode the iframe. `VideoPlayerSettingsDto.OpenTrailersExternally` (user override of the server default) sends YouTube to the system app on native clients and TV instead. Web desktop/phone always stay in the overlay. Non-embeddable sites always open externally. The native Android TV app always opens them externally (`TrailerPlaybackHelper.IsNativeTv`): the YouTube iframe shares the WebView main thread and stutters on TV boxes. It falls back to the overlay when nothing opens the link. On Android, `MauiExternalLinkService` sends a link to the app that owns it (YouTube, SmartTube) rather than to a browser, and never to the browser stub of Android TV, which takes https links and shows nothing.

MAUI `BlazorWebView.StartPath` opens `/select-profile` (or `/welcome` when no local users, `/linkdevice` on TV when Guest is disabled, or `/` for solo auto-login) so `MainLayout` / FeedHub do not run around `RedirectToLogin`. Video.js and audio player scripts are deferred until after first paint on Windows / Web (`PlaybackAssetLoader`). Play awaits them if the prefetch has not finished.

## Video playback (MAUI)

During video play on Android/iOS/Windows/Linux, MAUI uses a **native overlay** on top of the decode surface (ExoPlayer / MediaElement on Android, MediaElement on iOS, LibVLC on Windows and Linux Direct Play). Windows HLS uses Video.js in WebView2 under the same native chrome. Linux HLS uses Video.js in WebKitGTK under that same overlay. Web WASM stays Video.js + Blazor controls. Browse UI stays Blazor Hybrid. Details: [video-playback.md](video-playback.md).

## Music playback (MAUI Android)

Android music uses two Media3 ExoPlayers in `K7MediaLibraryService` (session player + idle player) so crossfade and gapless can overlap. Gapless prebuffer prepares the next URL while `CurrentTrack` is still the outgoing title, so the idle player stamps MediaItem metadata from that source `IndexedFileId` / `MediaId` rather than the outgoing queue row. Otherwise Android Auto keeps the first cover and title through the second song. The Media3 session binds to the incoming player as soon as that source is prepared, so the notification title is the incoming track. In-app chrome (title, cover, rating) stays on `CurrentDisplayedTrack` (the outgoing track) until the blend ends. `CurrentPlayingTrack` is already the incoming title. Lock-screen Next skips that title. Previous returns to the outgoing (last notification) title instead of seeking the dying player. After the blend, the incoming player is promoted in place (`ForwardingSimpleBasePlayer.setPlayer`). Radio then prepends already-played K7 queue rows and appends upcoming ones onto that single MediaItem so Android Auto previous can leave the current title. The next track is not reloaded onto the freed session player. A user skip during the blend cancels the fade and applies the new source. Phone Bluetooth (AVRCP, not Android Auto) skip uses the single-item intercept path: reuse the prebuffered next source when possible so the idle ExoPlayer is promoted, otherwise hard-cut (`Stop` + new `MediaItem`) so A2DP does not keep the old AudioTrack while MediaSession already shows the next title. In-app Next on a radio uses the same hard-cut. Seeking a native Media3 playlist from `SourceChanged` used to change artwork while audio stayed on the previous URI. Android Auto skip still uses the ExoPlayer playlist as source of truth. Next/previous seek the Media3 timeline, then `IAudioPlayerService` copies the current index without reloading the stream. Car radios still fast-start on a small first batch so playback is not blocked on a large fetch. Android Auto gets the first playable URI as soon as it exists, plus any extra URIs that resolve within a short budget. Remaining radio rows append after the player is ready. Media3 then `setMediaItems` the returned list, which can wipe extras, so the service re-reads the live player timeline and refills until it matches the K7 queue. The session player must stay IDLE or ENDED while that batch is resolving (empty Media3 timeline). Advertising READY so lock-screen Next stays tappable used to crash `GetState` and Android Auto showed "Unable to load your selection". Refill then appends to the Media3 playlist. In-app radios keep a single MediaItem so phone Next does not go through that playlist. Android Auto can bind this service without `MainActivity`. The service applies the server URL and restores the session before browse/play so the car does not depend on opening the phone app first. Headless restore also enables `AudioPlaybackProgressTracker` (admin active streams, scrobbles, history) and flushes `PendingPlaybackEvents` without waiting for Blazor paint. Android Auto custom actions (shuffle, repeat, 0-5 star cycle mapped to the 0-10 user rating) go through `IAudioPlayerService` and `IRatingService`. Media3 shuffle/repeat commands are forwarded the same way so the car never uses ExoPlayer's own shuffle order. A brief `NetworkAccess.None` while Bluetooth comes up must not wipe a still-valid Bearer. Headless restore retries until an online token is ready, and a 401 from ExoPlayer refreshes then prepares again. A network loss (`AndroidAudioRecoveryPolicy`: connection errors, timeouts, HTTP 408 / 429 / 5xx) keeps the MediaItems and position: the service prepares again after 2, 4, 8, 16, then 30 s, or 1 s after the connection returns, for 10 minutes. Meanwhile the session reports BUFFERING without the error (READY when paused), because Android Auto shows "Source error" and drops the player otherwise. Pause and stop end the retries. The music players buffer up to 2 minutes or 24 MB, and player errors go to `client.log`. Windows music stays on WebView2 / Web Audio. Linux music uses that same Web Audio path in WebKitGTK. iOS uses dual `AVPlayer`.

## Music album identification

Read-only pipeline: K7 never rewrites tags, so every decision is stored on `MusicAlbum` (`IdentificationSource`, `IdentificationConfidence`, `IdentificationScore`, `IdentificationReviewReason`, `IdentificationCandidates`). Code lives in `Application/Features/Medias/Services/MusicIdentification/`.

1. `MusicFileEvidence` keeps the tag reading and the path reading of a file side by side (`MusicTagSanitizer` drops placeholder tags).
2. `MusicAlbumGrouper` groups files per album folder, splits only on strong evidence, and votes the album name / artist / year (`MusicAlbumLocalEvidence`). `FileIndexer` queues one `CreateMediaCommand` per group.
3. `MusicMetadataIdentityService.ResolveAlbumAsync(evidence, ...)` trusts embedded ids, else runs `MusicAlbumIdentificationCascade` over a keyed `IMusicAlbumCandidateProvider` (MusicBrainz). `MusicAlbumSearchPlanner` orders the queries; `MusicAlbumCandidateScorer` scores each candidate on content and classifies it High / Medium / Low.
4. `CreateMediaCommand` stamps the outcome on the album. `RefreshMediaMetadatasCommand` applies full metadata at High and `ApplyLightMetadata` (ids and cover only, no track shells) at Medium.
5. `Manual` (`ReidentifyMediaCommand`) and `Local` (`KeepLocalMusicAlbumIdentificationCommand`, shown as "left unmatched": nothing is written next to the files) sources are settled (`RestartMusicAlbumIdentificationCommand` unsettles one album and requeues its files): `CreateMediaCommand` replays them instead of searching, rematch included.
6. A non-null `IdentificationReviewReason` surfaces as `DiagnosticIssue.MusicIdentificationReview`.

A provider without a keyed `IMusicAlbumCandidateProvider` keeps the legacy single-hit `SearchAsync` path and leaves the album stamps null.

### File-less track shells

At High, `RefreshMediaMetadatasCommand` adds a file-less `MusicTrack` for each slot of the chosen release that the album does not hold (`MusicAlbumTrackMatchHelper.CreateMissingTrackShells`). A slot is held by a track at the same disc+track, by the unique same-disc title (curly and straight apostrophes are the same title), or by a track that already carries the release's MusicBrainz recording id under a compatible title.

Nothing in the database prevents a second track on a slot, so the order of the writers matters:

- `CreateMediaCommand` queues the album refresh only after it has saved the tracks of its files. It used to queue it first: a worker started the refresh at once, the refresh read the album without those tracks, and saved their slots again as shells seconds later (one song twice, the shell holding the edition's ISRC and recording id).
- The refresh loads the album's tracks again after the provider call, which can take seconds, so tracks saved meanwhile hold their slots.
- After its save, the refresh runs `SameAlbumDuplicateTrackRepairHelper.FoldFileLessShellsAsync` on the album; `CreateMediaCommand` runs it too when it adds files to an existing album. A shell is folded into the track with a file on the same disc+track with a compatible title, or on the unique same-disc title when one side has no track number (a shared recording id or ISRC settles a title found twice). Its external ids (the kept track keeps its own recording id and ISRC), artist credits and user state (`MediaUserStateTransferHelper`: plays, ratings, playlists, collections, bookmarks) move to the kept track, then the shell is deleted. This also repairs albums damaged before the fix on their next refresh.

## Music session

Each device stores one music snapshot in `DeviceMusicSessions` (source, cursor, window). A playlist, album, artist, or radio keeps one previous track, the current track, and up to 8 upcoming tracks, then refills from that source. A queue without a source keeps up to 100 tracks. The Sessions page lists live playback on other devices and these saved rows. OpenSubsonic `getPlayQueue` / `savePlayQueue` and the ByIndex variants use the External device row for client name `c`, ad hoc, cap 100. `RememberMusicSession` defaults to on. Null in older settings JSON means on.

## Offline downloads (MAUI)

Offline transfers run in-process via `DownloadManager` (`HttpClient` streaming). The queue is in-memory: force-stop or process death still loses in-progress transfers (completed files persist in SQLite + `AppData/downloads`)). The SQLite file is `k7-offline.db`, read and written with raw `Microsoft.Data.Sqlite` (`OfflineDatabase`, no EF Core, for NativeAOT); its schema is the one EF created before, so existing devices keep their downloads. The OpenIddict client tokens live in `k7-openiddict-tokens.db` (`K7TokenStore`); the former `k7-openiddict.db` held only short-lived flow tokens (the refresh token is in SecureStorage) and is deleted on first start.

`ConnectivityService.IsOnline` is false only for `NetworkAccess.None`. A self-hosted server is often reached over a LAN with no upstream Internet, which the system reports as `Local` or `ConstrainedInternet`; treating those as offline kept progress in the local journal while the server was reachable. A call that fails while online still falls back to the journal.

Offline playback progress and ratings are queued in `PendingPlaybackEvents` with `IdentityUserId`. `PlaybackSyncService` flushes them after first Blazor paint (past select-profile / splash), or immediately after a headless Android Auto session restore, for the currently **online** authenticated user. Rows without a user id are dropped and never sent.

On Android, a `dataSync` foreground service (`DownloadForegroundService`) with an ongoing notification keeps the process alive while **user** downloads are queued, preparing, or transferring. Music-cache lookahead does not start that service (playback already has a media foreground service). Other MAUI platforms have no equivalent keep-alive yet.

Music-cache lookahead (`MusicCacheService`, rules in `MusicCachePolicy`) queues the next tracks as cache items once the current track has played 10 s. Cache downloads yield to the stream only while it is short of data: they pause when the player is buffering or has less than 15 s ahead, and resume from 30 s ahead or once the current track is fully loaded. A head that does not report its buffer keeps them paused during playback. The number of tracks comes from the per-network lookahead setting (3 on Wi-Fi, 2 on mobile data until the user picks a value), not from the download network switches, which only gate downloads the user asks for. At the size limit (500 MB by default), the oldest cached tracks are deleted down to 80 % of it, except the previous, current and next tracks. Returning online starts the lookahead again for the current track. On Android, `CachedTrackResolver` picks the cached file or the stream when ExoPlayer opens a track, because an Android Auto playlist fixes its URLs before the cache has fetched the next tracks. The choice stays the same for that URL: the two sources may not have the same bytes.

When a radio refill fails, `MusicRadioPlaybackService` retries after 15 s, or as soon as the device reports a network again or the hub reconnects.

## API call timeouts (clients)

`ApiResponseTimeoutHandler`, the innermost handler of the `K7ServerService` client, fails an API call that gets no response headers within 15 s (`ApiRequestTimeout.ResponseWait`) with the same `TaskCanceledException` (inner `TimeoutException`) as an `HttpClient` timeout. Each attempt has its own bound, so the retry after a token refresh gets a fresh 15 s. Uploads (multipart or stream bodies), download transfers and report calls flagged with `AllowingSlowResponse()` keep the `HttpClient` bound (100 s). `DiagnosticHttpFailureHandler` logs these timeouts as `timed out`: only a cancellation the caller asked for stays out of the client log.
