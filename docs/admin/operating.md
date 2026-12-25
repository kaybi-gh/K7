# Operating the server

Day-to-day administration after [install](install.md) and [configuration](configuration.md). End-user features: [Using K7](../user/guide.md).

## Memory and container sizing

K7 is a long-running .NET process. After a library scan or heavy work, Docker **memory used** (Working Set) can stay elevated even with **0 streams and 0 background tasks**. That is usually the runtime keeping pages for reuse, not a leak. Prefer Admin health **Memory used** vs **GC heap**: if the GC heap is clearly lower and stable across scans, treat sticky RSS as normal.

The published image defaults to **Workstation GC** (lower idle RAM for self-hosted). Large multi-user hosts can switch back with `DOTNET_gcServer=1`. The image also sets `MALLOC_TRIM_THRESHOLD_=131072` so native allocators (Skia / glibc) return memory more eagerly.

### Suggested `mem_limit` for `k7-server`

Size for the **peak** (scan, probe, optional software transcode), not the idle floor. A very high limit (for example 8g) gives the GC little reason to shrink the Working Set at rest.

| Profile | Limit | Typical fit |
|---|---|---|
| Small / trial | `1g` | Small library, direct play, little concurrency |
| Home | `2g` | Typical house: scan + metadata + 1-2 plays |
| Comfort | `3g`-`4g` | Large libraries, soft-transcode, several users |

Postgres is a separate container (~256-512 MiB extra).

### Concurrent streams (rough guide)

Playback peak depends on **how** clients play, not only on how many watch at once. Use these as order-of-magnitude add-ons on top of the base limit above. They are not a precise formula.

| Playback mode | Extra RAM per concurrent stream (order of magnitude) |
|---|---|
| Direct play / remux | Negligible for the K7 process |
| Hardware encode (VAAPI / NVENC) | About **0.1-0.3 GiB** process RAM (GPU memory is separate) |
| Software video transcode | About **0.5-1.5 GiB** depending on resolution and filters |

Examples:

- Home, mostly direct play, up to 2 clients: **`2g`** is usually enough.
- Home, 2 plays with 1 software transcode: aim for **`2g`-`3g`**.
- Four concurrent software transcodes: **`4g`+**.

Library scan and probe peaks are separate from stream count. Size for the worse of "large scan" and "max concurrent transcodes", not the sum of every worst case at once unless that can really happen together.

Optional: `DOTNET_GCConserveMemory=5` (values 1-9) makes the GC keep a smaller managed heap at the cost of more collections. Details: [.NET garbage collector config - Conserve memory](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector#conserve-memory).

Example Compose fragment:

```yaml
k7-server:
  mem_limit: 2g
  environment:
    DOTNET_GCConserveMemory: "5"   # optional
    # DOTNET_gcServer: "1"         # optional: Server GC on large hosts
```

Cold start at rest is often roughly **350-450 MiB**. After activity with a generous limit, **500-900 MiB** sticky RSS is common. Suspect a managed leak only if **GC heap** climbs unboundedly on every scan without plateauing.

## Libraries and media organization

Administrators create libraries in the admin UI and point each at a root folder visible inside the container (for example `/media/movies`).

1. Mount media read-only (recommended), e.g. `/media/movies`, `/media/series`, `/media/music`.
2. Create a library with a unique `RootPath` and the correct media type.
3. Optionally tune library processing (intro detection, seekbar thumbnails, chapter extraction, subtitle pre-extraction, automatic lyrics download, transmuxing/transcoding).
4. Run a scan / wait for background library-scan tasks.

**Realtime monitoring** (library setting): watches the root folder for adds/renames/deletes and queues a path-scoped scan after a short debounce. Each library uses one recursive watcher (one Linux inotify instance). It needs a filesystem that supports inotify (Linux) or equivalent (local ext4/xfs, typical Docker bind mounts to local disks). NFS, CIFS/SMB, and some FUSE/remote shares often cannot create watches - scans and auto-scan still work. K7 logs a Warning once with the failure reason, then retries quietly. Turn realtime monitoring off on those libraries and rely on **Auto scan interval**, or mount media the same way as a library that already shows `Started realtime monitor ...`. Huge local trees may still need a higher host `fs.inotify.max_user_watches`.

Access can be restricted per library and per profile beyond social visibility rules.

### Subtitle files next to a video

In Movie and Serie libraries, a subtitle file stored in the same folder as a video and named after it is offered as a subtitle track of that video, after the tracks of the file itself. K7 reads these files and never writes them.

- **Formats:** `.srt`, `.vtt`, `.ass`, `.ssa`. Image formats (`.sup`, `.sub` + `.idx`) are ignored.
- **Name:** the video name, then optional tags separated by dots, then the extension. `Movie (2020).mkv` takes `Movie (2020).srt`, `Movie (2020).fr.srt`, `Movie (2020).en.forced.srt`, `Movie (2020).en.sdh.srt`.
- **Tags:** a language (`fr`, `fre`, `french`, `pt-BR`...), `forced`, `sdh` / `cc` / `hi` (hearing impaired, `hi` alone being Hindi). Any other tag becomes the track title (`Movie (2020).en.Commentary.srt`). A file without language tag is an undetermined-language track.
- **Track selection:** these tracks follow the same language, forced and hearing-impaired preferences as the embedded ones.
- **Encoding:** UTF-8 is expected. A file that is not valid UTF-8 is read as Windows-1252.
- **Updates:** a file added, removed or renamed is picked up by the next library scan, without probing the video again. An edited file is converted again on its next playback.
- A subtitle file in a subfolder (`Subs/`) is not picked up.

### Subtitle pre-extraction

For Movie and Serie libraries, **Subtitle pre-extraction** (off by default) reads each video once at scan time and stores its text subtitle tracks as WebVTT at `Metadatas/indexed-files/{id}/subtitles/{track}.vtt`, next to the seekbar thumbnail sheet. Playback then serves that file instead of waiting on ffmpeg. Files already in the library are extracted on their first playback after the setting is turned on, and that copy is kept. Turning the setting on from the library edit dialog asks whether to queue that work for the files already there. Turning the setting off leaves existing extracts in place. They are removed when the file is deleted or its metadata is replaced.

Pre-extraction only concerns the tracks inside the video file. A [subtitle file next to the video](#subtitle-files-next-to-a-video) is a small text file, converted when it is first played.

Without the setting, a text track is still extracted on demand into the transcoding cache. While that full read runs, a client that sends its playback position receives the cues around that position. The complete track replaces them when the extraction finishes. The transcoding cache is deleted with stale transcode jobs, so the next playback extracts again.

### Online lyrics (LRCLIB)

K7 reads lyrics from audio tags and from a `.lrc` file next to the track. For a track that has neither, it can look the lyrics up on [LRCLIB](https://lrclib.net), a free community database of plain and synced lyrics. The lookup sends the title, artist, album and duration of the track to that service. No account or API key is needed.

Two settings of a Music library control it:

- **Download missing lyrics from the internet** (on by default). When a signed-in user opens the lyrics view of a track that has no lyrics, the server looks them up once. Turned off, the library never contacts LRCLIB: no lookup on demand, at scan, or through the API. Lyrics already downloaded are kept.
- **Automatic lyrics download at scan** (off by default, needs the first setting). Queues a lookup for every new track without lyrics at scan time, without waiting for a user to open them. Turning it on from the library edit dialog asks whether to queue the tracks already there.

`POST /api/libraries/{id}/lyrics-fetch` (administrator) queues a lookup for every track of a music library that has no lyrics. It works whether or not the automatic download is on, and queues nothing when the first setting is off.

Lyrics found are stored in the database, on the track. Nothing is written next to the media. Lyrics from tags, from a `.lrc` file, typed by hand, or in a locked field are never replaced. Lyrics deleted in **Edit metadata** count as a lookup that found nothing. A lookup that finds nothing is remembered for 30 days, so an instrumental track is not looked up again each time it is opened. A lookup that fails because LRCLIB cannot be reached is not remembered.

Lookups run on the Metadata lane under the `lrclib` provider, at most one request every 0.7 seconds (LRCLIB allows about 90 a minute). A library of 20,000 tracks without lyrics takes about 4 hours, up to twice that when most tracks are unknown to LRCLIB, since a miss costs a second search request. Tracks received from a federated peer are not looked up: their lyrics come from the peer.

### Chapter extraction

For Movie and Serie libraries, **Chapter extraction** (enabled by default) stores embedded file chapters (MKV, etc.) on video file metadata at probe time. Users can show or hide seekbar chapter ticks under Settings -> Video playback (server default under Admin -> Video playback). When ticks are on, the seekbar also shows intro/outro markers from detected media segments if present; overlapping file chapters win over duplicate intro/outro ticks.

Files already indexed without chapters show as **Chapters not extracted** under Admin -> Diagnostics
(details, polish work class) when the library setting is on. Fix with **Extract chapters**, Fix all
from details, a polish shortcut on the diagnostics dashboard, or play the file once (lazy sync extract
on stream session).

### Explore feed

Category cards on Explore open a per-group feed (`/explore?library-group={id}`) by default, or library browse (`/library-groups/{id}`) when that group's tap action is Browse. Set the default per group with the pencil of its card in Admin -> Default experience -> Navigation -> Explore (the sheet of a library group shows it). Shortcuts to a group follow it too. Users can choose for themselves with the same pencil under Settings -> Experience -> Navigation -> Explore, and keep their choice when the default changes. Long-press or right-click on a card still offers both destinations.

### Cards of Explore and My Space

**Admin -> Default experience -> Navigation -> Explore** and **My space** set which cards the page shows, their order, and extra cards (library group, collection, playlist, app page), for every account that did not arrange the page itself. An account only sees the cards it has access to: a card whose target is not open to it is left out, a private collection or playlist included. A library group created later shows after the other cards. An account that changes its page keeps its own arrangement until it resets it.

### Custom navigation

Users can enable extra shortcuts under Settings -> Experience -> Navigation -> Shortcuts (server default: Admin -> Default experience -> Navigation -> Shortcuts). Off by default. Administrators can pin admin sidebar pages as a separate shortcut type (Admin page). Those shortcuts are dropped for accounts without CanAccessAdmin. The main Home / Explore / My Space bar does not change. On desktop and TV the shortcuts are either a Home carousel of small category cards or a thin text bar under the top menu. Shortcuts that do not fit the bar width stay in a More menu. Bar pages are Home, Explore (Discover included), My Space, Settings (including admin, Sessions and My requests), and/or media pages (movies, series, music, catalog, search). Never auth or the player. The Home row never appears on the Explore group grid. Row pages are Home and/or Explore group feeds (`/explore?library-group=`). Each layout chooses desktop, phone, and/or TV (default: desktop and TV). On phones, only the Home row is used (never Explore feeds). On TV the Home row sits under the top menu, above the hero.

Shortcuts are library groups, collections, playlists (including dynamic playlists), or an allowlisted app page (My Space, Search, Settings, ...). The Downloads app page shortcut is offered on native apps only (hidden on the web client). Legacy filtered-catalog shortcuts still open if they were saved earlier. Reorder them by dragging the handle (or with up/down arrows on the handle). The Home row title is optional (empty hides it). Each shortcut card can match its target (icon, cover, color) or override those. Users override the server default and can reset.

### Themes

Admin -> Default experience -> Display -> Theme and language sets the default theme, shown to every account that picked nothing: one of the built-in themes or a server theme. **Server themes** are made there (editor, or import of a `k7-theme` JSON file, up to 20) and are offered to every account next to the built-in ones. They are saved as soon as they change. The default theme is saved with the Save bar. Deleting a server theme sends the accounts using it back to the default theme, and if it was the default, the default goes back to K7 dark. A theme only holds a name and colors, never CSS. Details for users: [guide - Themes](../user/guide.md#themes).


### Media cards

Admin -> Default experience -> Display -> Media cards sets the default card style of the server: title and subtitle under the card, extra details (year, runtime, rating, content rating, genre), where they go (under the card, badges on the artwork, badges on hover) and the hover and focus effect, for every card or for movies, series or music. Accounts that never changed their own card settings follow it; an account that did keeps its own style until it resets.

### Theme songs

Admin -> Default experience -> Display -> Media pages / Music player / Video player set the default presentation of the server: how media pages and the players look for the accounts that did not set theirs up. Admin -> Default experience -> Display -> Theme and language sets the default theme and corners the same way (the default language, in its own panel, is the same on every device; accent color and text size are left to each account). **Applies to** works like in the personal settings: **All** is the presentation shared by every device, and a type of device (computer, phone, tablet, TV) can get its own, until **Use the shared settings** removes it. The music player page also sets where the mini music player sits (in the navigation bar or as a bar at the bottom). An account follows each of the three as a whole until its owner changes something in it, and sees a new default the next time the app starts.

Detail pages can play an ambient theme when a file is available (user toggle: Settings -> Experience -> Display -> Theme songs. Optional per-device disable on the same page. Server default: Admin -> Default experience -> Display -> Media pages, in the Theme songs panel under the layout settings, like on the personal page). Theme continues across related series pages (serie / season / episode) and cast person digressions. A finished theme (natural end, watch, or trailer) does not restart on return to the same media. Playback pauses when the app is not visible. Leaving that media context fades out, and opening another media with a theme crossfades.

Movie and series trailers play in K7 by default. **Open trailers in YouTube** (Settings -> Video playback, server default under Admin -> Video playback) sends YouTube to the system app on native clients and TV. That can leave K7, and on a TV that keeps only one app in memory the system may unload K7. The browser (except TV) always stays in K7.

- **Library sidecar (read-only):** `theme.mp3` / `.flac` / `.m4a` / `.ogg` at the series root (next to season folders) or in the movie folder. For movies, same-basename audio is also accepted (for example `Movie Name (2020).mkv` + `Movie Name (2020).mp3`). Sidecars are never written by K7.
- **Series auto-extract:** when **theme song generation** and **intro/outro detection** are enabled on the library, and no sidecar exists, K7 may extract a faded MP3 from an Intro segment into `Metadatas/medias/{serieId}/theme.mp3`. Movies are not extracted from video; sidecar only.
- Existing metadata themes still play if generation or intro detection is later turned off; new extracts do not run.
- **Theme song not generated** (warning): series with generation on, at least one detection-eligible season (2+ episodes with files), and no theme file. Fix with **Generate theme song** (extracts if an Intro already exists; otherwise queues intro/outro detection on eligible seasons, which then queues theme extract).
- **Intro/outro missing** (warning): episodes in intro-detection-enabled libraries whose season is eligible, that are missing Intro and/or Outro, and that detection has not analysed yet. Once an episode has been analysed to the end, what is still missing is treated as absent from the file (cold opens, shows without a title sequence, credits shorter than 15s) and the episode leaves the list; an episode whose file could not be read stays listed and is retried. The Finition tile stays a single **Intro/outro missing** count. The remontees list shows which segment is missing (`Intro`, `Outro`, or both). Fix with **Detect intros/outros** (queues season-level detection; multiple episodes in the same season share one background task). Detection runs three passes per season. Audio: each episode is compared to its neighbours first (same opening era), then to up to 48 other episodes of the season, bridging noisy chromaprint runs; an intro shorter than 15s (down to 8s) is kept only when at least three episodes share it, and a shared opening can last up to 180s (logos and disclaimer included when every episode starts on them). Named chapters (`Opening` / `Intro` / `Ending` / `Credits` / ...): accepted from 5s, in the first half of the episode for openings and the second half for endings. Picture: when no ending was found, the last 450s are scanned for credit cards (lettering on a flat background, black or not) that run to the end of the file, which covers shows whose closing music changes every episode. When a season already has some segments, re-runs still retry the missing type (for example Intro when only Outro exists); the picture scan runs once per episode. An existing intro shorter than 15s is looked for again each time its season is analysed, and replaced only when a longer or better shared one is found. After an upgrade that improves detection, episodes analysed by the previous version are listed again and retried. Detection tasks use a 1h timeout. Re-running detection also queues theme extract when intros are found and theme generation is on. To hide a series that has no recurring intro/outro (shorts, anthologies), lock the synthetic field `IntroOutro` on that serie (Edit metadata -> locked fields, or API `lockedFields`).

### Shared URL previews

Discord, Telegram, Slack, and iMessage can show a media title, overview, and poster when someone pastes a movie, series, or album URL. Recipients still sign in to open the app. This is **on by default**. Under **Admin -> Content -> Public shares -> Link previews**, three switches leave out the image, the title (only the type is named) or the description. A [public share link](#public-share-links) is previewed too, with the same settings, unless it has a password or no longer opens. **Also preview share links** on that page turns that off. Messaging apps keep the preview they fetched: it stays in the conversation after the share is revoked or expires, so leave out what should not stay there. See [configuration.md](configuration.md#shared-url-previews).

### Folder and naming conventions

The scanner derives titles from filenames and folders. Prefer consistent layouts:

**Movies:** `Movie Name (2019).mkv` or `Movie Name (2019)/Movie Name (2019).mkv`. Year helps matching; rip/quality tags are stripped when parsing.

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

### Metadata providers

| Provider | Used for | Admin API key? |
|---|---|---|
| Auto (default for series) | Series identity + numbering | No - picks TMDb/TVDB per show |
| TMDb | Movies, series (forced or Auto) | No - bundled in the server |
| TheTVDB | Series (forced or Auto) | No - bundled in the server |
| MusicBrainz / Cover Art Archive | Music | No API key. Polite User-Agent only |
| LRCLIB | Song lyrics | No API key. Polite User-Agent only |

**Music album identification (grouping, cascade, review).** K7 never writes to audio files: what it decides about an album lives in its database only.

- **Grouping.** One folder is one album. `Disc N` / `CD N` subfolders belong to the album above them. A folder is split only on strong evidence: files carrying different embedded MusicBrainz release ids, or two album names whose disc+track numbers collide. Files dropped at the library root are grouped by album tag and main artist. The album name, album artist and year are a vote across every file of the folder, so one odd tag (`Artist feat. Guest`, a missing album artist, a typo) no longer renames or splits the album. Placeholder tags (`Unknown Album`, `Track 01`, a ripper URL) are ignored. A folder with a compilation flag or three or more main artists and no album artist tag becomes `Various Artists`.
- **Cascade.** Searches go from the most reliable reading to the least and stop at the first confirmed album: embedded MusicBrainz ids, tags as written, tags without edition / bracket / featuring noise (then without the artist), folder names (including a single `Artist - Year - Album` folder), then track titles (a release must be named by at least two tracks). The audio itself is never analysed for identification.
- **Validation.** A candidate is never trusted on its name alone. K7 fetches its tracklist and scores album title, artist, track titles, durations and track count against the files. The track count is not symmetric: fewer files than the release has tracks is an ordinary incomplete copy and costs little, more files than the release has tracks costs a lot, because that release cannot hold them. When the matched album exists in several editions, K7 loads the edition whose track and disc counts are closest to the files (the 11-track standard edition for 11 files, not the deluxe one). This costs a few extra MusicBrainz requests per album (at most 6 tracklists), paced by the same 1.1s limiter, so a first scan of a badly tagged library is slower than before.
- **Confidence.** *High*: the tracklist confirms the album - full metadata, artist id, and file-less track shells as before. *Medium*: the tracklist was compared and only partly matches - only the provider id and the cover are taken, the local title, artist and tracks are kept, and the album goes to review. *Low* or no candidate: the album stays exactly as the tags and folders describe it, and goes to review. A candidate whose tracklist could not be compared (not fetched, provider unavailable) is always low: matching names alone never attach a provider id. Untagged files named `Track 04` are matched by position and duration. A folder named `Artist - Album` or `Artist - 1998 - Album` directly under the library root gives both names.
- **Review.** Admin -> Diagnostics lists these albums as **Album identification to review** (warning, no bulk fix). The row opens a dialog with the reason (no match, ambiguous match, unconfirmed match, tags and folder disagree) and the scored candidates. **Use this album** applies the candidate with full metadata. **Leave unmatched** removes any guessed MusicBrainz id and stops the search: the album stays described by the tags and folder names of its files. Nothing is written next to the media (no tag, no `.nfo`): the decision lives in the database only.
- **Manual decisions are final.** An album identified by hand (review dialog or the regular re-identify dialog) or left unmatched is never searched again by a scan or a library Rematch. The decision is stored on the album row: it is lost only if the album itself is deleted and its files indexed again.
- **Left unmatched also clears "missing external id".** An album left unmatched has no provider id by decision, so it leaves the review queue and is no longer reported as missing an external id. Other issues (a missing cover, for instance) are still reported.
- **State and actions on the album.** The album **Edit metadata** dialog shows where the identification stands (matched automatically, matched by an administrator, left unmatched, waiting for review, no match found). **Leave unmatched** is available there on any album that is not already left unmatched. **Restart automatic identification** is available on an album matched by hand or left unmatched: it drops that decision and sends the files of the album through the identification again, like a Rematch limited to one album.
- **Score in the re-identify dialog.** When an album is re-identified by hand, the search results show their track count and a match percentage against the files of the album (same scoring as the automatic identification), best match first. Only the first 6 results are compared, one MusicBrainz request each. The percentage is that of the edition the search returned: once the album is chosen, K7 still loads the edition closest to the files.
- **Rematch corrects earlier automatic passes.** An album whose earlier automatic match no longer holds loses its MusicBrainz ids (pictures already downloaded are kept), placeholder artists such as `Unknown Artist` are removed from its tracks, and a placeholder track title such as `Track 04` is replaced by the release title once the album is confirmed. If MusicBrainz fails during the rematch, the album keeps what it had. File-less tracks left by an identity that no longer applies (the bonus disc of a deluxe edition once the standard edition is chosen, the tracklist of a dropped match) are deleted, unless they carry user data.
- Albums created before this version carry no confidence and behave as before. Run **Rematch** on a music library to pass them through the new identification.

**Music identification.** K7 prefers MusicBrainz ids embedded in audio tags (TagLib: release-group, release, artist, album artist, recording) before searching. Album search uses release + artist (or `arid:` when an artist MBID is known). Tag **year is not a hard Lucene filter** - a wrong year no longer zeros all hits. Year only re-ranks candidates. Lucene special characters in titles/artists are escaped. On-disk **track count and disc count** re-rank MusicBrainz releases inside a release-group when no release MBID is tagged. Layout track count uses **IndexedFiles** (not MusicTrack rows), so a prior title-only merge of 22 files onto 16 rows still hints 22. An embedded `MUSICBRAINZ_ALBUMID` (release id) always wins over layout guesses. Rematch re-queues album metadata refresh even when the release-group id is unchanged, and splits files that previously shared one MusicTrack when their disc+track diverge (studio vs live same title). After Rematch (or first ingest), album refresh propagates artist MBIDs from release credits with normalized name matching.

Disc and track numbers: complete embedded tags (disc + track) win, except when a parent folder named `Disc N` / `CD N` / `Disk N` disagrees with the tag disc - then the folder wins (and the filename track when present). Path layout otherwise fills gaps when tags are incomplete: explicit disc+track in the filename (`0101 - Title` DDTT, `1-06 - Title`, `Disc 2 - 03 - Title`) or a Disc N folder plus a track-only name (`03 - Title`). A packed tag track like `201` with no disc becomes disc 2 / track 1. After retagging files already in the library, run Rematch so MusicTrack disc/track refresh from the new tags.

Multi-disc deluxe releases often repeat titles across discs (studio Disc 1 + live Disc 2). K7 matches files by disc+track first, then by title on the same disc only when that title is unique on the disc - never by title alone across the album. MusicBrainz recording and ISRC ids keep a unique stored recording when its title still matches the local track; otherwise they prefer a unique same-disc title on the release, then a title-compatible disc+track slot. Shared or title-mismatched stamps are corrected on refresh. Attaching a scanned file by ISRC or recording id also requires a compatible title so a wrong tag cannot fold Spotlight onto 23. Rematch / reidentify re-slots a file onto the correct disc orphan when the previous row was the wrong disc's duplicate title. Album metadata refresh also creates file-less track shells for every medium/track on the chosen MusicBrainz release so a 10+12 deluxe shows both discs even when some files are still missing or mis-numbered. A shell is never added for a slot the album already holds, and each refresh folds a file-less track into the track that has the file for the same disc+track (or the same title when the file-less one has no number), keeping its listens, ratings and playlist entries. An album that shows each missing title twice after a download repairs itself on its next metadata refresh: the next scan of new files on that album, the scheduled refresh, or **Refresh metadata** on the album.

**MusicBrainz display language.** MusicBrainz official names are often in the artist's native script. K7 uses the library metadata language (default `fr`, fallback `en`) to pick a localized alias when one exists, and otherwise unfolds a Latin sort name (`Last, First` -> `First Last`). The official name is stored as `OriginalTitle`. Refresh existing albums/artists after this change to rewrite titles already saved in a non-Latin script.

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

After federation peering, remote libraries can appear according to share agreements - see [Federation](#federation).

## Transcoding

K7 uses **ffmpeg** for on-the-fly transcoding and HLS when the client or network cannot play the original.

| Deploy | ffmpeg |
|---|---|
| Official Docker image | Installed in the image (`PATH`) |
| Custom / local run | Install ffmpeg/ffprobe, or set `Paths:FFMpegBinaryFolder` |

| Setting | Role |
|---|---|
| `Paths:FFMpegBinaryFolder` | Optional directory override |
| `Paths:Transcoding` | Working directory for segments / temp files |

Size the transcoding volume for concurrent streams. Safe to wipe between runs (cache). Idle jobs are removed after about 1 hour.

### Hardware acceleration

The server probes ffmpeg once per process lifetime (in-memory cache), then **verifies** each candidate hardware encoder with a short encode test. Only encoders that actually work are listed under Admin -> Transcoding. Built-in ffmpeg encoder names (for example `h264_nvenc` on Ubuntu packages) are **not** enough - the GPU device and drivers must be reachable inside the container. Failed probes (for example NVENC without a GPU) are summarized once at Information without dumping full ffmpeg stderr. Details stay at Debug.

NVENC verification encodes a few lavfi frames from system memory. It does **not** require the `scale_cuda` filter (often missing from distro ffmpeg) or an explicit CUDA device init. If `scale_cuda` and the `cuda` hwaccel are both present, transcode keeps decode/scale on the GPU. Otherwise NVENC still encodes, with scale on the CPU.

Supported families:

- NVIDIA: `h264_nvenc`, `hevc_nvenc`
- Intel Quick Sync: `h264_qsv`, `hevc_qsv`
- VAAPI (Intel/AMD via `/dev/dri`): `h264_vaapi`, `hevc_vaapi`
- Also: VideoToolbox, AMF
- Software fallback: `libx264` / `libx265`

Controlled in **Admin -> Transcoding** (server setting `TranscodeSettings`), not `appsettings.json`:

- Hardware encoder mode: Auto / Software / HardwarePreferred
- HDR tonemap and concurrency / quota options
- APIs: `/api/admin/transcode/settings`, `/capabilities`, `/test`

Use **Test encoder** after changing Compose devices. If verification finds no working hardware encoder, Auto falls back to software.

#### Docker Compose device passthrough

The stock [`docker-compose.yaml`](../../docker-compose.yaml) does **not** pass through GPUs. Add one of the following to the `k7-server` service, then recreate the container and confirm Admin -> Transcoding.

**Intel / AMD (VAAPI)** - mount DRM render nodes:

```yaml
devices:
  - /dev/dri:/dev/dri
```

Rebuild/pull an image that includes VAAPI drivers (`va-driver-all`, plus Intel non-free when available on amd64). The stock K7 image installs these; older builds with only `ffmpeg` will not encode even with `/dev/dri` mounted.

The entrypoint adds `appuser` to the GIDs that own `/dev/dri/renderD*` / `card*` so you usually do **not** need Compose `group_add`. If encode probes still fail with permission errors, add the host `video` / `render` GIDs explicitly:

```yaml
# group_add:
#   - "44"    # video (example - check `getent group video` on the host)
#   - "992"   # render (example - check `getent group render` on the host)
```

`/dev/dri` does **not** enable NVIDIA NVENC. It only exposes Intel/AMD DRM devices for VAAPI (and often QSV on Intel).

K7 initializes VAAPI with `-init_hw_device vaapi=va:/dev/dri/renderD*` before the input, then `format=nv12,hwupload` + `h264_vaapi` / `hevc_vaapi`. If Admin still shows no hardware encoders after mounting `/dev/dri`, check container logs for `Hardware encoder probe complete` / Debug verification lines and run `vainfo` inside the container.

The web player (public share links included) and the Android app draw embedded PGS (Blu-ray image) subtitles themselves: the server sends the track as-is and does not transcode the video for it, so a file that only needed an audio conversion keeps its original video. Burn-in still applies to the Windows, Linux and Apple apps, federated libraries, and DVD / DVB image subtitles. A device registered before this version keeps burn-in until its app or browser tab has been reopened once.

PGS subtitle burn-in still does the overlay on the CPU (`scale2ref` / `overlay`). When VAAPI (or another encoder that sets a post-overlay `-vf`) is selected, K7 appends that filter inside the same `-filter_complex` (for VAAPI: `format=nv12,hwupload`) so encode can stay on the GPU. Decode stays software for burn-in so the overlay filters keep system-memory frames.

**NVIDIA (NVENC)** - NVIDIA Container Toolkit on the host, then:

```yaml
gpus: all
environment:
  NVIDIA_VISIBLE_DEVICES: all
  NVIDIA_DRIVER_CAPABILITIES: compute,utility,video
# or, Compose deploy form:
# deploy:
#   resources:
#     reservations:
#       devices:
#         - driver: nvidia
#           count: 1
#           capabilities: [gpu]
```

`NVIDIA_DRIVER_CAPABILITIES` must include `video`. Without it the toolkit does not inject `libnvidia-encode` and NVENC probes fail even when `gpus: all` is set.

After recreate: open Admin -> Transcoding, confirm detected hardware encoders lists only working encoders, and run **Test encoder**. Recreate the container (or restart the Aspire/local process) so the in-memory probe runs again.

Users pick stream quality in the player; that drives whether a remux/transcode session is needed.

## Federation

Federation links two K7 instances so friends can share and stream remote media without duplicating files.

### Prerequisites

1. Feature flag **Federation** enabled (Admin; **disabled by default**).
2. `BaseUrl` on **both** servers reachable by the peer (HTTPS recommended).
3. Optional `Server:Name` for invitations.
4. Network path open between peers.
5. For HTTP LAN peers, see `Security:Federation:*` in [configuration.md](configuration.md#security).

### Peering flow

1. Requester admin: Admin -> Federation -> request peering with the remote base URL.
2. K7 POSTs to the remote peer-request endpoint and stores a pending peer + token.
3. Remote admin accepts or rejects. Check the requester URL in the accept dialog before confirming - credentials are sent to that URL.
4. On accept: OpenIddict peer credentials, share agreements, library discovery. Optional **Automatically share new libraries** stores `AutoAddNewLibraries` on the peer.
5. To disconnect: revoke / delete the peer (best-effort notify + local cleanup).

### Library sharing

Outbound share agreements control which local libraries a peer can list via `GET /api/federation/libraries`.

- **Manual**: peer settings -> shared libraries.
- **Auto-share**: with `AutoAddNewLibraries` enabled on a peer, creating a **local** library creates an outbound agreement for that peer and best-effort `share-update` notify when outbound credentials exist. The consumer syncs (webhook, scheduled sync, or Admin -> Sync) and, with the same flag, enables the new inbound library automatically.

Back up `Paths:Config` - federation identity material lives with OpenIddict keys. User-level share/view scopes are separate - see [Using K7 - Privacy](../user/guide.md#privacy-and-visibility).

### Federated playback execution

The library owner (source) assigns who remuxes or transcodes for each consumer peer. The requester cannot claim the job.

| Setting | Who runs ffmpeg |
|---|---|
| **Peer** (default) | Requester remux and encode. Origin serves `direct-stream` (HTTP Range) + the HLS keyframe grid. |
| **Origin** | Source runs all remux/transcode. Requester proxies HLS or direct-stream. |

Configure under Admin -> Federation -> peer settings (**Remux / transcode execution**), only when you are the provider for that peer. Existing peers migrate to Peer.

With Peer, remux and encode cache the origin file in 4 MiB pieces under `Paths:Transcoding/federation-media`, then run the same local-file ffmpeg path as non-federated HLS. Origin does not remux or encode for that play. Direct Play is not rewritten to HLS: the requester proxies `direct-stream` with HTTP Range. The origin uses the real client type, so a Windows or Android native player can stay on LibVLC when the container and codecs match.

When Peer HLS cannot start (cache or ffmpeg failure), playback falls back to origin proxy so the stream can still start.

Admin -> Active streams shows the mode for **this** server (Direct when it only serves or proxies) plus a **Compute** badge for who runs remux/transcode.

First Peer play of a title waits for the origin keyframe HLS grid (inline ffprobe) and for the MKV header plus cues before ffmpeg can seek. The playback window then blocks on a short byte runway (64 MiB). The rest of the file fills while ffmpeg runs. Starting without that grid used a 6s equal-length fallback that looks like A/V desync and reverse seeks in the browser even on LAN. VLC on the raw file is unaffected (Direct Play).

Peer follows the same stream decision as local playback (do not force video encode when only AAC is required). Remux master playlists still advertise the source video codec.

## Administration UI

### Dashboard and diagnostics

Admin Dashboard KPIs and Libraries issue chips link into **Admin -> Diagnostics**.

To measure page load and TV navigation times on one device, turn on **Settings -> About -> Diagnostics -> Performance measurements on this device** (admins only). The timings go to the device logs (`adb logcat -s K7-Perf` on Android, browser console on the web). See [developing.md](../dev/developing.md#measuring-pages-perftrace). Turn it off when you are done.

The dashboard disk section lists free space for the filesystem that holds the app, each configured `Paths` directory, and each library root. In Docker, a bind-mounted library is measured on its own mount, separate from the container root. That root entry is labeled Runtime. Mounts that share one filesystem (two library folders on the same disk) appear as a single entry. Amounts stay in GB until 1024 GB, then switch to TB. The bar keeps the accent color while more than 20% is free, turns orange at 20% free, and red at 10% free.

- **`/admin/diagnostics` (dashboard):** media-health overview for K7 - severity totals, work-class
  issue cards (with Fix all when a bulk fix exists), see-all count links, and per-library
  Error/Warning/Info breakdown. Clicks deep-link into details. On TV, work-class issue cards are
  omitted to keep the WebView lighter. Use **View all issues** or the per-library table.
- **`/admin/diagnostics/details`:** work queue - filterable table, per-row fixes, re-identify, and
  **Fix all** when a single fixable issue filter is active. Use the toolbar hint if Fix all is disabled.
- **Bulk fix confirm dialog:** states what will be queued and realistic outcomes (including that
  re-identify / refresh / create-media may find no match and leave some items unchanged).

On TV (Android TV / native TV clients), Admin Dashboard skips live charts and metrics polling.
Current CPU / RAM / network stay as numbers. Active streams refresh about every 2 seconds on
desktop and mobile, and about every 10 seconds on TV so the WebView is not redrawn on every tick.
Background-task counts refresh on a longer debounce. Background tasks itself still live-updates,
but at most about every 10 seconds.

Severity (Error / Warning / Info) classifies findings - not a promise that a fix or refresh will
succeed. Work class is the nature of the work:

| Work class | FR | Examples |
|---|---|---|
| Catalog | Catalogue | Unlinked file (ex orphan/unidentified), missing file metadata, inaccessible path, duplicates |
| Enrichment | Enrichissement | Missing external id, album identification to review, metadata, pictures, stale metadata, missing artist members |
| Polish | Finition | HLS segments, chapters, theme song, intro/outro, audio analysis |

**Severity bands (surfaced):**
- **Error:** unlinked file, missing file metadata, missing external id, inaccessible library path
- **Warning:** duplicate external id, album identification to review (pick a suggested album or leave the album unmatched from the row dialog, no bulk fix)
- **Info:** missing metadata / pictures / members, stale metadata, polish issues, suspected duplicates

**Unlinked file** (`OrphanFile`): one surfaced issue for files with no media link (`MediaId` is null).
Always **Error**. Includes unidentified files (filename parse failed) while they remain unlinked.
Re-identify when identification is missing, Retry create media / Fix all when identification exists.
After a successful re-identify the file is linked and drops off even if filename identification is
still missing. `UnidentifiedFile` is kept for API compat but is not shown separately.

**Missing members** is music artists with no person credits (`PersonRoles`), not missing episodes or tracks.
Enrichment issues (missing metadata, pictures, external id, stale metadata, missing members) skip music albums and artists that have no indexed file. That is the usual shape of a K7-import shell. Duplicate detection still lists those shells so they can be merged. Missing metadata is only raised when a usable external id exists and genres are still empty (movies, series, music albums). Music tracks are not counted: genres live on the album. Artists use a missing formation date instead of genres. No id stays on missing external id. A Spotify id alone is ignored, because K7 cannot fetch metadata from Spotify. A solo artist's formation date falls back to that person's birth date.

Each title that exists on both a file-less album and the playable album is listed on its own, once for each side. Merging suspected duplicates copies listens, ratings and playlists from a file-less album onto the track that is already on the playable album of the same artist, then deletes that title from the shell. "Album (imported)" matches the title without that suffix. A title that is not already on the playable album stays on the shell and is no longer reported as a duplicate. A later import attaches to that playable track instead of creating another shell when the artist and album already match.

**Missing files on a media** is not diagnosed: medias may intentionally remain without files for watch
history, ratings, and stats.

In-app **?** help on the diagnostics dashboard and details lists each surfaced issue, definition,
applies-to scope, and what bulk fix will attempt.

Admin Dashboard still shows a short health overview and active streams (encoder / hardware vs software).

### Users and authentication

- Activate Guest, roles, profile restrictions, and per-user capability overrides under Admin -> Users.
- Five wrong passwords lock password sign-in for 15 minutes. Admin -> Users shows a **Locked** chip. **Unlock** clears the lock and the failed-attempt count. An already open session keeps working until it is signed out.
- **Sign out every session** on another account revokes its app tokens and browser cookies. Cookies drop within about a minute. Removing one device signs that device out when its sign-in is tied to it. A device that signed in before that link exists is closed by signing out every session. App passwords are unchanged. People do the same for their own devices under Settings -> Account, which can keep the current device.
- **Admin -> Devices** loads as you scroll. Filter by user, device type, client, system, install source, or outdated apps, and search by device, model, or account. The filters stay in the address and are remembered on your browser. **Select all** takes every result, loaded or not. Devices of share visitors are hidden until you show them.
- The sheet of a device shows what it can play, plus the version and install source of a native app. **Outdated** means the app is older than the server, or too old to send its version. It is informative: a store can take a few days to publish an update. "Manually installed APK" covers any APK opened from a browser or file manager, not only the GitHub one.
- Admin -> Users shows when each account was last active: its last connection to the server, on any device. Accounts that existed before this date was recorded start with the date of their most recent device. The list loads as you scroll, with filters by role, status and time without activity, and a sort by last activity. An account that was never seen counts from its creation. **View devices**, **View shares** and **View retrospectives** open these lists filtered on the account. The last two show only while the feature is on.
- `CanShareMedia` (create [public share links](#public-share-links)) is on by default for Administrator only.
- Restriction profiles hide matching library titles from browse, search, Home, and person filmography. Person **Known for** (external posters not in the library) is hidden entirely while a restriction profile is active, including on a shared profile. A content rating, network, studio, original language, or actor rule on a season or an episode uses the parent series value. Those media have none of their own. A rule only ever hides the media that can carry its field, whatever the operator ("is empty" and the negative operators included): content rating, studio, actor, and original language apply to movies and series; network to series only; artist, album, track number, disc number, and duration to music. So a content rating rule never hides music, a network rule never hides a movie, and an artist rule never hides a movie or a series. In the field list of the rule editor, chips (Movies, Series, Music) show that scope. A field with no chip applies to every media.
- The list of restriction profiles loads as you scroll. Search a profile by name or description, and keep those in use or the unused ones.
- Age restriction is opt-in per user (or shared profile): enable it and set a date of birth. K7 then hides movies and series whose content rating exceeds the computed age. Official labels (TMDB/TVDB, MPAA, CNC, etc.) and bare numeric age labels (`13`, `13+`, zero-padded `05`) are mapped the same way. Unknown labels and `NR` stay blocked. A date of birth without the flag does nothing. Music is not filtered. Titles with no content rating are hidden by default and can be shown with the unrated toggle.
- Guardianship: in Admin -> Users, open an account and choose **Guardianship**. Turn the **Enable guardianship** switch on and tick one or more guardians. A guardian can then open a device session for that account from the device-link page while signed in as themself (see the [user guide](../user/guide.md#signing-in-someone-elses-account-on-a-device-guardians)). Made for children who have no phone, including accounts that already exist through OIDC: the guardian never signs in to the identity provider as the child.
  - There is no separate role and no stored flag. An account is under guardianship (a managed account) as long as it has at least one guardian, and the list of users shows an **Under guardianship** chip.
  - Only an administrator sets or removes guardians. Nothing is asked of the managed account and it is not notified.
  - The managed account must be a local account with the User role. An Administrator account cannot be managed, and a managed account cannot be promoted to Administrator until its guardians are removed: a guardian gets a full session of the account. Guest and federated accounts cannot be managed.
  - A guardian is any local account with the User or Administrator role. A deactivated guardian, or a deactivated managed account, is refused.
  - The PIN of the managed account, when it has one, is asked on the device-link page. That form accepts 10 submissions per minute per client address, like the PIN check.
  - The session is an ordinary session of the managed account (same lifetime and refresh as any device). Removing a guardian, or turning the switch off, does not end sessions that are already open.
  - Each session opened this way is logged at Information level with the identity ids of the guardian and of the managed account.
  - Deleting an account, or merging it into another one, removes its guardian links on both sides.
- Guest playback is recorded in Admin -> Playback history (and active streams) without giving Guest continue watching or personal history.
- Admin -> Playback history can reassign a play (personal or any shared profile) and delete rows. A personal delete updates that user's play/skip counts. A shared-profile delete removes the row for the whole group without un-watching members. Bulk select works like Admin -> Users. Delete requires `CanDeleteHistory`. Reassign requires `CanReassignHistory`.
- `CanDeleteHistory` and `CanReassignHistory` are on by default for Administrator only (off for User and Guest). Enable them per User account when needed. Turning them off on an admin keeps history visible while blocking those actions.
- Authentication panel: **read-only** view of local / OIDC flags from config, plus editable password complexity (length, unique characters, digit / case / special-character requirements). Password rules apply after save. They do not require a restart.

### Public share links

A share link gives anyone holding it access to one media and everything below it, **without an account**: browse, play and, when allowed, download. See the [user guide](../user/guide.md#public-share-links) for the options of a share.

- **Off by default.** Turn it on with **Allow public shares** under **Admin -> Content -> Public shares**. Turning it off closes every link at once without deleting any share.
- **Who can share:** capability `CanShareMedia`, on by default for Administrator only. Grant it to a user under Admin -> Users (capabilities). A user can only share what they can access, and a visitor never gets more than the creator has: library exclusions, restriction profiles and age restriction of the creator apply to the link. Shares of a deactivated user, or of a user who lost the capability, are suspended.
- **Admin -> Content -> Public shares** lists the shares of every user with their status, access count and recent visitors (date, IP address, browser). The list loads as you scroll, with filters by creator, status and media type. You can edit, generate a new link, revoke or delete any of them. Users manage their own under My Space -> Shares.
- **Visitor playback** shows up in Admin -> Streams and Admin -> Playback history like guest playback, under the `k7-share-visitor` account and a device named "Share visitor". In Playback history that account is shown as **Public share** and can be picked in the user filter. It never appears in Admin -> Users.
- **What a visitor can reach:** only the shared media. The rest of the API answers 401, and nothing personal is exposed (no ratings, history or disk paths). Media hosted on a peer server cannot be shared.
- **Load:** visitors play through the regular stream endpoints, so a shared video can trigger a transcode like any other playback. Count visitors in your [concurrent streams](#concurrent-streams-rough-guide) budget.
- **Technical traces:** each visitor creates a device named `Share visitor`, removed 30 days after the visitor session expires. A technical account carries visitor requests. It has no password, cannot sign in and is not listed in Admin -> Users.
- Revoking, editing or deleting a share, and turning the switch off, take effect at once. An expiration is enforced within about 15 seconds.
- A share password needs at least 6 characters. After 5 wrong passwords in a row the share accepts none for 15 minutes. Setting a new password asks it again from everyone, visitors already in included.
- **Download off is not copy protection:** a visitor who can play a media can still save what the player receives. The option removes the download button and the original-file download.
- Behind a reverse proxy, the visitor IP shown on a share is the proxy address unless the proxy address is forwarded to K7.

The link token is in the URL fragment (`/share/<share id>#...`), which browsers do not send to servers, so it does not appear in access logs or reverse proxy logs. The share id in the path does appear there: it identifies the share (and lets messaging apps preview the link) but does not open it. Treat a link like a password: anyone who has it can open the share until it expires, is exhausted or is revoked.

### Discover, wishes and media requests

Members can browse titles the server does not have, keep them in their wishes and ask for them. See the [user guide](../user/guide.md#discover-wishes-and-requests) for what they see.

- **Wishes are collections:** wishes are a kind of collection, **Wishes**. Each account that may keep collections (capability `CanCreatePlaylist`) has a default wish collection, **My wishes**, made the first time it is needed. It can be hidden but not deleted, and a member can make more wish collections and pick another default. Wishes have no switch of their own and work with the Discover page and requests off. The page of a title outside the catalog is part of Discover, though: while Discover is off, or only for its kind of media (movies, series or music), that page, the page of a person of the provider, the Browse view, the search of Discover and the previews of albums are refused by the server and show **Discover is turned off**. Nothing is deleted: a wish or a request of that kind stays listed, and its link opens that message until Discover of its kind is on again. Requests are asked from the page of a title, so with Discover off members can no longer ask for new titles.

- **Admin -> Default experience -> Display -> Discover** (`/admin/interface/discover`) starts with the settings of the Discover page in their own group: the page on or off, **Suggested kinds of media** (movies, series, music), the cache duration and the audio previews, with a link to the request settings. With the page off, nothing else shows. Under it come the default rows and the suggested titles (below). One **Save** applies both; leaving the page with changes that were not saved asks first. **Reset to defaults** only puts back the rows and the suggested titles.
- **Admin -> Media requests** (`/admin/requests`) is the list of requests. The menu of your avatar has a **Requests to handle** entry that opens it, with the number of what waits for you: requests and series follows to accept or refuse, and problem reports still open. That number is also on your avatar, added to the news of your own requests, and updates as requests come in and are decided. The sheet of an approved request shows where its service stands (searching, nothing found yet, queued, downloading with the time left, paused, stuck, importing, being added to the library) and keeps it up to date while it is open; a series lists each asked season with its episodes there and downloading. K7 reads the queue of a service at most every few seconds whatever the number of open screens. **Settings**, in its header, opens the request settings (`/admin/requests/settings`), split like the other settings pages: **General**, **Quotas**, **Default rights**, **Movies**, **Series** and **Music** on the left, the chosen group on the right. The groups are saved together: you can change several, then press **Save** once. Leaving the page with changes that were not saved asks first.
- **Admin -> Integrations -> Media services** lists the services that fetch requested titles (Radarr, Sonarr, Lidarr), with the sheet of the selected one beside the list. A service is set up once there; which one receives the movies, the series or the music is chosen in the request settings.
- **Two switches:** the Discover page (in **Admin -> Default experience -> Display -> Discover**) and requests (in the request settings, **General**) are both **off by default** on a new server, like problem reports. A server that already saved these settings keeps what it saved. While the Discover page is off, members do not see it in My Space nor in their interface settings, and its address shows that it is turned off. Each can be turned off alone. While requests are off, nothing is deleted but nothing about requests shows: the list of requests holds only the problem reports (when they are on), without the requests, the wishes of the members and the follows of series, and the server refuses to accept or refuse a request or a follow. With problem reports off too, the list says requests are off and offers **Enable requests**, which opens the **General** group, and members no longer see **My requests** in the menu of their avatar; its address says it is turned off. The change shows at the next page a member opens, without signing out. Turning requests on again brings everything back.
- **Per kind of media:** under the Discover page switch, the list **Suggested kinds of media** takes a kind out of the page (its tab, its rows), its search and its Browse view. Under the requests switch, **Requestable kinds of media** does the same for what can be asked for. With music out of it, followed artists stop asking for their new releases. Every kind is in both lists by default.
- **Several accounts on one request:** a member who may request a kind of media can add their voice (**I want it too**) to a pending request of another account for the same title. Each voice counts in the quota of its account, and every account waiting is told when the title arrives, is refused or fails. An account whose quota is reached cannot join. When the joining account is an administrator, or holds the right **Accepted at once** for that kind, its voice approves the request; the sheet of the request shows what approved it (**Accepted by**: an administrator, an account approved automatically, the voice of an account, or the threshold). A member who leaves a pending request gets the quota back; when the author leaves, or its account is deleted or merged into another, the request stays for the others and the earliest of them becomes its author, with the follows of the series the author started. A request nobody else waits for goes with the deleted account. The request keeps its library and its profile. Only administrators see the names of the accounts waiting: the list shows their number and sorts by it (**Most requested**), and the requester filter keeps every request an account waits for.
- **Approval threshold:** the **Quotas** group of the request settings has, for movies, series and music, an **Approval threshold**: the number of accounts that accepts a pending request without an administrator (0, the default, turns it off; otherwise 2 to 100). It is checked each time an account joins. A title an administrator refused before is never accepted by the threshold, and a request that follows an artist always waits for an administrator. For a series, the threshold counts the accounts of each request, so of each set of seasons.
- **Requests start in Discover:** the **General** group of the request settings reminds that requests are asked from the pages of titles, which belong to Discover: turning Discover off, or one of its kinds, stops new requests of that kind. The server refuses them then, joining a request included. Completing a series the library already has is an action of the catalog, not of Discover: **Request the missing seasons** (and the follows of its window) stays on the series of the library as long as requests are on and the account may ask for series, whatever the Discover switches. Turning requests off hides it. Requests already made are kept and followed as usual.
- **Default rights** (request settings): what an account may ask for when nothing is set for it, in one group per kind of media (movies, series, music) then one for the rights of every kind. **Request movies** is on by default; off, movies cannot be requested and their page offers no request. For music: **One album**, **Discography of an artist** and **New releases of an artist** are all ticked by default. With only **New releases of an artist**, a member can follow an artist from now on but not ask for what is already out. With nothing ticked, no music can be asked for. **Kinds of release**, under it, says which releases may be asked for, by one album, with an artist or by following one: **Albums** (with live albums, compilations and soundtracks), **EPs**, **Singles**, all by default; one kind at least stays ticked (to allow no music, empty the choice above). A release of another kind stays listed on the page of its artist without **Request**; asking for one is refused ("Your account may not ask for this kind of release"); a request for an artist keeps only the allowed kinds; a followed artist brings only the kinds its author may ask for on the day of each check, so taking singles away also stops the singles of the artists that account already follows. For series, **A whole series**, **Chosen seasons**, **Upcoming seasons** and **While watching** are all ticked by default (**While watching** asks for the next season when two episodes or fewer remain unwatched in the last season the server has, whichever account watches): with only **A whole series**, a member asks for every missing season at once; without the two follows, the request window offers none. A request outside the rights of the account is refused. Administrators are not limited. **Choose the quality profile** is an advanced right, off by default, for every kind of title: an account that has it picks the quality profile of its requests among the profiles of the service of the library (the profile of the library is preselected); the series type stays the one of the library. Administrators always have it.
- **Default rows:** **Admin -> Default experience -> Display -> Discover** chooses which rows the Discover page shows, and in which order, for every account that did not choose its own. Movies, series and music each have their own seven rows, shown in the order of the list. The built-in order puts the genre shortcuts, then the general rows (trending, upcoming, Trakt; for music new releases, trending albums and artists), then the rows about the account (watched, people, genres liked; for music the artists the member listens to). Rows about the account placed next to each other come in turn on the page, so one reason does not fill it. A list saved with another order keeps it. Pick the kind above the list (only the suggested kinds are offered; with one, there is nothing to pick). Each member can then pick theirs under Settings -> Experience -> Display -> Discover. Choices saved before this version (one list for everything) are read as the rows of the movies and of the series, and of the music for the music rows. **Genre shortcuts** is the first row of each kind: one card per genre of the metadata provider (TMDb for movies and series, a fixed list of common genres for music), each opening Browse filtered on it, the genres the member watched or listened to lately on the server first. It lists no title. Choices saved before it existed get it first, switched on; move it or switch it off like the others.
- **Suggested titles:** the same page sets the default **original languages** (for example French and English, so titles made in other languages only show up in the search), the **release country** used for the dates of movies, and whether titles the server has or that are already requested are hidden. A member who changes anything on their own page follows their own choices.
- **Cache duration** (in the group of the Discover page): how long the lists read at the metadata provider are kept, from 1 hour to 1 week (12 hours by default). A shorter duration shows new titles sooner and calls the provider more often. The page of a title is kept at least one day; a search is kept 10 minutes.
- **Who:** capability `CanDiscover` for the Discover page, `CanRequestMedia` for requests and `CanReportIssues` for problem reports, all on by default for User and Administrator, editable per user under Admin -> Users (capabilities). Guests get none of it.
- **Restrictions:** an age restriction hides titles above the age of the member, using the certification of the metadata provider (unrated titles follow the member's "hide unrated" choice). A restriction profile cannot be checked on a title the server does not have, so a member under one has no Discover page and cannot request.
- **Quotas:** a number of requests per member over a number of days, set apart for movies, series, albums and artists, in one group per kind of media. A note at the top of the quotas and of the default rights recalls that each account can have its own, from **Admin -> Users**. 0 means no limit. Declined requests do not count and administrators have no quota. A whole artist counts for one request in the quota of artists, and the albums it brings do not count in the quota of albums. The quota of series counts seasons (**Seasons per period**): a request for three seasons counts three, a request made before requests by season counts one, and the seasons a follow asks for do not count.
- **One account:** the sheet of a member under **Admin -> Users** has a **Discover and requests** section (**Découverte et demandes**) while the Discover page is on, or requests or problem reports are on. **View requests** shows how many requests and problems the account sent and opens the list filtered on it (`/admin/requests?requester=<account id>`). While the Discover page or requests are on, **Configure Discover and requests** (**Configurer Découverte et demandes**) opens a dialog with the kinds of Discover, the quotas and the rights of that account, and a line under it says **Server values** while the account follows the server. While the Discover page is on, the dialog opens on a **Discover** tab (**Découverte**) with **Suggested kinds of media**, the same multiple choice as on **Admin -> Default experience -> Display -> Discover**, with every kind (**Movies**, **Series**, **Music**). The kinds the server suggests are picked by default, so an account sees what the server suggests. A kind the server does not suggest is marked as such and can still be picked: it is then shown to that account alone, which is how to keep music, for example, for a few members (leave it out of **Suggested kinds of media** on the server and pick it for them; the Discover page itself has to be on). Asking for a title of that kind still needs the kind among the requestable kinds of the server. A kind left out is hidden from that account: its tab of the Discover page, its rows, its search results, the pages of its titles outside the catalog, and starting a new request for such a title. With no kind left, the account sees Discover as unavailable, as with **See the Discover page** turned off in its capabilities, which stays the main switch. Requests the account already made stay listed, wishes keep working, and asking for the missing seasons of a series of the catalog does not depend on Discover. The switches of the server under **Suggested kinds of media** are the default of every account without its own kinds. While requests are on, the dialog then has the same fields as the requests settings of the server, in one tab per kind of media (Movies, Series, Music), plus an **Advanced** tab with the switch **Choose the quality profile**: a limit and a period per quota (0 = unlimited; the value of the server is recalled under each limit; as on the server settings, the period can be changed while the limit is 0: it counts nothing then, but is kept for the day a limit comes back), a switch **Request movies**, the rights for series and for music (nothing chosen: no request of that kind), and the **Kinds of release** of the music. The fields open on what applies to the account. A value left equal to the one of the server keeps following the server, also when the server changes later; any other value is kept for that account alone. **Back to the server values** puts every field back on the server; it is greyed while what is shown already follows the server. Nothing is kept before **Save**, which is greyed until a field differs from what the dialog opened on (and again when the change is undone); **Cancel** leaves the account as it was. The dialog opens wide (full width on a phone, where its tabs scroll sideways). An administrator's sheet has no **Configure Discover and requests** and only says that administrators have no quota, no limit on rights, and see everything Discover suggests. An administrator picks its own kinds under **Settings -> Experience -> Display -> Discover**, among every kind, the ones the server suggests by default: that is how an administrator sees music kept for a few members. Every account can also hide the Discover page or some of its kinds there, but never see more than it is given.
- **Approval:** a request waits for you unless its account may have its requests of that kind **Accepted at once**. That right is set per kind (movies, series, music) like the other rights: the server default in **Default rights** of the request settings (none by default), and an override per account in its sheet under **Admin -> Users** (requests). An administrator's own requests are approved at once. A title you declined stays yours to decide: a new request for it (for a series, one that asks a season you declined) waits for you even from an account with the right, and is approved only by you. A request for an artist that also follows its new releases always waits for you, even with the right: accepting it accepts every album the artist releases later. The right also starts the follows of a series at once (series right), and the voice of an account holding it accepts a pending request it joins. An account with the right that asks again for a title you refused is accepted at once, as before: take the right away from it if that is not wanted. The approval threshold never accepts a title you refused.
- **Who asked:** only administrators see which member asked for a title or follows a series. On the page of a title, the author of a request reads **Requested by you** and every other member only reads its state; the server does not send them the name nor the account.
- **The list of requests** shows one list, with the sheet of the selected title beside it. The list holds the requests of every member and, mixed with them, the titles members only keep in their wish collections (**Wishes only**). The sheet of a request says who asked, when, its status and progress, how many accounts keep the title in their wishes (an account counts once, whatever the number of its wish collections), and lets you approve, decline with a reason, retry a failed one or delete. A declined request can still be approved. Search by title, artist or member; the funnel button opens the filters (status or wishes only, movie, series, album or artist, requester, request date) and the sort (newest, oldest, most wanted, most requested, title). The filters are kept in the address and remembered on the device, except the requester. **My requests**, in the page header, opens your own requests. This page works with no service configured: an approved request then simply waits for you to add the title by hand, and turns **Available** when the title reaches a library. The whole list can be browsed: it reads on as you scroll. An app newer than the server still shows the 500 latest requests only, and says so when there are more: update the server to see the rest. When the list cannot be read, the page says the server failed and offers **Try again**, instead of showing an empty list.
- **Problem reports:** members can report a problem on a title of the catalog (wrong file, picture or sound damaged, sound or subtitles out of sync, wrong poster or episode, title to remove, something else) from the menu of its page, of its card or of a track. The switch is **Problem reports**, in the request settings, **General**. It is **off by default** and does not depend on requests: with problem reports on and requests off, the request settings only show **General**. A problem is reported once per member while it is open; there is no quota. A member may attach a playback report of their device.
- **The problems in the list:** the list of requests also holds the problems, marked **Problem**, and its filters keep one kind (**Request**, **Problem**, **Wish**) and the statuses of that kind (**Open**, **Resolved**, **Dismissed**). The sheet of a problem says what was reported, on which track, the comment, who reported it and when. **Open the media** goes to the title (a title removed since says so). **Mark as resolved** and **Dismiss** close it with an optional note the member reads; **Reopen** opens a closed one again; **Delete** removes it. When a playback report came with it, **See the reports** opens **Admin -> Reports** and **Download the playback report** saves the archive. The member sees the change at once under **My requests**.
- **Notifications of problems:** the events **Problem reported** and **Problem handled** can be picked in a notification rule, like the steps of a request. A rule on **Problem reported** sent to your own channel is how administrators hear of new problems.
- **Adding a service:** under **Media services**, press **Add a service**, choose its kind (Radarr, Sonarr or Lidarr), give it a name, its address and its API key, and press **Test connection** to check them. You can add several services of the same kind, for example a second Radarr for 4K. Each line of the list and the sheet of a service say which libraries send their requests to it (or **Not used**). Deleting a service names those libraries in the confirmation and removes their destination: they are no longer offered until linked again. The requests it already took are no longer followed.
- **Keys of the services:** a key is encrypted before it is written in the database and never comes back to the browser. The sheet of a service only says that a key is saved: leave the field empty to keep it, or type another one. A key belongs to an address: when you change the address of a service, type its key again.
- **Address of a service:** give the address of its API, with its **URL base** when the service has one (`http://radarr:7878/radarr`). An address that answers a web page instead of the API is reported as such by **Test connection**. K7 does not follow a redirection from a service, so the key is never sent somewhere else: give the final address.
- **Choosing who receives what:** a request goes to a library. In the request settings, the **Movies**, **Series** and **Music** groups list the libraries of that kind, each with the service, the root folder and the quality profile its requests go to. Press a library to choose them in a dialog: the folders and profiles are the ones the service lists (K7 never derives a path from the library folder, the service may see it under another path). A Sonarr library also has its **series type** (Standard, Anime, Daily), sent to Sonarr with each series; a Lidarr library has its metadata profile. One library per kind is the **Default**: it is preselected when a member has several to choose from. **Unlink** takes a library out: it is no longer offered. Badges tell **Not linked**, **Service unreachable** (with **Retry**) and **Folder missing** or **Profile missing** when the service no longer lists what was chosen. Every library starts **Not linked**, including after an update from a version that had one service per kind: set them once. A kind with no linked library can still be requested: no service hears about it, and an approved request waits for you to add the title by hand. When a kind has several libraries, the member chooses one (the default preselected); a series the server has, or an artist it has music of, goes to its library. Libraries hidden from an account are not offered to it, and an account that sees none of the linked libraries of a kind gets no request button for it. Libraries of another server cannot be linked. Changes are saved with the page's **Save**. The sheet of a library under **Admin -> Libraries** shows its destination with **Edit**, which opens this group. An approved movie is added to its service and searched. An approved series request names seasons: Sonarr gets the series with only those seasons monitored and searches them, or every season monitored for **Whole series**. On a series Sonarr already has, the asked seasons are monitored and searched, and the others keep their setting. The list and the sheet say which seasons ("Seasons 2, 3" or "Whole series"). Several members can ask for different seasons of one series; a season already on the server or already asked is left out, and a request with nothing left is refused. The request is **Available** once each asked season has an episode on the server. Progress is the one of the whole series at Sonarr. A title the service already follows is searched again. A request the service refuses is marked **Failed** with its answer. The list and the sheet of a request say where it goes ("Films 4K - UHD"). While a request waits (pending, failed or declined), its sheet has a **Library** and a **Quality profile** you can change before **Approve**: the libraries are the linked ones of its kind, the profiles those of the service of the library; an artist takes its albums along. When the library a request chose has lost its destination, the request is not sent anywhere: approved, it stays **Approved** with a **No destination** badge in the list, and its sheet says so and keeps **Approve** with the **Library** choice. Choose another library and approve it, or link that library again and the request leaves at the next pass. Its member only sees it approved. A request made while the kind had no library to choose from still goes to the default library once one is linked. Once the service has the request, it stays where it went. The request is saved as approved before the service hears about it. If the server stops in between, or no service was set up for that kind of title yet, the request is handed over later: K7 looks for approved requests no service heard about every 15 minutes.
- **Music:** the **Music** group takes a Lidarr service, a quality profile, a **metadata profile** and a root folder. K7 reads artists and albums at MusicBrainz and chooses the albums itself: an approved album is added to Lidarr with that album alone monitored, then searched. An artist Lidarr did not know is added with nothing else monitored, so Lidarr fetches nothing on its own. A request for an artist becomes one request per album when you approve it (albums, EPs and singles as the member ticked, only what is already out, what the server has or what is already requested left aside). The list shows the artist with **x of y albums**; the request is **Available** from the first album. Lidarr may refuse the albums of an artist it has just learned about until it has read its discography: K7 hands a refused album over again once a day for two days.
- **Followed artists:** a request for an artist may ask to follow its new releases, with or without what is already out. The sheet of the request says so (**New releases**). Once the request is accepted, K7 looks once a day (ten minutes after the server starts, then every 24 hours) for what each followed artist released since, of the kinds the member ticked, and asks for it as an album request already approved, in the name of the member. Those albums appear in the list like any request. **Stop following**, in the sheet, asks you to confirm, then ends the follow and keeps the albums already asked for; the member can do the same from the page of the artist. Deleting the request ends it too.
- **Followed series:** a series has at most two follows, one of each kind, each with the account that started it. **Upcoming seasons** asks once a day (twelve minutes after the server starts, then every 24 hours) for the seasons the metadata provider dates on or after the day the follow started. **While watching** asks for the next season when an account, any account, has two episodes or fewer left to watch in the last season on the server (played to the end or marked watched). A follow sent with a request starts when you approve the request and goes when you decline it. A request is either the whole series or **While watching**, never both, and **While watching** never comes with **Upcoming seasons** in the same request. A member who only follows **While watching** sends a request for the first season the server does not have (season 1 for a series outside the library), which counts as one season of their quota: approving it asks that season and starts the follow, which then asks the next ones. When that season is already requested or the server has every season, the follow is sent alone. A follow sent alone appears in the list of requests marked **Follow**, with **Approve**, unless it was started by an administrator or requests are approved automatically. The seasons a follow asks for are requests already approved, in the name of the author, outside the quota, whose sheet says, under **Origin**, that a follow of the series asked for them. A season you declined is never asked again by a follow. **Stop the follow**, in its sheet, asks you to confirm; the seasons already asked for stay.
- **Faster availability:** the sheet of a service shows the address to give it. In Radarr and Sonarr, add a **Webhook** connection on **On Import** (and On Upgrade), in Lidarr on **On Release Import** (and On Upgrade), to `https://<your server>/api/media-requests/import-notifications`, with the header `X-Api-Key` set to an administrator API key (Admin -> API keys). K7 then scans the imported files at once. Without it, the title shows up at the next library scan.
- **Notifications:** the rules of **Admin -> Notifications** can react to requests and wishes. The **Requests and wishes** category has six events: a request waits for approval, a request was approved, declined or failed at its service, a requested title is now available, and a title wished by an account is now on the server (once per account, even when it is in several of its wish collections). Each carries the title, its year and kind (movie, series, album or artist), the artist of an album, the name of the account, and the reason when the request was declined or failed. **PosterUrl** is the poster the provider showed when the title was asked for. When the server already has the title (always once it is available), **Media.Url** links to its page and **PictureUrl** / **BackdropUrl** to its pictures. **ImageUrl** is the picture of the server when there is one, else the poster, else empty: use it for a thumbnail. The albums an artist request brings at once stay silent: the request for the artist speaks for them. An album a follow asks for later raises its own events, with **From an artist follow** set, so a rule can announce only those. A rule sends to its webhook: to reach one person, add a condition on the account name and point the rule to the channel of that person. A wished title is announced once: if it leaves the server and comes back, nothing more is said.
- **Statistics:** **Admin -> Statistics** shows a **Requests and wishes** block when requests are on or some title is wished: the requests of the period by status and by kind (an artist counts once, the albums a follow asked for later count apart), requests over time, the number of artists followed now, how many were handled by a service and how many by hand, the average time between a request and its title being available, the accounts that request the most, and the titles the most accounts wait for (requested or kept in wishes, and not yet on the server). The block follows the period and the account chosen at the top of the page; the wish figures are always the current ones.
- **Titles already in your services:** K7 reads the library of every media service every 15 minutes (and soon after it hands a request over or the services change). A movie Radarr monitors without a file, a series Sonarr monitors without any episode (Sonarr 4 only: Sonarr 3 does not give the TMDb id K7 knows series by) and an album Lidarr monitors without a track, its artist monitored, show as **Approved** on the Discover rows, in Browse, in the search and on their page, with a note that the service already watches for them. No request is made in K7: they count against nobody's quota and are not listed in anybody's requests, and the request button is not offered for a movie or an album (a series can still be asked season by season). A title the service has a file of is left to the library scan of K7. A service that does not answer keeps its last list for two hours, then its titles simply show no state; nothing is shown as an error.
- **Paths:** Radarr, Sonarr, Lidarr and K7 must see the files under the same path (same mount point in each container). An import outside every library root queues nothing.
- **Audio previews:** with **Audio previews** on (Admin -> Default experience -> Display -> Discover, on by default), the page of an album the server does not have lets thirty seconds of each track be heard. K7 asks the public API of Deezer (`api.deezer.com`, no key, no account) for the album by the names of its artist and its own, then the browser plays the previews straight from the network of Deezer (`*.dzcdn.net`). Nothing is downloaded or stored, and no identifier of the account is sent. Deezer does not have every album and may list another edition: a track without a match has no button. Turn the option off to make no call to Deezer at all.
- **Network:** K7 calls the metadata provider (TMDb) for discovery, MusicBrainz, ListenBrainz, the Cover Art Archive and Wikidata for music, and Radarr, Sonarr and Lidarr for approved requests, their progress and the list of what each service watches for (one read of the whole library per service every 15 minutes). The search of music and the pages of artists and albums are read first at the metadata server of the Lidarr project (`api.lidarr.audio`, a copy of MusicBrainz that answers much faster, no key), with MusicBrainz as the fallback. The same server gives the wide picture shown behind the page of an artist of the catalog: K7 downloads it from `assets.fanart.tv` when it reads the metadata of the artist, keeps it with the other pictures, and an artist that has none keeps its portrait there. The browser loads the pictures of artists from `assets.fanart.tv` and `r2.theaudiodb.com` and the covers from `coverartarchive.org` and `archive.org`. When that server is away, MusicBrainz allows about one call a second, so the page of an artist with a long discography can take a few seconds the first time. The lists of the Discover page are kept after they got old and renewed behind, so only the first visit after a restart waits for their sources. Every call to one of these services has a time limit, so a service that stalls does not hold a page or a scan. After three failures in a row the metadata server of Lidarr is left alone for five minutes (fifteen at most when it asks for more) and MusicBrainz answers meanwhile.

When something does not work:

| What you see | Where to look |
|---|---|
| A request stays **Approved** and nothing is downloaded | No service receives that kind of title (request settings, group of the kind, **Service** on **None**), or the hand-over is waiting for the next pass (15 minutes at most) |
| A request stays **Approved** with a **No destination** badge | The library it was asked for no longer has a destination (unlinked in the request settings). It is never sent to the default library on its own: link that library again (the request leaves at the next pass, 15 minutes at most), or open its sheet, choose another library and **Approve** |
| A request is **Failed** and says the address is not the one of the API | The address of the service misses its URL base, or is the one of a reverse proxy that answers a web page |
| A request is **Failed** right after the artist was added in Lidarr | Lidarr has not read the discography yet. K7 hands the album over again once a day for two days |
| The title was imported but the request is not **Available** | The import webhook is not set, or the service and K7 do not see the file under the same path. The next library scan closes the request |
| The sheet of a service asks for its key again | Its address changed: a saved key is never sent to a new address |
| The Discover page says the server failed | The metadata provider or the server could not be reached. **Try again** reads the page again; discovery is not switched off |

### Retrospectives

A retrospective is the review of a calendar year of plays that each member can read under My Space -> Retrospective and choose to show. See the [user guide](../user/guide.md#retrospective) for what it contains.

- **Off by default.** Turn it on with **Turn on retrospectives** under **Admin -> Content -> Retrospectives -> Settings**. Members who may see their stats (`CanViewStats`) then get the entry in My Space. While it is off, the retrospectives page says so and leads to its settings.
- **Sharing stays the member's choice.** The scope of a retrospective is **Nobody** until the member widens it in Settings -> Social -> Sharing and privacy. There is no switch to share on their behalf.
- **Public links are a second switch**, off by default: **Allow public links**. A public link shows one member's year to anyone holding it, without an account. Turning either switch off closes every link at once (they answer "not found") without deleting any; turning it back on reopens the ones that are neither expired nor revoked.
- **Admin -> Content -> Retrospectives** lists the public links of every member, loaded as you scroll, searchable by member or year, filtered by member and state. Each link opens as a sheet with its member, period, creation date, expiry, number of openings and last opening. You can revoke any active one from its sheet. You cannot read a member's retrospective from there, nor renew a link: only its owner gets a new address for it.
- **What leaves the server:** counts, hours and names of titles, artists, genres and people. Never ids, devices, IP addresses, server or peer names, or the member's rank on the server. Artwork is only sent to signed-in members of this server.
- **Federation:** a retrospective crosses to a peer only when the member's scope allows that viewer, the federation social policy includes **Retrospective**, and the peer has that content turned on in its settings. It is computed by the member's own server.
- **Storage and load:** nothing is precomputed or stored except the public link rows (a hash of the token, the period, the expiry, counters). A retrospective is computed on demand from playback history and kept in memory for an hour (ten minutes for a period still in progress).
- **Time zone:** a year is read in the member's time zone, as last reported by one of their devices (UTC until then). A public link keeps the time zone it was created with.
- A link whose owner was deactivated, deleted or lost `CanViewStats` answers "not found".
- Opening a public link is rate limited like opening a public share. The link is `/retrospective/{link id}#token`: the token is in the URL fragment, so it does not appear in access logs or reverse proxy logs. The id in the path opens nothing by itself.
- **Link preview:** when share link previews and titles in previews are on (Admin -> Content -> Public shares -> Link previews), a public link pasted in a chat is titled with the owner's display name and the year ("2025 retrospective of Ada"). No figure, no title of a media and no image. With either setting off, the link previews like the server itself.
- **Sound:** on their own retrospective, a member can turn on an extract of the track a slide is about. It opens a normal stream of that track (it shows among active streams while it plays) but reports no progress, so it adds nothing to playback history or stats.

### Server defaults vs user overrides

Almost all personalization has server defaults (e.g. `/admin/video-playback`) and per-user overrides under `/settings/...`. For the playback settings (video player, music player, resume rules, track selection) the override is per setting: an account keeps what it chose and follows your default for everything else, so a new default reaches every account that did not choose that setting. A choice stays a choice even when it equals your default. **Customized settings**, on the sheet of a user (Admin -> Members -> Users), lists what the account chose next to your defaults, page by page, interface included. It is read only: only its owner can go back to your default (Settings -> Account -> My settings). The names an account gave to its shortcuts, home rows, collections and playlists stay private: you only see what kind they are. Users can reset to defaults from the settings action bar. The equalizer, the preamp and the limiter are chosen on each device instead of the account: your default is where a device starts from. Video playback defaults include track selection (preferred / fallback audio, including Original language) and **Remember audio and subtitle tracks** (on by default): last audio/subtitle choice is stored per movie or per series and reused on the next play unless the user opts out. While a shared profile is active, that memory is stored on the profile (shared by members), and the remember toggle follows the host's video playback setting.

### Background tasks

- List / cancel / summary: `/api/background-tasks`
- Settings: `GET/PUT /api/admin/background-tasks/settings` (worker count default 3, `0` pauses all
  workers; per-lane concurrency including Metadata ceiling, `0` pauses that lane)
- Library scans use the `library-scan` concurrency group (default limit 1). Workers reserve a group slot before claiming a task so the configured limit is not bypassed under parallel dequeue.
- In-app **?** help on Admin -> Background tasks summarizes work classes, lanes, metadata-provider
  limits, and the main task types (cheat sheet; this section remains the deep reference).

#### Lanes and time-to-usable

Scheduling has three axes, deliberately separated:

- **Lane** answers *which local resource does this saturate*. It is the only axis an operator
  configures, because it is the only one that maps onto hardware.
- **Work class** answers *what does this contribute to, and at which stage*. It is product policy, fixed
  in code and not configurable.
- **Priority** carries dynamic urgency (a user action, or a media someone just asked to play).

Selection order is work class descending, then priority descending, then creation date. Work class
values are the scheduling weights themselves, so the order is served directly by
`IX_BackgroundTasks_Status_WorkClass_Priority_Created`.

There is no time-based aging: deferring polish while critical work remains is intended, and once a scan
drains there is nothing critical left. Creation date as the last key keeps the order fair inside a class.

| Lane | Default | Work |
|---|---|---|
| `Probe` | 4 | `ffprobe` container reads: file metadata and chapter extraction. IO seek bound, safe to parallelize. |
| `LibraryScan` | 1 | Filesystem indexing. |
| `FfmpegPrepare` | 1 | Keyframe extraction for transmuxing, subtitle pre-extraction, stream preparation. CPU bound. |
| `MediaAnalysis` | 1 | Intro/outro detection, audio analysis, theme song extraction. |
| `ImageExtract` | 1 | Seekbar thumbnails and stills extracted with ffmpeg. |
| `ImageProcessing` | 2 | Local image variant generation. |
| `Metadata` | 8 | Identification, metadata refresh, provider downloads. Ceiling across external providers (1 task each). |
| `Federation` | 1 | Peer synchronization, isolated per peer. |
| `DownloadTranscode` | 1 | Transcoding when preparing offline downloads that cannot direct-play. |

Setting a lane to `0` pauses that category, which is useful to stop polish during a large import.

| Work class | Meaning |
|---|---|
| `CriticalProbe` | Container probe: makes a media playable. Ranks **above** `CriticalLink`. |
| `CriticalLink` | Media creation and file linking: makes a media visible and navigable. |
| `CriticalEnrich` | Metadata refresh and main poster: makes a visible media presentable. |
| `Prepare` | Keyframes and other work that only improves an already playable media. |
| `Polish` | Thumbnails, intro detection, subtitle pre-extraction, lyrics lookup, image variants, content hashing. |

Image variants: posters, covers and portraits get `Small` / `Medium` resized copies, stills `Small` (320 px) / `Medium` (640 px), backdrops `Medium` (1920 px), and user or shared-profile avatars `Small` (160 px) / `Medium` (400 px); the clients request `size=Small` for avatars so the browser never shrinks an uploaded photo itself (WebKitGTK renders that aliased). A picture requested in a size it has no variant for yet is served from the original (not cacheable) and its variants are generated in the background on that first request (ImageProcessing lane, one task per picture per 10 minutes), so avatars uploaded before this rule existed catch up on first display. `POST /api/metadata-pictures/generate-missing-variants` (admin only) still backfills every picture without variants in one go. K7 never writes into a library folder: variants of an image that lives next to your media (for example `cover.jpg`) are stored under the metadata path (`LocalPictures`), and that original is neither converted nor deleted, so read-only libraries work.

Why `Probe` is separate and parallel: playback negotiation needs the container and codecs of a file, so a
media stays unplayable until its probe has run. Probes used to share a single `ffmpeg` group limited to 1
and were therefore serialized behind transcoding, which made a first scan of a large library probe files
one at a time. Keeping `Probe` at or above the worker count also means the probes enqueued for a scan
batch drain before the media creation tasks of the same batch obtain a worker, so a media is normally
already playable by the time it becomes visible.

Probing ranks above linking on purpose: the probes of a scan batch drain before the media creation tasks
of the same batch obtain a worker, so a media is normally already playable by the time it becomes visible.
The reverse order lets a media appear while its probe is still queued, which is the ghost-page state this
scheduling exists to avoid. The trade-off is accepted knowingly: the first media appears slightly later,
and everything that appears is real.

During a scan, both probe and media creation tasks are enqueued as their files get persisted, rather than
in a single batch at the end, so the queue works while the scan is still walking the filesystem.
Identification still runs once over the whole library so grouping stays correct - an album or a serie
spans several save batches and must yield a single task - and a media creation task is only released once
every file it groups has been saved.

#### Duplicate media protection

Creating a media is a check-then-insert: look it up by external id, then by title, then insert. Nothing in
the database prevents a duplicate, since `Medias` has no unique constraint on identity and `ExternalIds`
is indexed but not unique. Two commands resolving to the same album, serie or movie can legitimately be
queued at once (two scan batches, a watcher flush racing a scheduled scan, two files of one movie), and
running concurrently on the `Metadata` lane they would both miss the lookup and both insert. Diagnostics
can merge some of those duplicates later, but creation itself still has to avoid inserting them.

Media creation is therefore serialized per media identity, on a key built from the library, the media type
and the same criteria the lookup uses (album plus artist plus year, serie title, movie title plus year).
Like the concurrency gate, this lock is held in-process, consistent with running a single instance.

The lock reduces the probability of a duplicate; it cannot remove it, because two different identity keys
can designate the same media (a renamed folder, a file named differently, a provider changing its mind).
Two read-only diagnostics therefore report duplicates instead of trying to prevent them, under
Admin -> Diagnostics:

| Diagnostic | Severity | Signal |
|---|---|---|
| Duplicate (shared external id) | Warning | Two medias, or two persons, share the same provider id on the same peer. A local media and its federated copy may legitimately share one, so only the same peer is compared. The same recording on different albums is not counted. A shared ISRC on one album is ignored when each track already has a distinct MusicBrainz recording id (two mixes of the same title). |
| Suspected duplicate (same identity) | Info | Movies and series: normalized title and release year in one library. Albums also require the same artist name, so two Greatest Hits from different artists stay apart. Music artists and persons: normalized name when they are not already distinct provider identities. A shared provider id stays on the external-id warning. Namesakes that each have their own provider id stay out. A copy with no provider id joins one identified namesake, or other copies that also have none, including a copy with no files of its own (typical of an import). |

Fix all on the shared-external-id issue queues a background job that first refreshes MusicBrainz metadata for every album that owns a flagged music track (so wrong recording/ISRC stamps can be corrected), then merges only the groups that still share an external id. Movies, series, albums, and tracks keep the entry with the most episodes, tracks, albums, or files. Album merges only fold tracks that share the same disc+track slot and a compatible title. Unmatched tracks (for example deluxe vs standard) stay on the source album. Music artists and persons keep the entry with the richest metadata, then the most albums, tracks, credits, or roles, so thin shells are absorbed instead of left as orphans. Cast, crew, and music-artist member roles on the absorbed media are reattached to the survivor (same for artist credits on albums and tracks). Fix all on suspected duplicates queues the same kind of background merge for music artists and persons that share a name and are not already distinct provider identities, and for file-less albums whose titles are already on the playable album. It also folds same-album file-less shells and flac/mp3 format pairs. Movies, series, and albums that have files stay for review. Selected-item merge uses the same background path.

Album metadata refresh stamps track MusicBrainz recording and ISRC ids using the local title when a stored id points at another song (or is shared across tracks), not disc+track alone - a wrong track number must not keep Spotlight on 23's recording.

Provider concurrency on the Metadata lane is fixed at **one in-flight task per metadata
provider** (`tmdb`, `tvdb`, `auto`, `musicbrainz`, `wikidata`, `wikimedia`, `coverart`, `lrclib`, `local`). HTTP pacing
stays on the outbound rate limiter (MusicBrainz 1.1s, Wikidata/Wikipedia 1s, LRCLIB 0.7s, and so on). The Metadata
lane limit is the **ceiling across providers** (default 8): how many different providers may run at
once. Set it to `0` to pause all Metadata work. The admin settings dialog lists each provider with
active/pending counts. The per-provider limit is not editable.

A provider HTTP **429** also starts an **admission cooldown** until the `Retry-After` instant: workers
skip that provider (spill over to other work) instead of launching tasks that would fail until the
window ends. The task that hit 429 is scheduled with `NextRetryAfter` aligned to that delay and a
priority boost so it is preferred when the cooldown lifts. The settings UI shows the cooldown end
time while it is active.

Workers prefer higher work classes, but **spill over** to eligible work on unsaturated lanes or
providers when the preferred head of the queue cannot acquire a slot, so idle workers do not wait
behind a saturated CriticalEnrich Metadata backlog while Polish or Probe work is available.

#### Provenance

Each task records who created it: `User`, `Scheduler`, `Watcher`, `System`, `Federation` or
`Diagnostics`. This is observability, not priority; the scheduler never orders on it. It does set the
initial priority, so an explicit user action starts ahead of a backlog. The task list can be
filtered by provenance.

#### On-demand boost

Asking to play a media that has not been probed yet returns 422 with the
`https://k7.media/problems/media-not-ready` problem type, an `indexedFileId` extension member,
and raises the priority of that media's pending tasks, then wakes the workers. The update is
scoped to one or two target entity ids and backed by `IX_BackgroundTasks_TargetEntityId`. Scores are
otherwise only ever set at enqueue time: a broad re-scoring pass would churn the scheduling index,
contend with the scan writer on SQLite and risk update-update deadlocks on Postgres.

Clients are told when a probe completes (`ReceiveMediaIndexedFilesUpdated`), so a page showing "being
prepared" recovers on its own.

#### Reliability

- Enqueue deduplication is atomic, enforced by a unique filtered index on
  `(Name, TargetEntityId)` over the active statuses. A watcher event and a scheduled scan racing on the
  same media now resolve to one task instead of two.
- Retry backoff is exponential (30s doubling, capped at 15 minutes) **with full jitter**, so tasks that
  failed together during a provider outage do not retry in a synchronized burst.
- An `InProgress` row past its timeout with no worker in this process is reclaimed to `Pending`, and the
  reclaim is **counted**. After 3 reclaims without completing, the task is failed instead of requeued:
  a task that kills the process (an OOM during ffmpeg) used to loop forever without ever incrementing
  its attempt count.
- Cancelling a running task now signals the handler through its cancellation token instead of only
  writing a status while the work kept running and held its lane slot. A cancellation asked for by an
  operator is reported as cancelled, not as a timeout.

#### Single instance

Concurrency counters and the cancellation registry live in the process. **K7 must run as a single
instance against a given database.** Two instances would each enforce the limits locally (doubling
every lane), and each would reclaim the other's in-flight tasks as orphans. Supporting several instances
would mean moving the counters into the database; Postgres advisory locks would serve, but SQLite has no
equivalent, so it would be a Postgres-only capability.

#### Upgrading from concurrency groups

The `BackgroundTaskConcurrencyLimits` setting (a free-form dictionary keyed by group name) is replaced by
`BackgroundTaskLaneLimits`, keyed by lane. **Previously configured limits are not carried over**; re-apply
them on the corresponding lanes. The former `file-metadata` and `ffprobe` groups are both folded into
`Probe`, and per-provider groups (`tmdb`, `musicbrainz`, ...) into `Metadata`.

The migration backfills existing rows: lane from the old group name, work class from the task name (a
better signal than the old priority, which mixed kind of work and urgency), and provenance defaults to
`System`. Duplicate active tasks are removed before the unique index is created, keeping the oldest of
each set.

### Outgoing notifications (webhooks)

The list under **Admin -> Notifications** loads as you scroll. Search a rule by name and keep the enabled or the disabled ones.
Outbound HTTP webhooks only (event filters + payload templates). CRUD + test: `/api/notifications/rules`.
Presets (Discord, Telegram, Slack, ntfy, Gotify, Signal) lock the message step to Raw JSON and prefill URL, method, headers, and payload.
Each preset shows URL helper text for the placeholders to replace (`...`, `<token>`, `your-topic`, ...).
Each rule can add time windows (server time zone, empty = always), an optional cooldown in seconds, and an optional media batch debounce (Media ready / Media created only).
Batch debounce waits for quiet time then groups leaf/mid-level adds like the Home recently-added feed: episodes and seasons under a serie, tracks under an album, albums under an artist. Top-level Movie, Serie, and MusicArtist send immediately (no batch delay). Template fields when batched: `Batch.Count`, `Batch.Kind` (`Episode` / `Season` / `Serie` / `Album` / `Artist`). Prefer `Library.Id` / `LibraryGroup.Id` for filters (UI hints show titles, stored value is the id). `Library.Title` / `LibraryGroup.Title` remain available for templates.
Template placeholders use `{{Name}}` (simple Mustache-style). A placeholder the event does not carry is sent as written. `PictureUrl`, `BackdropUrl` and `Media.Url` are absolute links built from the public URL of the server. Possible enum/bool values are listed under each parameter in the UI.
Optional advanced value maps: `{{Name|true=online|false=offline|*=fallback}}` (kept for power users, not used in default templates).
Title + Body is only for preset None and serializes as `{"title","body"}`. Switching to Raw JSON without a preset fills that object from the current title/body.
Template preview and the test endpoint use the sample value attached to each catalog parameter (`Server.Name`, TV/music fields, external ids).
Application logs: HTTP/exception failures as Error, successful sends as Debug.

Event catalog covers Playback, Library, Media, Playlist, Device, Download, Federation, Health, User, and Security
categories. User events include account lifecycle and per-user media hide changes. Security covers API keys and Subsonic app passwords.
Notable Federation / Health events for ops monitoring:

| Event | Category | Fires when |
|---|---|---|
| `PeerConnectivityChangedEvent` | Federation | A peer test (scheduled or manual) transitions success/failure state, e.g. a peer goes offline or comes back |
| `TranscodeFailedEvent` | Health | An on-the-fly transcode/remux session fails for a media file |
| `MusicIntelligenceUnavailableEvent` | Health | AudioMuse AI is enabled but unreachable during a health probe |
| `ClientErrorReportedEvent` | Health | A client posted to `/api/diagnostics/client-errors` (debounced 2 min per device+message). Use a rule cooldown if you want fewer webhooks |
| `LibraryScanCompletedEvent` | Library | A full or partial (path-scoped) library scan finishes, with added/skipped/inaccessible counts |
| `MediaCreatedEvent` | Media | Media row created from indexing (may still lack metadata). UI label: Media created |
| `MediaAddedEvent` | Media | First metadata refresh completed (poster/title ready). UI label: Media ready |
| `PlaybackStateChangedEvent` | Playback | Meaningful transitions: `Playing`, `Paused`, `Ended`, leave = `Idle` (templates: `Stopped`). `Buffering` only after ~15s continuous buffering on the client |

### Scrobbling

Global opt-out under **Admin -> Scrobbling** (`/admin/scrobbling`, stored as `Scrobbling`). Default is on.
Last.fm needs an API key/secret (Libre.fm: change the host). Trakt needs a client id/secret.
Users connect their own accounts under **Settings -> Integrations -> Scrobbling**. The list loads as they scroll, with a search and a filter on the enabled accounts. Native destinations: Last.fm, ListenBrainz, Trakt.
ListenBrainz user tokens come from [listenbrainz.org/settings/](https://listenbrainz.org/settings/).
Admin Last.fm keys: [last.fm/api/account/create](https://www.last.fm/api/account/create). Admin Trakt app: [trakt.tv/oauth/applications](https://trakt.tv/oauth/applications).
Webhook presets impersonate Jellyfin/Plex JSON for Yamtrack, Floppy, Ryot, and BetaSeries.
URL hints use `yourdomain.tld` placeholders (for example `https://yamtrack.yourdomain.tld/webhook/jellyfin/{token}`).
BetaSeries Plex webhook token: [betaseries.com/compte/plex](https://www.betaseries.com/compte/plex).
Yamtrack / Floppy / Ryot use the unofficial Jellyfin webhook shape (`Event`, `Item.Type` Movie/Episode, `ProviderIds`, `Session.PlayState.PositionTicks`, `UserData.Played`). Ryot needs TMDB (or TVDB) ids and numeric ticks.
After the completion scrobble (`Stop` + `UserData.Played: true`), K7 does not send further Play/Stop/progress for that session so Yamtrack stays Completed.
BetaSeries is posted like Jellyfin Generic Form: `application/x-www-form-urlencoded` with a `payload` field containing the Plex JSON (`event`, `Account`, `Metadata`, Guids). Tracking happens only on Watched (`media.scrobble`) - there is no in-progress state via this webhook. Movies need an IMDb id, episodes need a TVDB episode id. BetaSeries always returns HTTP 200, so a successful send does not prove a match.
Yamtrack, Floppy, Ryot, and BetaSeries are video-only (movies and episodes). Custom webhooks can still include music.
A HTTP 2xx only means the remote accepted the POST. Missing external ids are still ignored server-side.
Custom webhooks can subscribe to Play, Pause, Stop, Progress (position about every 10s while playing), and Watched/Listened (completion). Use `{{{Name}}}` for raw JSON numbers.
On a shared profile, K7 fans out each scrobble to every member's own accounts (each member needs `CanScrobble` and an enabled destination). Offline music stores the active profile and fans out when the journal syncs. OpenSubsonic `scrobble` and `reportPlayback` stay on the user who owns the app password. App passwords have no shared profile.

Capability `CanScrobble` is on for User and Admin, not Guest.

### Music intelligence (AudioMuse AI)

Optional self-hosted [AudioMuse AI](https://github.com/NeptuneHub/AudioMuse-AI):

1. In K7, create an API key under **Admin -> API keys** (admin only).
   - API keys are admin/automation credentials. They are not assigned to a user account.
   - **Read** is enough when K7 drives Music intelligence (K7 asks AudioMuse for track ids and creates playlists itself).
   - **Write** is required if AudioMuse must create or update playlists on K7 (analysis write-back).
2. In AudioMuse, add a media server of type **Navidrome** (OpenSubsonic-compatible) pointed at the K7 base URL (default HTTP port **7080**). Use the K7 API key in the OpenSubsonic **API key** field (AudioMuse sends `apiKey=` and must not send `u`). Leave username/password empty when using an API key. Prefer HTTPS in production (credentials travel in query strings). Requires AudioMuse-AI with OpenSubsonic `apiKey` auth support.
3. In K7: Admin -> Music intelligence (`/admin/music-intelligence`) - enable, set AudioMuse base URL, optionally an AudioMuse API token if AudioMuse auth is enabled, then test connection (stored as `AudioMuseAi`).

K7 talks to AudioMuse over AudioMuse's own HTTP API. AudioMuse talks back to K7 over the OpenSubsonic `/rest` facade (same Guid media ids as `/api`).

After music Guids are deleted or replaced (merge rematch / reidentify onto another album, orphan track cleanup after file delete), K7 debounces a best-effort AudioMuse **server align** then **catalogue cleaning**. Align remaps server item ids when fingerprints still match; cleaning drops mappings that no longer exist on any server. Pure in-place ExternalId corrections keep the same Guids and do not trigger reconcile.

**Analysis of new music:** AudioMuse only knows the tracks it has analysed, and it never learns about new files by itself. **Analyse new music automatically** on the same page is on by default. Once music files reach an album (new album, tracks added to an album that already exists, a file replaced on disk), K7 waits until no file has arrived for the configured delay (10 minutes by default), then starts an AudioMuse analysis (`POST /api/analysis/start`). The analysis only covers the albums whose files changed since the last analysis K7 started (`num_recent_albums`), and it waits while AudioMuse runs another task or while new music files still wait for their album. The first time, K7 does not know what AudioMuse has seen, so it asks for every album. AudioMuse skips the tracks it already analysed either way. **Periodic full analysis (days)** lists the whole library at that interval to catch anything missed (0 turns it off, the first run comes one interval after it is turned on).

The OpenSubsonic `getAlbumList2?type=newest` list, which AudioMuse uses for its recent albums, follows the files: an album moves to the top when one of its files is indexed or changes on disk, or when the album is created. Metadata edits and refreshes do not move it. With several music libraries, AudioMuse reads them one after the other in name order, so K7 asks for enough albums to reach the changed ones in the last library.

When disabled, AI discovery stays hidden; basic radios still work. User features: [Using K7 - Music discovery](../user/guide.md#music-discovery-audiomuse).

### Import from other servers

[tools/K7.Import/README.md](../../tools/K7.Import/README.md) - import from other libraries and services (also available as `ghcr.io/kaybi-gh/k7-import`). Back up the database first. There is no import undo (see [Backup and troubleshooting](backup-and-troubleshooting.md)).
