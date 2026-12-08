# K7 documentation

Guides for people who **use**, **operate**, or **develop** K7.

## Users

| Guide | Description |
|---|---|
| [Using K7](user/guide.md) | Accounts, clients, playback, customization, privacy, public share links, retrospective, discover and requests, offline, casting, shared profiles, AudioMuse, External clients |

## Administrators

| Guide | Description |
|---|---|
| [Install and run](admin/install.md) | Docker, volumes, first-run, upgrades |
| [Configuration](admin/configuration.md) | Settings, OIDC, reverse proxy, security |
| [Operating](admin/operating.md) | Libraries, memory sizing, transcoding, federation, admin UI |
| [Backup and troubleshooting](admin/backup-and-troubleshooting.md) | Backups, logs, common failures |
| [Import tool](../tools/K7.Import/README.md) | Migrate from Plex / Jellyfin / Spotify / etc. |

## Developers

Start with **[Contributing](../CONTRIBUTING.md)** (setup, style, PRs). Then:

| Guide | Description |
|---|---|
| [Architecture](dev/architecture.md) | Layers, request flow, UI layout |
| [Video playback](dev/video-playback.md) | MAUI native overlay, ExoPlayer on Android, LibVLC Direct / Video.js HLS on Windows, Video.js on Web |
| [Playback bookmarks](dev/playback-bookmarks.md) | Keep Watching, resume position, series next-up |
| [Recommendations](dev/recommendations.md) | Sources, merging, taste profile |
| [Public share links](dev/public-shares.md) | Anonymous access to one media: scope, visitor authentication, containment |
| [Discovery](dev/discovery.md) | Titles outside the catalog: wish collections, requests, Radarr, Sonarr and Lidarr |
| [Retrospective](dev/retrospective.md) | Review of a year of plays: computation, readers, redaction, public links |
| [Design](dev/design.md) | UI constraints, tokens, anti-patterns |
| [Developing](dev/developing.md) | Clients, DesignSystem, localization, API, testing, Renovate |
| [Releasing](dev/releasing.md) | Tags, Docker image, demo media, screenshots |
| [AGENTS.md](../AGENTS.md) | Agent / Copilot instructions |
