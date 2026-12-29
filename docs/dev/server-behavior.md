# Server behavior

Details of memory, diagnostics, accounts and settings that the administration pages of the documentation leave out.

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

## Dashboard and diagnostics

Admin Dashboard KPIs and Libraries issue chips link into **Admin -> Diagnostics**.

To measure page load and TV navigation times on one device, turn on **Settings -> About -> Diagnostics -> Performance measurements on this device** (admins only). The timings go to the device logs (`adb logcat -s K7-Perf` on Android, browser console on the web). See [developing.md](clients.md#measuring-pages-perftrace). Turn it off when you are done.

The dashboard shows one block per physical disk (`GET /api/admin/disk-usage`). `ServerDiskMetricsProvider`
finds the filesystem of the app, of each configured `Paths` directory and of each library root, and joins the
mounts that share one device. In Docker, the layer of the container (`/`, overlay) has its own device id but
sits on a real disk: `MergeSameDisk` joins it with the mount that has the same size and, within 64 MB, the same
free space. Two real disks are never joined, even when they look alike.

- **Libraries** count the sizes of their indexed files. A library whose folder is missing is left out, since its
  path would answer for the disk under it.
- **Files of K7** are read by `K7FilesMeter` in the background, at most once a day, or on demand with
  `POST /api/admin/disk-usage/refresh`. The database counts only when it is a file (Sqlite): Postgres keeps its
  own, which then stay in the other files.
- **Other files** are what the disk holds beyond that. K7 cannot tell media from system files there.
- The free space ends the bar: green, orange at 20% free, red at 10% free.

Server health shows the whole machine, with the part of K7 inside (`MachineMetricsReader`: `/proc` on Linux,
system calls on Windows, K7 alone elsewhere). The part of K7 includes the programs it started, such as FFmpeg. In
a container, `/proc` describes the host; a memory limit set on the container is shown beside the part of K7. The
bandwidth is an estimate: the sum of the bitrates of the current streams.

- **`/admin/diagnostics`:** the state of the libraries, then the issues in two groups: the ones that wait
  for a person (`DiagnosticIssueTaxonomy.NeedsAdministrator`) and the ones K7 repairs once asked. A line
  opens the details on its issue. The bar comes from `GET /api/diagnostics/state`, which counts each
  element once under its worst issue, the issues of a file under its title. It lists the same rows as
  `GetDiagnosticItems`, so both pages agree. A server without that route leaves the bar out.
- **`/admin/diagnostics/details?issue=`:** the issues on the left, the elements of one of them on the
  right, with search, library filter, row action and bulk repair. Older links (`severity`, `workClass`,
  `entityType`) open the first matching issue. Under 1024 px the list of issues is hidden: the first page has it.
  `GetDiagnosticItems` lists every row (id, name, issues) exactly, then reads the rest for the page asked
  only. Keep it that way: rows dropped after the page was cut leave the table waiting on ghost lines.
- **`/admin/diagnostics/decide?issue=`:** duplicates (`GET /api/diagnostics/duplicates`, 100 groups at most)
  and albums to confirm, one at a time. The chosen entry goes to the merge as
  `FixDiagnosticItemsRequest.KeepEntityId`; without it the fullest entry is kept. Entries of different
  types cannot be merged (`CanMerge` false): one of them has the wrong id and is identified again.
  The choice on screen is in the address (`at=`, the id of one of its entries): a sheet opened to compare
  comes back to it.
- The details of `DuplicateExternalId` list the same groups (`DuplicateGroupList`) instead of one line per
  entry, so that the button says which entry stays.
- **Ignored** (`IgnoredDiagnostic`, `POST /api/diagnostics/ignore`): one row per element and issue, removed
  with the element. A folder is kept by library and path, since each scan rewrites its issue. The lists, the
  counts, the bar and the bulk repairs leave ignored rows out; `GetDiagnosticItems?ignored=true` lists them.
  Copies are ignored and restored together, and a new copy brings its group back.
- **A movie that is also an episode** (the episode has a `tmdbmovie` id equal to the `tmdb` id of the movie,
  both with a local file) is listed as a suspected duplicate with `SpecialTwin` set. Nothing merges them:
  the page advises to keep both (ignore), delete one, or gather the files.
- The dashboard ends with a line per library (several libraries, no filter), which opens the details on it.
- Names, hints, icons and actions of the issues are in `DiagnosticIssueText`, for the three pages and the help.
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

In-app **?** help on the diagnostics dashboard and details lists each surfaced issue with its cause and what to do, one short line each.

Admin Dashboard still shows a short health overview and active streams (encoder / hardware vs software).

## Users and authentication

- Activate Guest, roles, profile restrictions, and per-user capability overrides under Admin -> Users.
- Five wrong passwords lock password sign-in for 15 minutes. Admin -> Users shows a **Locked** chip. **Unlock** clears the lock and the failed-attempt count. An already open session keeps working until it is signed out.
- **Sign out every session** on another account revokes its app tokens and browser cookies. Cookies drop within about a minute. Removing one device signs that device out when its sign-in is tied to it. A device that signed in before that link exists is closed by signing out every session. App passwords are unchanged. People do the same for their own devices under Settings -> Account, which can keep the current device.
- **Admin -> Devices** loads as you scroll. Filter by user, device type, client, system, install source, or outdated apps, and search by device, model, or account. The filters stay in the address and are remembered on your browser. **Select all** takes every result, loaded or not. Devices of share visitors are hidden until you show them.
- The sheet of a device shows what it can play, plus the version and install source of a native app. **Outdated** means the app is older than the server, or too old to send its version. It is informative: a store can take a few days to publish an update. "Manually installed APK" covers any APK opened from a browser or file manager, not only the GitHub one.
- Admin -> Users shows when each account was last active: its last connection to the server, on any device. Accounts that existed before this date was recorded start with the date of their most recent device. The list loads as you scroll, with filters by role, status and time without activity, and a sort by last activity. An account that was never seen counts from its creation. **View devices**, **View shares** and **View retrospectives** open these lists filtered on the account. The last two show only while the feature is on.
- `CanShareMedia` (create [public share links](../pages/admin/public-sharing.md)) is on by default for Administrator only.
- Restriction profiles hide matching library titles from browse, search, Home, and person filmography. Person **Known for** (external posters not in the library) is hidden entirely while a restriction profile is active, including on a shared profile. A content rating, network, studio, original language, or actor rule on a season or an episode uses the parent series value. Those media have none of their own. A rule only ever hides the media that can carry its field, whatever the operator ("is empty" and the negative operators included): content rating, studio, actor, and original language apply to movies and series; network to series only; artist, album, track number, disc number, and duration to music. So a content rating rule never hides music, a network rule never hides a movie, and an artist rule never hides a movie or a series. In the field list of the rule editor, chips (Movies, Series, Music) show that scope. A field with no chip applies to every media.
- The list of restriction profiles loads as you scroll. Search a profile by name or description, and keep those in use or the unused ones.
- Age restriction is opt-in per user (or shared profile): enable it and set a date of birth. K7 then hides movies and series whose content rating exceeds the computed age. Official labels (TMDB/TVDB, MPAA, CNC, etc.) and bare numeric age labels (`13`, `13+`, zero-padded `05`) are mapped the same way. Unknown labels and `NR` stay blocked. A date of birth without the flag does nothing. Music is not filtered. Titles with no content rating are hidden by default and can be shown with the unrated toggle.
- Guardianship: in Admin -> Users, open an account and choose **Guardianship**. Turn the **Enable guardianship** switch on and tick one or more guardians. A guardian can then open a device session for that account from the device-link page while signed in as themself (see the [user guide](../pages/features/restrictions.md)). Made for children who have no phone, including accounts that already exist through OIDC: the guardian never signs in to the identity provider as the child.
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

## Shared URL previews

Discord, Telegram, Slack, and iMessage fetch the media URL **without** a session cookie. K7 answers those GETs **before** login redirection, with a small public HTML document. Recipients still sign in to open the app. The document is sent with `Cache-Control: no-store`: the same URL serves the app once the browser holds a session cookie, so neither the browser nor a caching reverse proxy may keep a copy. A cached copy redirected signed-in browsers to the welcome page in a loop. The `og:image` host must be reachable from the internet (reverse proxy TLS plus forwarded `Host` / `X-Forwarded-Proto`, or `BaseUrl` when Host is missing).

Media title, overview, and poster are **on by default**. Under **Admin -> Content -> Public shares -> Link previews**, three switches choose what a preview shows: the image of the media (off: the 1200x630 K7 card), its title (off: only its type, such as Movie or Album) and its description (off: the description of the server). An example on the page follows the switches. The public HTML (and no login redirect) stays either way.

Every other page that needs an account (Discover, a playlist, a person, the administration) answers the same way with the K7 card, the name and the description of the server: nothing about what the page shows.

**Also preview share links** (`ShareLinkPreviewsEnabled`, on by default) applies the same settings to public share links. A share with a password never has a preview.

These settings are not retroactive: a messaging app fetches the preview when the link is pasted and keeps it. A link that was already sent keeps the preview it had, whatever changes afterwards (the page says so).

A server that had turned link previews off before these switches existed (`MediaLinkPreviewsEnabled`) keeps showing the K7 card only. The page shows its three switches off.

## Settings stored in the database (not env)

Configured in the admin UI (or APIs), not via `appsettings.json`:

- Feature flags (federation, media link previews)
- Transcode settings, background task limits
- Server-wide default playback / home / track-selection preferences
- Notification (webhook) rules
- AudioMuse connection
- Discovery and media requests (switches, suggested and requestable kinds of media, quotas, default request rights including the right to request movies, media services such as Radarr, Sonarr and Lidarr, and which one receives movies, series and music)
- Default rows of the Discover page, one list per kind (movies, series, music); a list saved by an older version is upgraded when read
- Library definitions and access rules

See [Keep the server healthy](../pages/admin/maintenance.md).

## Diagnostic reports

A signed-in user can download a client-only copy from Settings -> My device -> Troubleshooting without storing it, or send the report. A send stores it on this K7 server only. The device downloads a copy only when that switch is on. The server stores both sides under `Paths:Logs/support` and freezes a server excerpt at the same moment. Administrators open Admin -> System -> Reports to list those reports, download one, or delete it. That download is one zip:

- `INDEX.txt` explains the two sides
- `client/` holds the device report (versions, allowlisted settings, logs, and when requested the last 5 playbacks on that device, including the played file's technical tracks, plus the live player)
- `server/` holds the excerpt from that moment (allowlisted config, a short log window, active streams, the current transcode job, recent sessions for that device with the played file's technical tracks, media health counts)

On Android and Android TV the client log also carries the native player lines (`K7.NativeVideo`): the audio output it opened (bitstream or PCM), audio underruns, position jumps, dropped frames, track and HDMI mode changes. The lines are kept on the device after the playback ends, so for a sound that is out of step with the picture, leave the player and generate the report on that device soon after.

The list loads as it scrolls. It can be filtered on the user, the device and the platform (only those that sent a report are offered), searched, and sorted by date or size. The filters are in the address and remembered on the device. While a filter is on, **Delete all** becomes **Delete the results** and only deletes the reports it keeps. Both ask first.

The list shows the user and the device. The zip does not. The same path or the same token becomes the same label in both sides. The key that produces those labels stays on the server.

**Server report** on that page builds the server side only, at the moment you click. It is not stored. Use it when the bug has no client report.

Each side stays under about 8 MB. A user keeps 5 reports for 14 days, and the disk cap drops the oldest files. The stored files are already redacted. Send the downloaded zip as a file. There is no button that opens an issue.

## Health endpoint

`GET /alive` is liveness: the process is accepting HTTP (allowed during first-run). Docker
Compose and the image `HEALTHCHECK` probe this path every 5s. `Now listening on :7080` in
the logs is Kestrel binding. The container becomes `healthy` on the next successful `/alive`
probe (not instantly). The 60s `start_period` only ignores failures while migrations and
`chown` of `/data` still run. A success during that window marks the container healthy.

`GET /health` is readiness: `/alive` plus an EF Core Postgres `CanConnect` check. Helm uses
`/alive` for liveness and `/health` for readiness. A slow or blocked database makes `/health`
fail while `/alive` still succeeds.
