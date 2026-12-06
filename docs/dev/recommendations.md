# Recommendations

How K7 picks the titles of the "Recommended for you", "Because you watched" and "Because you like" home rows. Code: `src/Server/Application/Features/Recommendations/`.

## Overview

| Piece | Role |
|---|---|
| `IRecommendationSource` | One way of finding titles. Returns its own candidates, best first, without access checks |
| `RecommendationEngine` | Merges the sources by rank, then filters once |
| `ITasteProfileService` | What a user likes. Read by the taste source, the user profile endpoint and any other feature |
| `RecommendationSeedProvider` | The movies and series a user recently finished |
| `HomeRecommendationService` | What the home feed calls. One method per row |

Everything is counted on the movie, the serie or the album. An episode counts for its serie, a track for its album.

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

`GET /api/users/me/taste-profile` returns the positive affinities, strongest first in each kind, with a score from 0 to 1.

## Scoring a title against the profile

A title scores the sum of the affinities it matches. A genre match is weighted by how rare the genre is in the catalog, so a genre carried by most titles weighs little. People and artists weigh more than a genre. Disliked genres subtract.

The "Because you like" row uses the genre with the highest `affinity x rarity`, when at least three titles support it.

## Server activity

`ServerActivityRecommendationSource` reads what the other users played, and only lets counts out:

- A title is proposed, or listed in "Popular on this server", only when at least two users played it (`ServerActivityPrivacy.MinSupportingUsers`). With one, a row could reveal what a single other person watched.
- A user can opt out in Settings -> Social (`FederationPrivacySettingsDto.ContributeToServerActivity`, on by default). Their plays are then ignored for everyone else; their own recommendations keep working.
- Similar users are the ones who finished the seeds of the current user, weighted by how many seeds they share. At most 50 are used.

"Popular on this server" ranks movies, series and albums by the number of users who played one to the end in the last 30 days. Several episodes or tracks played by one user count once. It keeps the titles the user already played (`RecommendationQuery.IncludePlayed`).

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
