# Add your media

Create a library for each kind of media. K7 adapts to most ways of arranging files.

::: where
Administration > Content > Libraries
:::

Choose **New library**, the kind of media, then the folder as K7 sees it, such as `/media/movies`. The scan starts by itself.

![The window that adds a library](../../../site/src/captures/library-{lang}.jpg)

## What K7 recognizes

You probably have nothing to rename. K7 reads the most common names, including those of Radarr, Sonarr and Lidarr, and leaves out the quality, the codec and the name of the group. Arrange the folders as you like.

:::: tabs

::: tab Movies

K7 needs **the title, then the year**, in the name of the file or of its folder. All of these work:

```text
Movie Name (2019).mkv
Movie Name - 2019.mkv
Movie.Name.2019.1080p.BluRay.x264.mkv
Movie Name (2019)/movie.mkv
Action/Movie Name (2019).mkv
```

Without a year, K7 does not recognize the movie.

:::

::: tab Series

K7 needs **an episode number** in the name of the file. The name of the show and the season can come from the file or from the folders. All of these work:

```text
Show Name/Season 1/Show Name - S01E01 - Pilot.mkv
Show Name/Season 1/01 - Pilot.mkv
Show Name/1x01.mkv
Show.Name.S01E01.1080p.WEB.mkv
[Group] Anime Name - 12 [1080p].mkv
```

- A season folder can be called `Season 1`, `Saison 01` or `S01`. Special episodes go in `Specials`, or are called `S00E01`.
- Two shows share a name? Add the year to the folder: `Show Name (2023)`.
- To remove any doubt, add its number there: `[tvdbid-456]`, `[tmdbid-123]` or `[imdbid-tt0903747]`.
- A file that holds two episodes, such as `S01E01E02`, is filed under the first one.

:::

::: tab Music

**One folder is one album.** K7 uses the tags inside the files first. The names fill in what is missing. All of these work:

```text
Artist/Album/01 - Track.flac
Artist/Album (1998)/CD2/01 Track.flac
Artist - Album/Track.flac
Artist - 1998 - Album/1-06 Track.flac
```

Loose tracks at the root are gathered by their tags.

:::

::::

A file K7 did not understand shows in **Administration > Health > Diagnostics**, under **Unidentified files**. Rename it: the next scan picks it up.

## Add subtitles, lyrics or a cover

Put them next to the media, with these names. K7 reads them and never changes them.

```text
/media/movies/Movie Name (2019)/
  Movie Name (2019).mkv
  Movie Name (2019).en.srt          subtitles
  Movie Name (2019).en.forced.srt   foreign parts only
  Movie Name (2019).en.sdh.srt      for the hearing impaired
  theme.mp3                         music of its page

/media/music/Artist/Album/
  01 - Track.flac
  01 - Track.lrc                    lyrics
  cover.jpg                         cover
```

<details>
<summary>Other accepted names</summary>

- Subtitles: `.srt`, `.vtt`, `.ass` and `.ssa`.
- Cover: `cover`, `folder` or `front`, as `.jpg` or `.png`. A cover inside the files works too.
- Music of a page: `theme.mp3`, for a movie or a series.

K7 does not read `.nfo` files.

</details>

## See new files arrive

You have nothing to do: **Real-time monitoring** adds a file as soon as it arrives, and **Periodic scan (hours)** looks at the whole folder, every 6 hours at first. [Understand a scan](scan.md) says when a new title can be played.

> [!NOTE]
> On a network share (NFS, SMB), monitoring often does not work. Rely on the periodic scan.

## Go further

The first settings suit most servers. Each one can be changed per library.

<details>
<summary>Texts and posters</summary>

**Metadata language** chooses their language, and **Fallback language** is used when a text does not exist. **Metadata refresh (days)** updates them at this rhythm.

</details>

<details>
<summary>Comfort in the video player</summary>

- **Intro detection** finds openings and credits, to skip them.
- **Seekbar thumbnail generation** shows a picture when moving along the bar.
- **Chapter extraction** marks the chapters of the file on the bar.
- **Subtitle pre-extraction at scan** shows them without a wait, but reads each video in full.

</details>

<details>
<summary>Music</summary>

- **Theme song generation** makes the music of the page of a series from its opening.
- **Download missing lyrics from the internet** looks for them when someone opens them.
- **Automatic lyrics download at scan** looks for them without waiting.

</details>

<details>
<summary>Choose who sees the library</summary>

Open **Access**, in its menu.

</details>

<details>
<summary>Put several libraries under one card</summary>

**Content > Library groups** gathers libraries of the same kind, such as two disks of movies, under a single card of **Explore**.

The look of the card is set in **Navigation > Explore**, with the pencil of the card: picture, color, description, icon and **Tap action**, which opens the **Suggestions** or the catalogue, with **Browse**. Each person can change this last choice for themselves.

Without a choice of yours, the card shows the backdrop of the first title of the group rated for all ages, takes its color and gives the number of titles. If no title has this rating, the card shows its icon. The picture, the color and the text of the **Discover** card are set in the same place.

</details>

<details>
<summary>Start a job by hand</summary>

The menu of the library starts a scan again, refreshes the metadata or rematches the files. For lyrics and subtitles, turn on the option in the settings of the library: K7 then offers to handle the files already there too. Follow the work in **Health > Background tasks**.

</details>

<details>
<summary>Remove a library</summary>

**Delete the library** takes its titles out of K7. Your files stay where they are.

</details>

A title has the wrong poster? See [Correct a title](fix-titles.md).
