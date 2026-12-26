# Library processing

From a file on disk to a page with its title, pictures, subtitles, lyrics and chapters.

![Scan, probe, link, enrich, polish: a file is playable, then visible, then presentable](drawings/file-to-library.svg)

Why in this order: [Background tasks](background-tasks.md#lanes-and-time-to-usable).

## Metadata providers

| Provider | Used for | Admin API key? |
|---|---|---|
| Auto (default for series) | Series identity + numbering | No - picks TMDb/TVDB per show |
| TMDb | Movies, series (forced or Auto) | No - bundled in the server |
| TheTVDB | Series (forced or Auto) | No - bundled in the server |
| MusicBrainz / Cover Art Archive | Music | No API key. Polite User-Agent only |
| LRCLIB | Song lyrics | No API key. Polite User-Agent only |

**Music.** How a folder of tracks becomes an album, and what an administrator can decide: [Music album identification](music-identification.md).

**Series display language.** TMDb and TheTVDB often return the original-language title/overview (Japanese for anime) when the library language has no translation. K7 then uses the metadata fallback language (default `en`) when that text is still in a different script. Refresh existing series after this change.

**Series libraries default to Auto.** Auto scores TVDB and TMDb search hits together (title, year, popularity), stores both external ids when known, then picks the **numbering canon** (which S/E grid matches your files best). The other provider still enriches gaps (ratings, cast). Episode stills prefer **HD** (at least 1280x720): TVDB numbering keeps a screencap only until TMDb (or a later HD image) can replace it. Force **TMDb** or **TheTVDB** only when you need a fixed numbering scheme (for example Sonarr/TVDB-named packs).

**Specials (season 0).** Each provider numbers the specials its own way: S00E02 at TheTVDB is rarely S00E02 at TMDb. K7 therefore never reads a special from the other provider by its number alone. A special keeps the metadata of the provider that numbers the series; the other provider is tried for the same number only when the first has nothing or gives a length the file contradicts (a 105 minute file read as a 30 minute special), and is kept only when its length matches the file. When a special is still wrong, an administrator can choose it by hand: on the page of the episode, the admin menu has **Choose the episode** (**Choisir l'épisode**). It lists the episodes of a season at each provider the series is identified with, with their length next to the length of the file, and keeps the choice for later refreshes; **Reset** goes back to automatic. This works for any episode, not only specials.

**Movies among the specials.** TheTVDB links many anime movies listed as specials to their TMDb movie. A full metadata refresh of a series reads these links and keeps them, and the special itself keeps the TMDb movie number apart from its own numbers. Discover then knows the movie is on the server: a member who can open the special is sent to it and cannot request the movie again; a member who cannot open it (the series sits in a library hidden from them) may request it, but the request is never approved automatically and its sheet under **Admin -> Media requests** says **Already a special** with the series, the special and whether the member can open it. Either give the member access to that library and decline the request, or approve it to bring the movie anyway. The page of the series shows these movies in a **Related movies** row. Existing series learn their links at their next full refresh (**Refresh metadata** on the series). No link is guessed from titles: a special without a TMDb movie link at TheTVDB is not treated as a movie.

Optional folder tokens improve matching: `Series Name (2023) [tmdbid-123]` or `[tvdbid-456]` / `[imdbid-tt...]`.

**TMDb ids repaired at start.** Earlier versions could store the IMDb id of a movie or a series as its TMDb id, most often for series in Sonarr folders named with `[imdbid-tt...]`. Such a title played as usual but Discover showed it without its badge and listed all its seasons as missing. After updating, restart the server: about one minute after start, if any such id exists, a **RepairMediaTmdbIdsCommand** task appears under Admin -> Background tasks (Metadata lane, TMDb). It looks each title up at TMDb, about four per second, and writes the right number; nothing else needs to be done and no media is merged. A title that already exists under the same TMDb number is left as it is and named in the server log (warning `Left the TMDb id`): merge or delete the duplicate by hand. If TMDb could not be reached, the remaining titles are tried again at the next start. The Discover lists keep their cached answers for up to the catalog cache duration (12 hours by default), but the badges and the seasons of a title page are read from the database and are right as soon as the task has finished. A manual edit cannot bring such an id back: **Edit metadata** and **Identify** refuse a `tmdb` id that is not a positive number (an IMDb id typed as `imdb` stays accepted), and the editor shows the reason under the id.

Field locks in the UI prevent refreshes from overwriting manual edits. Artwork lives under `Paths:Metadatas` - recommended in backups (regenerable via metadata refresh, but slow).

**The lists of Admin -> Libraries and Admin -> Library groups** load as you scroll. Search libraries by name or path, and filter them by media type and origin (this server or a federated one). Search groups by their name or the name of one of their libraries, and filter them by media type. The filters stay in the address and are remembered on your browser.

**Scan files (Admin -> Libraries):** the scan button on a local library card queues a filesystem index. User access, metadata refresh, rematch, and delete are in the card menu. Federated libraries have no scan or delete.

**Rematch metadata (Admin -> Libraries):** after improving matching (or switching a series library to Auto), use the magnifying-glass action in the card menu on a **local** library. It queues a background task (same pattern as library index): pending/waiting-for-retry CreateMedia tasks for that library's files are cancelled first (so a prior scan cannot recreate duplicates after rematch), files are detached from media, then CreateMedia work is enqueued per movie/album/series. Progress appears under Admin -> Background tasks. It re-runs identification with the current algorithm and only re-links a file when the resolved identity differs. Probes and HLS stay on the files. Watch progress, playlists, collections, playback history, and exclusions transfer to the corrected media when a file is re-linked. For music, K7 prefers keeping the same track/album Guids when the corrected ExternalId is free (AudioMuse / OpenSubsonic ids stay stable). Merges onto an already-existing identity delete orphan Guids and then debounce an AudioMuse align + clean. Federated libraries cannot be rematched this way. Prefer rematch over delete/recreate when the library settings and file probes are still good. One failed CreateMedia (for example a single album) is retried independently and does not stop the rest of the library.

For music libraries that already mixed deluxe/standard (or other multi-folder editions) into one album, deploy the folder-aware album match first, then run **Fix all** on suspected duplicates (folds file-less shells and flac/mp3 pairs on the same album without merging different editions), then **Rematch** that music library so distinct folders become distinct albums again. Play stats follow the file.

**Refresh metadata (Admin -> Libraries):** the refresh action on a local library queues the same per-media metadata refresh used on a movie, series, album or artist page, for every such entry in that library. File identification is left unchanged. Locked fields stay as they are. A media that cannot be refreshed (no external id) is skipped and the others still queue. Progress shows up under Admin -> Background tasks. Federated libraries cannot be refreshed this way.

After federation peering, remote libraries can appear according to share agreements - see [Federation](federation.md#federation).

## Theme songs

Admin -> Default experience -> Display -> Media pages / Music player / Video player set the default presentation of the server: how media pages and the players look for the accounts that did not set theirs up. Admin -> Default experience -> Display -> Theme and language sets the default theme and corners the same way (the default language, in its own panel, is the same on every device; accent color and text size are left to each account). **Applies to** works like in the personal settings: **All** is the presentation shared by every device, and a type of device (computer, phone, tablet, TV) can get its own, until **Use the shared settings** removes it. The music player page also sets where the mini music player sits (in the navigation bar or as a bar at the bottom). An account follows each of the three as a whole until its owner changes something in it, and sees a new default the next time the app starts.

Detail pages can play an ambient theme when a file is available (user toggle: Settings -> Experience -> Display -> Theme songs. Optional per-device disable on the same page. Server default: Admin -> Default experience -> Display -> Media pages, in the Theme songs panel under the layout settings, like on the personal page). Theme continues across related series pages (serie / season / episode) and cast person digressions. A finished theme (natural end, watch, or trailer) does not restart on return to the same media. Playback pauses when the app is not visible. Leaving that media context fades out, and opening another media with a theme crossfades.

Movie and series trailers play in K7 by default. **Open trailers in YouTube** (Settings -> Video playback, server default under Admin -> Video playback) sends YouTube to the system app on native clients and TV. That can leave K7, and on a TV that keeps only one app in memory the system may unload K7. The browser (except TV) always stays in K7.

- **Library sidecar (read-only):** `theme.mp3` / `.flac` / `.m4a` / `.ogg` at the series root (next to season folders) or in the movie folder. For movies, same-basename audio is also accepted (for example `Movie Name (2020).mkv` + `Movie Name (2020).mp3`). Sidecars are never written by K7.
- **Series auto-extract:** when **theme song generation** and **intro/outro detection** are enabled on the library, and no sidecar exists, K7 may extract a faded MP3 from an Intro segment into `Metadatas/medias/{serieId}/theme.mp3`. Movies are not extracted from video; sidecar only.
- Existing metadata themes still play if generation or intro detection is later turned off; new extracts do not run.
- **Theme song not generated** (warning): series with generation on, at least one detection-eligible season (2+ episodes with files), and no theme file. Fix with **Generate theme song** (extracts if an Intro already exists; otherwise queues intro/outro detection on eligible seasons, which then queues theme extract).
- **Intro/outro missing** (warning): episodes in intro-detection-enabled libraries whose season is eligible, that are missing Intro and/or Outro, and that detection has not analysed yet. Once an episode has been analysed to the end, what is still missing is treated as absent from the file (cold opens, shows without a title sequence, credits shorter than 15s) and the episode leaves the list; an episode whose file could not be read stays listed and is retried. The Finition tile stays a single **Intro/outro missing** count. The remontees list shows which segment is missing (`Intro`, `Outro`, or both). Fix with **Detect intros/outros** (queues season-level detection; multiple episodes in the same season share one background task). Detection runs three passes per season. Audio: each episode is compared to its neighbours first (same opening era), then to up to 48 other episodes of the season, bridging noisy chromaprint runs; an intro shorter than 15s (down to 8s) is kept only when at least three episodes share it, and a shared opening can last up to 180s (logos and disclaimer included when every episode starts on them). Named chapters (`Opening` / `Intro` / `Ending` / `Credits` / ...): accepted from 5s, in the first half of the episode for openings and the second half for endings. Picture: when no ending was found, the last 450s are scanned for credit cards (lettering on a flat background, black or not) that run to the end of the file, which covers shows whose closing music changes every episode. When a season already has some segments, re-runs still retry the missing type (for example Intro when only Outro exists); the picture scan runs once per episode. An existing intro shorter than 15s is looked for again each time its season is analysed, and replaced only when a longer or better shared one is found. After an upgrade that improves detection, episodes analysed by the previous version are listed again and retried. Detection tasks use a 1h timeout. Re-running detection also queues theme extract when intros are found and theme generation is on. To hide a series that has no recurring intro/outro (shorts, anthologies), lock the synthetic field `IntroOutro` on that serie (Edit metadata -> locked fields, or API `lockedFields`).

## Subtitle files next to a video

In Movie and Serie libraries, a subtitle file stored in the same folder as a video and named after it is offered as a subtitle track of that video, after the tracks of the file itself. K7 reads these files and never writes them.

- **Formats:** `.srt`, `.vtt`, `.ass`, `.ssa`. Image formats (`.sup`, `.sub` + `.idx`) are ignored.
- **Name:** the video name, then optional tags separated by dots, then the extension. `Movie (2020).mkv` takes `Movie (2020).srt`, `Movie (2020).fr.srt`, `Movie (2020).en.forced.srt`, `Movie (2020).en.sdh.srt`.
- **Tags:** a language (`fr`, `fre`, `french`, `pt-BR`...), `forced`, `sdh` / `cc` / `hi` (hearing impaired, `hi` alone being Hindi). Any other tag becomes the track title (`Movie (2020).en.Commentary.srt`). A file without language tag is an undetermined-language track.
- **Track selection:** these tracks follow the same language, forced and hearing-impaired preferences as the embedded ones.
- **Encoding:** UTF-8 is expected. A file that is not valid UTF-8 is read as Windows-1252.
- **Updates:** a file added, removed or renamed is picked up by the next library scan, without probing the video again. An edited file is converted again on its next playback.
- A subtitle file in a subfolder (`Subs/`) is not picked up.

## Subtitle pre-extraction

For Movie and Serie libraries, **Subtitle pre-extraction** (off by default) reads each video once at scan time and stores its text subtitle tracks as WebVTT at `Metadatas/indexed-files/{id}/subtitles/{track}.vtt`, next to the seekbar thumbnail sheet. Playback then serves that file instead of waiting on ffmpeg. Files already in the library are extracted on their first playback after the setting is turned on, and that copy is kept. Turning the setting on from the library edit dialog asks whether to queue that work for the files already there. Turning the setting off leaves existing extracts in place. They are removed when the file is deleted or its metadata is replaced.

Pre-extraction only concerns the tracks inside the video file. A [subtitle file next to the video](#subtitle-files-next-to-a-video) is a small text file, converted when it is first played.

Without the setting, a text track is still extracted on demand into the transcoding cache. While that full read runs, a client that sends its playback position receives the cues around that position. The complete track replaces them when the extraction finishes. The transcoding cache is deleted with stale transcode jobs, so the next playback extracts again.

## Online lyrics (LRCLIB)

K7 reads lyrics from audio tags and from a `.lrc` file next to the track. For a track that has neither, it can look the lyrics up on [LRCLIB](https://lrclib.net), a free community database of plain and synced lyrics. The lookup sends the title, artist, album and duration of the track to that service. No account or API key is needed.

Two settings of a Music library control it:

- **Download missing lyrics from the internet** (on by default). When a signed-in user opens the lyrics view of a track that has no lyrics, the server looks them up once. Turned off, the library never contacts LRCLIB: no lookup on demand, at scan, or through the API. Lyrics already downloaded are kept.
- **Automatic lyrics download at scan** (off by default, needs the first setting). Queues a lookup for every new track without lyrics at scan time, without waiting for a user to open them. Turning it on from the library edit dialog asks whether to queue the tracks already there.

`POST /api/libraries/{id}/lyrics-fetch` (administrator) queues a lookup for every track of a music library that has no lyrics. It works whether or not the automatic download is on, and queues nothing when the first setting is off.

Lyrics found are stored in the database, on the track. Nothing is written next to the media. Lyrics from tags, from a `.lrc` file, typed by hand, or in a locked field are never replaced. Lyrics deleted in **Edit metadata** count as a lookup that found nothing. A lookup that finds nothing is remembered for 30 days, so an instrumental track is not looked up again each time it is opened. A lookup that fails because LRCLIB cannot be reached is not remembered.

Lookups run on the Metadata lane under the `lrclib` provider, at most one request every 0.7 seconds (LRCLIB allows about 90 a minute). A library of 20,000 tracks without lyrics takes about 4 hours, up to twice that when most tracks are unknown to LRCLIB, since a miss costs a second search request. Tracks received from a federated peer are not looked up: their lyrics come from the peer.

## Chapter extraction

For Movie and Serie libraries, **Chapter extraction** (enabled by default) stores embedded file chapters (MKV, etc.) on video file metadata at probe time. Users can show or hide seekbar chapter ticks under Settings -> Video playback (server default under Admin -> Video playback). When ticks are on, the seekbar also shows intro/outro markers from detected media segments if present; overlapping file chapters win over duplicate intro/outro ticks.

Files already indexed without chapters show as **Chapters not extracted** under Admin -> Diagnostics
(details, polish work class) when the library setting is on. Fix with **Extract chapters**, Fix all
from details, a polish shortcut on the diagnostics dashboard, or play the file once (lazy sync extract
on stream session).

## Folder and naming conventions

The scanner derives titles from filenames and folders. Prefer consistent layouts:

**Movies:** `Movie Name (2019).mkv` or `Movie Name (2019)/Movie Name (2019).mkv`. The year is required, in the file name or in its folder: without it the file stays unidentified. Rip/quality tags are stripped when parsing. Provider id tokens such as `[tmdbid-123]` are read for series only.

**TV series:** Prefer `SxxExx` or `s01e01` (also `1x01`). Season folders: `Season 1`, `Saison 1`, `S01`, `Show Name S04`, `Specials`, and release-style folders that contain `Saison NN` / `Season NN` (quality and group tags after that are ignored). Episode files named `01 - Title.ext` inside a season folder are treated as that season's episode 1. Prefer standard episode naming when possible. Include the year in the series folder when there are homonyms, and optionally a provider id: `Show Name (2023) [tmdbid-123]`.

When the last indexed file for an episode is removed (scan or delete), K7 removes orphan episodes with no user data and cascades to empty seasons and series. Episodes kept for watch history, playlists, or collections are retained without files until you clear that state. Library browse, home, and search only list series/seasons/episodes that still have playable files. Series detail carousels hide empty seasons and non-playable episodes. History, reviews, and stats deep links can still open those media pages (playback is disabled with an unavailable state).

A scan never treats an unreachable library as deleted content. When the library root is missing or empty (typically a network share that is not mounted), or when a full scan finds no media file at all, K7 keeps every indexed file and logs a warning instead of removing them. Files under a folder that cannot be read (access denied, timeout, I/O error) are kept the same way while the rest of the scan applies. To really empty a library, delete the library itself.

When a directory already has episodes attached to a single series, new files in that folder are attached to the same series (folder consensus). Close title variants parsed from filenames in the same folder are also unified before matching. A mis-matched episode file can be re-identified from the episode page (Indexed versions).

Adding a new episode to an existing series refreshes series-level fields (status, overview) and enriches the new episode (and its season when that season is new). Existing episodes keep their metadata and artwork. A manual **Refresh metadata** or the scheduled library refresh still re-fetches the whole series.

```text
/media/series/Show Name/
  Season 01/
    Show Name - S01E01 - Pilot.mkv
```

**Music:** `Artist/Album/01 - Track.ext` or `Album/01 - Track.ext`. Leading track numbers are recognized.
