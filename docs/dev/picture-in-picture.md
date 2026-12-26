# Picture in picture

How each platform keeps a video on screen when the user leaves it. The players are in [Video playback](video-playback.md).

The native chrome shows a picture-in-picture button while a video session is open on Android, iOS, and Mac Catalyst. Android TV hides it. Windows and Linux have no button: a compact app window is not system picture-in-picture, and GTK4 cannot pin a window above others. The web player keeps the browser's own picture-in-picture control.

| Host | Behavior |
|---|---|
| Android phone and tablet | System picture-in-picture (`supportsPictureInPicture`, API 26+). Home while video is playing enters it on Android 12+ via `SetAutoEnterEnabled`. Older releases use `OnUserLeaveHint`. The small window keeps ExoPlayer, including its subtitle view, and offers play/pause. Chrome hides until the window expands. Closing the player brings the activity back. |
| iOS and Mac Catalyst | `AVPictureInPictureController` on the MediaElement `AVPlayerViewController`. Leaving the app can start it automatically. Text cues drawn by the XAML sidecar stay in the app window, so they do not follow the system picture. |

[`WindowsVideoPlayback`](../../src/Clients/Shared/Helpers/WindowsVideoPlayback.cs) routes by URL: `ShouldUseLibVlc` for muxed `/direct-stream` and `file://`. `ShouldUseWebVideoPlayer` for HLS (`manifest.m3u8`). Windows **audio** still uses WebView2 (`WindowsAudioPlayback.UsesWebAudioPlayer`).

Android video (muxed `/direct-stream`, HLS remux/encode, and offline `file://` downloads) uses
**ExoPlayer / Media3** on a CommunityToolkit `PlayerView` surface. The toolkit `MediaManager` is
not an Exo `IPlayerListener` on Android TV (a TV Exo host must not tick the MAUI UI thread). HTTP streams
are `SetMediaSource` on the tuned player. `MediaElement.Source` is skipped so the toolkit cannot
open a second pipeline. Error recovery, the seek bar buffer, and logs read ExoPlayer
`CurrentPosition` / `BufferedPosition` / `PlayerError` because `MediaElement.Position` stays at 0
without a MediaManager listener. Auth is `Authorization` on a shared `DefaultHttpDataSource` factory with
long connect/read timeouts for slow HLS init. Direct Play MKV resume uses HTTP Range seeks natively.
Android uses `AndroidViewType=SurfaceView` and `setKeepContentOnPlayerReset`. PlayerView
artwork and the idle play-in-circle bitmap (`exo_edit_mode_logo`) stay off: close/stop
keeps a black shutter instead of scaling that placeholder to the panel. When video **hides**
(close or switch to audio) the MediaElement is parked / `GONE` **before** `Stop`. Do not
set `MediaElement.Source = null` on Android: that posts a late `PlaybackException` and
PlayerView paints "media could not be loaded" plus the edit-mode logo. Keep-content is
dropped so the last frame cannot linger over the Blazor shell. The next open must restore
PlayerView and VideoSurfaceView to `VISIBLE` and reattach `PlayerView.Player` **before**
`SetMediaSource` / `Prepare`. `PlayerView.setPlayer` is a no-op when the instance is already
set, so a surface destroyed on close is never given back unless the player is nulled then
set again. Do that only before Prepare. Doing it after Prepare (or calling
`clearVideoSurface` on stop) leaves audio with no video output and the startup veil waits
forever. Delayed placeholder `GONE` posts after close are ignored once video is visible
again, so a quick HLS reopen cannot hide the new surface. `exo_error_message`, `exo_artwork`, and `exo_image` are forced `GONE` and their
drawables cleared. `setUseArtwork(false)` is never called: Media3 maps it to artwork
mode FIT, which is what stretches the idle placeholder. Artwork mode stays OFF.
Flatten hides every non-surface child, including the controller. A late idle event
repeats that hide. The surface stays in the tree and is only set `GONE` with the
`PlayerView`. HDMI tunneling stays **off** on every device, including Amlogic TV boxes
(Nokia Streaming Box 8000). Tunneling plus EAC3 Direct Play can throw ExoPlayer
`ERROR_CODE_FAILED_RUNTIME_CHECK` (1004) at t=0 depending on HDMI sink and firmware, so two
identical boxes can disagree. NVIDIA Shield already needed tunneling off (Media3 hitch on Tegra).
Android TV ExoPlayer uses decoder fallback, FFmpeg extension
renderers ON, default MediaCodec order (no vendor-first reorder), audio offload ON.
That player uses Media3
`DefaultLoadControl` **Default** unless the user picks Large / Extra large (Media3 stock
LoadControl). Extra-large is 100s min / 120s max. Phone/tablet stay on Exo defaults unless the
user picks a size. The choice is device-local (`VideoExoBuffer`: auto / default /
large / extralarge) under Settings -> Video playback. HDMI auto frame rate is a
device-local setting (`VideoHdmiAfr`: disabled / device / tv). **Disabled** is the
default on every device, including Shield and Amlogic, and leaves the TV at its
current Hz (often 59.94). **Scale on device** keeps the current panel size and
switches rate only. **Scale on TV** picks the 1x/2x/2.5x HDMI size closest to the
file (1080p film goes to `1080p @ 23.98` instead of 4K). An empty preference stays
disabled. A value already stored on the device is kept. When AFR is on, `preferredDisplayModeId` matches content fps from
the file (ffprobe `avg_frame_rate` on the stream session) before ExoPlayer starts, then waits until the HDMI
mode is current. After the
switch, Amlogic HAL AFR is set to policy=0 so the
vendor HAL cannot retime HDMI. Policy 2 and the previous HDMI mode are restored after
`Stop` (wait until the saved mode is current). A later play with AFR off also restores a
leftover 24 Hz switch. Closing does not `Release` the tuned Exo instance - it `Stop`s and
`ClearMediaItems` so the next title does not keep a decoder clocked to the old rate. Do not pin
policy=0 when app AFR is disabled (AFR-off leaves the HAL default). Files scanned before `FrameRate` was stored get a one-shot
ffprobe on the first `CreateStreamSession` (value is persisted on the video tracks). A full
library rescan is not required. 23.976 prefers 24 / 47.95, then 59.94. Direct Play MKV
often has no Exo fps, so the server value is required. The HUD lists supported HDMI modes
(current marked `*`) and cadence (1x / 2x / 2.5x / 3:2 pulldown). ExoPlayer
`Surface.setFrameRate` is **off** when HDMI AFR is disabled. The panel stays at 59.94.
Exo poking the surface fights Amlogic HAL AFR. When AFR is on, Media3 OnlyIfSeamless stays. Audio offload is **on** for Android TV. HDMI tunneling stays off. Offload bypasses the
Sonic time-stretch processor, so playback speed != 1x would be a no-op on Direct Play
(offloaded original track). `TrySetAndroidVideoSpeed` therefore disables offload while
speeding (via `AndroidExoHlsTuning.SetAudioOffloadForSpeed`, re-decoding to a PCM + Sonic
path) and restores the policy default at 1x. HLS already decodes to PCM, so speed always
worked there. On Android TV, chrome-hidden native
overlay is taken out of composition (`View.GONE` plus off-screen translation) so a
full-screen transparent MAUI Grid cannot blend over the decode surface every vsync (Amlogic
hitch). Amlogic HEVC then drops ~3 frames every 10s the first time chrome hides during
playback. This is **not** composition, surface size, hardware-plane promotion, tunneling,
AFR, or the 10s progress report timer (all ruled out empirically - a TextureView, which is
never promoted to a hardware plane, drops identically). The trigger is a decode/render
timing de-sync. The cure is a **one-time native layout pass of an extra view in the video's
parent tree**. Opening the playback settings panel does exactly that (its native
`ContentViewGroup` goes `0x0` -> `560x872` and permanently stops the drops, even after it
closes). The fix replicates that automatically: the first time chrome hides,
[`NativePlaybackSettingsPanel.PrewarmNativeLayout`](../../src/Clients/MAUI/Controls/Video/NativePlaybackSettingsPanel.cs)
lays the panel out once off-screen at `Opacity=0` (no flash, no interactive open, no chrome
change), then hides it - once per session, on all Android TV as a safety net (harmless where
no drops occur - the bug is Amlogic-specific)
([`MaybeRunTvDecodeResync`](../../src/Clients/MAUI/Controls/Video/NativeVideoPlayerOverlay.cs)).
All devices keep `SurfaceView` (optimal AV sync / power). The prewarm alone clears the drops,
so no TextureView fallback is needed. Keep `PlayerView` non-focusable (software DPAD rings). Text cues use a
software `SubtitleView` layer so they do not GPU-blend over the HDMI overlay. Admins can turn on **Playback stats**
in the native overlay playback menu: a corner HUD (sibling of chrome, so TV can still
undraw the overlay - stats on must not keep the full-screen Grid in composition) mirrors the admin dashboard stream decision (Direct / Transmux /
Transcode, source -> stream codecs, burn-in vs sidecar, encoder, reason) plus live
device stats (HDMI Hz vs content fps, dropped frames, buffer, `host exo`, `buf default`,
AFR / DV / tunneling). The toggle is
`Capability.CanAccessAdmin` only and is stored on the device
(`VideoPlaybackNerdStats`). Android TV Dolby Vision Profile 8 defaults to **HEVC / HDR10**
(`VideoDvDecode`: empty = hevc on TV, native on phones). Native keeps `video/dolby-vision`
(TV DV banner). HEVC answers MediaCodec with `video/hevc` so the HAL plays the HDR10
base layer. Restart playback after changing it. If playback dies at start (ExoPlayer 1004 /
decoder init), native chrome stays usable and walks **Direct Play -> remux HLS (Original)**.
Cold remux `init.m4s` 503 looks like Video.js error 4 ("format not supported"). Stay on
remux for 25s instead of jumping to 1080p encode. Do not reload the HLS source (that
flips play/pause). Encode ladder only after that remux window. Logged as
`NativePlayer.QualityFallback`. If the ladder is exhausted
the player closes (`NativePlayer.PlaybackAborted`) and K7Snackbar shows MediaPlaybackUnplayable
after the Blazor WebView is restored. Closing the player force-hides chrome and resets overlay composition so the
Blazor UI is not left covered. Overlay chrome does not refresh the seek bar
while hidden. The BlazorWebView is hidden (opacity 0) during native play but stays running so
SignalR can push live video-player settings.

Windows Direct Play still uses LibVLC. Chromecast still uses
`ephemeral_token` on the URL because the receiver is a remote device.

`/direct-stream` is a Range-capable file response. Before writing the body, Kestrel buffering and the min response data rate are disabled (`X-Accel-Buffering: no` for nginx). Otherwise a player can pause reading once its buffer is full, Kestrel aborts the socket, and the picture freezes.

Offline / local files (`file://` or a filesystem path from the download store) open via MediaElement
`FromUri(file://...)` on Android (Exo DefaultDataSource) and `FromFile` on iOS.
`StreamUriService` builds a `file://` URI for offline sessions (`new Uri(androidPath)` throws
`UriFormatException` because the path has no scheme).

Seek buffering shows the overlay spinner only (last frame stays, no black veil). Android
lifts it on the next decoded frame. Windows Video.js lifts it when playback resumes.

`NativeVideoPlayerOverlay` (`src/Clients/MAUI/Controls/Video/`) targets 1:1 parity with the Blazor
`VideoPlayerControlsOverlay`: transport, seek bar with chapter ticks/sprite thumbnail preview and
hovered chapter title, playback settings (audio/subtitles/quality/speed/aspect, plus an
admin-only Playback stats toggle that shows a live HUD), with TV D-pad
focus navigation. Audio and subtitle labels are the normalized language plus the original
track name in parentheses when it is not just the ISO code), cast + remote device picker, synced playback (members, chat, reactions, floating
reaction overlay), skip segment (cooldown + auto-dismiss. After settings and segments load, native
chrome re-evaluates immediately so AutoSkip and the skip button do not wait on the next time tick.
`SeekBarKeyPolicy` (Clients.Shared) holds what the arrows, Select and the key hint do on the seek
bar. `navigation.js` mirrors it for the web player (`data-arrows-seek`, `K7.SeekBar._shownBySkip`): change
both. A bar alone on its line (`VideoControlsLayout.Stacked`) takes Left / Right directly and Select
toggles play / pause. Inline, the buttons are neighbours, so Select enters the bar first. Opening the
controls focuses the bar. A short skip with the controls hidden shows the bar, and Left / Right go on
skipping until the focus moves. Touch double-tap never goes through this path.
The seek preview sits on the bar and only goes up where it would cover the key hint, the poster, the
buttons or the time. On a single line the buttons are beside the bar, so it keeps one height (`K7.SeekBar.placePreview`, `GetSeekPreviewBottom` in the native overlay). The native
player loads the skin poster and logo in `NativeVideoPlayerOverlay.Artwork.cs`.
TV D-pad Up from the transport bar focuses skip when it is offered. Down returns to Settings. Skip
stays in the Left/Right focus ring after Settings. When chrome is hidden, TV Up/Down reveal chrome
onto skip when it is offered. Enter still skips while the offer is on screen), next-episode countdown/autoplay, and
touch gestures (brightness/volume swipe, double-tap skip with ripple; the web player has no brightness). On phone/tablet the
pan catchers are inset toward the vertical center (and slightly from the sides) so status shade,
edge, and nav system gestures are not stolen. Dedicated
TV remote Rewind / Fast-forward keys are intercepted in `MainActivity.DispatchKeyEvent` (they are
not D-pad events) and skip by the configured SkipBack / SkipForward durations even when chrome is
visible. Hold scrubs. When playback reaches the end, a series episode with a successor shows
the next-episode offer. `VideoPlayerSettingsDto.NextEpisodeBehavior` picks the outcome:
`PlayAfterCountdown` (default), `WaitForChoice` (offer without countdown) or `ClosePlayer` (no
offer). In countdown mode `InactivityPromptAfterEpisodes` (0 = off) swaps the countdown for a
"still watching?" prompt: `InactivityPromptTracker` (shared by `NextEpisodeOverlay` and the
native overlay) counts the episodes started by the countdown and resets on any player input or
on an episode the user started themself. An unanswered prompt closes the player after 2 minutes
(`StillWatchingTimeoutSeconds` in both overlays). Both overlays report
`IPlayerService.ScreenSleepAllowed` while the offer waits for the viewer (no countdown, a
countdown stopped by a key press or a move, or the "still watching?" prompt): `BlazorPage` then
drops `DeviceDisplay.KeepScreenOn` so the device can sleep. Only a running countdown keeps the
screen awake. `NextEpisodeOfferTiming.DuringCredits` (default `EndOfEpisode`) adds a card over the
detected outro while the video plays: `NextEpisodeCreditsOffer` (shared by `SkipSegmentOverlay` and
`NativeVideoPlayerOverlay.CreditsOffer.cs`) looks the next episode up 60 s before the outro, counts
down on the playhead updates (so not while paused, nor while the controls show), and replaces the
outro behavior given to `SkipSegmentPresenter.Tick`: none while the card may show, then the skip
button even for `AutoSkip`. Playing from the card moves the playhead to the end first
(`NextEpisodeLauncher.LeaveDuringCredits`), so the episode counts as watched. A movie
or last episode closes the player. Closing native chrome on Android/iOS restores the hero:
Play when present (movie, serie, episode pages), otherwise the season episode card that
had focus, and Embla carousels keep the snap from before the WebView was hidden (otherwise
0-width reInit jumps the episode/season row to the last card). Icons use
a bundled Phosphor TTF (`Resources/Fonts/Phosphor.ttf`, registered as font family `"Phosphor"`).
codepoints are kept in `NativePlayerGlyphs` and must stay in sync with `Phosphor.cs`'s CSS class
names. Labels not covered by `IStringLocalizer<SharedResource>` use hard-coded FR/EN fallbacks in
`NativeStrings` (ASCII only). Windows uses the same XAML overlay as Android/iOS.

Player quality options: **Original (Np)** is remux / bitstream copy when the client cannot
Direct Play the file. The ladder also offers the same height as a bitrate-capped encode
(e.g. `1080p` next to `Original (1080p)`), then lower rungs (`720p`, `480p`, ...).
**Auto** is the first entry. Clients that can switch rungs add `Ladder=all` on the master.
A current server then lists every rung (remux when copy is possible, plus encodes at or below
the source and any display cap) with one shared audio group and one shared subtitle group.
Segments stay on the same keyframe timeline, so the player changes rung without reloading.
The web player is Video.js 10 with hls.js. A manual rung sets `nextLevel` on that master. Auto leaves `nextLevel` at -1. Playback starts from the video settings quality for the link (Wi-Fi and Internet, or cellular on a phone). A phone that keeps mobile data on while Wi-Fi or Ethernet is connected uses the Wi-Fi value. Both default to Original. A browser cannot tell cellular apart. Without the transcode right, Auto and a fixed rung stay on the copy. The master lists `original` next to the encodes. hls.js orders same-height rungs by `AVERAGE-BANDWIDTH` and tries the last one first, so the remux average stays above the same-height encode. It then picks one rung from the estimate and can climb back to the remux when the link allows it. Audio and subtitle changes use the renditions already in the master. A cold encode can still wait for the next segment. The picture stays on the buffer already playing.
Android ExoPlayer keeps the ladder in one adaptive selection and changes the selected index for the next segment, then drops prefetched segments of the previous rung past the one on screen. A rung in another track group (different codec) is a track override. Auto leaves the choice to that adaptive selection.
`Quality` is still a real rung name. Auto is never sent as that value, so an older server
ignores `Ladder` and keeps returning one variant. Playback starts either way.
Manual quality locks one rung inside the master. Auto uses buffer health and client throughput.
Segment responses may include `X-K7-Segment-Wait-Ms`, `X-K7-Transcode-Active` and
`X-K7-Congestion`. A long encode wait or several running transcodes holds the rung, or steps
down once if the buffer is almost empty. Only a weak client link keeps walking down.
Web does not transcode just because the source is taller than the screen. The browser
decodes and scales. Devices report both logical screen size (`DisplayScreenHeight`,
CSS pixels or DIP) and physical pixels (`DisplayResolutionHeight`, CSS * DPR or DIP *
density). When an encode is already required (unsupported codec, burn-in, missing HLS
segments), GetStreamUri caps output to the largest ladder rung that fits
`DisplayResolutionHeight` so a 4K file on a 1080p client is not re-encoded at 4K.

Music does not use the Video.js player. A track the browser cannot decode (WMA for example) is transcoded to HLS, and `audioplayer.js` attaches the adapter of the Video.js `hlsjs-video` element (hls.js inside) to its own `<audio>` element. Windows and Linux MAUI hand it a `blob:` URL instead, so the adapter stays out of the way there.

When a track fails (element error, fatal hls.js error, source that cannot be resolved), `audioplayer.js` calls `OnPlaybackFailed` with the reason. `AudioPlayerService.OnPlaybackFailedAsync` loads the track once more at the same position, then skips to the next one, and stops after three failed tracks in a row. Each step is written to the client diagnostic log, and a track that is given up is also sent to the server (`/api/diagnostics/client-errors`). A failure while paused starts nothing: the next Play loads the track again. Native players (Android, iOS) keep their own recovery.

Direct Play (muxed file, no ffmpeg) is used on native Android/iOS/Mac/Windows when the device
reports the source container plus both codecs. Android also sends extra `vprofile:` tokens
(HEVC/AV1 Main vs Main 10, converted MediaCodec level, decoder max width x height) on
`SupportedMediaFormatIds`. When those tokens are present, GetStreamUri refuses Direct Play
(and HLS copy) for Main 10 / Dolby Vision / over-level / over-size even if a `video-*-hevc`
catalog id exists. Clients that send no tokens (Web, iOS, Windows) keep MIME-only matching.
10-bit H.264 (High 10, common on anime releases) follows the same gate: a profile-aware
client gets Direct Play or HLS copy only with `vprofile:h264:high10` (Android: MediaCodec
`AVCProfileHigh10`, Web: MSE `avc1.6E0028`). Phone hardware decoders advertise `video/avc`
and then fail with `ERROR_CODE_DECODING_FAILED` / `NO_EXCEEDS_CAPABILITIES`, so without the
token the video is encoded to 8-bit H.264. When a native decoder still fails on an Original
HLS remux, the client steps to the encode ladder at once (the stay-on-remux wait is for
Video.js cold `init.m4s` only).
Android TV plays `matroska` + HEVC + EAC3 via ExoPlayer track selection. Settings -> Video
playback on a native device can turn **audio passthrough** off. That stays on the device
(`VideoAudioPassthrough`) and is sent on the stream session (`AudioPassthrough=false`).
GetStreamUri then treats AC3/EAC3/DTS/TrueHD as not Direct Playable for that play
(remux/transcode to AAC) without rewriting the device capability list.
Android also adds `ac3`, `eac3`, `truehd` and `dts` when the platform reports HDMI
bitstream for AC3, EAC3, TrueHD or DTS-HD (48 kHz, stereo, 5.1, or 7.1). API 33+ uses
`AudioManager.getDirectPlaybackSupport` and keeps the codec only when the bitstream
bit is set. API 29-32 uses `AudioTrack.isDirectPlaybackSupported`.
MediaCodec often omits those encodings, so a Shield used to transcode them.
The probe only adds those four names. It does not drop a codec MediaCodec already listed.

HLS AAC encode channel count: the Web client stores `achannels:N`
(`AudioContext.destination.maxChannelCount`) next to its format ids
(`AudioOutputChannelTokens`). `GetStreamUri` resolves `HlsAudioChannelPolicy` = min(source,
device output, encoder) restricted to 1/2/6/8, puts it on `StreamDecisionDto.StreamAudioChannels`
and passes `MaxAudioChannels` to the master. The master advertises `CHANNELS` as the delivered
count and adds `TranscodingAudioChannels=N` to the audio URIs, which the audio job (`-ac N`,
distinct `audio-aacNch-aX` cache dir) honours. A stereo browser gets 2ch AAC from an AC3 5.1
source; a 5.1 output keeps 6. No token (natives, old clients) keeps the source layout.
A stereo downmix of a surround source adds an explicit `pan=stereo|...` matrix
(`FfmpegStereoDownmix`, keyed by the ffprobe channel layout: voices forward, LFE kept)
next to `-ac 2`. libswresample's default mix buries dialogue and drops LFE. Unknown layouts
or a failed probe keep plain `-ac 2`. Windows MAUI uses LibVLC
for the same formats. Android text cues use
ExoPlayer `SubtitleView` (`CaptionStyleCompat`). Windows Direct text cues use a sibling XAML
WebVTT layer on `RootGrid`. A non-Original quality step still promotes the session to HLS. The client builds that master URL itself, without `GetStreamUri` and so without `AudioTrackTranscodings`: the master then asks AAC for AC3/EAC3 on its own unless `VideoCodecsOnly` is set (Video.js), since copying them into `-f segment` fMP4 fails on the init header.
iOS/Mac do not advertise `matroska` (AVPlayer). Do not promote Direct Play to HLS burn-in just
to show PGS.

Web Video.js: when remuxed fMP4 audio from MPEG-TS fails in MSE (`audio append`
from Video.js), the client reloads the same HLS master with `AudioTrackTranscodings={index}:aac`
on the manifest URL (same query param as `GetHlsStreamManifest` already supports). Video stays
remux copy. One retry per play.

Web Video.js never gets video Direct Play. A muxed file would lock the first
audio/sub: Video.js hands native playback to the browser, and Chromium does not expose
in-container `audioTracks` (Safari is the exception for MP4). Maintainers recommend HLS
or DASH instead:

- [video.js#6442](https://github.com/videojs/video.js/issues/6442) (MKV multi-audio works in ExoPlayer, not Video.js)
- [Audio Tracks](https://docs.videojs.com/tutorial-audio-tracks.html) (switch is not handled by Video.js, VHS/HLS only)

The Web client always takes demuxed HLS (remux copy, or encode if the codec is not
HLS-compatible). A 4K HEVC file on a 1080p monitor remuxes when MSE accepts the
codec. Encode (when required) is capped to the display ladder rung. GetStreamUri starts the video and audio ffmpeg jobs as soon as the
session is created so Video.js is not waiting on a cold `init.m4s` after its playlist
waterfall. Web advertises video codecs from `MediaSource.isTypeSupported`
on fMP4 strings (`hvc1...`), not `<video>.canPlayType` (progressive `hev1`). HEVC Main
vs Main 10 are separate `vprofile:hevc:main` / `vprofile:hevc:main10` tokens: an 8-bit
`hvc1` probe must not unlock Main 10 remux. Settings -> My device lists those profiles
(and AC3/EAC3 when MSE reports `ac-3` / `ec-3`), not a flat `hevc` flag. When Main 10
MSE passes, HLS copies HEVC.
Otherwise GetStreamUri encodes to H.264. Demuxed `CODECS` is video-only (`hvc1` without
`mp4a`) so VHS does not call `isTypeSupported` on a combined type. HEVC `CODECS` uses
general_level_idc (`L120` for 4.0, not `L4`). AC3/EAC3 use the same MSE probe
(`ac-3` / `ec-3`). If the browser reports them, HLS remuxes audio, else AAC.
Native HLS (Android Exo) still encodes AC3/EAC3: copy often never finishes
`init.m4s`. DTS/TrueHD still encode to AAC. The AAC encode keeps the source channel
layout (no server-side `-ac` downmix): the master advertises the source `CHANNELS`, so
announcing N while delivering a forced stereo stream is what muted some 5.1 layouts.
ExoPlayer (or any client) downmixes N channels to the device output. Video.js
`MEDIA_ERR_DECODE` / `MEDIA_ERR_SRC_NOT_SUPPORTED` on Original quality steps the
encode ladder. Audio-only Direct Play is unchanged. Windows MAUI reports
LibVLC Direct Play formats (`LibVlcWindowsCapabilities`) instead of MSE.

Direct Play audio formats must exist for the file container (`audio-matroska-aac` and the
other container/codec pairs next to each `video-*` format). Missing those forced HLS remux
even when the decoder could play the file. ffprobe names (`mpeg2video`, `pcm_s16le`,
`h265`, `dca`, `av01`, `av02`) are matched to those catalog ids. AV1 is listed for
MKV/MP4/WebM/MOV/M4V/MPEG-TS. AV2 is listed for MKV/MP4/WebM. Direct Play still
needs the device to report an `av2` decoder (rare).

Playback ladder: Direct Play when the device can open the file. Otherwise remux copy
runs one ffmpeg from the play/seek point to EOF. Encode keeps the configured
`EncoderThrottleBufferSegments` window. Direct Play audio/sub changes are reported
on playback-progress so admin/history show the tracks in use. History is one row per
play. Track language on that row (and watch stats) freezes when the session is first
marked completed.
