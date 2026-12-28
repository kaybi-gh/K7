# Recommendations

How K7 picks the titles of the "Recommended for you", "Because you watched" and "Because you like" home rows, and the rows of other titles on movie and series pages. Code: `src/Server/Application/Features/Recommendations/`.

## Overview

| Piece | Role |
|---|---|
| `IRecommendationSource` | One way of finding titles. Returns its own candidates, best first, without access checks |
| `RecommendationEngine` | Merges the sources by rank, then filters once |
| `ITasteProfileService` | What a user likes. Read by the taste source, the user profile endpoint and any other feature |
| `RecommendationSeedProvider` | The movies and series a user recently finished |
| `HomeRecommendationService` | What the home feed calls. One method per row |

Everything is counted on the movie, the serie or the album. An episode counts for its serie, a track for its album.

The default home (`GetEffectiveHomeLayout`) asks for "Recommended for you" twice, once for movies and series and once for albums (`HomeLayoutRowTitles.RecommendedVideo`, `RecommendedMusic`): the ranking is the same, cut by media type. The music row is only added when the user has a music library. A stored layout keeps the rows it has.

## Sources

| Source | Candidates |
|---|---|
| `ProviderRecommendationSource` (`provider`) | Titles the metadata provider lists as recommendations of the seeds, when they are in the catalog |
| `TasteProfileRecommendationSource` (`taste`) | Any title of the catalog that matches the taste profile |
| `ServerActivityRecommendationSource` (`server`) | Movies and series finished by the users who finished the same titles as the user |
| `TraktRecommendationSource` (`trakt`) | Movies and series Trakt recommends to the user, when they are in the catalog. Empty unless Trakt is configured and the user linked an enabled account |

To add a source, implement `IRecommendationSource` and register it as `IRecommendationSource` in `DependencyInjection.cs`. A source that depends on something optional (an account, an external service) returns an empty list when it is not configured. A source that throws is logged and skipped: it never empties the row.

## Merging

Scores are not comparable from one source to the other, so the engine merges by rank (reciprocal rank fusion): each source adds `weight / (20 + rank)` to a title. A title that several sources place high comes first.

The engine then keeps the titles that:

- the user has not played or rated (`TasteProfile.ConsumedMediaIds`);
- are a movie, a serie or an album with at least one playable file;
- match the media types and libraries of the row;
- pass the library and media exclusions, the restriction profile and the age gate (`MediaAccessFilter.ApplyAllAsync`).

## Taste profile

Built by `TasteProfileService` from `UserMediaState` and `UserRating`, cached 30 minutes per user. Nothing is stored.

Signal of one title:

| Title | Signal |
|---|---|
| Movie | 1, plus a bonus for replays |
| Serie | `log2(1 + episodes played)`, capped at 3 |
| Album | `log2(1 + plays - skips / 2)`, capped at 3; negative when only skipped |

The signal is halved for each year since the last interaction (never under a quarter). A rating then adjusts it: under 4/10 the title counts against its genres and people, 8/10 or more it counts 1.5 times. A rated title counts even when it was never played on this server.

Each title spreads its signal on its genres, studios, networks, decade, artist and people (director and creator fully, writers and the first actors partly). A person needs two titles to be kept.

Video and music are two tastes. Every affinity carries a `TasteDomain`: `Music` when the title is an album, `Video` for a movie or a serie. A genre or a decade followed in both is two affinities, one per domain, each with its own weight and item count. `TasteProfile` also counts what each domain rests on: `VideoSampleSize` (movies and series), `MusicSampleSize` (albums) and `MusicPlayCount` (track plays behind those albums, since an album enters the profile from its first track).

People are counted twice. `TasteAffinityKind.Person` merges every role of a person (one title counts once, for the strongest role) and is what recommendations score on. `Director` (director or creator, two titles) and `Actor` (one of the first eight of the cast, three titles) hold the same credits split by role, for display: a profile sent to a client carries those two and never `Person`. Someone who directs and acts shows in both; writers only count in the merged kind.

`GET /api/users/me/taste-profile` returns the positive affinities, video then music, strongest first in each kind, with a score from 0 to 1 against the strongest of that kind in its domain. Video shows genres, studios, networks, directors, actors and decades; music shows genres, artists and decades. The profile page draws one `TasteDomainCard` per domain: the five strongest genres on an upright bar (the height of a part is its score), the other genres in a sentence, then the two strongest decades and up to three names of each other kind. It stays short on purpose: the statistics have the rankings.

## Scoring a title against the profile

A title scores the sum of the affinities it matches. A genre match is weighted by how rare the genre is in the catalog, so a genre carried by most titles weighs little. People and artists weigh more than a genre. Disliked genres subtract.

Tags are matched inside their domain: a movie or a serie only scores on the video genres, studios and networks, an album only on the music ones. A genre played in music alone never proposes a movie, and the other way round.

The "Because you like" row uses the genre with the highest `affinity x rarity`, when at least three titles support it. The row mixes video and music, so the two domains of a genre are summed there.

## Server activity

`ServerActivityRecommendationSource` reads what the other users played, and only lets counts out:

- A title is proposed, or listed in "Popular on this server", only when at least two users played it (`ServerActivityPrivacy.MinSupportingUsers`). With one, a row could reveal what a single other person watched.
- A user can opt out in Settings -> Social -> Sharing and privacy (`FederationPrivacySettingsDto.ContributeToServerActivity`, on by default). Their plays are then ignored for everyone else; their own recommendations keep working.
- Similar users are the ones who finished the seeds of the current user, weighted by how many seeds they share. At most 50 are used.

"Popular on this server" ranks movies, series and albums by the number of users who played one to the end in the last 30 days. Several episodes or tracks played by one user count once. It keeps the titles the user already played (`RecommendationQuery.IncludePlayed`).

## Watch stats

The stats page (`GetWatchStats`) is the factual side of the taste profile: counts over a period, no weighting. `WatchStatsCreditRankingsBuilder` ranks directors and creators, actors (cast order 0 to 7), studios, networks and decades for the movies and series played (`WatchStatsDto.TopDirectors` and the four lists after it, `TitleCountStatDto`). An episode counts for its serie: the ranking is on distinct titles, then on the time spent on them. Music never enters these lists. `TopGenres` reads the genres of the serie for an episode, since episodes carry no tags.

`TotalWatchTimeMinutes` is the time of the period and `PreviousWatchTimeMinutes` the time of the period of the same length just before (null for all time, or when nothing was played then). Each day of `PlaysOverTime` carries its minutes. The client sends its IANA time zone (`timeZoneId`): days, hours and weekdays are those of the reader, UTC without it. `TopShows` tells how many episodes one account finished (`WatchedEpisodes` of `EpisodeCount`, specials left out), `TopUsers` ranks the accounts for the whole server only.

`WatchStatsReport` renders all of it, for `WatchStats` and for `AdminStatsPanel`. "All" keeps what every type has in common (most played, types, devices, hours, weekdays, requests and wishes); music, movies and series each have their own blocks. An empty block is left out, and a column left alone takes the whole width. While new figures load, the previous ones stay on screen with the type they belong to.

## Media pages

`MediaSimilarityService` starts from one title instead of one user. `GET /api/medias/{id}/suggestions` (`GetMediaSuggestions`) returns two rows; `?similar=false` or `?samePerson=false` skips one. `GET /api/medias/{id}/similar` returns the first row alone.

| Row | Titles |
|---|---|
| Similar ("You might also like") | Three ranked lists merged by rank: the provider lists of the title (weight 2), what the users who finished it also finished (weight 1, two supporting users at least, opted-out users ignored), and the movies and series that share its genres, studios, networks, people or decade (weight 1) |
| Same person ("More from") | The other titles of the first director of a movie or creator of a serie, most recent first. Null under two titles |

Shared tags are weighted by rarity, people by role (director or creator 1, writer 0.5, first three actors 0.6, next five 0.3). The decade only lifts titles that already share something. Both rows go through `RecommendationEngine.FilterAsync` with `IncludePlayed`: same access rules as the home rows, played titles kept.

Each row has a switch in the media page settings (`MediaPageSkinDto.Shows(row)`, stored as `HideSimilar` and `HideSamePerson`, per kind of page, with server defaults in Admin). The page does not ask for a hidden row.

## Sharing the taste profile

The taste profile is a social content type (`FederationContentType.TasteProfile`), shared and viewed with the same scopes as playback history (`FederationContentVisibilityDto.TasteProfile`, `Nobody` by default on both sides).

- Local: `SocialUserProfileReader` adds `SocialUserProfileDto.TasteProfile` when the viewer is the owner, or when the owner shares it and the viewer chose to see it.
- Federation: `GET /api/federation/social/users/{id}/taste-profile` (`GetFederationSocialTasteProfile`), behind the server social policy, the per-peer agreement and the owner's Share scope. Entity ids are removed: they mean nothing on another server. A peer that does not know the endpoint yet gives no profile.
- `TasteProfileMappings.ToDto` is the one mapping for every surface (own endpoint, profile page, federation).

## External services

An external service is only called when it is configured. Without it, the feature returns nothing and no request leaves the server.

| Service | Needs | Used for |
|---|---|---|
| TMDb | Nothing (always available) | The lists stored on each title at metadata refresh: "recommendations" first, then "similar" (`TmdbLibCompat.MergeRecommendedIds`). Titles refreshed before this change only have the first list until their next refresh |
| TMDb | Nothing | "Trending this week": `IExternalTrendingProvider`, read by `ExternalTrendingService` and kept 12 hours (15 minutes after a failure). Same list for every user |
| Trakt | Application keys in Admin, and an enabled Trakt account linked by the user | `TraktRecommendationSource`. Read once per user every 6 hours. A refused token gives an empty list |
| Last.fm | Application key in Admin | Similar artists on an artist page when AudioMuse is off or unreachable (`GetSimilarMusicArtists`). Kept 24 hours per artist. No user account is involved |

External ids are matched with the kind of the title: at TMDb the same number can be a movie and a show.

To add a trending list, implement `IExternalTrendingProvider` in Infrastructure and register it. `ProviderName` is the name stored on `ExternalId`.

## Tests

`tests/Application.UnitTests/Features/Recommendations/`. `RecommendationTestBed` builds an in-memory catalog with the services wired as in the application.
