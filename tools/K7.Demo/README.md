# Screenshots

One C# tool, run with `dotnet run`. It takes the captures of the README gallery and of the store listings, from the live demo or another server.

```bash
dotnet run --project tools/K7.Demo -- --help
```

| Command | What it does |
| --- | --- |
| `capture` | Captures of the README gallery, in [`screenshots/`](../../screenshots/) |
| `play` | Captures and images of the store listings, in `screenshots/play/` (not tracked) |
| `showcase` | `movie-showcase-devices.png`, from the existing captures |

Playwright downloads its own Chromium the first time.

## Which server

The captures come from the live demo as a guest. Captures marked `"admin": true` are then left out.

```bash
dotnet run --project tools/K7.Demo -- capture --url https://k7.example.com --user alex
```

The password is read from `K7_DEMO_PASSWORD`. Without `--user`, the Guest account must be active on that server.

## Choose what is captured

[`screenshots.config.json`](screenshots.config.json) holds the profiles and the captures.

```bash
dotnet run --project tools/K7.Demo -- capture --profiles desktop mobile
dotnet run --project tools/K7.Demo -- capture --files home-tv.png --output some/folder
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
dotnet run --project tools/K7.Demo -- play
dotnet run --project tools/K7.Demo -- play --only listing   # listing, feature, banner or icon, from the existing captures
```

The settings are in [`playstore.config.json`](playstore.config.json). Phone captures are about 1080x1920, TV ones 1920x1080, in English and in French (`fr-FR/`). Upload:

- `listing/<locale>/phone-NN-*.jpg` and `tv-NN-*.jpg`, in their order. Captions and order are under `listing`; a locale's `tvCaptions` replaces a phone caption on TV;
- `icon.png` (512x512), `feature-graphic.png` (1024x500) and `tv-banner.png` (1280x720).

Store captures avoid trademarked characters (no Superman series): Google Play can reject a listing on intellectual property grounds even for public-domain works.

## Device showcase

```bash
dotnet run --project tools/K7.Demo -- showcase
```

`--background` is `transparent` (default), `fade` or `solid`; `--padding` is the margin around the devices (32).
