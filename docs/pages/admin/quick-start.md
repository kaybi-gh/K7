# Install K7

From an empty folder to your first movie on screen, with Docker Compose.

::: need
**You need**

- Docker Engine with Docker Compose v2
- A folder with movies, series or music
:::

::::: steps

### Get the two files

`docker-compose.yaml` describes K7 and its Postgres database. `.env` holds your passwords.

```bash
mkdir k7 && cd k7
curl -O https://raw.githubusercontent.com/kaybi-gh/K7/main/docker-compose.yaml
curl -o .env https://raw.githubusercontent.com/kaybi-gh/K7/main/.env.example
```

### Set your secrets

Open `.env` and replace both values. K7 does not start without them.

```ini
POSTGRES_PASSWORD=a-strong-password
SECURITY__APIKEYS__HASHSECRET=a-long-random-text
```

You can also choose the **setup token** here. K7 asks for it before it creates the first account, so that a stranger who finds the address cannot become the administrator. Without this line, K7 makes one up when it starts.

```ini
K7_SETUP_TOKEN=another-random-text
```

`openssl rand -hex 32` prints a good value for each of them.

<details>
<summary>You use Authentik, Pocket ID or another sign-in service (OIDC)</summary>

Set it up now, and your administrator account can come from it, with no K7 password and no setup token. K7 must already have its public address in HTTPS. Follow [Sign-in with another service](oidc.md) before you open K7 for the first time.

You can also do it later: an existing account can be linked to the service.

</details>

### Show K7 your media

In `docker-compose.yaml`, replace the example volume of `k7-server` with your own folders. The left side is the folder on your machine, the right side is the one K7 sees.

```yaml
volumes:
  - k7-data:/data
  - /home/me/movies:/media/movies:ro
  - /home/me/series:/media/series:ro
```

`:ro` means read only: K7 reads your files and never changes them.

### Start

```bash
docker compose up -d
```

### Get the setup token

You chose it in `.env`, or you will sign in with OIDC? Go to the next step. Otherwise, K7 wrote one in its logs:

```bash
docker compose logs --no-log-prefix k7-server | grep -B 2 -A 1 K7_SETUP_TOKEN
```

<pre class="console"><code>[20:14:03 WRN] ============================================================
[20:14:03 WRN] K7 first-run setup required. Use this token on /setup:
[20:14:03 WRN] K7_SETUP_TOKEN=<mark>F/fvMiBgP19IFor+hdpde5qOAm5g4AJkSSoo5WTOqqI=</mark>
[20:14:03 WRN] ============================================================</code></pre>

Copy everything after `K7_SETUP_TOKEN=`, including the `=` at the end. The token stops working once the account exists.

### Create your account

Open `http://localhost:7080`, or `http://` followed by the IP address of the server and `:7080` from another computer. Choose a name and a password, and paste the token in **Setup token**. This first account is the administrator.

If you set up OIDC, choose the button of your service under the form instead. K7 then asks for no token.

### Add your first library

Go to **Administration > Content > Libraries**, choose **New library**, then the kind of media. The folder is the right side of the line you wrote earlier, such as `/media/movies`.

![The New library window with the name Movies and the folder /media/movies](../../../site/src/captures/library-{lang}.jpg "One library per kind of media.")

:::::

K7 scans the folder as soon as the library is created. Posters and descriptions arrive while you browse: see [Understand a scan](scan.md).

## Then

- [Create accounts](accounts.md) for the people around you, and send them the address and [First steps](../use/first-steps.md).
- [Turn on sign-in with another service](oidc.md) (OIDC): Authentik, Pocket ID, Zitadel, Authelia, Keycloak.
- [Set the default experience](defaults.md): language, theme, home page.
- [Turn on the graphics card](transcoding.md) if several people watch at once.
- [Bring your history](import.md) from Plex, Jellyfin or Spotify.

## If it does not work

<details>
<summary>K7 finds no file in the folder</summary>

Check that the library uses the folder K7 sees (`/media/movies`), not the one on your machine. Then check who may read the files: the container runs as user `911`. Set `PUID` and `PGID` in `.env` to the owner of your media, and run `docker compose up -d` again.

</details>

<details>
<summary>A movie or an episode is not recognized</summary>

A movie needs its year, and an episode its number. For example:

```text
movies/Movie Name (2019).mkv
series/Show Name/Season 01/Show Name - S01E01.mkv
music/Artist/Album/01 - Track.flac
```

Many other names work: see [Add your media](libraries.md).

</details>

<details>
<summary>The setup page asks for a token I cannot find</summary>

It is written in the logs again at each start until the account exists. Run `docker compose restart k7-server`, then the `grep` line above. If you chose the token in `.env`, it is that one.

</details>

## Before you open it to the internet

- Put K7 behind [a reverse proxy with HTTPS](reverse-proxy.md) and set `SECURITY__FORCEHTTPS=true`.
- Set `BaseUrl` to the public address: [federation and external sign-in](configuration.md) need it.
- Plan [backups](backup.md) of the database and of `/data`.

Not using Docker Compose? See [Unraid](platforms.md#unraid) or [Kubernetes](platforms.md#kubernetes).
