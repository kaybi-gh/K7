# Configuration

ASP.NET Core configuration. In Docker, prefer environment variables with `__` for nesting (`Section__Key`). JSON keys use `:`. Primary defaults: [`src/Server/Web/appsettings.json`](../../src/Server/Web/appsettings.json).

Install first: [install.md](install.md). Day-to-day features: [operating.md](operating.md).

## Server identity and HTTP

| Key | Env | Default | Description |
|---|---|---|---|
| `BaseUrl` | `BaseUrl` | `https://localhost:7443` | Public URL of this instance. Must match what browsers and federation peers use. Required for OIDC redirects and peering. |
| `Server:Name` | `Server__Name` | *(empty)* | Display name for federation invitations and shared-URL previews (title). Empty: federation uses the `BaseUrl` host then the machine name, previews use K7. Media pages (`/movies/...`, `/series/...`, music artist/album) add title, overview, and poster for unauthenticated crawlers (Discord, Telegram, iMessage) without a login redirect. |
| `Cors:Origins` | `Cors__Origins` | `[]` | Allowed CORS origins. Non-empty: only those. Empty + Development: loopback. Empty + Production: deny all. Needed if WASM is hosted on another origin. |
| `AllowedHosts` | `AllowedHosts` | `*` | Standard ASP.NET host filtering. `*` disables host filtering; set explicit hostnames in production behind a known public URL. |

## Shared URL previews

Discord, Telegram, Slack, and iMessage fetch the media URL **without** a session cookie. K7 answers those GETs **before** login redirection, with a small public HTML document. Recipients still sign in to open the app. The document is sent with `Cache-Control: no-store`: the same URL serves the app once the browser holds a session cookie, so neither the browser nor a caching reverse proxy may keep a copy. A cached copy redirected signed-in browsers to the welcome page in a loop. The `og:image` host must be reachable from the internet (reverse proxy TLS plus forwarded `Host` / `X-Forwarded-Proto`, or `BaseUrl` when Host is missing).

Media title, overview, and poster are **on by default**. Under **Admin -> Content -> Public shares -> Link previews**, three switches choose what a preview shows: the image of the media (off: the 1200x630 K7 card), its title (off: only its type, such as Movie or Album) and its description (off: the description of the server). An example on the page follows the switches. The public HTML (and no login redirect) stays either way.

Every other page that needs an account (Discover, a playlist, a person, the administration) answers the same way with the K7 card, the name and the description of the server: nothing about what the page shows.

**Also preview share links** (`ShareLinkPreviewsEnabled`, on by default) applies the same settings to public share links. A share with a password never has a preview.

These settings are not retroactive: a messaging app fetches the preview when the link is pasted and keeps it. A link that was already sent keeps the preview it had, whatever changes afterwards (the page says so).

A server that had turned link previews off before these switches existed (`MediaLinkPreviewsEnabled`) keeps showing the K7 card only. The page shows its three switches off.

## Database

The sample [`docker-compose.yaml`](../../docker-compose.yaml) uses **Postgres** (recommended). Sqlite works for small trials but is less performant and not recommended for production. For Sqlite, set `Database__Provider=Sqlite` and `Database__Name` to a path under `/data` **without** a `.db` suffix (the server appends `.db`).

### Docker secrets (`__File`)

Any configuration value can be loaded from a file by setting a sibling `*:File` key (env form `__File`). The file contents become the parent value (trailing newlines stripped).

| Env | Effect |
|---|---|
| `Database__Password__File=/run/secrets/postgres_password` | Sets `Database:Password` from that file |
| `Authentication__Oidc__ClientSecret__File=/run/secrets/oidc_client_secret` | Sets `Authentication:Oidc:ClientSecret` |

Example Compose secrets (adjust the sample stack):

```yaml
secrets:
  postgres_password:
    file: ./secrets/postgres_password.txt

services:
  postgres:
    environment:
      POSTGRES_PASSWORD_FILE: /run/secrets/postgres_password
    secrets:
      - postgres_password
  k7-server:
    environment:
      Database__Password__File: /run/secrets/postgres_password
    secrets:
      - postgres_password
```

When using `POSTGRES_PASSWORD_FILE`, do not also set `POSTGRES_PASSWORD` on the Postgres service. The official Postgres image supports `_FILE` for its own variables; K7 uses `Database__Password__File` for the app.

| Key | Env | Default | Description |
|---|---|---|---|
| `Database:Provider` | `Database__Provider` | `Postgres` | `Postgres` or `Sqlite` (case-insensitive). |
| `Database:Server` | `Database__Server` | `localhost` | Postgres host. |
| `Database:Port` | `Database__Port` | `5432` | Postgres port. |
| `Database:UserID` | `Database__UserID` | `postgres` | Postgres user. |
| `Database:Password` | `Database__Password` | *(empty)* | Postgres password. |
| `Database:Name` | `Database__Name` | *(empty)* | Postgres DB name, or Sqlite path **without** `.db` (server appends `.db`). Example: `/data/k7` -> `/data/k7.db`. |
| `Database:MaxPoolSize` | `Database__MaxPoolSize` | `50` | Postgres pool size (code default). |

## Authentication

### Local accounts

| Key | Env | Default (appsettings) | Description |
|---|---|---|---|
| `Authentication:Local:SignInEnabled` | `Authentication__Local__SignInEnabled` | `true` | Allow username/password (and 2FA) sign-in. Set `false` for OIDC-only. |
| `Authentication:Local:RegistrationEnabled` | `Authentication__Local__RegistrationEnabled` | `false` | Allow self-service `/sign-up`. |

These flags are **config-only** (shown read-only under Admin -> Authentication). Changing them requires restart.

**Password complexity** is not set in appsettings. Defaults are length 10, uppercase, lowercase, a digit, and 4 distinct characters (special characters optional). Administrators can change these under Admin -> Authentication. Save to apply the new rules to create / reset / change password, registration, and setup.

**Username vs email:** the stable login id is `UserName`. Email is optional (setup, register, admin create, Settings). When an email is set it must be unique across users; empty emails are allowed for multiple users. Sign-in accepts username, and also email as a lookup fallback. Updating email does not rename the username.

**Admin create / register / setup:** username required; email optional. No placeholder emails such as `user@local` are synthesized.

### OIDC / SSO

| Key | Env | Default | Description |
|---|---|---|---|
| `Authentication:Oidc:Enabled` | `Authentication__Oidc__Enabled` | `false` | Register the OIDC scheme. |
| `Authentication:Oidc:Authority` | `Authentication__Oidc__Authority` | *(empty)* | IdP issuer URL. |
| `Authentication:Oidc:ClientId` | `Authentication__Oidc__ClientId` | *(empty)* | Client id. |
| `Authentication:Oidc:ClientSecret` | `Authentication__Oidc__ClientSecret` | *(empty)* | Client secret. |
| `Authentication:Oidc:Scopes` | `Authentication__Oidc__Scopes` | `openid,profile` | Comma-separated scopes requested from the IdP. |
| `Authentication:Oidc:DisplayName` | `Authentication__Oidc__DisplayName` | *(empty)* / class default `Oidc` | Sign-in button label. |
| `Authentication:Oidc:AutomaticAccountCreation` | `Authentication__Oidc__AutomaticAccountCreation` | `true` | Create User-role account on first login. If `false`, unknown users are rejected. |
| `Authentication:Oidc:WebSessionLifetime` | `Authentication__Oidc__WebSessionLifetime` | `7.00:00:00` (7 days) | **Optional. Web only.** Persistent Identity cookie lifetime for OIDC on the browser client. Default is 7 days; override only if you want a longer or shorter K7 web session. Does not affect MAUI (K7 refresh tokens). Independent of IdP token validity. Local "Remember me" still uses 30 days. |

**Lockout risk:** if both local sign-in and OIDC are disabled, nobody can sign in except via existing sessions / API keys until you fix config.

#### Enable OIDC

Set `BaseUrl` to the public URL of K7 first (browsers and the IdP must agree on it), then enable the provider and restart.

```yaml
# docker-compose environment (or matching appsettings / env vars)
BaseUrl: https://k7.example.com

Authentication__Oidc__Enabled: "true"
Authentication__Oidc__Authority: https://idp.example.com/application/o/k7/
Authentication__Oidc__ClientId: k7
Authentication__Oidc__ClientSecret: your-secret
Authentication__Oidc__Scopes: openid,profile
Authentication__Oidc__DisplayName: Authentik
Authentication__Oidc__AutomaticAccountCreation: "true"
# Optional (web only): Authentication__Oidc__WebSessionLifetime: "14.00:00:00"
```

Prefer a file secret in production: `Authentication__Oidc__ClientSecret__File=/run/secrets/oidc_client_secret`.

Web OIDC sessions use a persistent Identity cookie. Lifetime defaults to 7 days (`Authentication:Oidc:WebSessionLifetime`); set that key only if you want a different duration. This is web-only and independent of IdP token validity (e.g. Authentik "Token validity"). K7 does not continuously refresh against the IdP after login; expired sessions return to `/welcome` so Guest or Sign In remains choosable. MAUI clients are separate: they use refresh tokens issued by K7 itself (`/connect/token`).

#### Redirect URIs at the IdP

| Purpose | URI |
|---|---|
| Login callback | `{BaseUrl}/api/authentication/callback/login/oidc` |
| Post-logout | `{BaseUrl}/api/authentication/callback/logout/oidc` |

Challenge entry: `GET /api/authentication/login?returnUrl=...`.

#### Worked example (Authentik)

Assume K7 is at `https://k7.example.com` and Authentik at `https://auth.example.com`.

1. In Authentik: **Applications -> Providers -> Create** -> **OAuth2/OpenID Provider**.
2. Typical provider fields:

| Authentik field | Example value |
|---|---|
| Name | `K7` |
| Client type | Confidential |
| Client ID | `k7` (or leave Authentik-generated) |
| Client Secret | generate and copy once |
| Redirect URIs / Redirect URIs valid | `https://k7.example.com/api/authentication/callback/login/oidc` |
| Logout / Post-logout redirect URIs (if asked) | `https://k7.example.com/api/authentication/callback/logout/oidc` |
| Signing Key | any available certificate |
| Subject mode | Based on User's UUID (or equivalent stable subject) |

3. Create an **Application** that uses that provider (slug e.g. `k7`). Open the provider and note the **OpenID Configuration Issuer** URL - it usually looks like:

`https://auth.example.com/application/o/k7/`

That issuer URL is K7's `Authentication__Oidc__Authority` (trailing slash as shown by Authentik).

4. On the K7 host (compose env or `.env`):

```yaml
BaseUrl: https://k7.example.com
Authentication__Oidc__Enabled: "true"
Authentication__Oidc__Authority: https://auth.example.com/application/o/k7/
Authentication__Oidc__ClientId: k7
Authentication__Oidc__ClientSecret: <paste secret from Authentik>
Authentication__Oidc__Scopes: openid,profile
Authentication__Oidc__DisplayName: Authentik
Authentication__Oidc__AutomaticAccountCreation: "true"
```

5. Restart K7. On `/sign-in` you should see an **Authentik** button (the `DisplayName`). First successful login creates a local **User** role account when auto-provisioning is on.

**Other IdPs (Keycloak, Pocket ID, Authelia, ...):** same idea - confidential OIDC client, set the two redirect URIs above, put the issuer / discovery base URL in `Authority`, and copy Client ID + secret. Prefer scopes `openid,profile`; add `email` only if your IdP requires it for claims you care about (K7 links accounts by provider subject, not by email). Local accounts can explicitly link OIDC from **Settings -> Account** on the web client; OIDC sign-in never auto-links by email. Optionally set `WebSessionLifetime` if you want a web cookie lifetime other than the 7-day default (MAUI is unaffected).

#### Local + OIDC modes

| Goal | Config |
|---|---|
| Local + OIDC | Both enabled - sign-in page shows both |
| OIDC only | `Local:SignInEnabled=false`, OIDC on |
| Local only | `Oidc:Enabled=false` |

**OIDC account linking rules:**

| Situation | Behavior |
|---|---|
| First OIDC sign-in, unknown subject | Create a new local user when `AutomaticAccountCreation` is true; otherwise redirect with `auto_provisioning_disabled` |
| OIDC subject already linked | Sign in that account |
| Same email as an existing local user, different subject | **No auto-link.** Create fails with `account_exists` if email collides; otherwise a separate account may be created |
| Explicit link from Settings (web) | Attaches the OIDC subject to the signed-in account |
| Link subject already on this account | Info / no-op |
| Link subject already on another account | Conflict dialog; administrator must resolve (no merge) |

Settings shows the OIDC link control only when OIDC is enabled and the current account is not already linked. If OIDC is disabled and the account has no external logins, the login-methods section is hidden.

**First-run via OIDC:** if OIDC is enabled before setup completes, `/setup` offers **Create admin with ...**. Completing IdP login creates the first Administrator - **no `K7_SETUP_TOKEN`**. The password wizard still requires the token when one exists. Details: [install.md](install.md#first-run-setup).

When `AutomaticAccountCreation` is `false`, unknown users hit `/sign-in?error=auto_provisioning_disabled`. First-run via OIDC on `/setup` still works as above.

## Security

| Key | Env | Default | Description |
|---|---|---|---|
| `Security:ForceHttps` | `Security__ForceHttps` | `true` | Prefer secure cookies and OpenIddict transport security. Behind TLS-terminating proxy, keep `true` (private proxies are trusted by default - see `TrustPrivateProxies`). |
| `Security:TrustPrivateProxies` | `Security__TrustPrivateProxies` | `true` | When `KnownProxies` is empty, trust RFC1918 (`10/8`, `172.16/12`, `192.168/16`), loopback, and IPv6 ULA for `X-Forwarded-Proto`. Typical Docker + Traefik/Caddy/nginx needs no extra proxy IP. Set `false` to require explicit `KnownProxies` (or disable forwarding). |
| `Security:KnownProxies` | `Security__KnownProxies` | `[]` | Optional explicit trusted proxy **IPs** and/or **CIDR** networks. When non-empty, replaces the private-network defaults. |
| `Security:ApiKeys:HashSecret` | `Security__ApiKeys__HashSecret` | *(required)* | HMAC secret mixed into API key hashes. Required at startup (server refuses to boot if empty). Prefer `Security__ApiKeys__HashSecret__File` in production. Changing it invalidates all existing API keys. |
| `Security:Federation:AllowInsecurePeerHttp` | `Security__Federation__AllowInsecurePeerHttp` | `false` | Allow HTTP peer URLs (also allowed in Development). |
| `Security:Federation:BlockPrivatePeerUrls` | `Security__Federation__BlockPrivatePeerUrls` | `false` | Reject private/link-local peer URLs. |

### Hardening checklist

- Run the published image (non-root via `gosu`); set `PUID` / `PGID`; keep `no-new-privileges`.
- Mount media **read-only** unless you intentionally write tags back to disk.
- Do not publish Postgres to the internet. The sample compose maps host `5432` for local convenience - remove it (or bind `127.0.0.1` only) on public hosts.
- Leave registration disabled unless you want open sign-up; enable Guest only when needed.
- Encourage 2FA for password accounts; prefer OIDC with MFA when available.
- API keys (admin only): header `X-Api-Key` on the native API, and OpenSubsonic query `apiKey` on `/rest`. Admin CRUD at `/api/admin/api-keys`. Prefer least privilege (Read vs Write) and rotate unused keys. Keys are admin/automation credentials, not personal user tokens. `Security:ApiKeys:HashSecret` is required at startup (env/file). Request logs redact query strings that contain `apiKey`, `p`, or `t`.
- Enable federation only when needed; treat peering as trust. Inbound `peer-request` is public while invitations are enabled: it is rate-limited (10 / 10 min / IP) and capped at 25 pending requests. Set `BlockPrivatePeerUrls` to `true` on hosts that should not call RFC1918 peers.
- Prefer VPN (Tailscale, WireGuard) over wide public exposure for friends.
- Behind a reverse proxy: prefer not publishing K7 `:7080` on the LAN while `TrustPrivateProxies` is true (default).
- Set a realistic Docker `mem_limit` on `k7-server` (see [Operating - Memory](operating.md#memory-and-container-sizing)).

Auth, PIN verify, and inbound federation invitations are rate-limited in-app. Put broader abusive-traffic controls at the reverse proxy if you expose K7 widely.

## Paths

Resolved relative to the process working directory (`/k7` in the container) unless absolute.

| Key | Env | Default | Description |
|---|---|---|---|
| `Paths:Config` | `Paths__Config` | `config` | DataProtection keys and OpenIddict certificates. **Must be on a persistent volume.** |
| `Paths:Metadatas` | `Paths__Metadatas` | `metadatas` | Artwork and processed metadata files. |
| `Paths:Logs` | `Paths__Logs` | `logs` | Serilog file sink (`log-.log`). |
| `Paths:Transcoding` | `Paths__Transcoding` | `transcoding` | HLS / transcode working files. |
| `Paths:FFMpegBinaryFolder` | `Paths__FFMpegBinaryFolder` | *(empty)* | Directory containing ffmpeg/ffprobe. Empty = `PATH`. |

Created at startup under Config: `dataprotection-keys`, `openiddict-keys`.

## Logging (Serilog)

| Key | Env | Notes |
|---|---|---|
| `Serilog:*` | `Serilog__*` | Standard Serilog config. Always writes Console + File under `Paths:Logs`. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | same | If set, OpenTelemetry sink is added. |

Defaults (shipped `appsettings.json` / Docker image): `MinimumLevel.Default=Warning`, with overrides `K7=Information` and `Microsoft.Hosting.Lifetime=Information` so startup and first-run setup stay visible. Example to increase verbosity: `Serilog__MinimumLevel__Default=Debug`.

While setup is incomplete, every server restart logs a Warning banner containing a literal `K7_SETUP_TOKEN=...` line so `docker logs` / `kubectl logs` can be grepped for `K7_SETUP_TOKEN`. The plaintext token is cleared once setup completes.

## Bootstrap / setup (environment only)

| Env | Description |
|---|---|
| `K7_ADMIN_USERNAME` and/or `K7_ADMIN_EMAIL` + `K7_ADMIN_PASSWORD` | Create first admin and complete setup on first boot. Prefer `K7_ADMIN_USERNAME`; `K7_ADMIN_EMAIL` alone still works as username (and is stored as email when it contains `@`). |
| `K7_SETUP_TOKEN` | Required for the **password** setup wizard (or auto-generated and logged as `K7_SETUP_TOKEN=...`). Not required for OIDC setup. |
| `PUID` / `PGID` | Container UID/GID (default `911`). |
| `SmokeTest:SkipFfmpegVerification` | Skip ffmpeg check at startup (tests). |

## Settings stored in the database (not env)

Configured in the admin UI (or APIs), not via `appsettings.json`:

- Feature flags (federation, media link previews)
- Transcode settings, background task limits
- Server-wide default playback / home / track-selection preferences
- Notification (webhook) rules
- AudioMuse connection
- Discovery and media requests (switches, suggested and requestable kinds of media, quotas, default request rights including the right to request movies, media services such as Radarr, Sonarr and Lidarr, and which one receives movies, series and music)
- Default rows of the Discover page, one list per kind (movies, series, music); a list saved by an older version is upgraded when read
- Library definitions and access rules

See [operating.md](operating.md).

## Reverse proxy

Run K7 behind a reverse proxy for TLS. The app listens on **7080** inside the container. Kestrel does not redirect HTTP to HTTPS in Production. The proxy terminates TLS.

| Setting | Guidance |
|---|---|
| `BaseUrl` | Public URL users and peers use |
| `Security:ForceHttps` | Keep `true` for public HTTPS |
| `Security:TrustPrivateProxies` | Default `true` - trusts Docker/LAN private ranges for `X-Forwarded-Proto` |
| `Security:KnownProxies` | Optional override (IP/CIDR). Only needed for non-private proxies (e.g. public LB) or to narrow trust |
| `Cors:Origins` | Only if WASM is on another origin |

By default K7 trusts private networks for `X-Forwarded-Proto`, so Traefik/Caddy/nginx on the same Docker network works without listing proxy IPs. Set `KnownProxies` only when you need a tighter or non-private allowlist (that list then **replaces** the private defaults). Misconfiguration still causes cookie/HTTPS mismatches or redirect loops.

K7 compresses API JSON reads itself (Brotli or gzip, `GET` and `QUERY` under `/api/`, credential endpoints excluded). Static assets are served precompressed. The proxy does not need to compress, and must not strip `Accept-Encoding` or `Content-Encoding`.

Do not publish K7 `:7080` on an untrusted LAN while trusting private proxies: a client on that network could spoof `X-Forwarded-Proto`. Prefer exposing only the reverse proxy.

SignalR (remote control, synced playback) needs WebSocket upgrade, reasonable timeouts, and the same host/proto headers.

### Sample: Caddy

```caddy
k7.example.com {
    reverse_proxy k7-server:7080
}
```

### Sample: Traefik

Docker Compose labels on the `k7-server` service (Traefik v2/v3 on the same Docker network). Adjust the entrypoint / cert resolver names to match your Traefik stack:

```yaml
services:
  k7-server:
    # ... image, volumes, environment as in docker-compose.yaml
    labels:
      - traefik.enable=true
      - traefik.docker.network=proxy
      - traefik.http.routers.k7.rule=Host(`k7.example.com`)
      - traefik.http.routers.k7.entrypoints=websecure
      - traefik.http.routers.k7.tls=true
      - traefik.http.routers.k7.tls.certresolver=letsencrypt
      - traefik.http.services.k7.loadbalancer.server.port=7080
```

Set on the K7 container:

```yaml
environment:
  BaseUrl: https://k7.example.com
  Security__ForceHttps: "true"
  # KnownProxies usually omitted: TrustPrivateProxies (default) covers Docker networks.
```

`X-Forwarded-Proto` is set by Traefik automatically (`https` when TLS terminates there) - do not set it as a K7 env var.

Prefer keeping K7 on the Traefik Docker network only (do not publish `:7080` to the host) so private-proxy trust cannot be abused from the LAN.

### Sample: nginx

```nginx
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 443 ssl http2;
    server_name k7.example.com;

    location / {
        proxy_pass http://127.0.0.1:7080;
        proxy_http_version 1.1;
        proxy_set_header Host              $host;
        proxy_set_header X-Real-IP         $remote_addr;
        proxy_set_header X-Forwarded-For   $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade           $http_upgrade;
        proxy_set_header Connection        $connection_upgrade;
        proxy_read_timeout 86400;
    }
}
```

Health probes: `GET /alive` (process up, Docker healthcheck) and `GET /health` (also checks
Postgres). Both are allowed during first-run.
