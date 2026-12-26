# Unraid and Kubernetes

Install K7 without Docker Compose.

## Unraid

::::: steps

### Install PostgreSQL

Take the official `postgres:18` image and map its folder to `/var/lib/postgresql`.

### Install K7

Search for **K7** in the **Apps** tab, then fill in the fields of the database. K7 creates its database at the first start.

### Create your account

Open the page, and paste the setup token written in the logs of the container.

:::::

The full guide, with the Docker network, is on the page of the [Unraid template](https://github.com/kaybi-gh/unraid-templates#install).

## Kubernetes

The chart is on GHCR. Choose a version on the [releases page](https://github.com/kaybi-gh/K7/releases).

```bash
helm install k7 oci://ghcr.io/kaybi-gh/charts/k7 \
  --version 1.2.3 \
  --set database.mode=cnpg \
  --set security.apiKeysHashSecret=a-long-random-text
```

- `cnpg`: a Postgres cluster made by the [CloudNativePG operator](https://cloudnative-pg.io/), which has to be installed.
- `deployment`: one Postgres, for a trial or a home server.
- `external` (default): yours. Fill in `database.external.host`, `.user` and `.password`.

Other useful values:

- `persistence`: keep `/data`.
- `mediaVolumes`: mount your media, read only.
- `baseUrl`, `security.forceHttps=true`: behind an ingress with HTTPS.
- `setup.adminUsername`, `setup.adminPassword`: create the administrator without the setup page.

Without the last two, read the setup token in the logs: `kubectl logs deploy/k7-k7`.

- Run a single copy of K7 per database.
- The image starts as root, then changes user: it does not fit a namespace with the `restricted` level as it is.
- `/alive` tells that K7 is running, `/health` that it also reaches its database.
