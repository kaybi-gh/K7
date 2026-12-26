# Movies linked to a series

K7 links a series to its movies when TheTVDB gives the link. This mostly concerns anime, whose movies are often listed among the special episodes.

## Origin of the link

- TheTVDB lists the movie as a special episode of the series and gives its number at TMDb.
- The special lasts at least 40 minutes, or its duration is unknown.
- The link is read when the information of the series is fully updated.

No link is guessed from the titles.

## Related movies

The page of the series shows a **Related movies** row, in the order of the special episodes.

| Movie | Shown |
|---|---|
| On the server, as a movie or as a special episode | Yes, with its progress and watched state |
| Missing from the server | Only if the account has access to the movies of Discover |
| Above the age limit of the account | No |

## Movie filed as a special episode

When the file is among the special episodes, [Discover](discover.md) treats the movie as present:

| Account | Result |
|---|---|
| Can see the series | The movie opens the special episode and cannot be requested |
| Cannot see the series | The movie can be requested, without automatic approval. The administrator sees **Already a special** and decides |

This avoids adding the same movie twice.

## Limits

- A movie without a link at TheTVDB does not appear in the row.
- The link shows on the page of the series, not on the page of the movie.
- The files and the type of the title do not change: a special stays an episode, a movie stays a movie. A movie present in both forms keeps two separate progresses.
- For a series added before this function, **Refresh metadata** creates the links.
