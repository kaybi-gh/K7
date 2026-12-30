# Architecture

K7 follows Clean Architecture with a strict dependency direction:

![Which project uses which: Web, Infrastructure and Application on the server, the hosts, Shared/UI and Clients/Shared on the clients, all above Domain](drawings/layers.svg)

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

![A request goes from the client to the endpoint, through the pipeline, to the handler and the database](drawings/request.svg)

Pipeline behaviors, in the order of `AddApplicationServices`: UnhandledException, Authorization, MediaAccess, Validation, AdminRequestQueue, Transaction, Performance.

Response compression: `ResponseCompressionExtensions` applies Brotli/gzip (fastest level) to `application/json` reads under `/api/` (`GET`, `HEAD`, `QUERY`). Writes and credential-bearing routes (API keys, app passwords, authentication, ephemeral tokens) stay uncompressed. Socket-based MAUI heads set `AutomaticDecompression`.

Exceptions map via `CustomExceptionHandler` (`ValidationException` 400, `ForbiddenAccessException` 403, `NotFoundException` 404). Handlers throw typed exceptions; no `Result<T>` wrapper. An unknown address opened in a browser answers with the "page not found" page (`UseNotFoundPage`); API, streams and assets keep a bare 404.

Paged lists: a list route that gains filters or paging sends the total in the `X-Total-Count` header (`PagingHeaders`). Its presence tells a client that the server knows the filters. Without it (older server), the client reads everything and filters itself, as `DeviceListLoader` and `DeviceListFilter` do. Array routes keep an array body, so older clients still work: `PagedArray` on the server answers a page only when `pageNumber` or `pageSize` is given, and `K7ServerService.GetArrayPageAsync` reads it. A page with a list and a sheet inherits `PagedSheetPage`, which handles the address, the remembered filters, the loading on scroll and the selection. Keep the server and client filters in step.

CQRS layout: `Features/{Feature}/Commands|Queries/{Name}/{Name}.cs` (request + handler same file), validators alongside, domain event handlers under `EventHandlers/`. DTO mapping via extension methods in `Application/Common/Mappings/` (no AutoMapper). Endpoints in `Server/Web/Endpoints/` stay thin and delegate to `ISender`.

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

Playback: client requests a stream decision -> remux vs transcode -> encoder selection (software or hardware) -> temp files under `Paths:Transcoding`. Details: [Operating - Transcoding](transcoding.md#transcoding).

## Federation

Two administrators agree, then the servers talk to each other: see the drawing in [Federation](federation.md#peering-flow). What the servers show each other is under [Social content](federation.md#social-content).

## Domain events

Entities inherit `BaseEntity` and raise `BaseEvent` via `AddDomainEvent()`. EF Core interceptors dispatch events after save. Non-EF paths (e.g. transcode failures, AudioMuse health) use `IDomainEventPublisher`.
