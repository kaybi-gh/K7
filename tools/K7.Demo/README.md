# Demo media, local demo server and screenshots

One C# tool, run with `dotnet run`. It takes the pictures of the website, of the documentation and of the store listings, from a throwaway local server filled with free media.

```bash
dotnet run --project tools/K7.Demo -- --help
```

| Command | What it does |
| --- | --- |
| `site` | Pictures of the website and of the documentation, French and English, in [`site/src/captures/`](../../site/src/captures/) |
| `drawings` | Made-up posters and covers of the landing page, in [`site/src/img/`](../../site/src/img/) |
| `showcase` | `devices.png`, the picture of the README, from the pictures of the site |
| `play` | Captures and images of the store listings, in `tools/K7.Demo/play/` (not tracked) |
| `server` | The local demo server, to browse it by hand |
| `media` | Only downloads the demo media |

Playwright downloads its own Chromium the first time.

## The site

```bash
dotnet run --project tools/K7.Demo -- site
dotnet run --project tools/K7.Demo -- showcase
```

About 80 pictures in a few minutes, from the code of the working copy. Look at the result with `git diff` before a commit: a picture that did not change may still differ by a few pixels.

To work on one picture, leave a server open and take only that one, in seconds:

```bash
dotnet run --project tools/K7.Demo -- server
dotnet run --project tools/K7.Demo -- site --running --files look-home-1 request
```

- [`Site/SiteShots.cs`](Site/SiteShots.cs) lists the pictures: the page, the clicks to get there and the part to keep. The name is the one of the file, without its language.
- [`Site/Fiction.cs`](Site/Fiction.cs) is the made-up library of the site. It answers in place of the server, in the browser of the captures only. Its drawings are in [`fiction/pictures/`](fiction/pictures/), with a `-fr` and an `-en` file when there are words on them.
- A new title needs `poster-*.svg` and `back-*.svg`, then an entry in `Fiction.cs`.

The titles of the drawings use Bahnschrift and Georgia, two fonts of Windows: take the pictures from there.

## Device showcase

```bash
dotnet run --project tools/K7.Demo -- showcase
```

`--background` is `transparent` (default), `fade` or `solid`; `--padding` is the margin around the devices (32).

## The local server

It signs in as an administrator: admin pages, history and requests included. No Docker and no Postgres: the server uses SQLite, on `https://localhost:7791` only.

It needs `ffmpeg` and `ffprobe`: in the `PATH`, in the folder of `Paths:FFMpegBinaryFolder` of your `appsettings.Development.json`, or in the one of `K7_FFMPEG_DIR`. The ASP.NET Core development certificate must exist (`dotnet dev-certs https`).

What a run does:

1. **Build** the server in `tools/K7.Demo/.local/build`, so a server open in the IDE is not in the way.
2. **Snapshot**, the first time only: download the media (about 4.2 GB, in `demo-media/`), scan them for real and keep the database, the artwork and the account in `.local/snapshot`.
3. **Restore** a copy of the snapshot in `.local/run` and start the server. New migrations apply to that copy.
4. **Seed** the activity: two more accounts, devices, history, reviews and requests, with dates counted back from today. See [`Local/DemoSeeder.cs`](Local/DemoSeeder.cs).
5. **Capture**, then stop the server.

`--rebuild` scans again, for example after a change to [`demo-media.json`](demo-media.json) or to what a scan stores. `--media <folder>` uses another folder; the snapshot keeps the path, so pass `--rebuild` with it. The log of the server is `.local/server.log`.

`server` does the same and stays open. The account and its generated password are in `.local/run/account.json`.

## Store listings

```bash
dotnet run --project tools/K7.Demo -- play --local
dotnet run --project tools/K7.Demo -- play --only listing   # listing, feature, banner or icon, from the existing captures
```

The settings are in [`playstore.config.json`](playstore.config.json). Phone captures are about 1080x1920, TV ones 1920x1080, in English and in French (`fr-FR/`). Upload:

- `listing/<locale>/phone-NN-*.jpg` and `tv-NN-*.jpg`, in their order. Captions and order are under `listing`; a locale's `tvCaptions` replaces a phone caption on TV;
- `icon.png` (512x512), `feature-graphic.png` (1024x500) and `tv-banner.png` (1280x720).

Store captures avoid trademarked characters (no Superman series): Google Play can reject a listing on intellectual property grounds even for public-domain works. `hiddenSeries` hides them from the account of the local server; on another server, hide them from the account you capture with.

### Choose what is captured

[`playstore.config.json`](playstore.config.json) holds the profiles and the captures.

```bash
dotnet run --project tools/K7.Demo -- play --local --profiles play-phone
dotnet run --project tools/K7.Demo -- play --local --files tv-home.png --output some/folder
```

| Field of a capture | Use |
| --- | --- |
| `path` | Address of the page |
| `resolve` | Finds the page instead, since IDs change on each import: `{ "search": "Sintel", "kind": "movie" }` (`movie`, `series` or `album`) or `{ "category": "MOVIES" }` |
| `waitFor` | CSS selector, or `text=...`, that must show first |
| `clicks`, `keys` | Selectors clicked, then keys pressed as a remote would, for a state with no address |
| `optional` | A failure skips this capture instead of stopping the run |
| `admin` | Needs an account, skipped as a guest |

`culture` on a profile sets the language of the UI. Use the short code (`fr`).

### From another server

Without `--local`, the captures come from the live demo as a guest. Captures marked `"admin": true` are then left out.

```bash
dotnet run --project tools/K7.Demo -- play --url https://k7.example.com --user alex
```

The password is read from `K7_DEMO_PASSWORD`. Without `--user`, the Guest account must be active on that server.
