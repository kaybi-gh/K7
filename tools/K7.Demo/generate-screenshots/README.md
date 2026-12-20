# Screenshot capture

Playwright scripts to capture UI screenshots from the live demo for the README gallery.

Output: [`screenshots/`](../../../screenshots/) at the repository root.

## Setup

```bash
cd tools/K7.Demo/generate-screenshots
npm install
npx playwright install chromium
```

## Capture all screenshots

```bash
npm run capture
```

Configuration: [`screenshots.config.json`](screenshots.config.json) (demo URL, device profiles, captures).

Media detail / library list captures should use **`resolve`** instead of hard-coded IDs (IDs change on re-import):

```json
{ "resolve": { "search": "Sintel", "kind": "movie" } }
{ "resolve": { "category": "MOVIES" } }
```

`kind`: `movie` | `series` | `album`. Resolution uses `GET /api/medias?SearchText=...` (or `/api/search`), or clicks an Explore category card.

### Capture a subset

```powershell
# One or more profiles
$env:K7_SCREENSHOTS_PROFILES = "desktop,mobile"
$env:K7_SCREENSHOTS_FILES = "movie-detail-sintel-desktop.png,movie-detail-sintel-mobile.png"
npm run capture
```

## Play Store assets

Writes phone screenshots, Android TV screenshots, the 512x512 icon, and the 1024x500 feature graphic to [`screenshots/play/`](../../../screenshots/play/). Phone shots use a Pixel viewport (412x732 at 2.625x, about 1080x1920). TV shots are 1920x1080. The feature graphic sets the logo beside the TV home and the phone music player. The README gallery is left unchanged.

```bash
npm run play
```

Phone captures are taken in English (`phone-*.png`) and in French (`fr-FR/phone-*.png`). A profile's `culture` sets the UI language through the `BlazorCulture` key and the `.AspNetCore.Culture` cookie. A capture's `clicks` lists selectors clicked in order before the shot, for a state with no URL of its own (the music captures start the album and open the full player). Its `keys` lists key presses sent after that, as a remote would (the TV home moves the focus to Sprite Fright).

The phone listing uses the captioned shots in `listing/<locale>/phone-NN-*.jpg` (1080x1920 JPEG, no alpha), in their numbered order. Captions and order live under `listing` in [`playstore.config.json`](playstore.config.json). The Android TV listing uses `listing/<locale>/tv-NN-*.jpg` (1920x1080), set by `listing.tv`; it reuses the phone captions unless a locale's `tvCaptions` overrides one. Upload also `icon.png`, `feature-graphic.png`, and `tv-banner.png` (1280x720).

Rebuild the captioned shots from existing captures only:

```bash
node playstore.mjs --listing-only
node playstore.mjs --feature-only   # the feature graphic only
```

Store captures avoid trademarked characters (no Superman series): Google Play can reject a listing on intellectual property grounds even for public-domain works.

## Device showcase composite

Builds `screenshots/movie-showcase-devices.png` from existing captures (TV home, Sintel on laptop and phone):

```bash
npm run composite:movie
```

Background modes (`K7_SHOWCASE_BACKGROUND`):

| Value | Effect |
| --- | --- |
| `transparent` | Fully transparent PNG (default) |
| `fade` | Soft radial fade to transparent |
| `solid` | Solid `#10141b` background |

Optional: `K7_SHOWCASE_PADDING=32` (crop margin around devices, default 32).

## Profiles

| Profile | Viewport / device | Notes |
| --- | --- | --- |
| `desktop` | 1440x900 | Default browser layout |
| `tv` | 1920x1080 | Couch mode (`platform-tv` + `getParsedUserAgent` override) |
| `mobile` | 412x915 @2x (824x1830 PNG) | Pixel 8/9 viewport, bottom navigation layout |

Guest login is enabled by default against `https://k7.kaybi.dev`.
