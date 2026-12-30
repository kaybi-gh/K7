# Scrobbling

Scrobbling sends the playbacks of an account to external tracking services.

## Destinations

| Service | Media | Sent |
|---|---|---|
| **Last.fm** | Music | Now playing, then finished |
| **ListenBrainz** | Music | Now playing, then finished |
| **Trakt** | Movies, episodes | Now playing, then finished |
| **BetaSeries** | Movies, episodes | Finished |
| **Yamtrack, Floppy, Ryot** | Movies, episodes | Through a preconfigured webhook |
| **Webhook** | As chosen | At the chosen events |

## Rules

- Destinations belong to an account and are not visible to the others. An account can have several.
- Each destination receives the chosen kinds: movies, episodes, music.
- With a [shared profile](shared-profiles.md), a playback is sent to the destinations of every member.
- Music played offline is sent when the device is back online.
- Playback in an external music app is sent if that app reports it.

## Custom webhook

The available events are play, pause, stop, progress and finished title. Each has its own JSON message, built from a list of values, with a preview.

## Data received from Trakt

A linked Trakt account adds its recommendations to the [suggestions](recommendations.md), for the titles on the server, and a row to [Discover](discover.md).

## Limits

- Last.fm and Trakt need a key created by the administrator for the server.
- The administrator can turn scrobbling off for the server or for an account.
- A webhook reaches the internet. Only those of administrators also reach the local network of the server, unless the administrator allows it for everyone.
- A webhook is sent by POST or PUT, and redirects are not followed.
