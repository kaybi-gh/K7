# Video on Windows and Linux

The native players of the desktop apps. The rest is in [Video playback](video-playback.md).

## Windows: LibVLC Direct Play, Video.js HLS transcode

K7 HLS playlists are **fMP4** and emit `#EXT-X-MAP` (init segment). WinUI / Media Foundation **does not support** that HLS tag:

- [HTTP Live Streaming (HLS) tag support - Windows apps | Microsoft Learn](https://learn.microsoft.com/en-us/windows/apps/develop/media-playback/hls-tag-support) (`EXT-X-MAP` = Not Supported)

LibVLC demuxed HLS on Windows also failed reliably (adaptive never joined AUDIO, sample rate 0 on DDP). Windows MAUI therefore uses a **split pipeline**:

- **Direct Play** (muxed `/direct-stream`, offline `file://`): **LibVLC 4** + native XAML chrome (`WindowsVlcVideoPlayer`, loopback `VlcAuthProxy`). Real codecs (matroska, HEVC, EAC3) are preserved.
- **HLS** (encoded quality, burn-in, files that cannot Direct Play): **Video.js** in WebView2, same as Web WASM. The server never returns HLS **remux** for **native** Windows (`ClientType.Native` + `OperatingSystem.Windows`). `GetStreamUri` always **transcodes** to h264/aac so MSE/VHS stays reliable (`VideoCodecsOnly=true` on the master). Encoded audio is stereo: WebView2 rejects a 5.1 AAC append (`audio append failed`). Direct Play still carries the source layout. A quality step that promotes Direct to HLS rebuilds the master with `VideoCodecsOnly=true` and `MaxAudioChannels=2` (same stereo cap as `GetStreamUri`). Without that query, the fetch bridge used to force AAC without channel count and MSE failed. Linux MAUI Video.js HLS uses the same stereo cap. A web browser on Windows remuxes like any other web client. The loading spinner drops when the playback clock steps forward. A resume seek jump does not count, and a later `waiting` event does not bring the spinner back while that clock is still moving.
- The native settings panel (Windows and Android TV) sizes to the longest audio or subtitle label, up to the free width above the transport bar. Audio flags use the language inferred from the track title when the container tag is `und`.

LibVLC Direct Play uses D3D11 callbacks bound after `VideoView.Initialized` (LibVLC 4 dropped `--winrt-d3dcontext`). Direct Play seeks reopen with `:start-time` when HTTP `SetTime` is ignored. The loading veil stays until the first frame. Keyboard goes to the overlay via window `PreviewKeyDown`/`PreviewKeyUp`. Fullscreen uses `AppWindowPresenterKind.FullScreen`. The BlazorWebView is hidden only during LibVLC play. For Video.js HLS it stays visible under native XAML chrome (`InputTransparent`) so frames paint while the overlay owns input.

Pipeline swaps are exclusive. Direct to HLS fully disposes LibVLC (`StopWindowsVlc` + recreate
next Direct). HLS to Direct disposes Video.js (`DisposeWebPlayerAsync`). Text subtitles on
Windows HLS use a full sidecar VTT (`/subtitles/{index}.vtt` via the stream-fetch bridge,
parsed into in-memory `VTTCue`s - no `track.src` / blob XHR), not VHS `EXT-X-MEDIA` segments
(unreliable in WebView2). The XAML popup is the only cue painter on Windows. The Video.js overlay stays empty there so the same line is not drawn twice. Linux still paints in Video.js and skips the GTK label.
Volume is shared via `IPlayerService.Volume`. On Windows Direct, LibVLC maps UI 0-1 to software
volume 0-200 so perceived loudness matches Video.js/WebView2 (HTML5 0-1). The WASAPI "K7"
session is left alone (mmdevice owns it). Do not also drive it from `VolumeService` or Direct
becomes quieter than HLS. App exit during Direct Play: `AppWindow.Closing` runs
`PrepareForAppExit` (clear D3D Present callbacks, soft-release WinUI-owned SwapChain wrappers
without Dispose, LibVLC `Stop`/`Dispose` on a background thread) to avoid
`ExecutionEngineException` from Present-after-teardown.

Codec capability reporting for Direct Play is [`LibVlcWindowsCapabilities`](../../src/Clients/Shared/Helpers/LibVlcWindowsCapabilities.cs) (matroska / HEVC / EAC3). HLS transcode targets Web MSE (h264/aac), not LibVLC caps.

## Windows: optional MPC-HC / MPC-BE

Settings -> Video playback -> Advanced (this device) can send Play to **MPC-HC or MPC-BE** instead of LibVLC / Video.js. K7 does not embed madVR, LAV, or kaz. Those stay in MPC.

Flow:

1. `PlayerService.PlayIndexedFileAsync` intercepts when the device preset is on, and synced playback / remote receive / remote control / Chromecast are not active (`IExternalPlayerPolicy.SuppressExternalPlayer`, SyncPlay group, `IsControlling`, casting). Remote play onto this PC always uses the built-in player. Attach while MPC is already active is refused.
2. A stream session is created (progress reports still use it).
3. If Settings has a local folder for that library, the Windows client maps `IndexedFile.Path` against `Library.RootPath` and launches MPC with that filesystem path when the file exists. No extra session fields. No ephemeral token. Otherwise K7 falls back to `/api/indexed-files/{id}/direct-stream?ephemeral_token=...`. Extra args default `/fullscreen /close`, plus `/webport {port}` and `/start {ms}` from the K7 bookmark.
4. K7 does not show the in-app overlay. If `/start` is ignored, the host seeks once via `command.html` after the web UI answers.
5. K7 polls `variables.html` every 5s (localhost, default `127.0.0.1:13579`) and pumps `IPlayerService.ApplyExternalClock` so `PlaybackProgressTracker` keeps continue-watching. An HTTP token is revoked when MPC exits. Local-file play still reports through the same session.
6. `/webport` is applied at MPC process start only. An already-running instance without the web UI will not pick it up. If the web UI stays down, playback still starts. K7 cannot save a new position. Resume **into** MPC still uses the last K7 bookmark.

Launch failure shows a snackbar. There is no silent fallback to HLS / LibVLC for that Play. HTTP Direct Play is the fallback when the library path is not mapped.

`PlaybackOptionsDialog` lists movie releases by resolution, audio languages, codec, size, and
Local vs Federated when several files exist (not the media title). Play without the dialog
sends no track indexes so the server `TrackSelector` applies Settings -> Video playback
preferences. Confirming the dialog sends those indexes and they win over settings. Next
episode keeps the current audio/subtitle languages when those tracks exist on the next file.

## Linux: LibVLC Direct Play, Video.js HLS transcode

Same split as Windows, driven by the shared desktop glue
[`BlazorPage.DesktopVlc.cs`](../../src/Clients/MAUI/BlazorPage.DesktopVlc.cs) over
[`IDesktopVlcVideoPlayer`](../../src/Clients/MAUI/Playback/IDesktopVlcVideoPlayer.cs)
(Windows: `WindowsVlcVideoPlayer` + D3D11, Linux: `LinuxVlcVideoPlayer`).

- **Direct Play** (muxed `/direct-stream`, offline `file://`):
  [`LinuxVlcVideoPlayer`](../../src/Clients/MAUI/Platforms/Linux/LinuxVlcVideoPlayer.cs) uses
  LibVLC 4 **vmem callbacks** (`BGRA`, two buffers, alpha forced opaque): each displayed frame is copied into a
  `GLib.Bytes`, turned into a `Gdk.MemoryTexture` on the GTK main loop and set on the
  `Gtk.Picture` of [`LinuxVlcVideoView`](../../src/Clients/MAUI/Platforms/Linux/LinuxVlcVideoView.cs)
  (handler on the labs `GtkViewHandler`). Aspect modes map to the picture content fit, so VLC
  renders at the decoded size. libvlc itself comes from the `libvlc/linux-x64` bundle next to
  the app when present (release builds, `LinuxLibVlcBundle` locates it or `K7_LIBVLC_DIR`): the
  player dlopens the private libraries (ffmpeg and friends) and `libvlccore.so.9` by full path
  before libvlc so every plugin dependency resolves to the bundled sonames even next to a distro
  VLC 3, exports `VLC_PLUGIN_PATH` and runs with `--no-plugins-cache` (read-only install, no
  `plugins.dat`), without a bundle the resolver falls back to the system `libvlc.so.12`. The
  bundle contents and how it is built are described in
  [releasing.md](releasing.md#linux-libvlc-bundle); the Flatpak specifics (WebKit sandbox,
  libvlc `proxy` helper stub, runtime sonames) are in [releasing.md](releasing.md#linux-flatpak).
  The bundle must carry `wdummy`: `libvlc_video_set_callbacks` sets `window=dummy`, without
  that module the video output never opens and vmem stays black. Direct Play feeds libvlc
  through its media callbacks (`imem` access, `LinuxHttpRangeMediaInput`): the .NET side issues
  the HTTP `Range` requests with the Authorization header, so neither the libvlc HTTP stack nor
  the loopback proxy is involved. Inside Flatpak the modern libvlc HTTP module fails its
  connection to the loopback proxy ("HTTP connection failure", before any packet reaches the
  listener, TCP Fast Open or not) and VLC falls back to the legacy module, which cannot seek:
  every resume and track switch became a linear read from byte 0 ("prefetch cannot seek").
  Small forward seeks drain the current response; others open a new Range request. On
  hypervisor guests (`LinuxHostInfo.IsVirtualMachine`, DMI vendor) the vmem picture is capped
  at 1280 px wide (`K7_VLC_VMEM_MAX_WIDTH`, 0 = no cap): without a GPU the I0AL to BGRA
  conversion and the texture upload run on the CPU and a 1080p pipeline falls behind (decoder
  fifo full, HEVC reference errors, frozen picture).
  `K7_VLC_ACCESS=http` restores the libvlc HTTP module behind `VlcAuthProxy` (the Windows
  path). Seek and audio / PGS track switches reopen with `:start-time` like Windows. Text subtitles are the XAML
  sidecar label (no WinUI popup). Keyboard reaches the native overlay through a capture-phase
  `Gtk.EventControllerKey` on the window, fullscreen is `Gtk.Window.Fullscreen`.
  The CPU copy (decoded size x 4 bytes per frame) is fine for 1080p, a `Gtk.GLArea` /
  `libvlc_video_set_output_callbacks` OpenGL path is the follow-up for 4K.
- **Native chrome over GTK** (`BlazorPage.Linux`, `LinuxWidgetStack`, `LinuxGestureBridge`):
  GTK4 paints siblings in child order and the labs layout panel never reorders them (its
  `MapZIndex` even inverts `InsertAfter(parent, null)`, which inserts first, not last), so the
  page re-applies the MAUI ZIndex order to the RootGrid children when a Direct Play session
  starts (`LinuxWidgetStack.SortByZIndex`: decode surface 1, hidden WebView 2, close button 4,
  overlay 5, sidecar label and stats HUD 6). ZIndex is the only source of truth: the explicit
  send-to-back / bring-to-front pins used before fought the layout driver's sort on every tick
  and left the subtitle label under the overlay panel. The labs `BlazorWebViewHandler`
  is not a `GtkViewHandler`, so `IsVisible` / `Opacity` / `InputTransparent` never reach the
  WebKit widget: the page calls `SetVisible(false)` / `SetCanTarget(false)` on it for the
  session and restores it when the session stops (HLS keeps the WebView). The labs handlers
  also never attach MAUI `GestureRecognizers`, `LinuxGestureBridge` wires `Gtk.GestureClick`,
  `EventControllerMotion` and `GestureDrag` on every overlay view that owns Tap / Pointer /
  Pan recognizers and raises the MAUI events through the internal `Send*` entry points
  (press count 1 = single tap, 2 = double tap). `LinuxVlcVideoPlayer` keeps one vmem buffer
  set per libvlc video output (keyed by the vmem `opaque` handle, freed in the cleanup
  callback): VLC 4 stops asynchronously, so a seek reopen used to free the buffers the previous
  decoder was still writing to. `gtk stack ...` log lines dump the RootGrid children
  (visibility, opacity, hit-testing, allocation) at session start and three seconds later.
  Four more labs gaps are closed on the K7 side: `LinuxRootLayoutDriver` marks the page root
  panel `IsExternallyManaged` and re-runs the MAUI measure / arrange pass from a frame-clock
  tick whenever the panel allocation changes (maximize, fullscreen) or the tree invalidates its
  measure (a panel toggling `IsVisible`), then re-sorts every layout panel by MAUI ZIndex (labs
  arranges the root once with the window default size and keeps insertion order).
  `LinuxLayoutHandler` keeps `InputTransparent` layouts with `CascadeInputTransparent=false`
  targetable (GTK picking skips a non-targetable widget and its whole subtree, so the chrome
  buttons never got clicks) while the gesture bridge forwards clicks on their empty area to the
  tappable sibling underneath (the gesture catchers), `LinuxBoxViewHandler` paints `BoxView`
  gradients / solid backgrounds with Cairo instead of the labs opaque grey placeholder (the
  chrome scrim), `LinuxCrashLog` writes unhandled exceptions with their stack to stderr and
  `~/.local/state/k7/crash.log`. `LinuxScrollViewHandler` reports the content height (labs
  returns 50px, which collapsed the settings and cast panels) and `LinuxOverlayTheme` installs
  a display-wide GTK CSS provider scoped to the `k7-video-overlay` class that flattens the
  themed GTK buttons, labels and scrollbars under the overlay (no borders, shadows or 38px
  minimums, white text, translucent hover). Clicks and pointer moves that land on the empty
  area of a pass-through layout are re-dispatched by picking inside the topmost sibling below
  (settings / cast rows get synthetic Tapped and hover, `Gtk.Button`s are activated). No vmem
  cleanup callback is registered: LibVLCSharp's trampoline declares it `ref IntPtr opaque`
  while libvlc passes `void *opaque` (the MediaPlayer GCHandle), so the marshaller dereferences
  the handle and the process aborts on every video output teardown (seek reopen, track switch,
  close). The vmem opaque is the buffer-set id (LibVLCSharp virtualizes it), stale sets are
  released on the next format callback and on Stop. Window-level and per-view pointer motion
  ignores GTK's synthesized motion events (same coordinates after a widget-tree change), which
  otherwise re-show the chrome right after every hide. The `LibVLC` instance is process-wide
  and so is the `MediaPlayer` (`_sharedLibVlc` / `_sharedPlayer`): VLC 4 recycles the video
  output across inputs but destroys it on player release, which aborts the `vlc-vout` thread
  on the nightly builds, so sessions only Stop and reuse the player (static vmem callbacks
  and events forward to the current session). libvlc runs with `--codec=avcodec`: VLC 4 removed `--spdif` on Linux and tries its
  S/PDIF pass-through decoder first for AC3 / E-AC3 / DTS, which the Pulse output rejects
  only after a ~10s timeout (clock stalled at every open and seek) before falling back to PCM. `LinuxUiScale` scales the chrome
  glyphs and the subtitle font like WinUI / Android would (GTK reports scale 1 under WSLg
  whatever the monitor, `K7_GTK_UI_SCALE` overrides the monitor-based factor). The label
  provider also re-emits colour / font / background in its own CSS block, because the labs
  per-widget block is dropped as a whole when one value is rejected. WebKitGTK's user agent says Safari, so Video.js reports `IS_ANY_SAFARI` and VHS attaches MSE
  the Safari way (two `<source>` children: the MediaSource blob URL, then the manifest as the
  native-HLS fallback) instead of `video.src = blob`; inside the Flatpak runtime that left the
  element on the manifest in `NETWORK_NO_SOURCE` with no error and no request (endless
  spinner), so `videoplayer.js` hands VHS a `videojs.browser` copy without the Safari / iOS
  flags when `window.K7_LINUX_GTK` is set (`applyLinuxGtkVideoJsQuirks`, before the player is
  created). Video.js on the GTK host also gets `nativeAudioTracks: false` /
  `nativeVideoTracks: false` next to its `overrideNative: true` (the combination VHS documents
  for engines that expose native track lists on `<video>`, which WebKitGTK does). Like Windows,
  VHS does not fetch the HLS resources itself: `windowsStreamFetch.js` routes them through the
  .NET `WindowsStreamFetchJsBridge` (`FetchStreamAsync`, server HttpClient with the bearer), so
  the page's resource timing never shows them (`hlsRequests:0` in the probe is normal) and a
  bridge failure looks like "no request ever reaches the server"; the bridge traces its first
  fetches and every failure as `stream fetch ...` lines. HLS on Linux renders the
  Blazor `<video>` element under the native overlay (same split as Windows HLS, not the Web HUD).
  Music: WebKitGTK's GStreamer backend fails on `blob:` audio and treats a progressive upstream
  body with no finite length as live, so `currentTime` seeks are ignored. `windowsStreamFetch.js`
  asks the bridge (`GetLocalStreamUrlAsync`) to download the track and serve those bytes from a
  loopback range server when the page carries `window.K7_LINUX_GTK` (user script injected by
  `BlazorPage.Linux`). Admin charts: the labs
  WebView handler does not strip query strings, so `ApexChartAssets.Prepare` points the charts
  at the unversioned Blazor-ApexCharts module on the GTK host, and the GTK host marker script
  strips the query of `app://` URLs in `URL.prototype.toString` (the path Blazor's `import`
  interop takes). The Linux device registers `achannels:2` so HLS transcodes are stereo
  (WebKitGTK stalls on multichannel AAC), Direct Play keeps the original tracks. F9 in the
  player dumps the GTK stacks and the sidecar label state to the terminal, `vlc clock ...`
  lines trace the raw libvlc clock every 5 seconds. `K7_VLC_DEBUG=1` echoes every libvlc log line
  (all levels) to stderr as `vlc-dbg ...` (the bundle ships no logger module, so libvlc's own
  verbose output has nowhere to go). The vmem display callback drops a frame
  when GTK has not presented the previous one yet, instead of copying it: on GPU-less hosts the
  alpha pass and copy on the vlc-vout thread stalled the decoder fifo (HEVC "Could not find ref
  with POC", frozen picture). Linux HLS (Video.js) never draws the GTK sidecar label (Video.js
  paints the cues) and switches audio tracks in-player like Android, a master reload left
  WebKitGTK paused. The build also rewrites the
  Blazor-ApexCharts modules copied to the Linux output (`K7StripModuleVersionQuery`) so their
  static `import "./apexcharts.esm.js?ver=..."` loses the query the labs handler cannot serve.
  `Program.ConfigureWebKitSandbox` disables WebKit's bubblewrap sandbox under WSLg (or with
  `K7_WEBKIT_DISABLE_SANDBOX=1`): inside it the web process cannot reach the WSLg PulseAudio
  socket and every HTML5 media element fails ("PulseAudio: Unable to connect"), elsewhere the
  audio server directories are added to the sandbox. `LinuxSessionEnvironment` also exports
  `ALSOFT_DRIVERS=pulse,alsa` (OpenAL Soft, WebKit's Web Audio backend, otherwise probes
  PipeWire and bare ALSA) and `GST_PLUGIN_FEATURE_RANK=pulsesink:MAX`. The loopback proxy
  answers with CORS headers (`<audio crossorigin>`) and handles `OPTIONS` preflights, music
  proxies trace their requests (`vlc-proxy GET /direct range=...`). The Linux player maps
  libvlc Time by continuity (relative-to-start or absolute, whichever keeps the published clock
  continuous) because VLC 4 switches between both after `:start-time`, the seek spinner over
  Video.js hides once the clock advanced 0.75s (no Buffering state on WebKitGTK), and the
  volume popover only hides when GTK reports the pointer outside button and popover. Under
  WSLg (no usable GPU) or with `K7_WEBKIT_SOFTWARE_RENDERING=1`, `Program` exports
  `WEBKIT_DISABLE_DMABUF_RENDERER=1` (compositing itself stays on, MSE video needs it; never
  on other hosts, virtual machines included: on a Hyper-V guest the DMA-BUF renderer works and
  disabling it left Video.js HLS on an endless spinner): the
  DMA-BUF renderer otherwise leaves the view black once an accelerated `<video>` goes away, the
  page also unmaps / maps the WebView whenever it becomes interactive again so WebKit redraws.
  `K7_GTK_TRACE_POINTER=1` logs the GTK enter / leave the gesture bridge relays. GTK skips the
  whole subtree of a non-targetable widget while picking, so a pass-through layout cannot be
  made hit-transparent natively: besides taps and hover, the bridge also drives
  `IGraphicsView` interactions (press, drag, release, hover) of the GraphicsViews that sit
  under the empty area of such a layout (volume slider). Pass-through hover follows MAUI
  semantics: entering a child view does not exit its pointer-aware ancestors, and
  `IsPointerOver` is true for a view whenever the pointer is in one of its descendants. Every
  loopback proxy session traces its first twelve requests (`vlc-proxy GET /direct range=...`).
  The labs `GtkWebViewManager` renders Blazor on `Dispatcher.CreateDefault()`, a thread that is
  not the GTK main thread: component handlers of `IPlayerService` events raised by the host
  must go through `InvokeAsync` (WinUI and Android share the UI thread with the renderer, so
  a direct `StateHasChanged` only fails on GTK). Linux Direct Play opens media with
  `:demux=avformat`: VLC 4's Matroska demuxer loads the Cues over HTTP but fails
  `DEMUX_SET_TIME`, so the core reads and discards from the first cluster up to `:start-time`
  (minutes-long resume, remaining duration reported as Length). `K7_VLC_DEMUX=native` restores
  the built-in demuxers. Playback rate
  changes reopen the input at the current position with a `:rate=` option: VLC 4 stores the
  rate in the player but the running HTTP input does not apply it live. `LinuxLabelTextShadow`
  maps the label `Shadow` to a CSS `text-shadow` (offset plus a thin outline) instead of the labs
  `box-shadow`, so the sidecar subtitle style stays readable.
- **HLS transcode**: Video.js in WebKitGTK **under the native chrome**, as on Windows.
  `ShowBlazorWebViewUnderNativeChrome` keeps the GTK WebView visible and calls
  `SetCanTarget(false)` on it (labs ignores `InputTransparent`), the overlay sits above it in
  the RootGrid ZIndex order and owns keyboard and pointer. Stream
  requests (manifests, segments, sidecar VTT, music) go through the same
  [`WindowsStreamFetchJsBridge`](../../src/Clients/MAUI/Playback/StreamFetch/WindowsStreamFetchJsBridge.cs)
  as Windows (HttpClient with the bearer): the `app://localhost` WebView origin is not in the
  server CORS list. `BlazorPage.Linux` and `Program` also register the `app` scheme as local,
  CORS-enabled and secure in WebKit, otherwise stylesheets and dynamic `import()` of ES modules (ApexCharts) fail with
  "Importing a module script failed".
- **Server**: native Linux is a normal native client for Direct Play (`AllowsVideoDirectPlay`)
  and a Video.js consumer for HLS (`UsesVideoJsHlsManifest`, video-only `CODECS`).
  `ForcesWindowsHlsEncode` stays Windows-only: remux copy is allowed when WebKitGTK MSE accepts
  the codec. The Linux `CodecService` advertises the LibVLC catalog
  (`LibVlcWindowsCapabilities`, VA-API or avcodec), so MKV / HEVC / EAC3 stay muxed.
- **Music**: audioplayer.js in WebKitGTK (`WindowsAudioPlayback.UsesWebAudioPlayer`).
- **Runtime**: LibVLCSharp 4 needs a **VLC 4** libvlc (`libvlc.so.12`, `libvlc.so.5` or the
  unversioned `-dev` symlink are probed). Distros ship VLC 3, install a VLC 4 nightly
  (Ubuntu: `ppa:videolan/master-daily`, or a nightlies.videolan.org build). Without a VLC 4
  libvlc the open fails with `libvlc-unavailable`, `BlazorPage.Linux` shows the
  `LinuxLibVlcUnavailable` warning snackbar once and promotes the session to the Video.js
  transcode ladder (`IPlayerService.TryRecoverPlaybackStartAsync`), so video still plays.
- **Logs**: on Linux `VlcPlayerLog` writes `K7 VLC info|warn ...` to stderr (terminal or
  `journalctl --user`), including native libvlc errors and warnings (`vlc-native ...`), the
  vmem format, play / reopen / seek reasons and the first-frame fallback.
