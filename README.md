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

**[Overview](https://about.k7.kaybi.dev)** | **[Documentation](https://about.k7.kaybi.dev/docs)** | **[Demo](https://k7.kaybi.dev)** (guest account only) | **[Screenshots](https://about.k7.kaybi.dev/docs/screenshots.html)**

![K7 on TV, desktop, and mobile](site/src/captures/devices.png)

## Quick start

With Docker, `docker-compose.yaml` and `.env.example` from this repository:

```bash
cp .env.example .env   # set POSTGRES_PASSWORD and SECURITY__APIKEYS__HASHSECRET
docker compose up -d
```

Open `http://localhost:7080`. The [install guide](https://about.k7.kaybi.dev/docs/quick-start.html) explains each step, and there is one for [Unraid and Kubernetes](https://about.k7.kaybi.dev/docs/platforms.html).

## Community

This project was built for my own specific needs. While I think it could benefit some people, making it free and open source does not mean I will work on every feature request.

- **Something is broken**: open an [issue](https://github.com/kaybi-gh/K7/issues). For a security flaw, see [SECURITY.md](SECURITY.md).
- **An idea or a question**: start a [discussion](https://github.com/kaybi-gh/K7/discussions).
- **You want to contribute**: read [CONTRIBUTING.md](CONTRIBUTING.md) first. Opening a pull request does not guarantee a merge.

Be respectful and constructive, harassment and bad-faith behavior are not tolerated.

## Support

While a simple thank you is more than enough, I do accept donations. If K7 is useful to you and you feel like chipping in, the **Sponsor** button on this repository is the simplest way to do that.

K7 also relies on the projects and communities below, and many of them welcome donations too.

## Special thanks

K7 would not exist without the work of these projects and communities. The About page of the app has the full list.

**Software**

- [FFmpeg](https://ffmpeg.org) - transcoding and media processing
- [LibVLC](https://www.videolan.org/vlc/libvlc.html) - video playback on Windows and Linux
- [OpenIddict](https://github.com/openiddict/openiddict-core) - authentication and OIDC
- [TagLibSharp](https://github.com/mono/taglib-sharp) - reading and writing media tags
- [Chromaprint](https://acoustid.org/chromaprint) - detecting the intros and credits of series
- [AudioMuse AI](https://github.com/NeptuneHub/AudioMuse-AI) - optional music intelligence
- [Phosphor Icons](https://phosphoricons.com) - UI icons

**Metadata**

- [TMDb](https://www.themoviedb.org) - movies, series and people
- [TheTVDB](https://www.thetvdb.com) - series and episode numbering
- [MusicBrainz](https://musicbrainz.org) - artists, albums and tracks
- [LRCLIB](https://lrclib.net) - song lyrics
- [Wikimedia Commons](https://commons.wikimedia.org), [Wikidata](https://www.wikidata.org) and [Wikipedia](https://www.wikipedia.org) - pictures and biographies of artists

## License

K7 is licensed under the [GNU Affero General Public License v3.0](LICENSE) (AGPL-3.0). If you modify K7 and provide it over a network, you must share your changes under the same license. Please also give your version [another name and another logo](https://about.k7.kaybi.dev/docs/brand.html).
