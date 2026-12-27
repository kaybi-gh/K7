# Posters and information

K7 identifies the files and adds posters, texts, cast and lyrics from online databases. The media files are never modified.

![The page of a movie, with its poster, background and cast](../../../site/src/captures/look-movie-2-{lang}.jpg)

## Sources

| Source | Used for |
|---|---|
| **TMDb** | Movies, series, people |
| **TheTVDB** | Series, mostly episode numbering |
| **MusicBrainz**, **Cover Art Archive** | Artists, albums, covers |
| **LRCLIB** | Lyrics |

No key is needed. For a series, TMDb and TheTVDB complete each other: one gives the numbering, the other fills in the ratings, the cast and the pictures that are missing. How a file finds its title is described in [Media identification](identification.md).

## Language

Texts are in the language of the library. When a text is missing, the fallback language is used, English by default.

## Picture of an episode

When no database has a picture for an episode, K7 makes one from the video. It avoids the opening, the credits and black pictures. An administrator can also request it from **Edit metadata**.

## Manual changes

An administrator can change any text or picture in **Edit metadata**. A locked field is not overwritten by updates.

## Theme songs and trailers

- **Theme**: the `theme.mp3` file of the folder or, for a series, an extract made from the opening. It plays on the page of the title and stops when a video starts. It can be turned off for an account, or muted on a device, under **Video playback**, **Theme songs**.
- **Trailer**: available when TMDb or TheTVDB has one. It plays in K7, or in the YouTube app when **Open trailers in YouTube** is on. Android TV always uses the YouTube app when it is installed.

## Links between titles

- Each person in the cast has a page with their movies, series and albums.
- The page of a movie or a series suggests similar titles.
- The row **More from** lists the other titles of the director of a movie, or of the creator of a series. It needs at least two of them on the server.
- A series lists its [related movies](linked-movies.md).
- An artist lists the members of the band and similar artists.

## Limits

- Special episodes are not numbered the same way in every database. A wrong one is corrected by hand.
- MusicBrainz accepts about one request per second: the first identification of a large music library takes long.
