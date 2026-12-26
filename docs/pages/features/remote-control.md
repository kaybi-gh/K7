# Remote control and Chromecast

A title can be started on another screen, then controlled from the current device. The target is a device running K7 or a Chromecast.

## Kinds of targets

| | Device with K7 | Chromecast |
|---|---|---|
| Needed on the screen | K7 open with the same account | None |
| Network | Any | Same network, with access to the server |
| Sent from | Every version of K7 | Android phone, or browser that supports Cast |
| Image subtitles | Yes | No |
| Change of audio track | Immediate | Restarts at the same position |
| Progress saved | Yes | Yes |

## Available controls

Pause, position, audio track, subtitles and stop. Closing the remote control does not stop playback.

## My sessions

**My sessions** lists the current playbacks and the music queues of the other devices of the account. Each one can be controlled, or transferred to the current device at the same position.

## Limits

- Only the devices of the same account are visible.
- The Chromecast choice is hidden when the server is opened at `localhost`, which the Chromecast cannot reach.
- A downloaded title is sent to the Chromecast by the server, not by the device.
- A video open in MPC-HC or MPC-BE cannot be controlled.
