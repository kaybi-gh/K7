# Retrospective

A retrospective is the review of a period of plays of one user, told as slides. This page explains how it is computed and how it stays private. User and admin views: [user guide](../user/guide.md#retrospective), [operating](../admin/operating.md#retrospectives).

## Not stored

`IRetrospectiveBuilder.BuildAsync(userId, period)` computes a `RetrospectiveDto` from `MediaPlaybackSession` on demand. Nothing is precomputed: deleting or reassigning history changes the result, and there is no snapshot to migrate or to purge. The result is kept in `IBoundedMemoryCache` for one hour, ten minutes when the period is not over.

The only table is `RetrospectiveLinks` (public links): owner, SHA-256 of the token, period, time zone, expiry, `RevokedAt`, access counter.

## What counts

- A play is a distinct `ReferenceId` among completed sessions (`CompletedAt` set), the same rule as watch stats and the hit parade. A play resumed in a second session keeps its `ReferenceId`, so it counts once and its durations add up.
- The plays of a user are the sessions they own plus the ones they joined as a co-viewer (`MediaPlaybackSessionCoViewer`).
- `SharedPercent` is the part of video plays watched with someone: a co-viewer row, a session on a shared profile, or a session that carries `CoWatchingWithSnapshot`.
- A period is two dates read in a time zone (`RetrospectivePeriod`), at most 366 days. `Year` is set when it is exactly a calendar year.
- Music moments: the most repeated track is the highest count of one track in one local day (three plays at least); the late night track is the most played before 5 in the morning (three plays at least); a discovery is a track never finished before the period.
- The biggest binge is the highest number of episodes of one series in one local day (three at least).
- People and decades of video come from `WatchStatsCreditRankingsBuilder`, the usual genres from the taste profile (`ITasteProfileService`).
- `ServerRank` is the percentile of the user's play time among the users of the server over the period. It needs five ranked users and leaves out the ones who opted out of server activity (`ContributeToServerActivity`).

## Who reads it

| Reader | Entry point | Check |
|---|---|---|
| Owner | `GET /api/retrospectives/me` | signed in, feature on, `CanViewStats` |
| Member of the same server | `SocialUserProfileDto.Retrospective` | owner's `Retrospective` scope, through `IContentVisibilityEvaluator` |
| Member of a peer | `GET /api/federation/social/users/{id}/retrospective` (`Policies.PeerAccess`) | same scope, federation social policy and peer content settings for `FederationContentType.Retrospective` |
| Anonymous visitor | `POST /api/public/retrospectives/open` | token of an active link, both feature flags on |

`IRetrospectivePolicy` holds the rules shared by the handlers: the two feature flags (`RetrospectivesEnabled`, `RetrospectivePublicLinksEnabled`, both off by default), who has a retrospective (active account with `CanViewStats`), and the owner's time zone (`UserSettingKeys.TimeZone`, reported by clients through `PUT /api/users/me/time-zone`).

Shared views do not take a period from the reader: `ISharedRetrospectiveProvider` serves the year that just ended and, from December on, the current one.

## Redaction

Everything a reader other than the owner gets goes through `RetrospectiveDto.ForViewer`. It is a whitelist by construction: the DTO has no device, IP, peer or library field. `ForViewer` then removes what the owner view adds:

- media ids (`RetrospectiveItemDto.Id`), so nothing links back to the catalog;
- `ServerRank`;
- artwork URLs, except for members of the owner's server.

When adding a field to `RetrospectiveDto`, decide in `ForViewer` whether a stranger may read it, and add the item to `RetrospectiveItems.Enumerate` if it is a `RetrospectiveItemDto`.

## Public links

Same token rules as public shares (`ShareTokenHelper`): 256 random bits, only the hash is stored, the token is shown once and travels in the URL fragment (`/retrospective/{linkId}#token`) then in the body of the open call, never in a path or a query. The endpoint is anonymous, uses the `ShareOpenPolicy` rate limit and answers one 404 for every closed door (unknown, expired, revoked, feature off, owner without a retrospective). A link gives no session and no access to media.

The link id in the path is not a secret and opens nothing: it is what `LinkPreviewRoute` reads (`LinkPreviewKind.Retrospective`) so that the server-rendered `App.razor` can title the page "{year} retrospective of {owner}" for crawlers. `GetLinkPreviewQueryHandler` answers only for a link that still opens, and only when `ShareLinkPreviewsEnabled` and `LinkPreviewShowsTitle` are on. `/retrospective#token` (links made before the id was added) still opens, without a title.

`RegenerateRetrospectiveLinkCommand` (`POST /api/retrospectives/links/{id}/regenerate`, owner only) replaces the token hash of an active link and returns the new token: the way to read a link again, since the old token cannot be recovered. A revoked link is refused.

## Personality

`RetrospectivePersonalityResolver.Resolve` names one `RetrospectivePersonality` from the finished DTO with ordered rules (night owl, early bird, marathoner, explorer, loyalist, social, cinephile, series fan, music lover, regular, eclectic), or none under 20 plays. It reads nothing but the DTO, so it is as shareable as the rest. A new value needs `Personality_{Value}` and `Personality_{Value}_Description` in `RetrospectiveView.resx` and `.en.resx`.

## Ratings, reviews and facts

`IRetrospectiveHighlightsBuilder` adds three things to the DTO once the rest is computed.

- `Reviews`: what the user rated (`UserRating`, dated by `LastModified`) and reviewed (`MediaReview`, dated by `Created`) over the period. Every rating is turned into stars from 0.5 to 5, whatever its scale. `Highest` holds the titles given the best rating when it is four stars or more, `Lowest` the ones given the worst when it is two stars or less.
- `Distinctions`: second titles shown under the personality. `Critic` from 10 reviews, `Rater` from 30 ratings, `ToughJudge` or `Generous` from 10 ratings with an average of 2.5 stars at most or 4.25 at least.
- `Facts`: what sets the period apart (`RetrospectiveFactKind`). A kind is only there when the period stands out for it, so two users rarely read the same ones. They come in the order of the enum, the rarest first. Several can be about the same title: the client shows the first four, one per title, and no slide under two.

| Kind | Holds when |
|---|---|
| `OnlyOne` | an artist (10 plays), a serie (5 episodes) or a movie (2 plays) that no other user played over the period, with four other active users at least |
| `Obsession` | an album played 15 times within 14 days, then not for 30 days |
| `NewFavorite` | an artist of the top five (10 plays) never played before the period, when the account has an earlier history |
| `SerieCompleted` | every episode of a serie of 8 episodes or more was watched |
| `AgainstTheGrain` | a rating of the period two stars away from the rating of the metadata provider |
| `WeeklyRitual` | an artist played on 8 days that are the same day of the week, and half of the days it was played at least |
| `Rewatch` | a movie watched three times |
| `TimeTravel` | 40 years between the oldest and the most recent title played |
| `Faithful` | an artist played in 10 different months |
| `Discography` | 40 different tracks of one artist |
| `Bookends` | always: the first play, and the last one once the period is over |

`OnlyOne` says of every other user, opted out of server activity or not, that they did not play one title. It names nobody and shows no figure of theirs. `AgainstTheGrain` reads the rating of the provider, never the ratings of other users.

`ForViewer` removes `Reviews`, `Distinctions`, `OnlyOne` and `AgainstTheGrain`: ratings and reviews have a sharing scope of their own, which sharing a retrospective does not widen.

A new kind needs `Fact_{Kind}` (and `Fact_{Kind}Other` when the sentence names the reader) in `RetrospectiveView.resx` and `.en.resx`, an icon in `FactIcon`, and its values described on `RetrospectiveFactDto`.

## Client

- `K7Story`: generic slides (catalog: Components). Clickable progress segments, previous and next buttons, and with `Titles` the name of the slide in front plus a contents list. No key moves the slides on its own: the arrow keys are left to the focus so that every control can be reached, and a focused arrow is activated like any button. On a touch screen, a sideways swipe on the slide moves through it too. A slide or a contents list taller than the story scrolls inside it; under 600px the arrows sit in a row under the slide and the name of the story takes its own line. `Label` names the story in the bar, before the position. `Toolbar` adds buttons, `Backdrop` draws behind a slide, `Immersive` fills the height of the parent.
- `RetrospectiveView`: turns a `RetrospectiveDto` into slides and leaves out the ones with nothing to tell. One sentence per slide, the artwork of its subject blurred behind it (no decorative gradient: the color comes from the media). The slides about the whole period (intro, profile, closing) show a mosaic of the artworks of the top albums, movies, artists, series and tracks instead, from six different artworks on. `ToolbarContent` puts controls of the page in the bar of the story. Bars and columns use size classes in tenths, no inline style. It fills its parent, which must give it a height.
- Wording: every sentence has a key for the owner ("Your ...") and, when it differs, a `{key}Other` twin told in the third person, used when `OwnerDisplayName` is set. The owner's name is always `{0}`. French sentences are written with `de {0}` / `que {0}`; the view elides them before a vowel.
- Sound: with `AllowSound`, the view resolves the track of the slide through `IMediaService` and `IStreamUriService` and plays it in an `<audio>` element, started by `js/retrospective.js` at the volume of the slider. Off by default. On a desktop, hovering the button shows a vertical slider, as in the video player. The volume starts from the one of the music player and is never written back to it. No progress is reported, so it never becomes a `MediaPlaybackSession`. Shared views cannot play: `ForViewer` removed the ids.
- `RetrospectiveShareDialog`: profile hint, creation of a link, list with renew and revoke. Opened from the share buttons of the view (`OnShare`): the page has none of its own.
- Pages: `MySpaceRetrospectivePage` (`/my-space/retrospective`, full-bleed, also a `CustomNavRoutes` entry; no header, the year select sits in the bar of the story), `RetrospectivePage` (`/retrospective` and `/retrospective/{linkId}`, anonymous, `ShareLayout`), `AdminRetrospectivesPanel` (`/admin/retrospectives` and `/admin/retrospectives/{linkId}`, list and sheet in a `K7SettingsSplit`, like the request queue) with its sub-page `AdminRetrospectiveSettingsPanel` (`/admin/retrospectives/settings`, the two switches, saved as soon as they change). The profile tab lives in `SocialUserProfileView`.
- `IRetrospectiveService` is the signed-in API; the anonymous call is on `IPublicShareService`, which never redirects to sign-in.
