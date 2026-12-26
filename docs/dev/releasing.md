# Releasing

## Version flow

1. PRs merge to `main` with Conventional Commit titles and changelog labels.
2. **release-drafter** keeps a draft GitHub Release updated (`.github/workflows/release-drafter.yml`, `.github/release-drafter.yml`).
3. Maintainers prepare a **draft** GitHub Release with tag name `vX.Y.Z` (target `main`). Saving a draft does **not** create the git tag yet; that is normal.
4. **client-release** uploads native clients to the draft. If the git tag is missing, the workflow creates it from the release target commitish (usually `main`), then builds:
   - `K7-{version}-android.apk` - sideload / Android TV. `versionCode` is `(major * 10000 + minor * 100 + patch) * 100`, so `1.18.0` is `1180000`. PR builds of that version use `1180001` through `1180099`. The `1.18.1` release is `1180100`.
   - `K7-{version}-win-x64.zip` - self-contained unpackaged Windows. Extract the whole folder and run `K7.exe` (needs matching `K7.pri` sidecars, not a single-file exe). Requires WebView2 Runtime and a recent Windows App Runtime on the machine.
   - `K7-{version}-ios-sideload.ipa` - ad-hoc-signed iOS client for AltStore / SideStore / Sideloadly, plus AltStore source `apps.json`
   - `K7-{version}-linux-x64.flatpak` - Flatpak bundle (`flatpak install --user ./K7-...-linux-x64.flatpak`), the only Linux package. GNOME Platform 49 provides GTK4 / WebKitGTK / GStreamer, libvlc 4 is inside the app (see [Linux libvlc bundle](#linux-libvlc-bundle)). Installs the desktop entry and the `k7://` scheme handler. See [Linux Flatpak](#linux-flatpak).
5. Maintainers **publish the draft** (human / non-`GITHUB_TOKEN`). That triggers **sync-version**, **docker-release**, **site** and **store-release** (see [Store submission](#store-submission)).
6. **sync-version** rewrites `<Version>` in `Directory.Build.props` to match the tag and commits `chore: sync version to ...`.
7. **docker-release** builds and pushes `ghcr.io/kaybi-gh/k7` and `ghcr.io/kaybi-gh/k7-import` with semver tags and `latest`, passing `APP_VERSION` as a Docker build-arg.
8. **site** builds the landing page and the documentation from the tag and pushes them as `ghcr.io/kaybi-gh/k7-site` (version and `latest`), except for a pre-release. To publish a correction in between: Actions -> Site -> Run workflow on `main`. On pull requests the workflow only builds, to catch broken links. Hosting: [site/README.md](../../site/README.md#hosting).

Between two releases, the tag `edge` follows `main`. Each image moves on its own:

| Image | A push to `main` updates it when |
|---|---|
| `ghcr.io/kaybi-gh/k7:edge` | a file it contains changed: the server, the web client it serves, or the code they share (`build.yml`, amd64 only). Its version reads `1.2.3-edge-abc1234`, after the last release |
| `ghcr.io/kaybi-gh/k7-site:edge` | the built pages changed (`site.yml`) |

Example:

```bash
# Draft from the UI (choose tag vX.Y.Z, target main, Save draft) or:
gh release create vX.Y.Z --draft --target main --title "K7 vX.Y.Z" --notes-file notes.md
# Editing a draft does not re-run clients. Drafter-created drafts also do not
# auto-start other workflows (GITHUB_TOKEN). Start clients once:
gh workflow run client-release.yml -f tag=vX.Y.Z
# After APK, Windows zip, Linux Flatpak, and iOS IPA appear on the draft:
gh release edit vX.Y.Z --draft=false
```

Manual re-attach: Actions -> Client release -> Run workflow with the tag (creates the git tag if still missing).

Pull requests do not upload these assets. For a one-off build of a PR (Android, Windows, Linux, iOS), run **PR client builds** and let it comment the links. See [developing.md](developing.md#pr-client-builds).

iOS ships as a sideload IPA on that draft. No Apple Developer certificate is required. The sideloader re-signs with the user's Apple ID at install. Users add a stable AltStore/SideStore source:

`https://github.com/kaybi-gh/K7/releases/latest/download/apps.json`

`apps.json` uses a fixed name so `latest/download/` tracks the newest published release. The IPA URL inside `apps.json` points at that release's versioned asset. The source icon is [`branding/icon.png`](../../branding/icon.png). Details: [`altstore/README.md`](../../altstore/README.md). Mac Catalyst packages are not published.

## Release notes

Draft body comes from `.github/release-drafter.yml`. Section order:

1. **Breaking changes** - curated summary (edit before publish; replace the placeholder with "None" or short bullets)
2. **Highlights** - 1-3 manual bullets (edit before publish)
3. **Changes** - full categorized list via `$CHANGES` (Breaking Changes, Features, Bug Fixes, Documentation, Miscellaneous)
4. **Artifacts** - Docker image and client asset names with `$RESOLVED_VERSION`
5. **New contributors** - via `$NEW_CONTRIBUTORS` (first-time PR authors only)

Edit **Highlights** and the top **Breaking changes** summary just before you publish. Release Drafter regenerates the draft on pushes to `main`, so earlier manual edits may be overwritten.

Client assets land on the draft; publishing the draft triggers **docker-release**. Artifact references in the notes:

| Artifact | Path / reference |
|---|---|
| Docker (server) | `ghcr.io/kaybi-gh/k7:$RESOLVED_VERSION` (also `latest`) |
| Docker (import) | `ghcr.io/kaybi-gh/k7-import:$RESOLVED_VERSION` (also `latest`) |
| Android | Release asset `K7-{version}-android.apk` |
| Windows | Release asset `K7-{version}-win-x64.zip` |
| iOS | Release assets `K7-{version}-ios-sideload.ipa`, `apps.json` |
| Linux | Release asset `K7-{version}-linux-x64.flatpak` |

### Linux Flatpak

Release CI packs the same self-contained publish tree (with the libvlc bundle) into a single-file bundle with [`tools/linux/build-flatpak.sh`](../../tools/linux/build-flatpak.sh); manifest, wrapper and desktop files live under [`tools/linux/flatpak/`](../../tools/linux/flatpak/). App id `com.k7.maui` (Flatpak requires reverse-DNS). The host only needs Flatpak and the GNOME Platform 49 runtime, pulled from Flathub on first install together with its `codecs-extra` extension (H.264 / AAC for WebKitGTK HLS; `ffmpeg-full` and `openh264` no longer exist on freedesktop 25.08).

It is the only Linux package. The `.deb` and the `.tar.gz` that shipped the same publish tree were dropped: they bundled libvlc but depended on the host GTK4, WebKitGTK and GStreamer versions (Ubuntu 24.04 in practice), and the HLS player behaved differently per host WebKitGTK, which made them impossible to test from one machine. The publish tree can still be run directly for development on a GTK4 / WebKitGTK 6.0 host (`./K7.Clients.MAUI` from the publish folder; `LinuxPackaging` then registers the per-user `k7://` handler), but that is a developer workflow, not a shipped package. A bundle does not self-update: users install the new release's `.flatpak` the same way (a self-hosted Flatpak repository would enable `flatpak update`).

```bash
flatpak install --user ./K7-*-linux-x64.flatpak
flatpak run com.k7.maui 2>&1 | tee /tmp/k7.log
```

What the sandbox changes compared with running the publish tree directly on a GTK4 host, all handled by the wrapper (`/app/bin/k7`) or the manifest:

- WebKit's nested bubblewrap sandbox cannot start inside Flatpak: the wrapper exports `K7_WEBKIT_DISABLE_SANDBOX=1`.
- libvlc's HTTP access asks the `proxy` helper (libproxy) for every URL; the runtime one may hand back a proxy for the loopback `VlcAuthProxy`, so `/app/bin/proxy` answers `direct://` and is first on `PATH`.
- The GNOME runtime has no `libbz2.so.1.0` soname and no `libbsd` / `libmd`: `bundle-libvlc.sh` ships them. It ships no `libva*` (the runtime GStreamer needs its own, newer libva).
- The wrapper selects the GSK GL renderer (`GSK_RENDERER=ngl`): the runtime GTK defaults to Vulkan, which aborts on live window resize on software Vulkan (Hyper-V, WSLg, xrdp guests). `GSK_RENDERER=cairo` is the slow but safest override if GL misbehaves. Under WSL (kernel banner, `/mnt/wslg` is not mounted in the sandbox) it also switches WebKit to its software path (`WEBKIT_DISABLE_DMABUF_RENDERER=1`); on other machines, virtual or not, the DMA-BUF renderer must stay on: disabling it on a Hyper-V guest left Video.js HLS on an endless spinner.
- libvlc's own HTTP module cannot connect to the loopback proxy inside the sandbox (root cause unidentified: resolution succeeds, the connect fails before any packet reaches the listener, with or without TCP Fast Open). Linux Direct Play therefore feeds libvlc through media callbacks (`LinuxHttpRangeMediaInput`, .NET HTTP Range requests; the bundle ships `access/libimem_plugin.so`). `K7_VLC_ACCESS=http` selects the libvlc HTTP module again for comparison.
- Per-user `k7://` registration is skipped (`LinuxPackaging.IsFlatpak`): the exported desktop entry already carries `MimeType=x-scheme-handler/k7`.

Not done on purpose: no `WEBKIT_DISABLE_COMPOSITING_MODE` (it breaks MSE / HLS), no software GL or renderer overrides, no Flathub submission (prebuilt bundle only). Local build on Ubuntu 24.04 after `dotnet publish ... -o /tmp/k7-linux` with the libvlc bundle in place:

```bash
sudo apt install flatpak flatpak-builder
bash tools/linux/build-flatpak.sh /tmp/k7-linux 1.16.0 /tmp/K7-1.16.0-linux-x64.flatpak
```

On WSL keep the publish dir and the output under `/tmp` (flatpak-builder wants one filesystem).

From the Windows dev machine, do not run `flatpak-builder` on the host and do not call `bash` from PowerShell (that `bash` is a broken WSL relay). Cross-publish here, then pack in a privileged Ubuntu 24.04 container:

```bash
dotnet publish src/Clients/MAUI/K7.Clients.MAUI.csproj -f net11.0 -c Release -r linux-x64 --self-contained true -p:K7PublishPlatform=linux -p:Version=1.18.0 -o artifacts/k7-linux
docker run -d --name k7-flatpak --privileged -v "%CD%:/src" -w /src ubuntu:24.04 sleep infinity
```

Use the version from `Directory.Build.props`. Restore LibMan in `src/Clients/Shared/UI` first when `wwwroot/dist` is missing. `src/Clients/MAUI/libvlc/linux-x64/libvlc.so.12` must already be there, or run `tools/linux/bundle-libvlc.sh` in the container. Do not set `K7_FLATPAK_ALLOW_NO_VLC`.

In the container, install `flatpak`, `flatpak-builder`, `ca-certificates`, and `dbus`. `flatpak --user` as root needs `XDG_RUNTIME_DIR=/tmp/runtime-root` (mode 700) and a session bus at `/tmp/dbus-session.sock`. Install `org.gnome.Platform//49` and `org.gnome.Sdk//49` from Flathub (a new container downloads them again). Shell files copied from Windows must be UTF-8 without BOM and LF. Windows PowerShell 5 cannot write that encoding with `Set-Content`.

Then `bash /src/tools/linux/build-flatpak.sh /src/artifacts/k7-linux 1.18.0 /tmp/K7-1.18.0-linux-x64.flatpak`. The script copies the publish tree onto the container disk before `flatpak-builder`. Leave its checks in place, including `K7.Clients.Shared.UI.styles.css` (Release fingerprints the scoped bundle and the GTK host only serves the stable name `index.html` requests). Copy the bundle out with `docker cp` to `C:\Users\Kaybi\Documents\K7-<version>-linux-x64.flatpak`.
### Linux libvlc bundle

Windows ships libvlc 4 through the `VideoLAN.LibVLC.Windows` NuGet (copied to `libvlc/win-x64`). No such package exists for Linux, and distros only ship VLC 3, so the Linux job builds the bundle itself with [`tools/linux/bundle-libvlc.sh`](../../tools/linux/bundle-libvlc.sh):

1. Downloads the VideoLAN `vlc` snap from its edge channel (nightly VLC 4, base core24), pinned by revision and SHA-256 (`VLC_SNAP_REVISION` / `VLC_SNAP_SHA256` at the top of the script).
2. Extracts `libvlc.so.12`, `libvlccore.so.9`, `libvlc_pulse` and the plugin subset K7 uses (file and HTTP input, demuxers, avcodec and the other decoders, packetizers, audio filters and mixers, Pulse output, software chroma converters, deinterlace and scale filters, the vmem video output). Encoders, hardware decoders, subtitle renderers and network protocols K7 never plays through libvlc are dropped.
3. The snap links those plugins against Ubuntu 24.04 libraries it does not contain (ffmpeg 6.1, dav1d, libmatroska, libva). The script resolves them with `ldd` on the runner (`vlc-plugin-base` is installed as a dependency magnet) and copies them to `lib/`. Libraries every GTK4 / WebKitGTK desktop and the GNOME runtime already have stay on the host (`HOST_LIBS` in the script). `libxml2.so.2` is private as well: newer distributions only ship that soname inside `libxml2-16`.
4. Writes `BUNDLE.txt` (VLC version, plugins, private and host libraries) and fails if anything is left unresolved.

The output lands in `src/Clients/MAUI/libvlc/linux-x64` (gitignored). `K7CopyLibVlcLinuxNatives` / `K7PublishLibVlcLinuxNatives` copy it next to the app. At run time `LinuxLibVlcBundle` finds it (or `K7_LIBVLC_DIR`) and `LinuxVlcVideoPlayer` loads the private libraries and libvlccore by full path before libvlc, then sets `VLC_PLUGIN_PATH`. Without the directory the client still runs and uses a system VLC 4 when there is one.

### Android NativeAOT check

Release Android is NativeAOT (see [Developing](developing.md)). Reflection that was not compiled ahead of time builds fine and only fails on the device, so run the tour on a real device:

- before a release;
- after adding or bumping a .NET package the client UI uses: a Blazor component library such as Blazor-ApexCharts, `Microsoft.AspNetCore.Components.*`, MAUI, CommunityToolkit, `System.Text.Json`;
- after adding a JS interop call that passes a new shape (an enum, a nullable, an array of structs, a struct property).

A JS-only library, served from `wwwroot` with no .NET package, does not need it.

Build the APK with `-p:K7MibcLaunch=true -p:K7TraceExceptions=true`, install it, let `AotProfileTour` run to `AotProfileTour-done`, and read `adb logcat -s K7-Error K7-Trace`. A `Reflection_InsufficientMetadata_EdbNeeded` line names the instantiation to add to `src/Clients/MAUI/Platforms/Android/NativeAot.rd.xml`. Reinstall a normal build afterwards: the `K7MibcLaunch` APK starts the tour on every launch. The tour does not reach Android Auto or Cast: check those by hand when their code or packages change.

#### In CI

**Android NativeAOT check** (`.github/workflows/android-aot-check.yml`) runs the same tour on an emulator:

1. A Windows job publishes the release APK with the `client-release.yml` flags, plus `-p:K7MibcLaunch=true -p:K7TraceExceptions=true`, `-p:K7AndroidRids=android-x64` (the emulator architecture; the metadata does not depend on it) and `-p:K7TourServer=https://k7.kaybi.dev`. It is signed with the debug key and kept 3 days as an artifact, never shipped.
2. A Linux job boots an API 34 x86_64 emulator with KVM, installs the APK and waits up to 30 minutes for `AotProfileTour-done` (`tools/android/run-aot-tour.sh`).
3. `tools/android/aot-check-report.py` fails the check when the tour does not finish (timeout or crash), on any `Reflection_InsufficientMetadata_EdbNeeded` line, and on any `K7-Error` line.

`K7TourServer` bakes `K7_TOUR_SERVER` into the APK. With it set, the app saves that server instead of showing the setup page and signs in by itself. How depends on `K7TourSignIn`:

- `account` (when the repository has the `K7_TOUR_PASSWORD` secret): the welcome page opens the device link and logs its code as the `TourServer-device-code-<code>` marker. `tools/android/approve-device-code.py` reads it from logcat, signs in on the server's `/sign-in` page with the `K7_TOUR_USERNAME` and `K7_TOUR_PASSWORD` secrets, and approves the code on `/connect/verify`, as a person would on `/link`. No credential goes into the APK or the artifacts.
- `guest` (no secret, such as a PR from a fork): the welcome page signs in as guest. The tour then sees what a guest sees: admin pages and some account settings are not covered.

The tour account is a dedicated local account on the demo, kept for this check: User role: the tour then reaches every page but the admin ones (`/users`, `/sessions`), and an exposed secret gives no admin right on the demo. No two-factor authentication: the script cannot answer it. The tour plays a movie, an episode and an album and opens menus, so its history and continue watching change on every run; it changes no setting. To set it up once: create the account on the demo, then add the repository secrets `K7_TOUR_USERNAME` and `K7_TOUR_PASSWORD`. Changing the password means updating the secret.

The check needs the demo server up, with guest login on for the guest mode.

When the check fails, the job summary says why. For missing metadata it lists each instantiation and drafts the `<Type>` entries to paste into `NativeAot.rd.xml`, grouped by `<Assembly>`. Assembly names come from the build; check any `CHECK-ASSEMBLY` placeholder. The `android-aot-check-logcat` artifact holds the K7 lines, the full logcat, the install output and a screenshot of the last screen.

Only the emulator gets a second attempt: a boot or adb failure, or the emulator dying during the tour (adb loses the device, logcat stops, result `emulator-lost`). A tour that fails in the app (crash, missing metadata, timeout) is never retried.

It runs on pull requests that change `Directory.Packages.props`, `Directory.Build.props`, `global.json`, `src/Clients/**`, `src/Shared/K7.Shared/**` or the check itself, which covers Renovate NuGet bumps and PRs labeled `clients`. A first **Tour scope** job then skips the build and the tour when the PR cannot change the APK (`tools/android/aot-check-scope.py`, reasons in its job summary): it tours when client files change, or when `Directory.Packages.props` bumps a package a client project references (the MAUI project and the projects it references), a transitive pin no project references, or anything besides package versions. A bump of a package only server or test projects reference is skipped, so Scalar, test packages or Docker images cost no tour. Its gap: such a package the app also gets through another package is pinned for the app as well (transitive pinning), and goes untested. Adding the `clients` label to a PR runs the tour again, whatever the scope says. `workflow_dispatch` runs it on any branch, against another server if needed (the account secrets must work there, else guest login must be on). It takes about 30 minutes (15 to 20 for the build, about 10 on the emulator).

### Android signing

Prefer repository secrets so APK updates keep a stable signature:

| Secret | Purpose |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | Base64-encoded `.keystore` / `.jks` |
| `ANDROID_KEYSTORE_PASSWORD` | Keystore password |
| `ANDROID_KEY_ALIAS` | Key alias |
| `ANDROID_KEY_PASSWORD` | Key password (defaults to store password if unset) |
| `RENOVATE_APP_PRIVATE_KEY` | Private key of the Renovate GitHub App, with the repository variable `RENOVATE_APP_CLIENT_ID` (see [Developing - Dependency updates](developing.md#dependency-updates)) |
| `K7_TOUR_USERNAME`, `K7_TOUR_PASSWORD` | Dedicated account of the [Android NativeAOT check](#in-ci) on the demo server. Without them the check tours as guest |

If secrets are missing, CI generates an ephemeral keystore (sideload only; signature changes each run).

### Store submission

**store-release** (`.github/workflows/store-release.yml`) sends the Android client to Google Play and the Amazon Appstore. It runs when a release is **published**, never on a draft: a draft can still be re-tagged and its assets rebuilt, a published release is immutable. Prereleases are skipped, because `1.18.0-rc1` and `1.18.0` share one `versionCode`.

| Store | What is sent | Result |
|---|---|---|
| Google Play | An AAB built from the published tag (Play does not take APKs). It is not attached to the GitHub release; it is kept 14 days as the `android-aab` workflow artifact. | Production track, 100% rollout |
| Amazon Appstore | The `K7-{version}-android.apk` asset of the published release, unchanged | Edit committed, submitted for review |

Release notes on both stores are the GitHub release URL, in every language of the store listing.

Secrets, on top of the `ANDROID_KEYSTORE_*` ones (required here, there is no ephemeral keystore fallback):

| Secret | Purpose |
|---|---|
| `GOOGLE_PLAY_SERVICE_ACCOUNT_JSON` | JSON key of a Google Cloud service account invited in the Play Console with the release permission on the app |
| `AMAZON_APPSTORE_CLIENT_ID` | Client ID of the security profile attached to the App Submission API |
| `AMAZON_APPSTORE_CLIENT_SECRET` | Client secret of that security profile |
| `AMAZON_APPSTORE_APP_ID` | App ID shown in the Amazon Developer Console |

On a published release, a store whose secrets are missing is skipped with a notice, so the workflow stays green until the store accounts exist.

To stop the automatic submission to one store, set its repository variable to `false` (Settings -> Secrets and variables -> Actions -> Variables). Unset or any other value means enabled. A manual run ignores the variables, so a disabled store can still be fed on demand.

| Variable | Store |
|---|---|
| `STORE_RELEASE_GOOGLE_PLAY` | Google Play |
| `STORE_RELEASE_AMAZON` | Amazon Appstore |

```bash
gh variable set STORE_RELEASE_AMAZON --body false   # off
gh variable delete STORE_RELEASE_AMAZON             # back on
```

One-time setup, by hand:

- Create the app in each console (listing, screenshots, content declarations) and upload a first binary there. The APIs only update an existing app.
- Google Play: when enrolling in Play App Signing, provide the existing keystore as the app signing key. With a Google-generated key the Play build and the GitHub APK carry different signatures and cannot update each other.
- The package name `com.k7.maui` is permanent once the app exists on a store.

Replay a failed submission with the published tag, for one store or both:

```bash
gh workflow run store-release.yml -f tag=vX.Y.Z -f store=google-play   # or amazon, or all
```

Replays are safe:

- Google Play: a `versionCode` Google already received is not uploaded again, it is only put on the production track. A version already live is left alone. If the upload itself keeps failing, download the `android-aab` artifact and upload it in the Play Console.
- Amazon: only one edit can be open per app, so an edit left by a failed run is reused. Changes made to that edit in the console are submitted with it. A version already live is left alone. HTTP 412 on edit creation means a version is still in review.
- A version rejected by store review cannot be replayed: a `versionCode` is consumed once a store has it, so cut a new patch release.

## Labels

### Changelog (required on PRs)

`pr-label-check.yml` requires at least one of: `breaking-change`, `enhancement`, `bug`, `chore`, `documentation`, `skip-changelog`.

### Path labels (automatic)

`.github/labeler.yml` via `label-pr.yml`: `server`, `clients`, `ci`, `tests`, etc. release-drafter also autolabels from Conventional Commit prefixes.

## Docker images

| Item | Value |
|---|---|
| Server image | `ghcr.io/kaybi-gh/k7` (`Dockerfile`) |
| Import image | `ghcr.io/kaybi-gh/k7-import` (`tools/K7.Import/Dockerfile`) |
| Trigger | Published GitHub Release |
| Build arg | `APP_VERSION` -> `dotnet publish -p:Version=...` |

Post-push Trivy scan (`docker-release`) is best-effort: the step uses `continue-on-error` so a flaky Trivy binary install does not fail the release after the image is already on GHCR. Treat scan failures as advisory and re-run or scan locally if needed.

Operator upgrade notes: [Install - Upgrades](../pages/admin/upgrade.md).

### Unraid template

The Unraid Community Applications template lives in a separate repository: [kaybi-gh/unraid-templates](https://github.com/kaybi-gh/unraid-templates) (`templates/k7.xml`). It pulls `ghcr.io/kaybi-gh/k7:latest`, so a normal release needs nothing there.

Update the template in the same release when the container contract changes:

- a new required environment variable, or a renamed or removed one that the template sets (`Database__*`, `Security__*`, `Paths__*`, `PUID` / `PGID`, `K7_SETUP_TOKEN`, `BaseUrl`);
- a changed port, container path (`/data`, `/media`) or default value;
- a new dependency, or a new requirement on Postgres (major version, extension, volume path).

Also check the setup guide in that repository's README. Community Applications picks up the change from `main` within a few hours; no new submission is needed.

Contributors do not cut releases from a PR - focus on correct labels and commit titles so draft notes stay accurate.

## Demo media and screenshots

### Demo media

[`tools/K7.Demo`](../../tools/K7.Demo/README.md) downloads sample movies, series, and music (free licenses, about 4.2 GB). Useful for local demos and screenshot capture.

```bash
dotnet run --project tools/K7.Demo -- media --media /path/to/media
```

[`download-demo-media.sh`](../../tools/K7.Demo/download-demo-media.sh) does the same on a server without the .NET SDK (`bash`, `curl`, `jq`; default `MEDIA_ROOT=/k7/media`). Point a K7 library at that folder and scan.

### Screenshots

The pictures of the app live in [`site/src/captures/`](../../site/src/captures/). The website, the documentation and the README share them. The same tool takes them all, in both languages, from a throwaway local server:

```bash
dotnet run --project tools/K7.Demo -- site
dotnet run --project tools/K7.Demo -- showcase
```

One picture at a time, new pictures and store listings: [`tools/K7.Demo/README.md`](../../tools/K7.Demo/README.md).
