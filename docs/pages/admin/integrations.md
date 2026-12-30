# Connect other services

Prepare Last.fm and Trakt for everyone, and let AudioMuse suggest music.

## Last.fm and Trakt

::: where
Administration > Integrations > Scrobbling
:::

Each person links their own account, but these two services first need a key for the server.

| Service | Where to create the key | What to copy |
|---|---|---|
| **Last.fm** | [last.fm/api/account/create](https://www.last.fm/api/account/create) | API key and secret |
| **Trakt** | [trakt.tv/oauth/applications](https://trakt.tv/oauth/applications) | Client ID and secret |

The Last.fm key also shows similar artists on the artist pages. The other services need nothing from you. **Enable scrobbling** turns everything off at once for the server.

Your own webhooks can reach a service on the server's network, such as `http://yamtrack:8000`. For the other accounts, turn on **User webhooks to the local network**. Only do it if you trust them: they can then send requests to any service on that network.

## AudioMuse AI

[AudioMuse AI](https://github.com/NeptuneHub/AudioMuse-AI) listens to your music and finds tracks that sound alike. It runs next to K7, on your own machine.

::::: steps

### Create a key in K7

In **Administration > Integrations > API Keys**. A read key is enough. Choose a write key only if AudioMuse has to create playlists by itself.

### Add K7 in AudioMuse

Choose the type **Navidrome**, enter the address of K7 (port `7080`) and paste the key in **API key**. Leave the user name and the password empty.

### Connect K7 to AudioMuse

::: where
Administration > Integrations > AudioMuse AI
:::

Turn it on, enter the address of AudioMuse, then test the connection.

:::::

**Analyse new music automatically** starts an analysis some time after the last file arrives. The first one covers the whole library and can take long.

Once it is ready, everyone gets similar radios, a search by description and playlists made from a sentence. See [Music](../features/music.md).

## Radarr, Sonarr and Lidarr

They receive the titles people ask for. See [Turn on requests](requests-setup.md).

## Your own scripts

**API Keys** creates keys for the K7 API, to send in the `X-Api-Key` header. The scope sets the rights of a key: **Read** has those of a guest, **Write** those of a user, **Admin** those of an administrator. Choose the lowest one that works, and delete the keys you no longer use.
