# Developing

Day-to-day development. Architecture: [architecture.md](architecture.md). Setup and PRs: [CONTRIBUTING.md](../../CONTRIBUTING.md).

When you add or change a feature, also update **tests** and **documentation** (user / admin / `docs/dev` as relevant). See [CONTRIBUTING - Pull requests](../../CONTRIBUTING.md#pull-requests).

## Clients (Web + MAUI)

### Web (Blazor WASM)

`K7.Clients.Web` is hosted by `K7.Server.Web`. The WASM `HttpClient` uses `HostEnvironment.BaseAddress` (same origin).

```bash
dotnet run --project src/Shared/Aspire/AppHost
# or
dotnet run --project src/Server/Web
```

Launch profiles: `src/Server/Web/Properties/launchSettings.json`. Typical HTTPS URL: `https://localhost:7443` (HTTP: `http://localhost:7080`). There is no supported standalone "WASM only against remote API" profile in-repo.

### MAUI (Blazor Hybrid)

Project: `src/Clients/MAUI`.

```bash
dotnet workload install maui
```

1. Start the server and note a URL reachable from the emulator/device.
2. Launch MAUI for the desired TFM.
3. On first launch, enter the server URL; the app probes `{url}/health` and stores preference `BackendUrl` (`K7_SERVER_URL`).
4. After first URL setup the app **closes** (known limitation) - reopen it, then sign in.
5. Retarget via Settings -> My device -> Device settings -> Change server, or clear the preference.

Android emulator often needs `http://10.0.2.2:PORT` instead of `localhost`. Physical devices need the host LAN IP. Mac Catalyst builds are untested by the maintainer. iOS device builds are compiled in CI (`maui-ios-smoke`) and the sideload IPA is produced by [client-release](releasing.md).

Native video chrome on Android/iOS/Windows/Linux is documented in [video-playback.md](video-playback.md). When `MauiNativeVideoChrome.IsEnabledFor` is true, the host shows `NativeVideoPlayerOverlay` above ExoPlayer (Android), MediaElement (iOS), LibVLC (Windows and Linux Direct Play), or Video.js in the WebView (Windows HLS in WebView2, Linux HLS in WebKitGTK) instead of the Blazor HUD. Web WASM stays on Video.js + full Blazor controls. Picture in picture is on that chrome for Android, iOS, and Mac Catalyst. Windows and Linux have no system picture-in-picture. The web player uses the browser control.

OIDC on MAUI uses `k7://callback/login` on all platforms (Windows and Linux included). The unpackaged Windows build registers that protocol under HKCU at startup (no admin). The Linux build writes `~/.local/share/applications/com.k7.maui.desktop` with `MimeType=x-scheme-handler/k7` and runs `xdg-mime default` (per user, no root). After native sign-in the server sends Windows / Android / iOS tabs to `/auth/complete` (close message) then that page opens `k7://`. A raw custom-scheme 302 is unreliable after local MFA in Chrome Custom Tabs. `http://localhost/` remains accepted by the server for older clients. On Linux, `K7_AUTH_REDIRECT=loopback` switches the authorize request to the OpenIddict loopback listener for sandboxed browsers that cannot launch host applications for custom schemes. Register compatible URIs at your IdP when testing SSO.

Android (single TFM via `K7PublishPlatform`; do not pass global `-p:TargetFrameworks=`):

```bash
dotnet publish src/Clients/MAUI/K7.Clients.MAUI.csproj \
  -f net11.0-android \
  -c Release \
  -p:K7PublishPlatform=android
```

Release Android is CoreCLR with ReadyToRun. Limit the ABIs with `-p:K7AndroidRids=android-arm64`. Do not pass a global `RuntimeIdentifiers`. That property leaks into referenced projects and the build looks for an Android RID of `K7.Server.Domain`.

Windows unpackaged (self-contained):

```bash
dotnet publish src/Clients/MAUI/K7.Clients.MAUI.csproj \
  -f net11.0-windows10.0.19041.0 \
  -c Release \
  -r win-x64 \
  --self-contained true \
  -p:K7PublishPlatform=windows \
  -p:UseMonoRuntime=false \
  -p:WindowsPackageType=None
```

Output entry point is `K7.Clients.MAUI.exe` (plus `K7.Clients.MAUI.pri`). Release CI also copies those to `K7.exe` / `K7.pri` for a shorter launcher name - WinUI requires the `.pri` basename to match the `.exe`. Do not ship a renamed exe without the matching `.pri`.

### Linux desktop (GTK4)

Experimental, built on the [dotnet/maui-labs Linux.Gtk4](https://github.com/dotnet/maui-labs/tree/main/platforms/Linux.Gtk4) backend (`Microsoft.Maui.Platforms.Linux.Gtk4*` preview packages). It is the plain `net11.0` TFM of the MAUI project: no custom TFM and no MAUI workload (the MAUI SDK is not imported for that TFM). `Platforms/Linux` holds the GTK entry point, the `k7://` registration and platform services. Helpers the Windows smoke tests cover live in `src/Clients/MAUI/Linux`. On a Linux host the project defaults to `net11.0`. Elsewhere opt in with `K7PublishPlatform=linux`.

Runtime requirements: GTK 4.12+ and WebKitGTK 6.x (`libgtk-4-1`, `libwebkitgtk-6.0-4` on Debian/Ubuntu, `gtk4` and `webkitgtk6.0` on Fedora), `xdg-utils` for the scheme handler, and a VLC 4 libvlc for Direct Play (LibVLCSharp 4 alpha, same as Windows). Release builds ship libvlc 4 next to the app in `libvlc/linux-x64` (produced by `tools/linux/bundle-libvlc.sh`, see [releasing.md](releasing.md#linux-libvlc-bundle)). A source checkout has no bundle, so either run that script once on an Ubuntu 24.04 machine or install a system VLC 4. Distros ship VLC 3. `K7_LIBVLC_DIR` points at a bundle elsewhere. Restricted user namespaces (Ubuntu 24.04+, containers, Flatpak) may need `K7_WEBKIT_DISABLE_SANDBOX=1` (the Flatpak wrapper sets it by default).

```bash
dotnet run --project src/Clients/MAUI/K7.Clients.MAUI.csproj -f net11.0 -p:K7PublishPlatform=linux

dotnet publish src/Clients/MAUI/K7.Clients.MAUI.csproj \
  -f net11.0 \
  -c Release \
  -r linux-x64 \
  --self-contained true \
  -p:K7PublishPlatform=linux
```

The output entry point is `K7.Clients.MAUI`. `wwwroot/` (own assets plus `_content/` of the RCLs) is copied next to it by `K7CopyStaticWebAssetsLinux` / `K7PublishStaticWebAssetsLinux`: the GTK BlazorWebView serves files from disk. Cross-compiling from Windows works (`-r linux-x64`), so `dotnet build -p:K7PublishPlatform=linux` is a valid compile check on any host. Runtime needs a Linux desktop session.

`K7_WEBKIT_INSPECTOR=1` opens the WebKit Web Inspector. `K7_WEBKIT_CONSOLE=1` copies the page console (JS errors, failed fetches) to stdout instead, handy under Flatpak or remote desktop. Every HLS start on Linux also logs `web video probe hls+2s|6s|15s {...}` (and F9 logs one on demand): Video.js players, `<video>` source / readyState / error, container visibility, the stream bridge and VHS state (`bridge`, `player`: tech, `<source>` children, MediaSource and playlist loader state), the last console warnings / errors (`log`) and the HLS requests the page saw (`hlsRequests`, always 0 on Linux: VHS fetches through the .NET bridge, traced as `stream fetch ...` lines). Under WSLg / RDP, WebKitGTK reports wrong `KeyboardEvent.code` values. Enter detection in `navigation.js` and the card components trusts `code` only when `key` is empty or `Unidentified`. `audioplayer.js` accepts `key` as well as `code`. `Program.Main` clones the process culture with a dot decimal separator so a French alpha `0,6` does not drop a GTK style block. The `app` scheme is registered as local, CORS-enabled and secure before the first WebView. `LinuxSessionEnvironment` fills `XDG_RUNTIME_DIR` and `PULSE_SERVER` when the shell did not. LibVLC uses `--aout=pulse`. WebKitGTK media (music, HLS) needs the GStreamer good, bad, libav, pulseaudio and gl plugins.

Direct Play is LibVLC 4 through vmem into a `Gtk.Picture`, with the native overlay. HLS is Video.js in WebKitGTK under that same overlay (the WebView stays visible and loses pointer targeting). Music is audioplayer.js. MediaElement and SKLottieView have no GTK handlers and are removed at construction. The splash Lottie is Skottie into a `Gtk.Picture` (`LinuxLottieView`). See [video-playback.md](video-playback.md#linux-libvlc-direct-play-videojs-hls-transcode).

`k7://` on Linux: the browser launches a second process with the URI. The primary holds `$XDG_RUNTIME_DIR/k7-maui-primary.lock`. A second process never boots GTK. It forwards the URI over `$XDG_RUNTIME_DIR/k7-maui-protocol.sock`, else the callback file, then exits. Release asset: `K7-{version}-linux-x64.flatpak`, the only Linux package (the `.deb` and the tarball depended on the host GTK4 / WebKitGTK / GStreamer versions and were dropped; the publish tree still runs directly for development). Flatpak packing: [`tools/linux/build-flatpak.sh`](../../tools/linux/build-flatpak.sh) (see [releasing.md](releasing.md#linux-flatpak)). On the Windows dev machine follow that section's container steps. Do not run `flatpak-builder` on Windows. Run with `flatpak run com.k7.maui`. Flatpak exports the desktop file (scheme handler) to the host so browser sign-in works. Inside the sandbox, `FLATPAK_ID` only skips a redundant per-user desktop rewrite that would not reach the host.

iOS device (macOS host, single TFM via `K7PublishPlatform`). .NET 11 iOS uses CoreCLR and ReadyToRun. Do not pass `RunAOTCompilation` or `UseInterpreter`.

```bash
dotnet build src/Clients/MAUI/K7.Clients.MAUI.csproj \
  -c Release \
  -f net11.0-ios \
  -p:K7PublishPlatform=ios \
  -p:RuntimeIdentifier=ios-arm64 \
  -p:MtouchLink=None \
  -p:EnableCodeSigning=false
```

Release CI applies extra sideload packaging (ad-hoc IPA, AltStore `apps.json`). See [releasing.md](releasing.md) and [`altstore/README.md`](../../altstore/README.md).

Published Release assets (APK, Windows zip, Linux deb / tarball / Flatpak, iOS sideload IPA) are produced by [client-release](releasing.md) on each GitHub Release.

Android Release builds run R8 (`AndroidLinkTool=r8`, `AndroidR8ObfuscationMode=private-members`): the Java side is shrunk, optimized and its private members are renamed. Google Play flags a release whose DEX obfuscation or optimization is below 25 %; each build writes the same figures to `obj/Release/net11.0-android/r8.json` (`stats`, as "no..." percentages, so 100 minus the value). Java members reached only by name through reflection are invisible to R8 and must be kept in [`Platforms/Android/proguard.cfg`](../../src/Clients/MAUI/Platforms/Android/proguard.cfg) (the public surface of Media3 is kept for that reason). Keep rules as narrow as possible: every kept private member lowers the obfuscation score. The build writes `mapping.txt` next to the APK / AAB; the AAB embeds it so Play deobfuscates Java stack traces.

Android 17 (API 37) requires `ACCESS_LOCAL_NETWORK` for a server on the LAN and for Cast discovery. The manifest declares it. On API 37 the app asks once, before the first server connection and before Cast discovery. A denial is not asked again. Setup and the Cast picker explain it. Older Android versions skip the prompt.

Android TV: leanback launcher category is registered - use a TV emulator for D-pad testing. Fire TV Stick uses the same APK (leanback / Fire TV feature / AFT model, not UiMode alone). Couch layout stays near 1920 CSS px so a 4K framebuffer does not shrink the 10-foot UI.

Shared UI placement: [architecture.md](architecture.md#ui-layout).

### MAUI startup

Typical sequence for a returning multi-user device: Android DecorView shows `k7_logo`, starts a looping Skottie blit when ready, and builds `BlazorPage` immediately under that overlay. First paint of `/select-profile` (EmptyLayout, local users and pinned SharedProfiles from device storage) dismisses the overlay. The picker does not call SharedProfiles. Solo auto-login applies `BackendUrl` first, then restores the session, starts at `/`, and dismisses on MainLayout first paint. `GetAuthenticationStateAsync` returns the current principal immediately (provisional access token when still valid) and does not start OpenIddict restore. `OpenIddictClientService` is resolved lazily so CascadingAuthenticationState first paint does not pay its DI cost. OpenIddict SQLite, offline DB, server registration, session restore, and playback warmups run after `FirstPaintSignal` (layout `OnAfterRender`), not after early `AppReadySignal` from page init. Headless Android Auto runs the same heavy work via `EnsureReadyAsync` then awaits restore. A `BlazorPage` construction failure keeps the stored server URL (it must not dump the user onto native setup). First-run TV with Guest disabled starts at `/linkdevice`.

**Android cold-start work (hybrid floor):**

- `MauiStartupTrace` markers (filter `adb logcat -s K7-Startup`; every line ends with `jit=methods/ms asm=N gc0=N`, the Mono JIT and assembly-load totals at that point): `env`, `CreateMauiApp-*`, `CreateWindow-*`, `SessionRestore-*`, `AssignStartPage-*`, `WebView-create-*` / `WebView-connect-*`, `BlazorWebView-initialized`, `SplashOverlay-LogoShown` (or `LogoMissing`), `SplashOverlay-TickerThrottled`, `SplashOverlay-SkottieAttached`, `splash-dismiss-ui`, `StartPage-Loaded`, `BlazorPage-Loaded`, `AuthState-first-*`, `ProvisionalToken-*`, `MauiRoutes-init` / `MauiRoutes-firstRender`, `EmptyLayout-init`, `SelectProfile-init-*`, `SelectProfile-params-set`, `AppReadySignal`, `EmptyLayout-firstRender` / `FirstPaintSignal`, `DeferredHeavy-*` (`start`, `offline-db`, `openiddict-db`, `server-url`, `auth-restore`, `end`: each step of the worker-thread heavy work), `SelectProfile-shell-painted`, `StartPageSet-notified`, `MediaLibrary-warmup-*`, `MediaLibrary-StartService` (or `MediaLibrary-start-failsafe`), `MediaLibrary-OnCreate-*` with `MediaLibrary-services-resolved`, `MediaLibrary-base-address`, `MediaLibrary-players-created`, `MediaLibrary-sessions-built` in between, `BlazorPage-Loaded-subscribed`, `NativeVideoOverlay-init-*` (native video chrome, built 1.5 s after first paint), `ServerUrl-manager-resolve-start` / `ServerUrl-manager-resolved` / `ServerUrl-registration-end` (OpenIddict options build vs registration), `OpenIddictKeys-persisted` (or `-ephemeral-fallback`), `AuthRestore-start` / `AuthRestore-refresh-start` / `AuthRefresh-token-endpoint-*` / `AuthRestore-refresh-end` / `AuthRestore-shared-profile` / `AuthRestore-end`, `AuthSession-restored-from-storage` (signed in from the stored token + claims snapshot, no token endpoint), `AccessToken-changed`, `ProvisionalToken-prefetched` (worker-thread SecureStorage read started at `StartRestore`), `Headless-*` (`ready-start`, `heavy-done`, `auth-start`, `attempt`, `auth-usable` or `auth-exhausted`, `auth-done`, `device-done`, `reporting-done`, `music-done`: the `EnsureReadyAsync` chain the media service runs on the thread pool), `Hub-ensure-start` / `Hub-connect-start` / `Hub-connected`, `MainLayout-init` / `MainLayout-firstRender` (solo auto-login lands here), `MediaLibrary-token-read` (the one SecureStorage read the service caches; the launcher's Media3 browse callbacks used to re-read it on the main thread every few seconds), `SplashOverlay-web-painted` / `splash-fade-start` / `splash-dismiss`. `js-*` markers come from MAUI `index.html` through the `K7StartupTrace` JavaScript bridge (`StartupTraceJsBridge`, Android only; `console.log` fallback elsewhere): page load (`js-head-start`, `js-head-end`, `js-dom-content-loaded`, `js-window-load`), Blazor IPC (`js-blazor-start`, `js-first-message-to-dotnet`, `js-first-render-batch-received`, `js-first-dom-mutation`, `js-first-render-completed-sent`), `js-dismiss-preload`, script loading (`js-critical-scripts-loaded`, `js-deferred-scripts-*`). `MainThread-stall#n Xms` lines come from a 90 s watchdog thread (post latency to the main looper above 250 ms). `Mark` logs a name once; markers that end in `#n` come from `MarkRepeat` and log every occurrence (token refreshes, restore attempts) - the one-shot form hid four extra refresh grants per cold start. Stored session: older servers issue encrypted access tokens (OpenIddict JWEs - the server now signs plain JWTs with `DisableAccessTokenEncryption`), so the client cannot rely on reading `exp` or claims from them (`JwtSecurityTokenHandler` returns `DateTime.MinValue` and no claims without throwing). `CustomAuthenticationStateProvider` therefore stores the expiry from the token response (`AccessTokenExpiresAt`, Preferences) and a claims snapshot (`SessionClaims`, SecureStorage) next to the token, and `StoredSession` (shared helper) decides "still usable" (1 min skew) and "near expiry" (10 min, `AuthSessionKeeper`). While the token is usable, cold start signs in from storage (provisional token at first paint, no OpenIddict or network), the headless loop stops at its first check, and the keeper only refreshes near expiry; the snapshot is removed with the access token (sign-out, user switch, invalid grant). Android DecorView splash (logo + Skottie, throttled to ~10fps once BlazorWebView is initialized) stays until the page has painted: index.html wraps `K7.dismissPreload`, the `K7StartupTrace` bridge receives `dismiss-preload` and fades the overlay out (350 ms) over the page while the in-page preload fades; `BlazorPage` keeps a fallback at `FirstPaintSignal` + 400 ms and a 20 s failsafe. Dismissing at WebView init used to leave ~2 s of dark WebView between the mark and select-profile on TV. The OpenIddict client uses persisted symmetric keys on Android/iOS (`OpenIddictClientKeys`: HS256 + A256KW, 256-bit, SecureStorage, reset with the server, registered through `options.Configure` so the storage read happens when the options are built on the DeferredHeavy worker and not inside `CreateMauiApp`); they only protect the state tokens of interactive logins, and ephemeral RSA keys cost two RSA-2048 generations per launch (10 s of the DeferredHeavy path on a 32-bit TV box). The refresh grant itself runs on the thread pool (`Task.Run` in `TryRefreshTokenAsync`): its first run JITs the OpenIddict pipeline and must not stall the Blazor dispatcher during the solo auto-login. `AppReady` at SelectProfile init (no JS await). `FirstPaintSignal` from layout `OnAfterRender` starts DeferredHeavy - not on early `AppReady` (that starved shell ~13s). DeferredHeavy is one shared worker-thread task (`MauiSessionBootstrap.EnsureHeavyWorkAsync`); headless `EnsureReadyAsync` awaits it and nothing runs it inline on the main thread. `MainActivity` starts `K7MediaLibraryService` 2 s after `FirstPaintSignal` (30 s failsafe) after warming its DI graph on a worker thread (`WarmUpDependencies`); the service's `OnCreate` sets only the HTTP base address. It used to start at `StartPageSet` and call `ApplyServerUrl` (OpenIddict options + ephemeral RSA keys) on the main thread: 24 s stall before first paint and an ANR on a 32-bit TV box. The deferred start has three guards: a start refused because the app left the foreground is retried on `OnResume` (which also restarts a service Android stopped while music was paused, `K7MediaLibraryService.IsRunning`); a service that starts under an existing queue adopts it (`AdoptExistingSessionAsync`: restored session prepared paused, or started when Play was pressed before the service existed - `AudioPlayerService` keeps the restore armed on `Buffering` while no native player listens to `SourceChanged`); Play on an empty ExoPlayer reloads the current track. The headless first-paint wait is skipped when the app is not in the foreground and capped at 6 s outside TV, so Android Auto does not stall behind a window that is not painting.
- `BlazorPage.xaml` is WebView + splash logo only. `MediaElement` / `SKLottieView` are created in code. On Android, video MediaElement/Exo attaches on first play (DecorView Skottie covers splash). Markers: `InitializeComponent-*`, `CreatePlatformChrome-*`, `AssignStartPage-begin`. Android Auto keeps its own Exo in `K7MediaLibraryService`.
- MAUI `index.html` keeps theme / Blazor / spatial-nav / `navigation.js` early on every device (`navigation.js` is the shell JS API: menu anchors, music flush hook, mobile locks; MainLayout's first render calls it, and the solo auto-login reaches home faster than a deferred load). Embla, QR and `playbackAssets.js` load after AppReady (4s failsafe). Carousel / QR / players call `K7.ensureEmbla` / `ensureQrCode` / `ensurePlaybackAssets` on demand.
- Release Android is NativeAOT (`PublishAot`, `K7AndroidNativeAot=true` by default): no JIT at startup, so the `jit=` totals of the startup markers stay at 0. `-p:K7AndroidNativeAot=false` builds the previous CoreCLR APK (full ReadyToRun, or partial ReadyToRun plus `src/Clients/MAUI/tour.mibc` once it exists) for an A/B on a device; `maui profile startup` also turns NativeAOT off. Mono is unsupported (NETSDK1242). Leave `RunAOTCompilation` unset. What NativeAOT needs from the code: the MAUI client has no EF Core (offline downloads, the playback journal and the OpenIddict tokens are raw `Microsoft.Data.Sqlite`: `OfflineDatabase`, `K7TokenDatabase` and the `K7TokenStore` of OpenIddict.Core), and JSON goes through source-generated contexts (`K7JsonContext` and the `K7*JsonContext` stored formats in K7.Shared, `ClientJsonContext` and its siblings in Clients.Shared, `UiJsonContext`, `UiPageFilterJsonContext` and `SettingsFormJsonContext` in Shared.UI). K7.Shared, Clients.Shared and Shared.UI set `IsAotCompatible` (with `IsTrimmable` false: the server names the interactive WASM components, so a trimmable Shared.UI vanished from the Release WASM publish), so a reflection-based `JsonSerializer` call or an anonymous request body fails their build. A new API result type goes in `K7JsonContext`, a new settings form state in `SettingsFormJsonContext` (`JsonContextCoverageTests` checks both). Blazor JS interop still serializes its arguments by reflection (`JsonSerializerIsReflectionEnabledByDefault` stays on). Reflection JSON over a struct needs its generic types compiled ahead of time: `Platforms/Android/NativeAot.rd.xml` lists the converters and property metadata the BlazorWebView IPC (`JsonElement[]`, `JSCallType`, `JSCallResultType`, `NavigationOptions`) and the K7 interop calls need (arrays of `double`, `float` and `ElementReference`, `BrowseViewMode`, nullable and struct-typed properties). A new JS interop argument, result or `[JSInvokable]` parameter that is or holds an enum, a struct, a nullable or an array of structs needs its entry, and an interop object must be a class with settable properties, never an anonymous type or a positional record holding a struct (their constructor converter cannot be listed in advance); a missing entry logs `Reflection_InsufficientMetadata_EdbNeeded, <type>` in `K7-Error` (a missing IPC entry stops Blazor from rendering, and the splash waits for its 20 s failsafe). Blazor also creates components by reflection, so `K7.Clients.MAUI`, `K7.Clients.Shared.UI` and `K7.Clients.Shared` are `TrimmerRootAssembly`. So is `Blazor-ApexCharts`, which serializes its chart options by reflection: the rd.xml lists a converter group per ApexCharts enum, to regenerate when a new ApexCharts version adds one. The ExoPlayer code reads Media3 members typed or through JNI, and the protected `MediaManager` of the toolkit through `UnsafeAccessor`. The Media3 binding emits two `onGetSession` Java methods and a target drops the `MediaSession` override before javac, keeping its `native` declaration, which NativeAOT registers when the class loads. `-p:K7TraceExceptions=true` sends first-chance exceptions and the Blazor, WebView and JS interop logs to `adb logcat -s K7-Trace`; crashes and unobserved task exceptions always go to `K7-Error`. On every MAUI platform, each `JSException`, caught ones included, goes to `k7-js-exceptions.log` (first 500 per run, included in the diagnostic report) and a rate-limited sample to the server (`/api/diagnostics/client-errors`). The Mono `.aprof` profiles are gone. `AotProfileTour` records a ReadyToRun `.mibc` for the CoreCLR build: `tools/record-mibc-profile.ps1` runs `maui profile manual` and attaches the trace only after home is up. The profiling launch keeps ReadyToRun, because the CLI default of forcing it off makes OnCreate return without calling through to super. The script stops the trace when logcat shows `AotProfileTour-done`.
- Cast SDK JNI initializes on first cast use, not in `AndroidCastService` ctor.
- **Native first-gate shell** (native select-profile) is gated: only if phone interactive stays above ~1.5 s or TV above ~3 s after the hybrid wins above. Do not start that port without a new baseline.

**Smoke after startup changes:**

- Phone + TV: select-profile, solo home, first video play (lazy Exo), TV D-pad on picker.
- Android Auto headless: cold start from car only, browse + play, auth still valid, now-playing / scrobble path.
- Music session: play on phone, kill process, relaunch (restore). Play on Auto, disconnect, reopen phone. Pause still flushes.

Player scripts (`video.min.js`, videoplayer, audioplayer, ambient theme) load after first paint through `K7.ensurePlaybackAssets` (`playbackAssets.js`) on MAUI / Windows / Web, and are awaited if play happens before the prefetch finishes. The web host loads the Google Cast sender with `async`: only the device picker uses it.

Theme songs stream through the HTML audio element wherever it can be authenticated without a token in the URL: the web client gives it the same-origin theme URL (cookie), Android loads `https://k7-theme-proxy/{mediaId}` with `fetch()` into a blob (the WebView media stack rejects intercepted responses, `fetch` does not), and `BlazorPage.OnWebResourceRequested` replays that request against the server through the app `HttpClient` (bearer header). Both go through `IThemeSongSourceResolver` and `IAmbientThemeService.TryKeepOrStartStreamingAsync`. Other heads, and any stream that fails to start, fall back to the byte download handed to `K7.AmbientTheme.playBytes`.

Android `MainActivity` ignores restored instance state so a TV/process death cannot paint a frozen Blazor snapshot (visible select-profile, dead remote). `OnDisappearing` must not throw. A throw aborts window teardown, the process stays up via the media service, and the recreated activity paints select-profile over the previous page so the remote still starts playback behind the picker. Stale windows whose host activity is gone are closed, and spatial nav on `/select-profile` stays inside `.empty-layout`. `OnResume` resumes WebView timers, puts focus back on the WebView, dismisses leftover splash overlays, and re-inits spatial nav. `OnWindowFocusChanged` retries that focus once the window can take it. D-pad is forwarded into the page when the WebView does not own focus. The activity is recreated if the JS bridge or the Blazor dispatcher does not answer. That probe only runs once `FirstPaintSignal` is set: `AppReady` fires at SelectProfile init, and probing a page that is still booting recreated the activity mid-start. On TV the WebView renderer is kept while the screen is off so standby cannot leave a frozen frame. `AppLifecycleGate` suppresses music UI renders while the host is paused so the mini player does not replay every track change when the screen turns back on.

On Android the splash is attached to the activity DecorView so it stays above WebView / MediaElement and survives `BlazorPage` construction. Playback uses Skottie rendered into an `ImageView` (not `SKCanvasView` and not Airbnb Lottie): after the SkiaSharp 4 bump, `SKCanvasView.PaintSurface` often never fires on Android TV, while Skottie itself still renders to a bitmap. The overlay is shown immediately in `OnCreate` (static `k7_logo`). When Skottie is ready it loops and `BlazorPage` starts right away under it. The overlay stays until Blazor dismisses. Windows / iOS keep `SKLottieView` on the Blazor overlay. The Android 12+ system splash icon is always a circle, so `MauiSplashScreen` is brand color only (`#0d0907`).

### Measuring pages (PerfTrace)

An admin can turn on **Settings -> About -> Diagnostics -> Performance measurements on this device** (per device, stored in device preferences). While it is on, `PerfTrace` (`Clients/Shared/Services/PerfTrace.cs`) writes one line per event, timed from the last navigation:

- `nav#N /path`: navigation start (`MainLayout` listens to `LocationChanged`).
- `nav#N http GET /api/... 200 182ms 12.0KB +190ms`: every API call (`PerfTraceHttpHandler`, outermost handler: includes the auth handler). The duration runs to the response headers, or the full body when the caller buffers it. Compressed responses show `?KB`.
- `nav#N Movie data +180ms` then `nav#N Movie ready +240ms`: data applied, then first render with content (Movie, Serie, Season, Episode - Home and Explore log `ready` only). The gap between the two is client render time. `Serie resume` when the Play/Resume target is known. `Theme stream` or `Theme bytes` when the theme song starts.
- `nav#N dpad n=20 median=35ms p95=80ms max=120ms move=8ms after=25ms dom=420`: arrow key to the frame after the focus moved (`K7.PerfTrace` in `navigation.js`), every 20 presses or after 3 s idle. `move` is the spatial search (key to focus change), `after` the work the focus change triggers before the next frame, `dom` the focusable element count.
- Diagnostic notes: `select up held=... active=... snapshot=...` and `select click ...`, or the branch that took the OK instead (`select inside open menu`, `select routed to hidden video player`, `select media card link`, `select ignored: stale key-up`) (TV remote OK path in `handleTvRemoteSelect`), `select-user start` or `select-user ignored` (profile picker), `carousel click suppressed after drag` (carousel click guard), `theme play failed <error> mediaError=<code> src=url|blob` (theme stream that did not start - the byte fallback follows).

Both root layouts (`MainLayout` and `EmptyLayout`, which hosts the profile picker) initialize it, so the picker is covered from cold start. Read them with `adb logcat -s K7-Perf` on Android and in the browser console on the web. Independently of that switch, MAUI writes Blazor errors (renderer and component exceptions, including those outside an ErrorBoundary such as the dialog host) to `adb logcat -s K7-Error` and reports them to the server error list once per minute per kind (`BlazorErrorLoggerProvider`). When it is off, each call returns after one field read and the JS listeners are not installed, so the calls stay in Release builds and measure what ships. Add a `PerfTrace.Mark(page, "ready")` in the `OnAfterRender(Async)` of a new page to measure it.

### Driving the app on a device (DevFlow)

`-p:K7DevFlow=true` builds the MAUI app with the DevFlow agent ([dotnet/maui-labs](https://github.com/dotnet/maui-labs), experimental) and the WebView DevTools socket on, so an agent can drive and measure the real app on an emulator or a TV over adb. It is off by default and never set in CI or in a release. The Linux GTK host does not wire it.

```bash
dotnet publish src/Clients/MAUI/K7.Clients.MAUI.csproj -f net11.0-android -c Release \
  -p:K7PublishPlatform=android -p:K7AndroidRids=android-arm -p:K7DevFlow=true \
  -p:K7TourServer=https://your.server -o artifacts/devflow-android-arm
```

- RID: `android-arm` for a 32-bit TV box (`adb shell getprop ro.product.cpu.abilist`), `android-x64` for an x86_64 emulator. .NET Android does not run on the 32-bit x86 emulator images.
- The APK is signed with the debug key: it cannot update a release install, so uninstall K7 first (the device loses its server link and local settings).
- `-p:K7TourServer` skips the native server setup; sign in through the device link (`/link`) when the server has Guest off.
- Native side: `adb forward tcp:9223 tcp:9223`, then `maui devflow ui status --agent-port 9223` (screenshots, visual tree, logs).
- WebView side (raw CDP): `adb forward tcp:9222 localabstract:webview_devtools_remote_<pid>` (`adb shell pidof com.k7.maui`), then `http://127.0.0.1:9222/json` for the DevTools target: `Performance.getMetrics`, `Tracing`, `Runtime.evaluate`. The DevFlow Blazor bridge (`maui devflow webview`) does not register the WebView yet in this build.
- D-pad: `adb shell input keyevent 22` (right), `21` (left), `20` (down), `19` (up), `23` (OK). Several codes in one call act like a held key.
- `adb shell dumpsys gfxinfo com.k7.maui` counts the frames the WebView draws (`reset` first); a main thread that drops frames shows better in a `requestAnimationFrame` probe or in the trace than in `gfxinfo`.
- An emulator on a PC hides most of the cost of a TV box: measure on the device.

## DesignSystem

`src/Clients/DesignSystem` is a **Blazor Server catalog** of the shared UI library (branding, tokens, components, forms, settings, collections, media, players, dialogs, layout). It uses mock services - no K7 server required. Wide pages (forms, settings, collections, media, players) drop the 900px column so split settings, heroes, and virtual lists can lay out.

Pre-colored logo and symbol SVGs (the Branding page variants) live in [`branding/`](../../branding/).

```bash
dotnet run --project src/Clients/DesignSystem
# or via Aspire (service k7-design-system)
dotnet run --project src/Shared/Aspire/AppHost
```

Standalone URL: see `src/Clients/DesignSystem/Properties/launchSettings.json` (typically `https://localhost:61567`). Use the Dark / Light toggle in the catalog sidebar to check contrast.

### Adding or changing a shared component

1. Implement in `src/Clients/Shared/UI/Components/` (or `Dialogs/`, `Players/`) with the triad + localization. `K7GroupedList` is the searchable grouped catalog (notification parameters, rule fields).
2. Add a demo section on the matching DesignSystem page (`Pages/Components.razor`, `Forms.razor`, `Settings.razor`, `Collections.razor`, `Media.razor`, `Players.razor`, `Dialogs.razor`, ...) with a stable `id`.
3. If the type name starts with `K7`, add it to that section in `DesignCatalog.cs`. The home page lists uncatalogued `K7*` types via reflection, and the sidebar is generated from the same catalog.
4. Keep the sidebar entry in `DesignCatalog.cs` (do not hand-edit `Layout/DesignLayout.razor`).
5. If the component needs services, add a mock in `Mocks/MockServices.cs` and register it in `Program.cs`.
6. Run DesignSystem and confirm the home page no longer flags the component as missing.
7. Extend `Clients.DesignSystem.SmokeTests` only if new host DI is required for startup.

Visual rules and the public theme contract: [design.md](design.md).

## Localization

- Default `.resx` files are **French** (proper diacritics in values)
- English in `*.en.resx`
- Resource **keys** stay ASCII
- No hardcoded user-facing strings - use `IStringLocalizer`

Supported interface languages: `src/Shared/K7.Shared/SupportedLanguages.cs` (`fr`, `en`). Resources under `src/Clients/Shared/UI/Resources/...` and some under `src/Server/Web/Resources/`.

**Adding a string:** French default `.resx` -> English `*.en.resx` -> inject localizer -> spot-check both cultures.

**Adding a language:** extend `SupportedLanguages` and request localization registration; add `*.xx.resx` siblings.

## API (OpenAPI)

K7 generates an **OpenAPI 3.1** document for the server HTTP API.

| Item | Detail |
|---|---|
| Build output | `src/Server/Web/wwwroot/openapi/specification.json` (generated into `obj/` then copied, `OpenApiGenerateDocumentsOnBuild`) |
| Runtime static spec | `/openapi/specification.json` |
| Scalar UI | `/scalar` - **Development only** |

A normal `dotnet build` on `src/Server/Web` regenerates the document. Generation writes under `obj/` then copies into `wwwroot`. If the host still has the file mapped (Aspire debug restart) that copy is skipped and the previous spec stays until the next unlocked build. Prefer shared DTOs in `K7.Shared` for first-party clients. Automation uses API keys via `X-Api-Key` (native API) or OpenSubsonic `apiKey` on `/rest` - see [Configuration - Security](../admin/configuration.md#hardening-checklist). OpenSubsonic facade: [Architecture](architecture.md#opensubsonic-compatibility-layer).

## Testing

Stack: **NUnit**, **AwesomeAssertions**, **NSubstitute**. Blazor component tests use **bUnit**. Naming: `{ClassUnderTest}Tests`, `{Method}_Should{Expected}_When{Condition}`.

New behavior should ship with tests in the matching project (unit, bUnit, functional, or integration). Prefer covering the happy path and important failure cases for Application handlers and critical UI.

### Test projects

| Project | What | CI |
|---|---|---|
| `Domain.UnitTests` / `Application.UnitTests` / `Import.UnitTests` | Unit | `build.yml` (fast) |
| `Clients.ComponentTests` | bUnit | fast |
| `Web.SmokeTests` / `Clients.DesignSystem.SmokeTests` | Smoke | fast |
| `Clients.MAUI.SmokeTests` | MAUI smoke | `build.yml` `maui-smoke` (Windows, after `build-and-test`, client changes only) |
| MAUI iOS compile | Sideload-shaped `net11.0-ios` build | `build.yml` `maui-ios-smoke` (macOS, after `build-and-test`, client changes only) |
| `Application.FunctionalTests` / `Infrastructure.IntegrationTests` | HTTP + EF | `build.yml` `integration` (after `build-and-test`) |
| `Tests.Helpers` | Factories, Testcontainers | referenced |

[`K7.CI.slnf`](../../K7.CI.slnf) is the **fast CI** filter (excludes MAUI, Aspire AppHost, functional and integration tests).

```bash
dotnet test
dotnet test tests/Application.UnitTests/Application.UnitTests.csproj
dotnet test --filter "FullyQualifiedName~CreateLibrary"
dotnet test K7.CI.slnf
```

Functional/integration tests need **Docker** (Testcontainers.PostgreSQL + Respawn). Without Docker, unit and bUnit projects still run.

`build.yml` runs `build-and-test` first (restore, vulnerable-package check, Release build of `K7.CI.slnf`, fast tests). `maui-smoke`, `maui-ios-smoke`, integration tests, CodeQL, and `publish-image` start only if that job succeeds.

`maui-smoke` and `maui-ios-smoke` are skipped when no changed file can reach the MAUI client. `build-and-test` compares the pushed range (or the PR base and head) and keeps both jobs for `src/Clients/**`, `src/Shared/**`, `src/Server/Domain/**` (`K7.Shared` references Domain), `tests/Clients.MAUI.SmokeTests/**`, `Directory.*.props`, `global.json`, `NuGet.config`, `.config/**` and `build.yml` itself. A change limited to Application, Infrastructure or `Server/Web` cannot change what the MAUI client compiles, so it skips them. Manual runs, new branches, a failed comparison and diffs of 300 files or more always run them. Add a path to the `Detect client changes` step when the client starts to depend on a new folder.

CodeQL on push and PR uses `build-mode: none` (no compilation). The weekly schedule in [`codeql.yml`](../../.github/workflows/codeql.yml) still compiles the solution under the tracer and uploads under the `/language:csharp-traced` category. A manual `workflow_dispatch` uses `build-mode: none`.

If branch protection requires status checks, use the names under the **Build** workflow (`build-and-test`, `maui-smoke`, `maui-ios-smoke`, `Integration tests / integration`, `CodeQL / Analyze (csharp)`, `publish-image`). The old standalone **Integration Tests** and **CodeQL** PR checks no longer run on push/PR.

## PR client builds

Pull requests do not build installable clients. Release assets still come from [client-release](releasing.md). To hand someone a build of a PR, run [`.github/workflows/client-pr.yml`](../../.github/workflows/client-pr.yml). It checks out that PR head (forks included) and comments download links on the PR. Pick any of Android, Windows, Linux, and iOS. Mac Catalyst is not built.

Write access is required. Two ways:

- Actions -> **PR client builds** -> Run workflow. Enter the PR number and tick the clients.
- Comment on the PR, command alone on the first line: `/build-clients android windows` (`linux`, `ios`, or `all`).

The workflow definition used for a comment is the one on the default branch. `workflow_dispatch` can run from a branch that already contains the file, and still checks out the PR you name. A new request for the same PR cancels the previous run. Artifacts expire after 14 days and need a signed-in GitHub account. GitHub wraps each download in a zip. The Android APK is re-signed with the release keystore after the build, in a job that does not run PR code, so it can update an installed K7. Its `versionCode` is the release code for that `Version` plus 1, then 2, and so on for each later Android build of the same PR (max 99). The next patch release is 100 above the release code, so it still installs over those PR builds. Another PR of the same version has its own count. Publish flags match `client-release.yml`. Update both when those flags change.

## Dependency updates

K7 uses **[Renovate](https://docs.renovatebot.com/)** (self-hosted via GitHub Actions), not Dependabot version updates. Config: [`renovate.json`](../../renovate.json). Workflow: [`.github/workflows/renovate.yml`](../../.github/workflows/renovate.yml) (every 6 hours + `workflow_dispatch`). The cron is the only schedule: the job runs Renovate with `at any time`, because GitHub often starts scheduled jobs hours late and a Renovate time window would then skip the run.

Renovate groups only packages that must bump together (OpenIddict, OpenTelemetry, SkiaSharp, LibVLC, SQLite natives, Google Play Services, Microsoft runtime minors including `dotnet-ef`, Microsoft MAUI). The Microsoft 11.0.x runtime group is intentional: with `CentralPackageTransitivePinningEnabled`, splitting EF Core from Extensions/AspNetCore causes NU1109. MAUI stays in its own group (`11.0.x`-style versions). Everything else gets its own PR so one breaking bump cannot block the rest. Majors for `Microsoft.OpenApi` (4.x is incompatible with `Microsoft.AspNetCore.OpenApi` 11) are disabled.

`Directory.Packages.props` also pins some transitive packages (`Azure.Identity`, `System.Drawing.Common`, `SSH.NET`) to patched versions. CI fails `dotnet list package --vulnerable` if those pins are removed.

A bump of a .NET package the client UI uses needs the [Android NativeAOT check](releasing.md#android-nativeaot-check) before merge: the build does not catch missing NativeAOT metadata. The **Android NativeAOT check** workflow runs it on an emulator for every PR that changes client code or the version of a package the clients reference. When it fails, its job summary lists the entries to add to `NativeAot.rd.xml`.

### Automerge

Renovate merges minor, patch and digest updates by itself (squash), never majors:

- only when every check on the PR is green, and for minor and patch updates only 3 days after the release (`minimumReleaseAge`), so a release pulled the next day never lands. Digest updates (same tag, rebuilt image, such as `postgres:18-alpine`) skip that delay: a digest often has no release timestamp, and Renovate would then hold it forever;
- on its next run, not when CI finishes: `platformAutomerge` is off because `main` has no required status checks, and GitHub native auto-merge would then merge before CI ends. Hence a run every 6 hours;
- without rebasing a branch that is only behind `main` (`rebaseWhen: conflicted`). Rebasing on every push to `main` restarts CI, so each run found the checks pending and never merged. `main` does not require an up-to-date branch, so the squash merge still lands. Renovate rebases only on a conflict, or when you tick the rebase box on the PR;
- for NuGet packages the clients use, only once the **Android NativeAOT check** is green: Renovate waits for every check on the PR, and that check tours the app for any bump of a package a client project references (a server or test package skips it, see [the check](releasing.md#in-ci)). The check does not reach Cast (`Xamarin.GooglePlayServices.*`), LibVLC playback, the Windows audio stack (`NAudio`, `SharpDX`) or the browser sign-in (OpenIddict), so those packages never automerge. Android Auto has no package of its own. A group merges only when every package in it may automerge.

Add a client package the check cannot reach to that list in `renovate.json`. Automerged commits land on `main` on GitHub: pull before pushing local work.

Commit messages use `chore(deps): bump <package> to vX.Y.Z`. Renovate always writes **one commit per PR** (it force-pushes that single commit when it rebases). Isolated per-package history therefore comes from ungrouped PRs, not from multiple commits inside a grouped PR.

The job installs the `maui-android` workload on the runner so NuGet restore works for MAUI, including `android-arm` (Fire Stick / 32-bit).

Renovate pushes and opens PRs with a **GitHub App** installation token, so its PRs start **Build** through `pull_request` like any other PR. Setup, once:

1. Create a GitHub App owned by the repository owner. No webhook. Repository permissions: Contents, Issues, Pull requests, Workflows and Commit statuses read and write; Checks and Dependabot alerts read (automerge reads the checks, vulnerability alerts read the Dependabot alerts). Commit statuses must be write: Renovate sets `renovate/stability-days` on each branch, and without it every run aborts after the first branch with "Repository has changed during renovation".
2. Install it on this repository only.
3. Add the repository **variable** `RENOVATE_APP_CLIENT_ID` (the app's client ID) and the repository **secret** `RENOVATE_APP_PRIVATE_KEY` (a private key generated for the app).

The Workflows permission lets Renovate update files under `.github/workflows`, which `GITHUB_TOKEN` cannot do.

Without the variable, the job falls back to the workflow `GITHUB_TOKEN`. Repo **Settings -> Actions -> General** must then allow Actions to create pull requests. GitHub holds the `pull_request` runs of a `GITHUB_TOKEN` PR until a maintainer approves them, so the fallback dispatches **Build** on any `renovate/*` head that still has no check runs. Those checks are attached to the commit and do not show in the PR check list.

`RENOVATE_IGNORE_PR_AUTHOR` is set so Renovate keeps managing PRs opened under the previous identity. `renovate/**` is not a `push` trigger of `build.yml`: the PR run already covers those branches.

Run **Actions -> Renovate -> Run workflow** once to verify after changing Renovate config. Pick the `debug` log level there when a run stops early (for example on "Repository has changed during renovation"): `info` does not say why.

You can still enable **Dependabot alerts** (security advisories) in GitHub Settings without Dependabot version-update PRs.

Close or merge any leftover open Dependabot PRs so they do not compete with Renovate.
