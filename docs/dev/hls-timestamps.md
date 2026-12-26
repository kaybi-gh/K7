# HLS timestamps

Why audio and video segments need the same clock, and what each player does with it. See also [Video playback](video-playback.md).

K7 serves separate audio and video fMP4 playlists on one keyframe-aligned timeline (`#EXTINF`).
Web (Video.js / hls.js) follows playlist timing, so small `tfdt` drift is invisible.

Android ExoPlayer (Media3) uses fMP4 `tfdt`. Encode playlists keep
`#EXT-X-INDEPENDENT-SEGMENTS` (forced IDR at each cut). Remux omits that tag.

Many remux sources (Heroes HEVC Main 10) are **open GOP**: one IDR at t=0, then CRA
at every playlist keyframe. ffmpeg marks each CRA as a sync sample. ExoPlayer flushes
the decoder at that flag, so linear play cuts at every GOP even with a single ffmpeg
process and correct `tfdt`. Remux keeps sync RAP flags on disk so Video.js / MSE can
seek into the shared cache. Android Exo demotes CRA sync **in memory on serve only**
(never rewrite shared `.m4s`). Head-start RAP segments keep sync. IDR files stay sync.
Android Original remux seek uses EXACT so PREVIOUS_SYNC does not snap video back
to t=0 (or the last RAP) while independent AAC audio seeks. That froze the last
frame with a moving seek bar. Encode HLS keeps PREVIOUS_SYNC (forced IDR /
`#EXT-X-INDEPENDENT-SEGMENTS`). A remux seek jump also marks the landing index as
RAP so an already-ready `.m4s` is served with its CRA sync flag (no new head).

Remux copy uses **multi-head** ffmpeg: ready `N.m4s` files are immutable
(staging `head-{id}/` then atomic promote, never overwrite). A staging file is promoted
only once it is **closed**: `N+1.m4s` exists in the same staging dir, or the head's ffmpeg
exited. Complete fMP4 boxes are not enough: `frag_keyframe` flushes a moof+mdat at every
collapsed interior keyframe, so a mid-segment snapshot validates but misses the rest of
the GOP. Copying it froze truncated segments into the shared cache (video holes, Video.js
buffered ranges split at every such segment, Firefox seek never completing on resume).
Web resume: media playlists carry `#EXT-X-START:TIME-OFFSET=<raw resume>` and VHS seeks
there itself on first `play()` (`setupFirstPlay`). Do not snap it to the segment boundary
and do not seek again from JS when the URL has `startSeconds`: three seeks in a row on
Firefox MSE left the player in `seeking` forever. Video.js runs with `preload: 'none'`:
with any other value VHS starts the main segment loader at t=0 on `loadedmetadata`,
before `setupFirstPlay` seeks, so a resume first requested segment 0 (30s server wait on
the paired video segment the landing head never writes). `changeSourceAndSeek` calls
`play()` once right after `src()` so the master loads.
A seek/resume that lands
on a ready segment is served as-is. If a live head already covers the request (or the
nearest tip is within ~60s), wait on that head. Otherwise spawn a new head at the
landing index. First successful head owns shared `init.m4s`. Remux mux options use
`use_editlist=0` for stable init across heads. Absolute playlist `tfdt` still comes
from serve/finalize rebase (`absolute_tfdt` is not available on current ffmpeg builds).
Encode ladder stays windowed single-process for now.

After a window fills Target, keep one BufferSize lookahead while
the last GET is still near the ready frontier (pause stops further remux).

A lazy ffmpeg window that resets timestamps to ~0, or an audio-copy
timeline that is not the same as video, looks like a discontinuity: audio drifts, then
snaps back.

Video copy windows use `-copyts -start_at_zero` so IDR cuts stay coherent. Audio copy keeps
source PTS (input+output `-ss`, `-copyts -copytb 1`, `-output_ts_offset`, no `-start_at_zero`).
Video remux seeks a short pad (~200ms) past the playlist IDR with `-noaccurate_seek` (not the
GOP midpoint: collapsed interior IDRs still exist in the bitstream and a midpoint land makes
`-segment_times` cut on the wrong frames - jumps / rewind). The HLS keyframe builder keeps any
source keyframe inside `RemuxSeekClearanceMs` (250ms) as a playlist boundary so that pad cannot
hit a hidden IDR. AAC encode subtracts encoder
priming from `-output_ts_offset`.

On serve, rebase video **copy** `tfdt` only for a true ffmpeg window reset (1s or more). Do
**not** flatten the source ~83ms video CTS/composition onto the playlist (that 20ms align
caused a constant A/V offset on remux). Persist that rebase on disk only after ffmpeg has
exited (include the kept after-pad). Writing while the muxer still holds the file mixed
absolute and window-relative `tfdt` (rewind + cuts). Video **encode** (720p and below) uses the 20ms
align and subtracts the first-sample CTS. Hardware-encoder delay (VAAPI / NVENC / AMF,
often hundreds of ms) sits under 1s and otherwise stays as late video that ExoPlayer
drops (lipsync + sporadic rewind). HLS encode forces `-bf 0`, disables scene-cut
(`-sc_threshold 0`, nvenc `-no-scenecut 1`), and applies the ladder
`b:v` / `maxrate` / `bufsize` 5x (720p is 2.8 / 3.5 Mbps, not scale-only). Extra
scene-cut IDRs make `-f segment` cut off the shared keyframe timeline.

Encode cuts use exact keyframe `-ss` (accurate seek) on the **deliver** segment (no
remux pad). `-segment_times` and `force_key_frames source` follow source keyframes
(playlist grid). Hardware encoders also need `-g` capped and IDR forcing
(`-forced_idr` on AMF, `-forced-idr` on NVENC). PGS burn-in `filter_complex` strips
source keyframe flags: use absolute `force_key_frames` (source PTS, because
`-copyts` keeps the encoder clock there) plus `-g 72`. Relative times are already
past after a mid-file `-ss` and never fire, so `-g 72` cuts every 3s. Serve rebase
then stamps playlist starts onto those oversized files and the next segment
overlaps (rollback). `-segment_times` stays relative to the keyframe because
`-start_at_zero` zeros the muxer only. Do not add output `-t` on encode
(`-copyts` + `-f segment` yields zero frames). Remux **seek** still uses a short past-IDR
`-ss` + `-noaccurate_seek` with one-segment pads. Sequential remux continue (previous
playlist index already ready) skips the before-pad but keeps that past-IDR seek: an
accurate remux `-ss` snaps to the previous IDR and writes the same GOP twice. Remux
`-segment_times` also cuts at the
exclusive window end so the last `.m4s` closes on its playlist boundary (otherwise
the next GOP is packed in and ExoPlayer jumps). That closer file is deleted after
ffmpeg exits. Do not extend input `-to` by a seek pad: remux lands on the keyframe,
not past mid-GOP. Do not micro-rebase **audio copy** onto `#EXTINF`.

- ffmpeg window padding must not punch holes in playlist indices. A missing `N.m4s` with
  later segments on disk restarts ffmpeg at `N` only when that process is not already running
- remux continue after a ready `N-1.m4s` must not rewrite `N-1` as a seek pad (that forced
  1-2 segment windows and video micro-freezes). It must still past-IDR seek: accurate remux
  `-ss` replays the previous GOP (rewind). Seek windows still pad
- a video window that starts at segment 0 takes the **container start time** (ffprobe format
  `start_time`) as the `-segment_times` origin (`ResolveVideoCutOrigin`). Playlist segment 0
  starts at 0 and the next ones at raw source keyframe times, while `-copyts -start_at_zero`
  subtracts the container start from every packet. With origin 0 and a start above
  `-segment_time_delta` (62ms against 50ms), ffmpeg missed the first cut: `0.m4s` packed two
  GOPs and every later file held the GOP after its playlist index. Serve rebase then stamped
  playlist starts on them (picture jumps and rollbacks, video one GOP ahead of the audio).
  Mid-file windows keep the landed keyframe as origin
- federated master burn-in follows `SubtitleBurnInStreamIndex` on the manifest query.
  PGS is not a sidecar VTT. A playback URL that omits the index turns burn-in off.
  The video playlist then carries the index so the encode overlays that stream
- federated master audio follows `DefaultAudioTrackIndex` from the manifest query.
  When both the query and the decision omit the index, the paired audio kick
  does not start. Mapping stream 0 (often the video) as audio makes ffmpeg exit
  immediately, and a wiped-cache reset then restarts the empty remux head on every GET
- a Direct Play decision that later opens HLS must not pass the source codec
  (AC3) to the audio encoder. Quality downscale sets Mode to Transcode but
  keeps that copy codec. AC3 copy into the fMP4 segment muxer fails the header
  write, so the video-encode pair becomes AAC stereo. AAC asked without a
  channel count on a copy decision is stereo, because WebView2 rejects a 5.1
  AAC append
- a stopped remux head that still has `head-*` staging is not a wiped cache
- local remux copy keeps cooperative heads to EOF. Piece-cache remux (federated
  `EnsureInputCoverage`) stays on a buffer window: Target is pinned to that head
  and must not inherit an EOF advertise, or ffmpeg reads sparse holes (video
  segments twice as long as audio, audio gaps, rollback). Seek never purges ready
  shared remux `.m4s`. Missing far targets spawn another head. Near targets wait
  on an existing tip (~60s). Ready remux segments stay immutable across clients
- encode seek that keeps the cache must delete `.m4s` from the new anchor forward.
  Leaving those files next to a re-anchored window overlaps PTS (rollback) even
  when each file's first sample matches audio. Segments before the anchor stay
  for seek-back
- a remux head started because `init.m4s` is missing must keep running until shared
  init is promoted. Stopping just because `From` and `From+1` are already cached
  (resume mid-movie, cache kept) spawned heads 77+ that died before ffmpeg wrote
  init, then the client 90s-timed-out `init.m4s` (HTTP 503, Video.js error 4)
- promoting remux init must look at the landing `.m4s` file itself, not
  `IsSegmentReadyOnDisk(0)`. Segment 0 readiness also requires init, so a From=0
  head that promoted and deleted staging `0.m4s` never copied init into the shared
  cache
- deleting the transcode cache under a live job must reset that job. An empty output
  plus a stale EOF `TargetSegmentIndex` used to start `init.m4s` near the end (70s wait,
  then Video.js error 4 / 1080p fallback). Recover stops zombie ffmpeg, forgets landings,
  and starts init at 0. But remux copy advertises Target = EOF and writes to `head-*`
  staging before promoting, and an encode resume window has no shared `.m4s` until the
  first one lands: both are cold starts, not wipes (`TranscodeWipedOutputPolicy`,
  `HasObservedReadyOutput`). Treating them as wipes killed the live head on the next
  request and the browser waited forever on `init.m4s`
- resume passes `StartSeconds` on session create; prefetch `EnsureSegment`s the landing
  index first, then `init.m4s`. Starting the AAC encode at 0 while Video.js asked for
  segment ~1055 stalled the audio playlist for tens of seconds. The prefetch is never
  awaited by the session create (it may stop/restart an AAC window or wait for a slot);
  the keyframe rows are read on the request DbContext before the task starts
- a job never counts itself in `WaitForTranscodeSlotAsync`: a remux job spawning a second
  head while its first head runs to EOF waited on itself, and `/api/stream-sessions` hung
- player closed (`Idle`) or media finished (`Ended`) in `UpdatePlaybackProgress` calls
  `ReleaseSessionAsync`: the session is detached from its jobs and ffmpeg is stopped on
  jobs left without any session (cache kept). Synced playback / co-watching viewers each have
  their own stream session on the shared job, so the last one leaving stops it. Without
  this, a relaunch paid the stop of the still-running AAC window (~10s) on its first request
- after ffmpeg exits, `FinalizeClosedDeliverSegments` skips indices with no file. The
  finalize retry (50 x 20ms, for a file still flushing) cost ~1s per missing index over the
  whole window of an early-stopped head or AAC window (minutes), so stop / release /
  restart appeared to hang on "ffmpeg did not exit". Stops and slot waits are bounded
  (10s / 15s) with a warning as a safety net
- `MaxConcurrentTranscodes` 0 means unlimited (admin hint); the save command must not clamp
  it to 1, which serialized every ffmpeg on the server
- `MinDistanceSecondsToLiveHead` ignores heads whose `From` is after the request: a head
  never writes behind its start, so restart-from-0 while a resume head runs must spawn
- Web `hideVideoJs` hides only its player (never `blankK7VideoSurfaces`, which dispose()s
  every instance); `showVideoJs` undoes it on init / new source / play. Sidecar VTT is not
  awaited from Blazor and is injected only while the player tech is live (dispose bumps
  the token). Chrome stays visible while Buffering so the Play button is reachable when
  Firefox blocked autoplay (GetStreamUri + HLS load drop the click gesture). No implicit
  `Play()` on overlay tap: a play() while VHS is still joining restarts the seek. Natives
  blank surfaces themselves (`blankK7VideoSurfaces` from BlazorPage), not via `hideVideoJs`

- encode keeps `EncoderThrottleBufferSegments` (`requested + BufferSize` windows)
- encode seek no longer purges ready `.m4s`. A real seek (more than 3 minutes past the
  ready tip) re-anchors the window (`TranscodeJob.WindowStartIndex`) and keeps existing
  segments, so a seek back into an already-encoded range serves instantly instead of
  re-encoding. A closer forward request, including a quality switch, extends the same
  window. Re-anchoring that lookahead made the playhead segment 404 and the player jump
  ahead. `GetCurrentSegmentIndex`
  reports the contiguous ready run from `WindowStartIndex` (not the lowest index on disk), so
  far-away kept segments cannot fool the scan. Remux jobs leave `WindowStartIndex` at -1 and
  keep the disk scan
- when `HlsSegments` rows exist they drive copy and transcode (shared audio group / ABR).
  Without them, playback starts immediately on a 6s equal-length transcode grid
- new keyframe HLS rows collapse bursts from `RemuxSeekClearanceMs` (250ms) up to 1s
  (ExoPlayer). Keyframes closer than 250ms stay as boundaries so remux seek cannot land
  on a hidden IDR. Open-GOP CRAs that are followed (in decode order) by packets with
  lower PTS are also excluded: ffmpeg `-f segment` drops those trailing B-frames and
  leaves multi-frame holes in remux playlists. Existing rows stay until HLS is recomputed

- HLS media `init.m4s` waits up to 90s and `N.m4s` up to 180s before 503. That is not an
  early 503. Sidecar WebVTT extract must not block `.vtt` HTTP. A cache miss returns 503
  immediately and ffmpeg fills the cache in the background. Do not return empty WEBVTT 200:
  ExoPlayer caches that and never shows cues. Waiting on extract (~10s) stalled A/V prefetch.
  A request that includes `position` (seconds) gets a partial WebVTT (`NOTE k7-partial`) of
  the cues already extracted around that time, while the full track is still being read.
  Clients show that partial track at once and poll until the complete file replaces it.
  Libraries with subtitle pre-extraction skip this wait: the VTT is written to
  `Metadatas/indexed-files/{id}/subtitles/` at scan time and is not deleted with the transcoding cache.
- A subtitle track is either a stream of the video (`SubtitleTrackSource.Embedded`) or a file
  of its own (`SubtitleFileTrack.ExternalPath`, today `Sidecar`: a `.srt` / `.vtt` / `.ass` /
  `.ssa` next to the video, see `SidecarSubtitleFiles`). Both kinds share the track list and
  the `{index}` of the subtitle routes, so clients need nothing specific. The index of an
  external track is not a stream index: it starts at `SubtitleFileTrack.ExternalIndexBase`
  (1000) and derives from the file name suffix (`.fr.forced.srt`), so adding another subtitle
  file does not renumber it (the VTT cache and the remembered track are keyed by index).
  Never give such an index to ffmpeg with the video as input: `HlsSubtitleVttExtractor.ReadExternalAsync`
  converts stream 0 of the subtitle file instead, in the request (a small text file, no 503
  polling), into the transcoding cache with a `.vtt.source` stamp (path, size, write time)
  that triggers a new conversion when the file changes. A file that is not valid UTF-8 is
  first copied as UTF-8 from Windows-1252, since ffmpeg rejects it otherwise. External tracks
  are text only, so burn-in, PGS and pre-extraction ignore them. The probe
  (`CreateFileMetadatas`) adds the sidecar tracks of a new or modified video. For the other
  videos the scan carries the subtitle file names it listed (`ScannedFileEntry.SidecarSubtitlePaths`)
  and `SidecarSubtitleTrackSync` replaces the stored tracks when they differ.
- Web Video.js remembers the selected subtitle slug and re-applies it on `seeked` (and after
  plain `seek()`). VHS often disables EXT-X-MEDIA text tracks after a seek discontinuity
  even when A/V remux continues on the same master.
- Video.js / VHS has **no native retry** for HLS `EXT-X-MEDIA` subtitle errors: the playlist
  loader `error` handler disables the track immediately ("Disabling subtitle track"). Web
  and Windows Video.js therefore load text subs via the full sidecar
  `GET /api/indexed-files/{id}/subtitles/{index}.vtt` (`loadSidecarSubtitleTrack`), parse cues,
  and inject them on a remote text track **without** `src` (`manualCleanup` so quality/encode
  `src` swaps do not auto-drop the track). Pending sidecar is re-applied on `loadedmetadata`.
  A remote file id is not a local path. That request is proxied to the origin
  federation session `subtitles/{index}.vtt`, which extracts from the real file.
  A `blob:` `src` fails when the media element uses credentials (`ProgressEvent` status 0).
  Segmented HLS subtitle playlists are not used. Android Exo uses HLS VTT segments but
  never selects a text rendition until the sidecar VTT is ready: playback starts with text
  disabled (`TryDisableAndroidTextTrack` right after `Prepare`, so a forced/AUTOSELECT
  rendition cannot auto-load and 503-stall A/V), then `WarmAndroidHlsSubtitleThenSelectAsync`
  polls `GET /subtitles/{index}.vtt` and applies the Exo text override once the server
  returns 200. 503 means the extraction is still running (ffmpeg reads the whole file, minutes
  on a large remux), so the poll follows `SubtitleVttRetryPolicy` (1 s between the first polls,
  then 3 s, bounded at 10 minutes of elapsed time, transient network errors retried) and logs
  `WarmHlsSubtitle gave up` when it stops. The previous fixed 40 attempts gave up silently and
  left the selected track off until the user toggled it (reported on a Shield after
  "next episode"). Audio and video are never gated on ffmpeg subtitle extraction, and the
  selected rendition never hits a 503 (which previously surfaced as an ExoPlayer
  "media could not be loaded" error and its placeholder art on the panel).

Android video clock comes from ExoPlayer (`ExoPlaybackBridge` / `GetExoPlaybackPositionSeconds`
into `IPlayerService`), not toolkit `MediaElement.Position`. A skip or seekbar tap on a stale
toolkit position used to jump minutes backward. Stale `.m4s` from an older rebase can be
deleted from the transcode cache. Sidecar SRT uses `GET /api/indexed-files/{id}/subtitles/{index}.vtt`
(503 polled on the same `SubtitleVttRetryPolicy` schedule by the XAML sidecar loader, which
used to give up after 8 polls). Web Video.js wraps VHS xhr the same way
(`ensureVtt503RetryXhr` in `videoplayer.js`): exponential backoff on `.vtt` 503 (`K7_VTT_503_MAX_ATTEMPTS`, about ten minutes like the
native policy) so VHS
does not disable the subtitle track on the first cold-cache miss. Retries install at the
native `XMLHttpRequest` layer (so VHS cannot bypass module wrappers) and also wrap
`videojs.xhr` while keeping `Vhs.xhr.original = true`. Windows Direct uses the
XAML sidecar loader. Windows HLS uses Video.js remote text tracks via the stream-fetch bridge.
