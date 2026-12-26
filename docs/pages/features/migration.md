# Import from another media server

A command line tool copies the history, the ratings and the playlists of another service to K7. The media files are not moved.

## Data by source

| Source | History | Ratings | Playlists |
|---|---|---|---|
| **Plex** | Watched titles | Yes | Yes |
| **Jellyfin** | Watched titles | Likes | Yes |
| **Tautulli** | Each playback, with its date | No | No |
| **Tracearr** | Each playback, with its date | No | No |
| **Spotify** | Each playback, from the files exported by Spotify | Liked songs | Yes |

The position of titles in progress is also copied. They appear in **Continue watching**.

## Matching of titles

A title is searched by its identifier at the providers, then by the path of its file, then by its name. A title missing from K7 is created without a file. An option leaves these titles out.

## Matching of accounts

The accounts of the source are linked to those of K7 one by one, or by name. An account without a match gives a temporary account, which can be merged later.

## Trial run

A trial run lists what would be imported, for each account, without writing anything.

## Limits

- An import cannot be undone. The database has to be saved beforehand.
- Plex and Jellyfin do not provide the date of each playback. Tautulli and Tracearr complete them.
- The smart playlists of Plex are not imported by default.
- The tool requires administrator access.
