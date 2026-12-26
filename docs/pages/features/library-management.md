# Libraries

A library associates a folder of the server with a kind of media: movies, series or music. K7 reads its files without renaming or modifying them.

![The window that adds a library](../../../site/src/captures/library-{lang}.jpg)

## Processing of a file

::: flow
- **Found** By folder monitoring or by a scan
- **Playable** The content of the file is analyzed
- **Visible** The title is identified and joins the library
- **Complete** Poster and texts, then thumbnails and openings
:::

A title opened before the end of its processing gets priority.

## Recognition of names

| Kind | Needed | Accepted source |
|---|---|---|
| Movie | Title and year | Name of the file or of its folder |
| Series | Episode number | The show and the season can come from the folders |
| Music | One folder per album | Tags of the files first |

The rules, and the correction of a mistake, are in [Media identification](identification.md).

Subtitles, lyrics, covers and theme songs placed next to the media are also used.

## Settings of a library

- Language of the texts, fallback language, frequency of updates.
- Detection of openings and credits, thumbnails, chapters, pre-extracted subtitles.
- Lyrics from the internet, theme songs made from the opening.
- Permission to transcode videos.
- Accounts that can access it.

## Library groups

A group shows several libraries of the same kind as a single card, with its own title, icon, picture and color.

## Files moved or deleted

| Event | Result |
|---|---|
| File moved inside the library | The title is kept |
| File deleted | The title leaves the library. If it was watched, rated or put in a list, it stays in the history, without playback |
| Folder unavailable, disk not mounted | Nothing is deleted |
| Library deleted | Its titles are removed from K7, the files stay |

## Limits

- A movie without a year is not identified. It is listed in the diagnostics.
- A file with two episodes is filed under the first.
- `.nfo` files are not read.
- On a network share, new files are often detected by the periodic scan only, every 6 hours by default.
