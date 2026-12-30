# Track what you play elsewhere

Send what you watch and listen to in K7 to Last.fm, ListenBrainz, Trakt and others.

::: where
Settings > Integrations > Scrobbling
:::

These services keep a diary of what you play, whatever the app. Sending it to them is called scrobbling.

Add a destination, then follow its page:

| Service | What it receives | What you need |
|---|---|---|
| **Last.fm** | Music | An account. The administrator prepares the connection |
| **ListenBrainz** | Music | Your [token](https://listenbrainz.org/settings/) |
| **Trakt** | Movies and episodes | An account. The administrator prepares the connection |
| **Yamtrack, Floppy, Ryot** | Movies and episodes | The webhook address given by the service |
| **BetaSeries** | Movies and episodes, once finished | Your [token](https://www.betaseries.com/compte/plex) |
| **Webhook** | What you choose | The address of your service |

The destinations of the accounts you link stay yours.

## Choose what is sent

- **Types to scrobble**: movies, episodes or music.
- **Send now playing**: also shows what you are playing right now, not only what you finished.

<details>
<summary>Write your own webhook</summary>

With **Webhook**, you choose the moments to send: play, pause, stop, progress and finished title. Each has its own JSON message, with a preview and the list of available values.

The ready-made presets, such as Yamtrack or Ryot, fill in these messages for you.

</details>

## Good to know

- With a [shared profile](watch-together.md), every member gets the playback on their own accounts.
- Music played offline is sent when the device is back online.
- Linking Trakt also adds its recommendations to yours, for the titles the server has.
- If your Yamtrack or another service runs on the same network as the server, the administrator may have to allow it first.
- If the page is missing, the administrator turned scrobbling off for the server or for your account.
