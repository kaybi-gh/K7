# Configuration reference

Every setting K7 reads when it starts. The others are in the **Administration** pages.

Write them in the `environment` of `k7-server`, with two underscores between the levels, then run `docker compose up -d`. Several already have a line in the sample `docker-compose.yaml`: change that line instead of adding a second one.

> [!TIP]
> To keep a secret out of the file, add `__File` to its name and give the path of a file: `Database__Password__File=/run/secrets/postgres_password`.

## Server

| Setting | Default | What it does |
|---|---|---|
| `BaseUrl` | `https://localhost:7443` | Public address of the server. Needed for links with other servers and for external sign-in |
| `Server__Name` | Empty | Name shown to linked servers and in link previews |
| `AllowedHosts` | `*` | Host names K7 answers to |
| `Cors__Origins` | Empty | Other sites allowed to call the API |

## Database

| Setting | Default | What it does |
|---|---|---|
| `Database__Provider` | `Postgres` | `Postgres` or `Sqlite` |
| `Database__Server` | `localhost` | Address of Postgres |
| `Database__Port` | `5432` | Port |
| `Database__UserID` | `postgres` | User |
| `Database__Password` | Empty | Password |
| `Database__Name` | Empty | Name of the database. For Sqlite, a path without `.db`, such as `/data/k7` |
| `Database__MaxPoolSize` | `50` | Connections kept open with Postgres |

Sqlite works, but it is slower. Prefer Postgres for a server you keep.

## Sign-in

| Setting | Default | What it does |
|---|---|---|
| `Authentication__Local__SignInEnabled` | `true` | Sign-in with a K7 password |
| `Authentication__Local__RegistrationEnabled` | `false` | Anyone can create an account |
| `Authentication__Oidc__Enabled` | `false` | Sign-in with another service |
| `Authentication__Oidc__Authority` | Empty | Address of the issuer |
| `Authentication__Oidc__ClientId` | Empty | Client ID |
| `Authentication__Oidc__ClientSecret` | Empty | Client secret |
| `Authentication__Oidc__Scopes` | `openid,profile` | What K7 asks the service for |
| `Authentication__Oidc__DisplayName` | `Oidc` | Text of the button |
| `Authentication__Oidc__AutomaticAccountCreation` | `true` | Creates the account at the first sign-in |
| `Authentication__Oidc__WebSessionLifetime` | `7.00:00:00` | How long the browser stays signed in, here 7 days |

The steps are in [Sign-in with another service](oidc.md).

## Security

| Setting | Default | What it does |
|---|---|---|
| `Security__ApiKeys__HashSecret` | Required | Secret that protects the API keys. Changing it cancels them all |
| `Security__ForceHttps` | `true` | Requires HTTPS. The sample file sets it to `false` for the first start |
| `Security__TrustPrivateProxies` | `true` | Trusts a proxy on a private network |
| `Security__KnownProxies` | Empty | Addresses of the trusted proxies. Replaces the private networks |
| `Security__Federation__AllowInsecurePeerHttp` | `false` | Accepts linked servers without HTTPS |
| `Security__Federation__BlockPrivatePeerUrls` | `false` | Refuses linked servers on a private network |

## Folders

| Setting | In the sample file | What it holds |
|---|---|---|
| `Paths__Config` | `/data/config` | Keys of the server. Must be kept |
| `Paths__Metadatas` | `/data/metadatas` | Posters and pictures |
| `Paths__Logs` | `/data/logs` | Logs |
| `Paths__Transcoding` | `/data/transcoding` | Videos being converted. Can be emptied |
| `Paths__FFMpegBinaryFolder` | Empty | Folder of ffmpeg, when it is not the one of the image |

Without an absolute path on a volume, these files disappear when the container is recreated.

## First start

| Setting | What it does |
|---|---|
| `K7_SETUP_TOKEN` | Chooses the setup token instead of reading it in the logs |
| `K7_ADMIN_USERNAME`, `K7_ADMIN_PASSWORD` | Create the administrator without the setup page |
| `K7_ADMIN_EMAIL` | Its email address, optional |

## Container

| Setting | Default | What it does |
|---|---|---|
| `PUID`, `PGID` | `911` | User and group that read your files |
| `DOTNET_GCConserveMemory` | Empty | From 1 to 9. Uses less memory, a little more processor |
| `DOTNET_gcServer` | `0` | `1` for a large server with many people |

## Logs

| Setting | Default | What it does |
|---|---|---|
| `Serilog__MinimumLevel__Default` | `Warning` | `Debug` writes much more |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Empty | Sends the logs to an OpenTelemetry collector |

## Addresses for your tools

| Address | What it is for |
|---|---|
| `/alive` | Answers when K7 runs |
| `/health` | Answers when K7 also reaches its database. Use it for a monitor such as Uptime Kuma |
| `/openapi/specification.json` | Description of the whole API, for your scripts |
| `/rest` | OpenSubsonic address, for music apps |

## Example file

`.env` also accepts `POSTGRES_USER`, `POSTGRES_DB` and `POSTGRES_PORT`. Change the first two before the first start only: Postgres does not read them again.
