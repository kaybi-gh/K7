<!-- english: 3fb26230 -->

# Sauvegarder et restaurer

Gardez ce qui ne se reconstruit pas, et sachez comment le remettre en place.

K7 n'a pas de bouton de sauvegarde. Vous sauvegardez deux choses vous-même : la base de données et le dossier `/data`.

## Ce qu'il faut garder

| Quoi | Où | Nécessaire |
|---|---|---|
| La base de données | Le volume Postgres | Oui |
| Les clés du serveur | `/data/config` | Oui, avec la base de données |
| Vos médias | Vos propres dossiers | Oui |
| Vos réglages | `docker-compose.yaml` et `.env` | Oui |
| Les affiches | `/data/metadatas` | Conseillé. K7 peut les retélécharger, lentement |
| Journaux, conversions | `/data/logs`, `/data/transcoding` | Non |

> [!IMPORTANT]
> Restaurez `/data/config` et la base de données du même jour. Avec des clés différentes, tout le monde doit se reconnecter et les liens avec d'autres serveurs peuvent se rompre.

## Sauvegarder

```bash
docker compose exec -T postgres pg_dump -U postgres -d K7 -Fc > k7.dump
docker compose cp k7-server:/data/config ./k7-config
```

Copiez les deux sur un autre disque ou une autre machine. Pour le faire chaque nuit, mettez les deux commandes dans un script et lancez-le avec cron, le planificateur de votre NAS ou un minuteur systemd. Gardez plusieurs jours, et essayez une restauration une fois.

## Restaurer

::::: steps

### Arrêter K7

```bash
docker compose stop k7-server
```

### Remettre la base de données

Cette commande remplace tout ce que contient la base actuelle.

```bash
docker compose exec -T postgres pg_restore -U postgres -d K7 --clean --if-exists < k7.dump
```

### Remettre les clés

```bash
docker compose cp ./k7-config/. k7-server:/data/config
```

### Redémarrer

```bash
docker compose start k7-server
```

Connectez-vous et ouvrez un titre pour vérifier que les dossiers de médias sont les bons.

:::::

## Avec Sqlite

Arrêtez K7, puis copiez le fichier `.db` et `/data`.
