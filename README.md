<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="branding/logo.svg">
    <img src="branding/logo-on-light.svg" alt="K7" width="160">
  </picture>
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-AGPL--3.0-blue" alt="License: AGPL-3.0"></a>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-11.0-512BD4" alt=".NET 11"></a>
</p>

K7 is a self-hosted media server for movies, series and music, with built-in discovery, requests and federation.

The name comes from the French pronunciation `/ka.sɛt/` *(cassette)*. The idea is to bring back that feeling of a shelf at home: audio tapes, VHS, everything yours and local.

![K7 on TV, desktop, and mobile](screenshots/movie-showcase-devices.png)
More screenshots: [`screenshots/README.md`](screenshots/README.md).

## Demo

Access the live demo [here](https://k7.kaybi.dev). Only guest login is available, so features that require a full account are not accessible.

## Quick start (Docker)

```bash
cp .env.example .env   # set POSTGRES_PASSWORD and SECURITY__APIKEYS__HASHSECRET
docker compose up -d   # pulls ghcr.io/kaybi-gh/k7:latest
```

Open `http://localhost:7080` and complete first-run setup. Install details: [Install K7](docs/pages/admin/quick-start.md).

On Unraid, install **K7** from Community Applications - see [Unraid](docs/pages/admin/platforms.md#unraid).

## Features

**Why K7**
- **Movies, series and music** - one shelf for everything you own locally
- **Federation** - link your server with a friend's to browse and stream each other's libraries without copying a file
- **Discover and request** - find the movies, series and albums you do not have yet and ask for them from the app
- **Same feel on every screen** - one familiar interface from the phone to the TV, nothing to learn twice
- **Yours to shape** - themes, home page, media pages, cards and players are all customizable
- **Private by default** - nothing you do is shared until you decide so
- **Open source (AGPL-3.0)** - your server, your rules, no vendor lock-in

**Clients**
- **Apps** - web, Android phone and TV, and Windows, plus Linux (experimental) and Mac and iOS (untested, no Apple hardware)
- **TV and keyboard navigation** - the whole app works with a TV remote or arrow keys
- **Play on another device** - start or control playback on your TV from your phone, or any device from another
- **Chromecast** - cast video and music to a TV from the web or Android
- **External clients** - OpenSubsonic apps like Symfonium or Feishin, and MPC-HC or MPC-BE on Windows

**Playback**
- **Plays anything** - direct play when the device can, transcoding with hardware acceleration when it cannot
- **Video player** - quality per network, audio and subtitle tracks, intro and outro skip, chapters, seekbar thumbnails and trailers
- **Music player** - synced lyrics, a queue that picks up where you left off, and Android Auto in the car
- **Offline downloads** - take media with you on native apps and sync progress when you are back

**Your library**
- **Playlists and collections** - manual lists, and dynamic playlists that grow with the library, like a mixtape that updates itself
- **History, stats and reviews** - everything you played and what you thought of it
- **Retrospectives** - your year of plays as story slides, to keep or to share
- **Scrobbling** - Last.fm, ListenBrainz, Trakt, and webhooks for Yamtrack, Ryot and others

**Discovery**
- **Taste profile** - the genres, people, artists and decades you come back to the most
- **Discover** - trending, upcoming and picked-for-you titles the server does not have yet
- **Wishes** - keep the titles you want in wish collections
- **Requests** - ask for a movie, a series (whole or by season), an album or an artist, sent to your favorite PVR, and follow the download live
- **Follows** - get the new seasons of a series or the new releases of an artist automatically
- **AudioMuse AI** - optional self-hosted [AudioMuse AI](https://github.com/NeptuneHub/AudioMuse-AI) for mood radios, similar tracks, sonic paths, prompt playlists and natural-language search

**Together**
- **Synced playback** - watch or listen together remotely, as if you were on the same couch
- **Shared profiles** - follow a series as a couple or a family, with merged history and stats
- **Friends' activity** - see the reviews, lists, history and retrospectives your friends share, local or federated
- **Visibility controls** - set apart what you **share** and what you **accept to see**, per content type: nobody, your server, federated servers or specific people
- **Public share links** - share a movie, a series or an album with someone without an account, with password, expiry and access limits

**Customization**
- **Themes** - ten built-in themes, accent color, text size, and your own themes to share
- **Home and navigation** - choose the rows of your home page and pin your shortcuts
- **Media pages and cards** - choose the header and the parts of each page, and how cards look
- **Theme songs** - the theme of a series or movie plays softly while you browse its pages
- **Players** - background, layout and controls of the music and video players
- **Global filters** - hide content you never want to see, across the whole app
- **Server defaults** - the admin sets the defaults, each user can override them

**Administration**
- **Simple to deploy** - Docker Compose or a Helm chart, with Postgres
- **Accounts** - local accounts that work offline at home, optional 2FA, OIDC single sign-on, guest mode, and guardians to sign in a child's TV
- **Access control** - per-library and per-profile restrictions, and per-account rights for requests and sharing
- **Metadata** - TMDb, TheTVDB and MusicBrainz, manually editable with field locks
- **Dashboard and diagnostics** - active streams, background tasks and health at a glance
- **Webhooks** - outgoing notifications with event filters and payload templates
- **Import** - migrate from Plex, Jellyfin, Spotify and more ([tools/K7.Import](tools/K7.Import/README.md))

## Documentation

All guides (users, admins, developers): **[docs/README.md](docs/README.md)**.

## Community

This project was built for my own specific needs. While I think it could benefit some people, making it free and open source does not mean I will work on every feature request.

Contributions are welcome:
- **Issues** - bugs (not security reports; see [SECURITY.md](SECURITY.md))
- **Discussions** - ideas, feature requests, and questions
- **Pull requests** - opening a PR does not guarantee a merge

Please read [CONTRIBUTING.md](CONTRIBUTING.md) for guidelines and to start contributing.

## Code of conduct

Be respectful and constructive. Harassment and bad-faith behavior are not tolerated. Maintainers may close or remove contributions that violate this.

## Support

While a simple thank you is more than enough, I do accept donations. If K7 is useful to you and you feel like chipping in, the **Sponsor** button on this repository is the simplest way to do that.

K7 also relies on many other open source projects and communities listed below, many of them welcome donations too.

## Special thanks

K7 would not exist without the work of many projects and communities, including:

- [FFmpeg](https://ffmpeg.org) - transcoding and media processing
- [LibVLC](https://www.videolan.org/vlc/libvlc.html) - Windows Direct Play video decoding
- [OpenIddict](https://github.com/openiddict/openiddict-core) - authentication and OIDC
- [AudioMuse AI](https://github.com/NeptuneHub/AudioMuse-AI) - optional music intelligence
- [MusicBrainz](https://musicbrainz.org) - music metadata
- [LRCLIB](https://lrclib.net) - song lyrics
- [TMDb](https://www.themoviedb.org) - movie metadata
- [TheTVDB](https://www.thetvdb.com) - TV series metadata
- [Wikimedia Commons](https://commons.wikimedia.org), [Wikidata](https://www.wikidata.org), and [Wikipedia](https://www.wikipedia.org) - artist images and person metadata
- [Chromaprint / AcoustID](https://acoustid.org/chromaprint) - audio fingerprinting
- [TagLibSharp](https://github.com/mono/taglib-sharp) - reading and writing media tags
- [Phosphor Icons](https://phosphoricons.com) - UI icons

See the in-app About page for a fuller list of credits.

## License

K7 is licensed under the [GNU Affero General Public License v3.0](LICENSE) (AGPL-3.0). If you modify K7 and provide it over a network, you must share your changes under the same license.
