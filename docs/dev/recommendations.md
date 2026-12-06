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

## Tests

`tests/Application.UnitTests/Features/Recommendations/`. `RecommendationTestBed` builds an in-memory catalog with the services wired as in the application.
