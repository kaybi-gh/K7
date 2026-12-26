<!-- english: 9af831fd -->

# Unraid et Kubernetes

Installez K7 sans Docker Compose.

## Unraid

::::: steps

### Installer PostgreSQL

Prenez l'image officielle `postgres:18` et reliez son dossier à `/var/lib/postgresql`.

### Installer K7

Cherchez **K7** dans l'onglet **Apps**, puis remplissez les champs de la base de données. K7 crée sa base au premier démarrage.

### Créer votre compte

Ouvrez la page, et collez le jeton de configuration écrit dans les journaux du conteneur.

:::::

Le guide complet, avec le réseau Docker, est sur la page du [modèle Unraid](https://github.com/kaybi-gh/unraid-templates#install), en anglais.

## Kubernetes

Le chart est sur GHCR. Choisissez une version sur la [page des versions](https://github.com/kaybi-gh/K7/releases).

```bash
helm install k7 oci://ghcr.io/kaybi-gh/charts/k7 \
  --version 1.2.3 \
  --set database.mode=cnpg \
  --set security.apiKeysHashSecret=un-long-texte-au-hasard
```

- `cnpg` : un cluster Postgres créé par l'[opérateur CloudNativePG](https://cloudnative-pg.io/), à installer avant.
- `deployment` : un seul Postgres, pour un essai ou un serveur à la maison.
- `external` (par défaut) : la vôtre. Remplissez `database.external.host`, `.user` et `.password`.

D'autres valeurs utiles :

- `persistence` : garder `/data`.
- `mediaVolumes` : monter vos médias, en lecture seule.
- `baseUrl`, `security.forceHttps=true` : derrière un ingress en HTTPS.
- `setup.adminUsername`, `setup.adminPassword` : créer l'administrateur sans la page d'installation.

Sans ces deux dernières, lisez le jeton de configuration dans les journaux : `kubectl logs deploy/k7-k7`.

- Lancez une seule copie de K7 par base de données.
- L'image démarre en root, puis change d'utilisateur : elle ne convient pas telle quelle à un espace de noms de niveau `restricted`.
- `/alive` indique que K7 tourne, `/health` qu'il joint aussi sa base de données.
