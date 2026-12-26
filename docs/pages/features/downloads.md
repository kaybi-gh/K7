# Downloads

A download copies a title to the device, to play it without the server. The function exists in the installed apps only.

## Content that can be downloaded

Movie, episode, album, artist and playlist. For a video, the audio track and the subtitles are chosen beforehand. The original file is copied, unless the chosen audio track has to be converted.

## States of a download

::: flow
- **Queued** The title waits for its turn
- **Preparing** The server prepares the file
- **Downloading** The progress is shown
- **Downloaded** The title plays without the server
:::

## Playback without a connection

- When the server does not answer, the app offers the downloaded titles.
- Progress and ratings are saved on the device, then sent when the profile is next opened online.
- Music played offline is then also sent to the [scrobbling](scrobble.md) destinations.

## Automatic cache

During playback, the app stores the next tracks of the queue. Their number is set separately for Wi-Fi and for mobile data.

## Storage and network

| Setting | Effect |
|---|---|
| Max download storage | Limit for the downloads |
| Max cache storage | Limit for the cache, emptied automatically |
| Downloads over Wi-Fi, over mobile data | Allowed or not |

Emptying the cache never deletes downloads.

## Limits

- Downloads belong to the device. They are not copied to the other devices of the account.
- On Android, downloads continue in the background. Force-stopping the app cancels those in progress.
- When a group is interrupted, the files already complete are kept.
