# Federation

What two linked servers exchange, and which one does the work.

Federation links two K7 instances so friends can share and stream remote media without duplicating files.

## Prerequisites

1. Feature flag **Federation** enabled (Admin; **disabled by default**).
2. `BaseUrl` on **both** servers reachable by the peer (HTTPS recommended).
3. Optional `Server:Name` for invitations.
4. Network path open between peers.
5. For HTTP LAN peers, see `Security:Federation:*` in [configuration.md](../pages/admin/configuration.md).

## Peering flow

![Admin A asks, admin B accepts, then the two servers exchange credentials and libraries](drawings/federation.svg)

1. Requester admin: Admin -> Federation -> request peering with the remote base URL.
2. K7 POSTs to the remote peer-request endpoint and stores a pending peer + token.
3. Remote admin accepts or rejects. Check the requester URL in the accept dialog before confirming - credentials are sent to that URL.
4. On accept: OpenIddict peer credentials, share agreements, library discovery. Optional **Automatically share new libraries** stores `AutoAddNewLibraries` on the peer.
5. To disconnect: revoke / delete the peer (best-effort notify + local cleanup).

## Library sharing

Outbound share agreements control which local libraries a peer can list via `GET /api/federation/libraries`.

- **Manual**: peer settings -> shared libraries.
- **Auto-share**: with `AutoAddNewLibraries` enabled on a peer, creating a **local** library creates an outbound agreement for that peer and best-effort `share-update` notify when outbound credentials exist. The consumer syncs (webhook, scheduled sync, or Admin -> Sync) and, with the same flag, enables the new inbound library automatically.

Back up `Paths:Config` - federation identity material lives with OpenIddict keys. User-level share/view scopes are separate - see [Using K7 - Privacy](../pages/features/social.md).

## Social content

Social playback history is a live query of `MediaPlaybackSession` rows where the profile owner is the acting `UserId` (co-viewers are not federated), gated by `FederationContentType.PlaybackHistory` and the owner's Share privacy. Peers do not store a replica, so a personal delete (or last-participant shared delete) disappears on the next fetch. An actor opt-out that transfers `UserId` moves the federated row to the new actor. A co-viewer opt-out does not change federated history. Inbound peer stream logs (`GetFederationPlaybackHistory` / `StreamSessions`) are a separate surface. The taste profile is shared the same way, computed on demand and never replicated (`FederationContentType.TasteProfile`, see [Recommendations](recommendations.md#sharing-the-taste-profile)).

## Federated playback execution

The library owner (source) assigns who remuxes or transcodes for each consumer peer. The requester cannot claim the job.

| Setting | Who runs ffmpeg |
|---|---|
| **Peer** (default) | Requester remux and encode. Origin serves `direct-stream` (HTTP Range) + the HLS keyframe grid. |
| **Origin** | Source runs all remux/transcode. Requester proxies HLS or direct-stream. |

Configure under Admin -> Federation -> peer settings (**Remux / transcode execution**), only when you are the provider for that peer. Existing peers migrate to Peer.

With Peer, remux and encode cache the origin file in 4 MiB pieces under `Paths:Transcoding/federation-media`, then run the same local-file ffmpeg path as non-federated HLS. Origin does not remux or encode for that play. Direct Play is not rewritten to HLS: the requester proxies `direct-stream` with HTTP Range. The origin uses the real client type, so a Windows or Android native player can stay on LibVLC when the container and codecs match.

When Peer HLS cannot start (cache or ffmpeg failure), playback falls back to origin proxy so the stream can still start.

Admin -> Active streams shows the mode for **this** server (Direct when it only serves or proxies) plus a **Compute** badge for who runs remux/transcode.

First Peer play of a title waits for the origin keyframe HLS grid (inline ffprobe) and for the MKV header plus cues before ffmpeg can seek. The playback window then blocks on a short byte runway (64 MiB). The rest of the file fills while ffmpeg runs. Starting without that grid used a 6s equal-length fallback that looks like A/V desync and reverse seeks in the browser even on LAN. VLC on the raw file is unaffected (Direct Play).

Peer follows the same stream decision as local playback (do not force video encode when only AAC is required). Remux master playlists still advertise the source video codec.
