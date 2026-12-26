# Music

The music player reads tracks, albums, playlists and radios. It keeps a queue for each device and shows the lyrics.

![The music player on a TV](../../../site/src/captures/tv-music-{lang}.jpg)

## Radios

A radio adds tracks to the queue without end, from a starting point.

| Radio | Content |
|---|---|
| **Random discovery** | Tracks never played or rated |
| **Genre** | Random tracks of one genre |
| **Recently added** | Latest tracks added, not played yet |
| **Time Capsule** | Tracks played one year earlier |
| Artist of a track | Tracks of the artist and of close artists |
| Genre of a track | Tracks of the same genre |

With AudioMuse AI, a separate program that analyzes the sound of the tracks:

| Radio | Content |
|---|---|
| **Similar discovery** | Tracks close to the favorites, not rated yet |
| **Sonic path** | Gradual transition from one track to another |
| **Similar to** a track | Tracks with a similar sound |
| **Intelligent search** | Tracks that match a description or some lyrics |

## Lyrics

The lyrics come from the tags of the file, then from the `.lrc` file next to it, then from [LRCLIB](https://lrclib.net). Synced lyrics follow playback. An administrator can correct them, and turn the online search off for a library.

## Queue

- The queue and the position are kept when the app closes. Playback resumes paused.
- Starting a video suspends the music, which comes back afterwards.
- **My sessions** lists the queues of the devices of the account, to resume or delete them.
- A queue played to the end is deleted.

## Hit parade

A ranking of the most played tracks over a year, a season, a month or chosen dates. **Me** covers the account, **Server** covers every account.

A track counts as played at half of its length, or after four minutes. The threshold is set in **Audio playback**.

## Sound settings

| Setting | Scope |
|---|---|
| Volume normalization, crossfade, quality | Account |
| **Adaptive crossfade (uses waveform)**, based on the silence at the end of a track | Account |
| **Play similar tracks when queue ends**, with AudioMuse AI | Account |
| Equalizer, preamp, limiter | Device |

**Gapless** plays the tracks of an album without interruption. **Sleep timer** stops playback after a delay, or at the end of the track.

## Visualizer

The full screen player can show moving bars on the cover, drawn from the sound of the track. It is turned on in the menu with three dots. TVs do not have it.

## Controls of the system

The current track and its controls appear in the media controls of the phone, including on the lock screen, and in those of the browser when it has some.

## Android Auto

Android Auto gives access to the home page, the library, the playlists, the downloads and the radios.

## Limits

- An album only shows the tracks that have a file on the server.
- A track without lyrics in the file or on LRCLIB shows none.
- A device plays one queue at a time.
