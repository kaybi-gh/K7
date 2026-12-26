# Back up and restore

Save what cannot be rebuilt, and know how to bring it back.

K7 has no backup button. You save two things yourself: the database and the `/data` folder.

## What to save

| What | Where | Needed |
|---|---|---|
| Database | The Postgres volume | Yes |
| Keys of the server | `/data/config` | Yes, together with the database |
| Your media | Your own folders | Yes |
| Your settings | `docker-compose.yaml` and `.env` | Yes |
| Posters | `/data/metadatas` | Recommended. K7 can download them again, slowly |
| Logs, conversions | `/data/logs`, `/data/transcoding` | No |

> [!IMPORTANT]
> Restore `/data/config` and the database from the same day. With different keys, everybody has to sign in again and the links with other servers can break.

## Save

```bash
docker compose exec -T postgres pg_dump -U postgres -d K7 -Fc > k7.dump
docker compose cp k7-server:/data/config ./k7-config
```

Copy both to another disk or another machine. To do it every night, put the two commands in a script and start it with cron, the scheduler of your NAS or a systemd timer. Keep several days, and try a restore once.

## Restore

::::: steps

### Stop K7

```bash
docker compose stop k7-server
```

### Bring the database back

This replaces everything in the current one.

```bash
docker compose exec -T postgres pg_restore -U postgres -d K7 --clean --if-exists < k7.dump
```

### Bring the keys back

```bash
docker compose cp ./k7-config/. k7-server:/data/config
```

### Start again

```bash
docker compose start k7-server
```

Sign in and open a title to check that the media folders are the right ones.

:::::

## With Sqlite

Stop K7, then copy the `.db` file and `/data`.
