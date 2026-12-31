# Background tasks

How the server queues, orders and repeats its work.

- List / cancel / summary: `/api/background-tasks`
- Settings: `GET/PUT /api/admin/background-tasks/settings` (worker count default 3; `isPaused` stops all
  workers and keeps the count, a count of `0` pauses too; per-lane concurrency including Metadata ceiling, `0` pauses that lane)
- Library scans use the `library-scan` concurrency group (default limit 1). Workers reserve a group slot before claiming a task so the configured limit is not bypassed under parallel dequeue.
- In-app **?** help on Admin -> Background tasks summarizes work classes, lanes, metadata-provider
  limits, and the main task types (cheat sheet; this section remains the deep reference).

## Lanes and time-to-usable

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
| `Metadata` | 8 | Identification, metadata refresh, provider downloads. Ceiling across external providers (2 tasks each). |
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

Pictures picked at TMDb (`TmdbImageRanking`): the language first (no text for a backdrop), then the pictures that are wide enough, then the rating weighted by its number of votes, so one vote of 10 does not win. A 4K backdrop gets a head start of half a point, because its size shows on a dense screen; a clearly better rated one still wins. The same order lists the pictures in the edit dialog. At TheTVDB (`TvdbArtworkRanking`) it is the language (none for a backdrop), then the size, then the score, which has no scale to weigh against a size. A series of an auto library that takes its numbering from TheTVDB still gets its backdrop from TMDb, in the TMDb pass after the refresh (`EnrichSerieTmdbSupplementalCommand.PreferTmdbBackdrop`), unless that one is under Full HD; its other pictures stay those of TheTVDB. A provider returns one picture per type: a title keeps the last one it is given.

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

## Duplicate media protection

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

Provider concurrency on the Metadata lane is fixed at **two in-flight tasks per metadata
provider** (`MetadataProviderLimit`) (`tmdb`, `tvdb`, `auto`, `musicbrainz`, `wikidata`, `wikimedia`, `coverart`, `lrclib`, `local`). HTTP pacing
stays on the outbound rate limiter (MusicBrainz 1.1s, Wikidata/Wikipedia 1s, LRCLIB 0.7s, and so on). The Metadata
lane limit is the **ceiling across providers** (default 8): how many different providers may run at
once. Set it to `0` to pause all Metadata work. The per-provider limit is not editable: the **?** help of
the page gives it, with what each provider is doing. The settings dialog groups the lanes by what they work
on (`LaneGroups`), and the state of a lane takes the place of its description so no line moves.

A provider HTTP **429** also starts an **admission cooldown** until the `Retry-After` instant: workers
skip that provider (spill over to other work) instead of launching tasks that would fail until the
window ends. The task that hit 429 is scheduled with `NextRetryAfter` aligned to that delay and a
priority boost so it is preferred when the cooldown lifts. The **?** help shows the cooldown end
time while it is active.

Workers prefer higher work classes, but **spill over** to eligible work on unsaturated lanes or
providers when the preferred head of the queue cannot acquire a slot, so idle workers do not wait
behind a saturated CriticalEnrich Metadata backlog while Polish or Probe work is available.

## Provenance

Each task records who created it: `User`, `Scheduler`, `Watcher`, `System`, `Federation` or
`Diagnostics`. This is observability, not priority; the scheduler never orders on it. It does set the
initial priority, so an explicit user action starts ahead of a backlog. The task list can be
filtered by provenance.

## On-demand boost

Asking to play a media that has not been probed yet returns 422 with the
`https://k7.media/problems/media-not-ready` problem type, an `indexedFileId` extension member,
and raises the priority of that media's pending tasks, then wakes the workers. The update is
scoped to one or two target entity ids and backed by `IX_BackgroundTasks_TargetEntityId`. Scores are
otherwise only ever set at enqueue time: a broad re-scoring pass would churn the scheduling index,
contend with the scan writer on SQLite and risk update-update deadlocks on Postgres.

Clients are told when a probe completes (`ReceiveMediaIndexedFilesUpdated`), so a page showing "being
prepared" recovers on its own.

## Reliability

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

## Single instance

Concurrency counters and the cancellation registry live in the process. **K7 must run as a single
instance against a given database.** Two instances would each enforce the limits locally (doubling
every lane), and each would reclaim the other's in-flight tasks as orphans. Supporting several instances
would mean moving the counters into the database; Postgres advisory locks would serve, but SQLite has no
equivalent, so it would be a Postgres-only capability.

## Upgrading from concurrency groups

The `BackgroundTaskConcurrencyLimits` setting (a free-form dictionary keyed by group name) is replaced by
`BackgroundTaskLaneLimits`, keyed by lane. **Previously configured limits are not carried over**; re-apply
them on the corresponding lanes. The former `file-metadata` and `ffprobe` groups are both folded into
`Probe`, and per-provider groups (`tmdb`, `musicbrainz`, ...) into `Metadata`.

The migration backfills existing rows: lane from the old group name, work class from the task name (a
better signal than the old priority, which mixed kind of work and urgency), and provenance defaults to
`System`. Duplicate active tasks are removed before the unique index is created, keeping the oldest of
each set.
