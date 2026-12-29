# See who is watching

Follow the current streams, understand why a video is converted, and correct the history.

## Right now

::: where
Administration > Dashboard
:::

![Two active streams: one sent as it is, one converted](../../../site/src/captures/streams-{lang}.jpg)

Each stream shows the person, the device and what the server does for them:

::: flow
- **Direct** The file is sent as it is
- **Transmux** Only the container changes
- **Transcode** The picture or the sound is converted
:::

Only converting the picture is much work for the server.

Open the stream to read the reason:

<details>
<summary>Video codec, audio codec or container not supported</summary>

Use the installed app rather than the browser: it plays more formats.

</details>

<details>
<summary>Subtitle burn-in</summary>

Choose text subtitles, or another track.

</details>

<details>
<summary>Reduced quality</summary>

The person chose a lower quality, or their settings did.

</details>

<details>
<summary>Resolution not supported</summary>

Normal on a small or old screen.

</details>

If many videos are converted, turn on [your graphics card](transcoding.md).

## Later

- **Activity > Playback History**: who played what, when, on which device, and how it was sent. The picture opens the album or the series. The menu at the end of the line has the usual actions, plus **Reassign** and **Delete**.
- **Activity > Statistics**: titles, hours, devices and reasons for converting.
- **Members > Devices**: which apps are used, and which are older than the server.

<details>
<summary>What the statistics show</summary>

- Watch time by day, by hour and by day of the week, for everybody or for one person, and who watches and listens the most. Choose a person to open their history over the same period.
- The most played movies, series, artists, albums and tracks, and the most skipped tracks.
- Resolutions, languages of the sound and the subtitles, and reasons for converting.
- **Requests and wishes**: the average time before a title arrives, the top requesters, each with a link to their requests, and the **Most wanted titles**.

</details>

<details>
<summary>Sort out the devices</summary>

**Devices** filters by type, system, version or install source. **Outdated** only keeps the apps that are older than the server. The sheet of a device lists the formats it can play, which explains many conversions.

Deleting a device signs it out: it has to sign in again. You can pick several at once.

</details>

## Correct the history

Someone watched with the wrong profile? In the history, **Reassign** moves the playback from their own profile to a shared profile, or the other way. You can also delete one line or several.

Members can do it for their own history if you allow it, in **Account capabilities**.

> [!NOTE]
> Tell the people on your server that administrators see this history. Their reviews and tastes stay private until they share them.
