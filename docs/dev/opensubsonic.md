# OpenSubsonic

The layer that lets music apps made for Subsonic talk to K7.

K7 exposes an OpenSubsonic-compatible facade under `/rest`, alongside the native `/api` used by first-party clients. Outbound Music intelligence calls go to AudioMuse's own HTTP API. When AudioMuse is configured as the mediaserver for K7, it reaches K7 through `/rest` with an OpenSubsonic `apiKey`.

| Concern | Behavior |
|---|---|
| IDs | Same Guid strings as `/api/medias/{id}` (no prefix) |
| Auth | `apiKey` query (extension `apiKeyAuthentication`) for admin/automation, or username + **app password** via `u`+`p` or Subsonic `t`+`s` (not the account password). API keys are not assigned to another user. Client name (`c`) registers an **External** device for admin devices, active streams, and history. |
| Implementation | `Application/Features/OpenSubsonic` + `Web/OpenSubsonic` |
| Streaming | Direct file when possible. Progressive ffmpeg transcode when `format` / `maxBitRate` requires it (`timeOffset` via `transcodeOffset`). History is written on `scrobble` / `reportPlayback`, not on `stream` alone. `reportPlayback` stopped uses the real position. Completion follows the effective K7 audio playback policy. Classic `scrobble(submission=true)` remains client-driven (full end). When a client starts another track without ending the previous one, K7 ends only the latest open session on that device at its known progress (no wall-clock backfill of older abandoned plays). Finished listens under 30s watched are flagged `IsSkipped` in playback history and increment `UserMediaState.SkipCount` (music player and Most skipped in watch stats). |
| Extensions | `apiKeyAuthentication`, `songLyrics`, `formPost`, `playbackReport`, `transcodeOffset`, `playQueueByIndex` |
| Starred | Mapped to `UserRating` with value `> 5` (same store as star ratings in the K7 UI) |
| Play queue | `getPlayQueue` / `savePlayQueue` and the ByIndex variants read and write an ad-hoc `DeviceMusicSession` on the External device for client name `c`. Cap 100. Two client names do not share a row. K7 does not auto-load that queue. |
| Admin progress | External clients hide the active-stream progress bar until `reportPlayback` provides a timeline (`HasPlaybackProgress`). |
| Scrobble scope | `scrobble` and `reportPlayback` record the user who owns the app password. App passwords are user-scoped and these requests are not a shared-profile session, so member fan-out does not run. |

Out of scope for the facade: video, podcasts, internet radio, public shares, chat, jukebox, user admin via Subsonic, bookmarks, sonic-path OS extensions. Backlog: richer OS `transcoding` endpoints (`getTranscodeDecision` / `getTranscodeStream`).
