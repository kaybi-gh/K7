# Fix a problem

Start from what you see, or from the line in the logs.

```bash
docker compose logs -f k7-server
```

The same logs are in `/data/logs`. To write more, set `Serilog__MinimumLevel__Default=Debug`.

## K7 does not start

<details>
<summary>It cannot reach the database</summary>

`Database__Server` must be `postgres`, the name of the service, not `localhost`. Check the password too.

</details>

<details>
<summary>It stops at once, about a missing secret</summary>

Set `SECURITY__APIKEYS__HASHSECRET` in `.env`.

</details>

<details>
<summary>Postgres mentions /var/lib/postgresql/data</summary>

See [Update K7](upgrade.md#postgres-does-not-start-after-the-update).

</details>

<details>
<summary>The setup page comes back every time</summary>

The setup was never finished, or the volume of the database was deleted.

</details>

<details>
<summary>Accounts and settings are gone after an update</summary>

`/data` is not on a volume. See [the folders](configuration.md#folders).

</details>

## Nobody can sign in

<details>
<summary>AntiforgeryOptions.Cookie.SecurePolicy = Always</summary>

You use HTTP. Set `SECURITY__FORCEHTTPS=false`, or go through your HTTPS address.

</details>

<details>
<summary>The page reloads forever</summary>

The proxy must send `X-Forwarded-Proto: https`. See [Reverse proxy](reverse-proxy.md).

</details>

<details>
<summary>The Windows or Android app stays on the sign-in page</summary>

Use the same `https://` address in the app and in the browser. On plain HTTP, set `SECURITY__FORCEHTTPS=false`.

</details>

<details>
<summary>Failed to determine the https port for redirect</summary>

Nothing. This message is expected with the sample file.

</details>

## Media

<details>
<summary>No file found</summary>

The library must use the folder K7 sees, such as `/media/movies`.

</details>

<details>
<summary>Permission denied</summary>

Set `PUID` and `PGID` to the owner of the files.

</details>

<details>
<summary>New files are not noticed: Realtime monitor ... created no watches</summary>

The folder is on a network share. Turn off **Real-time monitoring** for this library and keep the **Periodic scan (hours)**.

</details>

<details>
<summary>The same message with a very large local library</summary>

Raise `fs.inotify.max_user_watches` on the machine.

</details>

## Playback

<details>
<summary>Videos stop or do not start</summary>

Look at **Dashboard**, then check the free space of `/data/transcoding`.

</details>

<details>
<summary>The hardware encoder fails</summary>

See [Hardware transcoding](transcoding.md#if-it-does-not-work).

</details>

<details>
<summary>Only one person has the problem</summary>

Ask them to lower the quality, then to [send a report](../use/report-problem.md).

</details>

## Read a report

::: where
Administration > Health > Reports
:::

A report holds the logs and settings of the device, and what the server was doing at that moment. Names, addresses and passwords are removed from it. You can download it as one file to attach when you [report a bug](../feedback.md). **Server report** makes one without a device.

The server keeps five reports per account, for 14 days.
