# Synced playback

A synced playback session plays the same title at the same position on several devices, each with its own account.

## How a session runs

- Playback starts when every device is ready.
- Pause, position and change of title apply to every device.
- A device more than two seconds off is moved back to the common position.
- A participant who joins later starts at the current position.
- The session has a common queue, a chat and reactions. They are deleted with it.

## Invitations

| Invited person | Means | Condition |
|---|---|---|
| Account of the server | Notification in K7 | Invitations allowed for the account and the device |
| Person without an account | Link, then choice of a nickname | Guests accepted by the server and by the invitation |

## Rights in the session

| Action | Participant | Creator |
|---|---|---|
| Play, pause, position, next title | Yes | Yes |
| Add to the queue | Yes | Yes |
| Remove from the queue | No | Yes |
| Create the invitation link | No | Yes |
| Remove a participant | No | Yes |

## Difference with a shared profile

In synced playback, each participant keeps their own progress. A [shared profile](shared-profiles.md) has a single progress for several people in front of the same screen.

## Limits

- The session closes when every participant has left, or after 30 minutes without activity.
- It does not survive a restart of the server.
- It is not available with MPC-HC and MPC-BE.
