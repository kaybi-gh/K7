# Demo media, local demo server and screenshots

One C# tool, run with `dotnet run`. It takes the captures of the README gallery and of the store listings, from the live demo or from a throwaway local server filled with free media.

```bash
dotnet run --project tools/K7.Demo -- --help
```

| Command | What it does |
| --- | --- |
| `capture` | Captures of the README gallery, in [`screenshots/`](../../screenshots/) |
| `play` | Captures and images of the store listings, in `screenshots/play/` (not tracked) |
| `showcase` | `movie-showcase-devices.png`, from the existing captures |
| `server` | The local demo server, to browse it by hand |
| `media` | Only downloads the demo media |

Playwright downloads its own Chromium the first time.

## From a local server (recommended)

```bash
dotnet run --project tools/K7.Demo -- capture --local
```

The captures then show the code of the working copy, signed in as an administrator: admin pages, history and requests included. No Docker and no Postgres: the server uses SQLite, on `https://localhost:7791` only.

It needs `ffmpeg` and `ffprobe`: in the `PATH`, in the folder of `Paths:FFMpegBinaryFolder` of your `appsettings.Development.json`, or in the one of `K7_FFMPEG_DIR`. The ASP.NET Core development certificate must exist (`dotnet dev-certs https`).

What a run does:

1. **Build** the server in `tools/K7.Demo/.local/build`, so a server open in the IDE is not in the way.
2. **Snapshot**, the first time only: download the media (about 4.2 GB, in `demo-media/`), scan them for real and keep the database, the artwork and the account in `.local/snapshot`.
3. **Restore** a copy of the snapshot in `.local/run` and start the server. New migrations apply to that copy.
4. **Seed** the activity: two more accounts, devices, history, reviews and requests, with dates counted back from today. See [`Local/DemoSeeder.cs`](Local/DemoSeeder.cs).
5. **Capture**, then stop the server.

`--rebuild` scans again, for example after a change to [`demo-media.json`](demo-media.json) or to what a scan stores. `--media <folder>` uses another folder; the snapshot keeps the path, so pass `--rebuild` with it. The log of the server is `.local/server.log`.

`server` does the same and stays open. The account and its generated password are in `.local/run/account.json`.

## From another server

Without `--local`, the captures come from the live demo as a guest. Captures marked `"admin": true` are then left out.

```bash
dotnet run --project tools/K7.Demo -- capture --url https://k7.example.com --user alex
```

The password is read from `K7_DEMO_PASSWORD`. Without `--user`, the Guest account must be active on that server.

## Choose what is captured

[`screenshots.config.json`](screenshots.config.json) holds the profiles and the captures.

```bash
dotnet run --project tools/K7.Demo -- capture --local --profiles desktop mobile
dotnet run --project tools/K7.Demo -- capture --local --files home-tv.png --output some/folder
```

| Field of a capture | Use |
| --- | --- |
| `path` | Address of the page |
| `resolve` | Finds the page instead, since IDs change on each import: `{ "search": "Sintel", "kind": "movie" }` (`movie`, `series` or `album`) or `{ "category": "MOVIES" }` |
| `waitFor` | CSS selector, or `text=...`, that must show first |
| `clicks`, `keys` | Selectors clicked, then keys pressed as a remote would, for a state with no address |
| `optional` | A failure skips this capture instead of stopping the run |
| `admin` | Needs an account, skipped as a guest |

| Profile | Viewport | Notes |
| --- | --- | --- |
| `desktop` | 1440x900 | Default layout |
| `tv` | 1920x1080 | Couch layout (`platform: tv`) |
| `mobile` | 412x915 at 2x | Pixel viewport, bottom navigation |

`culture` on a profile sets the language of the UI. Use the short code (`fr`).

## Store listings

```bash
dotnet run --project tools/K7.Demo -- play --local
dotnet run --project tools/K7.Demo -- play --only listing   # listing, feature, banner or icon, from the existing captures
```

The settings are in [`playstore.config.json`](playstore.config.json). Phone captures are about 1080x1920, TV ones 1920x1080, in English and in French (`fr-FR/`). Upload:

- `listing/<locale>/phone-NN-*.jpg` and `tv-NN-*.jpg`, in their order. Captions and order are under `listing`; a locale's `tvCaptions` replaces a phone caption on TV;
- `icon.png` (512x512), `feature-graphic.png` (1024x500) and `tv-banner.png` (1280x720).

Store captures avoid trademarked characters (no Superman series): Google Play can reject a listing on intellectual property grounds even for public-domain works. `hiddenSeries` hides them from the account of the local server; on another server, hide them from the account you capture with.

## Device showcase

```bash
dotnet run --project tools/K7.Demo -- showcase
```

`--background` is `transparent` (default), `fade` or `solid`; `--padding` is the margin around the devices (32).
