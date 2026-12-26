# Video playback

The video player reads the movies and episodes of the server, chooses the tracks and the quality, and saves the progress of the account.

## Playback modes

| Mode | When | Effect |
|---|---|---|
| **Direct** | The device can read everything | The original file is sent |
| **Transmux** | The container or the sound is not supported | The picture is not changed |
| **Transcode** | The picture is not supported, or a lower quality is requested | The picture is [converted](conversion.md) |

K7 uses the first mode that is possible. In the player, **Original** requests the best quality the screen can show, and **Auto** adapts to the connection and to the load of the server.

When a video does not start, the player tries the next mode by itself, then a lower quality. An error is shown when nothing works, or when the account or the library does not allow transcoding.

## Version of a title

When a movie has several files, on this server or on a [linked server](federation.md), **Tracks selection** on its page chooses the file to play. Each one is described by its resolution, its sound, its format and its size.

## Audio and subtitle tracks

The preferred languages apply to every title. A change made during playback is remembered for that movie or series.

![The settings of the default tracks](../../../site/src/captures/tracks-{lang}.jpg)

Several dubs in the same language are told apart when the file says so: VFF, VFQ, VFI.

Subtitles have four modes: off, foreign parts only, full, for the hearing impaired. Font, size and colors can be set for text subtitles.

| Format | Support |
|---|---|
| Inside the video, `.srt`, `.vtt`, `.ass`, `.ssa` | Shown by the player |
| PGS (Blu-ray) | Shown by the browser and the Android app, burned into the picture elsewhere |
| DVD | Burned into the picture, which requires transcoding |

## Progress and Continue watching

- A title enters **Continue watching** after about 5% of the video. Videos under 5 minutes never enter it.
- At 90%, the title is watched. The next episode replaces it.
- After 14 days without playback, the title leaves the row. Its position is kept.
- A finished series returns when a new episode arrives.
- Removing a title from the row does not change its watched state.

These thresholds are set in **Video playback**.

## Openings and next episode

| Setting | Values |
|---|---|
| Opening and credits | Automatic skip, button, or nothing |
| End of an episode | 15-second countdown, offer, or close |
| Moment of the offer | At the very end, or at the start of the credits |
| **Still watching?** | After 2 to 5 episodes without interaction. Off by default |

Openings are found by comparing the sound of the episodes of a season, and by reading the chapters. The season needs at least two episodes and an opening that repeats.

## Thumbnails and chapters

The progress bar shows a thumbnail of the targeted moment and the position of the chapters. Thumbnails are available once the server has generated them.

## Display and speed

| Function | Values or devices |
|---|---|
| **Speed** | From 0.25 to 2 times |
| **Aspect Ratio** | Fit, fill by cropping, stretch |
| Picture in picture | Android and iOS phones and tablets, browser |

On Android, leaving K7 during a video starts picture in picture.

In the installed apps, **Playback stats** shows the technical details of the video in progress. Only administrators see this option, in the settings of the player.

## Settings of the device

- Audio passthrough to an amplifier (Dolby, DTS): Android and iOS.
- Refresh rate matched to the video: Android TV.
- Dolby Vision, native or as HDR10: Android TV.

## External player on Windows

K7 can open a video in MPC-HC or MPC-BE. The Windows path of each library has to be given, such as `K:\movies` for `/data/movies`. The progress is saved. Synced playback, remote control and skipping openings are not available.
