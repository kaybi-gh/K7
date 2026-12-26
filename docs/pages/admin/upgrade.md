# Update K7

Move to a new version without losing anything.

::::: steps

### Back up

Follow [Back up and restore](backup.md). You cannot go back to an older version without a backup.

### Read the release notes

They are on [GitHub](https://github.com/kaybi-gh/K7/releases). Look for the changes that ask something of you.

### Update

```bash
docker compose pull
docker compose up -d
docker compose logs -f k7-server
```

K7 updates its database by itself at the first start.

:::::

## Choose how fast you follow

| Image | What you get |
|---|---|
| `ghcr.io/kaybi-gh/k7:latest` | Each new version |
| `ghcr.io/kaybi-gh/k7:1` | The versions that start with 1 |
| `ghcr.io/kaybi-gh/k7:1.2.3` | This one only, until you change it |
| `ghcr.io/kaybi-gh/k7:edge` | Each change, before it is released |

An exact version is safer for a server other people rely on.

> [!WARNING]
> `edge` is for testing, on amd64 (Intel or AMD) only. It can break, and it can change the database in a way the current version cannot read. Back up first, or use a second server.

## Postgres does not start after the update

The logs mention `/var/lib/postgresql/data` and `pg_upgrade`. Postgres 18 stores its files in another place, and an old volume cannot be reused as it is.

:::: tabs

::: tab New server

Nothing is stored yet. Take the current `docker-compose.yaml`, whose volume points to `/var/lib/postgresql`, then recreate the containers.

:::

::: tab Server with data

Save the data with the old version, empty the volume, then restore. Replace `PROJECT` with the beginning of the name shown by `docker volume ls`.

1. Stop everything, then start an old Postgres on the same volume:

```bash
docker compose down
source .env
docker run --rm -d --name k7-pg17 -v PROJECT_k7-postgres-data:/var/lib/postgresql/data -e POSTGRES_PASSWORD="$POSTGRES_PASSWORD" postgres:17-alpine
```

2. Save, and check that the file is not empty:

```bash
docker exec k7-pg17 pg_dump -U postgres -d K7 -Fc > k7-before-pg18.dump
ls -lh k7-before-pg18.dump
docker stop k7-pg17
```

3. Delete the volume of Postgres only. Never use `docker compose down -v`, which also deletes `/data`.

```bash
docker volume rm PROJECT_k7-postgres-data
```

4. Start the new Postgres, restore, then start K7:

```bash
docker compose up -d --wait postgres
docker compose exec -T postgres pg_restore -U postgres -d K7 --clean --if-exists < k7-before-pg18.dump
docker compose up -d
```

Keep the file until you have checked your libraries.

:::

::::
