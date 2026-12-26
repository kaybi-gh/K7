# Media identification

Identification gives each file its title: a movie, an episode or a track. It relies on the names of the files and folders, on the tags, and on the online databases.

## What is read

| Kind | Read | Role of the folder |
|---|---|---|
| Movie | Title and year | Replaces the name of the file when it has no year |
| Series | Show, season, episode, year | Gives the show and the season when the name of the file does not |
| Music | Tags, then names | One folder is one album |

Quality and release tags, such as `1080p` or `BluRay`, are ignored.

## Identification of a series

The rules apply in this order:

1. **Files of the same folder.** A new episode joins the series already identified in its folder.
2. **Number in the name of the folder.** `[tvdbid-456]`, `[tmdbid-123]` or `[imdbid-tt0903747]` designates the series.
3. **Search.** TMDb and TheTVDB are compared by title, year and popularity.

Close spellings of the show within a folder are treated as one series.

## Numbering of the episodes

TheTVDB and TMDb do not always number episodes the same way. K7 keeps the numbering that fits the files best. The other database completes what is missing: ratings, cast, pictures. The settings of a library can impose one of them.

A special episode is only taken from the second database when its length matches the file.

## Identification of an album

K7 uses the MusicBrainz identifiers in the tags, then the tags, then the folder names, and compares the track list with the files.

| Match | Result |
|---|---|
| Full | All the information is applied |
| Partial | Names from the files, cover found online, album to check |
| None | Information from the files, album to check |

When an album has several editions, the one closest to the files is used.

## Several files of one title

Files identified as the same movie or episode are grouped under one title. For a movie, the file is chosen [before playback](playback.md#version-of-a-title).

## Correction

An administrator can correct a title, a single file, an episode, or a whole library.

| Action | Scope |
|---|---|
| **Re-identify** | The title |
| **Re-identify this file** | One file |
| **Choose the episode** | One episode, among those of the databases |
| **Rematch files** | Every file of the library |

The data of the accounts moves to the corrected title: progress, watched state, history, ratings, reviews, playlists, collections and hidden titles.

A decision made on an album is final: neither a scan nor **Rematch files** changes it. **Restart automatic identification** cancels it.

## Limits

- A movie without a year is not identified. It is listed in the diagnostics.
- A number in the name of a folder is read for series only.
- For movies and series, **Rematch files** starts from the names again. It can replace a correction made by hand.
