# Import from another media server

Bring your history, your ratings and your playlists from Plex, Jellyfin, Tautulli, Tracearr or Spotify.

| Source | History | Ratings | Playlists |
|---|---|---|---|
| **Plex** | What was watched, without the date of each playback | Yes | Yes |
| **Jellyfin** | What was watched, without the date of each playback | Likes | Yes |
| **Tautulli** | Each playback | No | No |
| **Tracearr** 2.0 or later | Each playback | No | No |
| **Spotify** | From the files you ask Spotify for | Liked songs | Yes |

Your media files do not move: point K7 at the same folders.

> [!WARNING]
> An import cannot be undone. [Back up the database](backup.md) first: restoring it is the only clean way back.

::::: steps

### Scan your libraries first

The import then finds your titles in K7.

### Try without writing

`--dry-run` shows what would be imported, and for whom.

```bash
docker run --rm -it ghcr.io/kaybi-gh/k7-import:latest \
  --source plex \
  --source-url http://192.168.1.10:32400 \
  --source-api-key "your-plex-token" \
  --k7-url http://192.168.1.10:7080 \
  --dry-run
```

The tool shows a code. Open the address it gives, enter the code and sign in as an administrator.

### Link the accounts

Without this, each person gets a temporary account, to merge later in **Members > Users**.

```bash
--user-mapping "john:john" --user-mapping "jane:janet"
```

`--auto-map-users` links the accounts that have the same name.

### Import

Run the same command without `--dry-run`.

:::::

## Where to find the key

<details>
<summary>Plex</summary>

On [app.plex.tv](https://app.plex.tv), open a movie, then **Get Info > View XML**. The key follows `X-Plex-Token=` in the address.

</details>

<details>
<summary>Jellyfin</summary>

Dashboard, then API Keys.

</details>

<details>
<summary>Tautulli</summary>

Settings, then Web Interface.

</details>

<details>
<summary>Tracearr</summary>

Settings, then General.

</details>

<details>
<summary>Spotify</summary>

None for the history: ask for your data on [your account](https://www.spotify.com/account/privacy/), then use `--spotify-data-dir`.

</details>

## Useful options

- `--include history`: imports only this. Also `ratings`, `playlists`.
- `--only-match-existing`: ignores the titles K7 does not have. By default, it creates them without a file.
- `--users`: imports only these people.
- `--report report.txt`: writes the whole list to a file.

The Plex Home profiles, the folder mapping and all the options are in the [reference of the tool](../../../tools/K7.Import/README.md).
