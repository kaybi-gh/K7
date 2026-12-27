# Video playback (clients)

How first-party clients play video, and why the MAUI hosts differ by platform.

## MAUI layout during play

| Platform | Decode surface | Controls |
|---|---|---|
| Android | Direct Play, HLS remux/encode, offline files: **ExoPlayer** (Media3 via MediaElement) | Text cues: ExoPlayer `SubtitleView` (UX style via `CaptionStyleCompat`). Chrome: native XAML `NativeVideoPlayerOverlay` (ZIndex 5). All Android: `SurfaceView` + Media3 tunneling **off**. Android TV: audio offload **on**, Dolby Vision Profile 8 defaults to HEVC/HDR10 |
| iOS | MediaElement (AVPlayer) | Same native XAML chrome |
| Windows | Direct Play + offline: **LibVLC**. HLS transcode: **Video.js** (WebView2) | Native XAML chrome for both (LibVLC and HLS). HLS keeps WebView2 visible under the overlay for Video.js frames only. Remote-control sessions hide the overlay so Blazor `RemoteControlPanel` receives input |
| Linux (GTK4, experimental) | Direct Play + offline: **LibVLC 4** (vmem frames into a `Gtk.Picture`). HLS transcode: **Video.js** (WebKitGTK) | Native XAML chrome for both, like Windows: the WebKitGTK view paints Video.js under the overlay and loses pointer targeting (`SetCanTarget(false)`). Music: audioplayer.js through a loopback auth proxy |
| Web (WASM) | Video.js | Blazor `VideoPlayerControlsOverlay` |

Browse / library UI stays Blazor Hybrid. On Android/iOS, when `IPlayerService.IsVisible` is true, MAUI hides the BlazorWebView and shows the native decode surface + XAML chrome. Android, iOS, and Mac do not mount a Video.js `<video>` for HLS. That element is only for Windows, Linux, and the browser. Leaving it in the Android WebView paints its play artwork once the native surface closes. **Windows and Linux** hide the WebView for LibVLC Direct Play / local files. HLS transcode keeps the WebView visible under the same native chrome (Video.js video element only, no Blazor HUD). Web WASM keeps Video.js + Blazor controls. Control plane remains [`IPlayerService`](../../src/Clients/Shared/Interfaces/IPlayerService.cs).

## Client-drawn PGS subtitles

The Web player and the Android app draw embedded PGS (Blu-ray bitmap) subtitles themselves
instead of asking the server to burn them into a video transcode. A 4K remux whose only
obstacle is a PGS track (plus, say, a DTS audio encode) stays an HLS **transmux**: video
copied, audio encoded.

Contract:

- A client declares `pgs` in `PlaybackCapabilities.SupportedSubtitlesCodecs`
  (`BitmapSubtitleCodecs.Pgs`). Web always does, MAUI only on Android.
- `GetStreamUri` then leaves `SubtitleBurnInStreamIndex` off the manifest for a PGS track
  (`BitmapSubtitleCodecs.CanRenderOnClient`), so the decision keeps its mode and
  `IsSubtitleBurnIn` stays false. The selected track still shows on the decision.
- The track is served as a lossless, windowed `.sup` sidecar:
  `GET /api/indexed-files/{id}/subtitles/{index}.sup?position=&duration=`
  (`GetSubtitleSup`, `StreamAccess` policy). ffmpeg input-seeks to `position`, copies the
  stream for `duration` (capped at 600 s) with `-copyts -start_at_zero`, and the response
  forwards display sets as they are read, so a seek far into a file never reads it from
  the start and timestamps stay on the media timeline.
- Only embedded PGS qualifies. VobSub and DVB bitmaps are still burned in. So are
  federated files (the origin strips `pgs` from the forwarded capabilities, the sidecar is
  not proxied) and the Windows / Linux / Apple apps.
- Public shares draw PGS too: the visitor device declares `pgs`
  (`EnsureShareVisitorDevice`), and the `.sup` route is a stream route, so
  `ShareStreamScopeRequirement` limits a visitor to the files of its shares. The visitor
  HTTP handler lets `/api/indexed-files/` through.
- Direct Play is unchanged: the track stays in the file and the native player renders it.

Client side (`Clients/Shared/Helpers`):

- `PgsParser` parses the `.sup` stream incrementally: palettes (YCbCr to RGBA, BT.709 for
  HD planes and BT.601 for SD), run-length objects, fragments, cropping, composition
  states. Palettes and objects persist through an epoch. A display set whose object or
  palette was never seen is dropped, never treated as a clear.
- `PgsSubtitleLoader` asks for 120 s windows starting 10 s behind the playhead and extends
  45 s before the end. An extending window keeps the parser (epoch state); a seek outside
  the loaded range starts a new parser, so a screen whose epoch began before the window
  shows from the next epoch start. A 4xx stops the loader; other failures retry three times.
- `PgsTimeline` keeps the screens ordered. A screen stays up until the next display set,
  but never past what has loaded.
- `ClientBitmapSubtitles.ShouldDraw` is the single switch: PGS track, HLS source, no
  `SubtitleBurnInStreamIndex` on the URL. Both player services build that URL, so a mid-play
  track change does not reload the manifest unless a burn-in was active.

Rendering:

- Web: `VideoPlayer.Pgs.cs` pushes each decoded screen to a canvas over the Video.js player
  (`k7Pgs*` in `videoplayer.js`), painted on `requestAnimationFrame` against the player clock.
- Android: `AndroidPgsSubtitleLayer` adds a bitmap view to the Media3 `PlayerView` overlay
  frame and ticks every 100 ms on the ExoPlayer position. The view is `GONE` while the plane
  is empty so it does not blend over the video surface.
- Both scale the PGS plane onto the picture along its uncropped side, so lines authored in
  a letterbox stay under a cinema-scope picture, and keep objects inside the player.

## Subtitle appearance

`VideoPlayerSettingsDto` font / size / color / background opacity / shadow settings are mapped
by `SubtitleStyleHelper` (same values as the settings preview). Font size scales by
`DeviceType` (phone/watch, tablet, desktop, TV). Values are density-independent (CSS px on
Web, MAUI `FontSize`, Android `COMPLEX_UNIT_SP`) so a phone Medium cue is 28sp, not 28
physical pixels. Web and Windows HLS Video.js apply them via
`applySubtitleStyle` (CSS on `.vjs-text-track-cue` / `::cue`) using the same
`SubtitleStyleHelper.ToFontSizePx` values. Video.js is configured with `nativeTextTracks: false`
and `textTrackSettings: false` so cues stay on those sizes instead of Video.js
`1.4em` / `fontPercent` (or native `::cue` height-relative sizing). Android text subs use ExoPlayer
`SubtitleView` + `CaptionStyleCompat` (`AndroidExoSubtitleStyle`, `SetFixedTextSize` in SP).
Windows Direct text subs use the XAML sidecar label (same helper). Image subtitles (PGS),
burned in or drawn by the client, are bitmaps and cannot be restyled.

After save or reset, the server pushes `ReceiveVideoPlayerSettingsUpdated` on the K7 hub
(user identity group). `VideoPlayerUxSettingsSync` applies the payload to `IPlayerService`
and subtitle CSS/ExoPlayer styling on every connected client (other browser tabs, phone, TV)
without restarting playback.

## Native player traces

`NativeVideoDebug.Log` writes to adb logcat (`adb logcat -s K7NativeVideo:E *:S`) and to the
client diagnostic log under the `K7.NativeVideo` category, so a diagnostic report generated on
the device carries the lines. `NativeVideoDebug.Trace` is logcat only: use it for periodic
lines. The 2 s ExoPlayer heartbeat uses `Trace`, except for the first tick of a playback and
the ticks where the dropped frame count moved.

`AndroidExoPlaybackStats` logs the audio output through `ExoAudioSyncTrace`: `AudioTrack
init` / `release` (encoding, tunneling, offload, buffer size), `AudioPosition advancing`,
`AudioUnderrun`, `AudioSinkError`, `AudioCodecError`, `AudioInput`, and every `Discontinuity`
with its reason. The audio output is the ExoPlayer clock, and video and subtitles follow it.
A sound that is out of step with a picture whose subtitles are still on time, and that a
reopen cures, is an audio output position problem and not a stream problem. Read these lines
first: two `AudioTrack init` at the start of one playback, an underrun, or an `internal`
discontinuity is the lead.

Opening a title stops ExoPlayer first (`ReleaseExoCodecs before open`), so each title gets new
decoders. Without that stop, `SetMediaSource` flushes and reuses the decoder of the previous
title, and some TV decoders then drop frames or freeze on the next episode. In the heartbeat, a
`draw` count that stays still while `pos` moves is a stuck video decoder.

## Related

- Client hosts: [developing.md](clients.md#maui-blazor-hybrid)
- Architecture layers: [architecture.md](architecture.md)
