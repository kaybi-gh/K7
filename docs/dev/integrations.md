# Integrations

Outgoing webhooks, scrobbling services and AudioMuse AI.

## Outgoing notifications (webhooks)

The list under **Admin -> Notifications** loads as you scroll. Search a rule by name and keep the enabled or the disabled ones.
Outbound HTTP webhooks only (event filters + payload templates). CRUD + test: `/api/notifications/rules`.
Presets (Discord, Telegram, Slack, ntfy, Gotify, Signal) lock the message step to Raw JSON and prefill URL, method, headers, and payload.
Each preset shows URL helper text for the placeholders to replace (`...`, `<token>`, `your-topic`, ...).
Each rule can add time windows (server time zone, empty = always), an optional cooldown in seconds, and an optional media batch debounce (Media ready / Media created only).
Batch debounce waits for quiet time then groups leaf/mid-level adds like the Home recently-added feed: episodes and seasons under a serie, tracks under an album, albums under an artist. Top-level Movie, Serie, and MusicArtist send immediately (no batch delay). Template fields when batched: `Batch.Count`, `Batch.Kind` (`Episode` / `Season` / `Serie` / `Album` / `Artist`). Prefer `Library.Id` / `LibraryGroup.Id` for filters (UI hints show titles, stored value is the id). `Library.Title` / `LibraryGroup.Title` remain available for templates.
Template placeholders use `{{Name}}` (simple Mustache-style). A placeholder the event does not carry is sent as written. `PictureUrl`, `BackdropUrl` and `Media.Url` are absolute links built from the public URL of the server. Possible enum/bool values are listed under each parameter in the UI.
Optional advanced value maps: `{{Name|true=online|false=offline|*=fallback}}` (kept for power users, not used in default templates).
Title + Body is only for preset None and serializes as `{"title","body"}`. Switching to Raw JSON without a preset fills that object from the current title/body.
Template preview and the test endpoint use the sample value attached to each catalog parameter (`Server.Name`, TV/music fields, external ids).
Application logs: HTTP/exception failures as Error, successful sends as Debug.

Event catalog covers Playback, Library, Media, Playlist, Device, Download, Federation, Health, User, and Security
categories. User events include account lifecycle and per-user media hide changes. Security covers API keys and Subsonic app passwords.
Notable Federation / Health events for ops monitoring:

| Event | Category | Fires when |
|---|---|---|
| `PeerConnectivityChangedEvent` | Federation | A peer test (scheduled or manual) transitions success/failure state, e.g. a peer goes offline or comes back |
| `TranscodeFailedEvent` | Health | An on-the-fly transcode/remux session fails for a media file |
| `MusicIntelligenceUnavailableEvent` | Health | AudioMuse AI is enabled but unreachable during a health probe |
| `ClientErrorReportedEvent` | Health | A client posted to `/api/diagnostics/client-errors` (debounced 2 min per device+message). Use a rule cooldown if you want fewer webhooks |
| `LibraryScanCompletedEvent` | Library | A full or partial (path-scoped) library scan finishes, with added/skipped/inaccessible counts |
| `MediaCreatedEvent` | Media | Media row created from indexing (may still lack metadata). UI label: Media created |
| `MediaAddedEvent` | Media | First metadata refresh completed (poster/title ready). UI label: Media ready |
| `PlaybackStateChangedEvent` | Playback | Meaningful transitions: `Playing`, `Paused`, `Ended`, leave = `Idle` (templates: `Stopped`). `Buffering` only after ~15s continuous buffering on the client |

## Scrobbling

Global opt-out under **Admin -> Scrobbling** (`/admin/scrobbling`, stored as `Scrobbling`). Default is on.
Last.fm needs an API key/secret (Libre.fm: change the host). Trakt needs a client id/secret.
Users connect their own accounts under **Settings -> Integrations -> Scrobbling**. The list loads as they scroll, with a search and a filter on the enabled accounts. Native destinations: Last.fm, ListenBrainz, Trakt.
ListenBrainz user tokens come from [listenbrainz.org/settings/](https://listenbrainz.org/settings/).
Admin Last.fm keys: [last.fm/api/account/create](https://www.last.fm/api/account/create). Admin Trakt app: [trakt.tv/oauth/applications](https://trakt.tv/oauth/applications).
Webhook presets impersonate Jellyfin/Plex JSON for Yamtrack, Floppy, Ryot, and BetaSeries.
URL hints use `yourdomain.tld` placeholders (for example `https://yamtrack.yourdomain.tld/webhook/jellyfin/{token}`).
BetaSeries Plex webhook token: [betaseries.com/compte/plex](https://www.betaseries.com/compte/plex).
Yamtrack / Floppy / Ryot use the unofficial Jellyfin webhook shape (`Event`, `Item.Type` Movie/Episode, `ProviderIds`, `Session.PlayState.PositionTicks`, `UserData.Played`). Ryot needs TMDB (or TVDB) ids and numeric ticks.
After the completion scrobble (`Stop` + `UserData.Played: true`), K7 does not send further Play/Stop/progress for that session so Yamtrack stays Completed.
BetaSeries is posted like Jellyfin Generic Form: `application/x-www-form-urlencoded` with a `payload` field containing the Plex JSON (`event`, `Account`, `Metadata`, Guids). Tracking happens only on Watched (`media.scrobble`) - there is no in-progress state via this webhook. Movies need an IMDb id, episodes need a TVDB episode id. BetaSeries always returns HTTP 200, so a successful send does not prove a match.
Yamtrack, Floppy, Ryot, and BetaSeries are video-only (movies and episodes). Custom webhooks can still include music.
A HTTP 2xx only means the remote accepted the POST. Missing external ids are still ignored server-side.
Custom webhooks can subscribe to Play, Pause, Stop, Progress (position about every 10s while playing), and Watched/Listened (completion). Use `{{{Name}}}` for raw JSON numbers.
On a shared profile, K7 fans out each scrobble to every member's own accounts (each member needs `CanScrobble` and an enabled destination). Offline music stores the active profile and fans out when the journal syncs. OpenSubsonic `scrobble` and `reportPlayback` stay on the user who owns the app password. App passwords have no shared profile.

### Where a webhook may connect

The address of a scrobble webhook is typed by a user, so the server checks it (`OutboundAddress`, `ScrobbleWebhookHttp`). The check runs in the connection callback, on the resolved IP address: a host name or a DNS answer that changes cannot get around it.

| Address | Administrator | Other accounts |
|---|---|---|
| Public | Yes | Yes |
| Local: loopback, private, CGNAT, unique local | Yes | Only with `AllowUserLocalWebhooks` (off by default) |
| Blocked: link-local and cloud metadata, multicast, reserved | No | No |

- The role and the setting are read at each send (`ScrobblingAccess`), so a change applies to the existing webhooks.
- HTTP or HTTPS, by POST or PUT. Redirects are not followed and proxy environment variables are ignored.
- A failed test reports the HTTP status or an error code (`ScrobbleErrorCodes`), never the response body or the transport error, which goes to the Debug log.

Capability `CanScrobble` is on for User and Admin, not Guest. Adding or testing an account answers 403 without it, or when scrobbling is off for the server.

## Music intelligence (AudioMuse AI)

Optional self-hosted [AudioMuse AI](https://github.com/NeptuneHub/AudioMuse-AI):

1. In K7, create an API key under **Admin -> API keys** (admin only).
   - API keys are admin/automation credentials. They are not assigned to a user account.
   - **Read** is enough when K7 drives Music intelligence (K7 asks AudioMuse for track ids and creates playlists itself).
   - **Write** is required if AudioMuse must create or update playlists on K7 (analysis write-back).
2. In AudioMuse, add a media server of type **Navidrome** (OpenSubsonic-compatible) pointed at the K7 base URL (default HTTP port **7080**). Use the K7 API key in the OpenSubsonic **API key** field (AudioMuse sends `apiKey=` and must not send `u`). Leave username/password empty when using an API key. Prefer HTTPS in production (credentials travel in query strings). Requires AudioMuse-AI with OpenSubsonic `apiKey` auth support.
3. In K7: Admin -> Music intelligence (`/admin/music-intelligence`) - enable, set AudioMuse base URL, optionally an AudioMuse API token if AudioMuse auth is enabled, then test connection (stored as `AudioMuseAi`).

K7 talks to AudioMuse over AudioMuse's own HTTP API. AudioMuse talks back to K7 over the OpenSubsonic `/rest` facade (same Guid media ids as `/api`).

After music Guids are deleted or replaced (merge rematch / reidentify onto another album, orphan track cleanup after file delete), K7 debounces a best-effort AudioMuse **server align** then **catalogue cleaning**. Align remaps server item ids when fingerprints still match; cleaning drops mappings that no longer exist on any server. Pure in-place ExternalId corrections keep the same Guids and do not trigger reconcile.

**Analysis of new music:** AudioMuse only knows the tracks it has analysed, and it never learns about new files by itself. **Analyse new music automatically** on the same page is on by default. Once music files reach an album (new album, tracks added to an album that already exists, a file replaced on disk), K7 waits until no file has arrived for the configured delay (10 minutes by default), then starts an AudioMuse analysis (`POST /api/analysis/start`). The analysis only covers the albums whose files changed since the last analysis K7 started (`num_recent_albums`), and it waits while AudioMuse runs another task or while new music files still wait for their album. The first time, K7 does not know what AudioMuse has seen, so it asks for every album. AudioMuse skips the tracks it already analysed either way. **Periodic full analysis (days)** lists the whole library at that interval to catch anything missed (0 turns it off, the first run comes one interval after it is turned on).

The OpenSubsonic `getAlbumList2?type=newest` list, which AudioMuse uses for its recent albums, follows the files: an album moves to the top when one of its files is indexed or changes on disk, or when the album is created. Metadata edits and refreshes do not move it. With several music libraries, AudioMuse reads them one after the other in name order, so K7 asks for enough albums to reach the changed ones in the last library.

When disabled, AI discovery stays hidden; basic radios still work. User features: [Using K7 - Music discovery](../pages/features/music.md).
