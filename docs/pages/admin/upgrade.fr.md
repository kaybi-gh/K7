<!-- english: 11ea008d -->

# Mettre K7 à jour

Passez à une nouvelle version sans rien perdre.

::::: steps

### Sauvegarder

Suivez [Sauvegarder et restaurer](backup.md). Sans sauvegarde, vous ne pouvez pas revenir à une version plus ancienne.

### Lire les notes de version

Elles sont sur [GitHub](https://github.com/kaybi-gh/K7/releases). Cherchez les changements qui vous demandent quelque chose.

### Mettre à jour

```bash
docker compose pull
docker compose up -d
docker compose logs -f k7-server
```

K7 met sa base de données à jour tout seul au premier démarrage.

:::::

## Choisir à quel rythme suivre

| Image | Ce que vous recevez |
|---|---|
| `ghcr.io/kaybi-gh/k7:latest` | Chaque nouvelle version |
| `ghcr.io/kaybi-gh/k7:1` | Les versions qui commencent par 1 |
| `ghcr.io/kaybi-gh/k7:1.2.3` | Celle-ci seulement, jusqu'à ce que vous la changiez |
| `ghcr.io/kaybi-gh/k7:edge` | Chaque changement, avant sa sortie |

Une version exacte est plus sûre pour un serveur dont d'autres dépendent.

> [!WARNING]
> `edge` sert à tester, sur amd64 (Intel ou AMD) seulement. Elle peut mal fonctionner, et modifier la base de données d'une façon que la version actuelle ne sait pas lire. Sauvegardez d'abord, ou utilisez un second serveur.

## Postgres ne démarre plus après la mise à jour

Les journaux parlent de `/var/lib/postgresql/data` et de `pg_upgrade`. Postgres 18 range ses fichiers ailleurs, et un ancien volume ne peut pas être réutilisé tel quel.

:::: tabs

::: tab Nouveau serveur

Rien n'est encore enregistré. Prenez le `docker-compose.yaml` actuel, dont le volume pointe vers `/var/lib/postgresql`, puis recréez les conteneurs.

:::

::: tab Serveur avec des données

Sauvegardez les données avec l'ancienne version, videz le volume, puis restaurez. Remplacez `PROJECT` par le début du nom affiché par `docker volume ls`.

1. Arrêtez tout, puis lancez un ancien Postgres sur le même volume :

```bash
docker compose down
source .env
docker run --rm -d --name k7-pg17 -v PROJECT_k7-postgres-data:/var/lib/postgresql/data -e POSTGRES_PASSWORD="$POSTGRES_PASSWORD" postgres:17-alpine
```

2. Sauvegardez, et vérifiez que le fichier n'est pas vide :

```bash
docker exec k7-pg17 pg_dump -U postgres -d K7 -Fc > k7-before-pg18.dump
ls -lh k7-before-pg18.dump
docker stop k7-pg17
```

3. Supprimez uniquement le volume de Postgres. N'utilisez jamais `docker compose down -v`, qui supprime aussi `/data`.

```bash
docker volume rm PROJECT_k7-postgres-data
```

4. Lancez le nouveau Postgres, restaurez, puis lancez K7 :

```bash
docker compose up -d --wait postgres
docker compose exec -T postgres pg_restore -U postgres -d K7 --clean --if-exists < k7-before-pg18.dump
docker compose up -d
```

Gardez le fichier jusqu'à ce que vous ayez vérifié vos bibliothèques.

:::

::::
