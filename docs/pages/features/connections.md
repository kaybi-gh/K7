# Connected services

K7 can exchange data with external services. All of them are optional.

## Supported services

| Service | Role |
|---|---|
| **Radarr, Sonarr, Lidarr** | Search and download of requested titles |
| **AudioMuse AI** | Analysis of the sound of the music, for radios, searches and playlists |
| **OpenSubsonic apps** | Playback of the music in Symfonium, Feishin and others |
| **Last.fm, ListenBrainz, Trakt, BetaSeries** | [Scrobbling](scrobble.md) |
| **Discord, Telegram, ntfy and others** | [Notifications](alerts.md) |
| **OpenID Connect** | [Sign-in](sign-in.md) with an external account |

## Download services

Each library is associated with a service, a folder and a quality. An approved request is sent to the service, and K7 tracks its state until the title is added. The service can notify K7 when a file arrives.

## OpenSubsonic

- An app password, separate from that of the account, identifies the app.
- Ratings are shared with K7.
- Playback joins the history when the app reports it.

## API and keys

K7 has an HTTP API, documented on each server. A key gives access to it, with a scope: read, write or administrator. A key can have an expiry date, and can be revoked at any time.

## Limits

- AudioMuse AI is a separate program, to be installed next to K7. The first analysis of a large library takes long.
- Without Radarr, Sonarr or Lidarr, K7 downloads nothing. The files are added by hand.
- OpenSubsonic only covers music.
