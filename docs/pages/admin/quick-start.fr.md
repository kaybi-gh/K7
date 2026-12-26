<!-- english: 2f55de49 -->

# Installer K7

D'un dossier vide à votre premier film à l'écran, avec Docker Compose.

::: need
**Il vous faut**

- Docker Engine avec Docker Compose v2
- Un dossier avec des films, des séries ou de la musique
:::

::::: steps

### Récupérer les deux fichiers

`docker-compose.yaml` décrit K7 et sa base Postgres. `.env` contient vos mots de passe.

```bash
mkdir k7 && cd k7
curl -O https://raw.githubusercontent.com/kaybi-gh/K7/main/docker-compose.yaml
curl -o .env https://raw.githubusercontent.com/kaybi-gh/K7/main/.env.example
```

### Choisir vos secrets

Ouvrez `.env` et remplacez les deux valeurs. K7 ne démarre pas sans elles.

```ini
POSTGRES_PASSWORD=un-mot-de-passe-solide
SECURITY__APIKEYS__HASHSECRET=un-long-texte-au-hasard
```

Vous pouvez aussi choisir ici le **jeton de configuration**. K7 le demande avant de créer le premier compte, pour qu'un inconnu qui trouve l'adresse ne devienne pas administrateur. Sans cette ligne, K7 en crée un au démarrage.

```ini
K7_SETUP_TOKEN=un-autre-texte-au-hasard
```

`openssl rand -hex 32` affiche une bonne valeur pour chacun.

<details>
<summary>Vous utilisez Authentik, Pocket ID ou un autre service de connexion (OIDC)</summary>

Réglez-le maintenant, et votre compte administrateur peut venir de ce service, sans mot de passe K7 ni jeton de configuration. K7 doit déjà avoir son adresse publique en HTTPS. Suivez [Connexion avec un autre service](oidc.md) avant d'ouvrir K7 pour la première fois.

Vous pouvez aussi le faire plus tard : un compte existant peut être relié au service.

</details>

### Montrer vos médias à K7

Dans `docker-compose.yaml`, remplacez le volume d'exemple de `k7-server` par vos dossiers. À gauche, le dossier de votre machine. À droite, celui que K7 voit.

```yaml
volumes:
  - k7-data:/data
  - /home/moi/films:/media/movies:ro
  - /home/moi/series:/media/series:ro
```

`:ro` veut dire lecture seule : K7 lit vos fichiers et ne les modifie jamais.

### Démarrer

```bash
docker compose up -d
```

### Récupérer le jeton de configuration

Vous l'avez choisi dans `.env`, ou vous passerez par OIDC ? Allez à l'étape suivante. Sinon, K7 en a écrit un dans ses journaux :

```bash
docker compose logs --no-log-prefix k7-server | grep -B 2 -A 1 K7_SETUP_TOKEN
```

<pre class="console"><code>[20:14:03 WRN] ============================================================
[20:14:03 WRN] K7 first-run setup required. Use this token on /setup:
[20:14:03 WRN] K7_SETUP_TOKEN=<mark>F/fvMiBgP19IFor+hdpde5qOAm5g4AJkSSoo5WTOqqI=</mark>
[20:14:03 WRN] ============================================================</code></pre>

Copiez tout ce qui suit `K7_SETUP_TOKEN=`, y compris le `=` de la fin. Le jeton ne sert plus une fois le compte créé.

### Créer votre compte

Ouvrez `http://localhost:7080` ou, depuis un autre ordinateur, `http://` suivi de l'adresse IP du serveur et de `:7080`. Choisissez un nom et un mot de passe, et collez le jeton dans **Jeton de configuration**. Ce premier compte est l'administrateur.

Si vous avez réglé OIDC, choisissez plutôt le bouton de votre service, sous le formulaire. K7 ne demande alors pas de jeton.

### Ajouter votre première bibliothèque

Allez dans **Administration > Contenu > Bibliothèques**, choisissez **Nouvelle bibliothèque**, puis le type de média. Le dossier est la partie droite de la ligne écrite plus haut, par exemple `/media/movies`.

![La fenêtre Nouvelle bibliothèque avec le nom Films et le dossier /media/movies](../../../site/src/captures/library-{lang}.jpg "Une bibliothèque par type de média.")

:::::

K7 parcourt le dossier dès que la bibliothèque est créée. Les affiches et les résumés arrivent pendant que vous naviguez : voir [Comprendre un scan](scan.md).

## Ensuite

- [Créez des comptes](accounts.md) pour vos proches, et envoyez-leur l'adresse et les [Premiers pas](../use/first-steps.md).
- [Activez la connexion avec un autre service](oidc.md) (OIDC) : Authentik, Pocket ID, Zitadel, Authelia, Keycloak.
- [Réglez l'expérience par défaut](defaults.md) : langue, thème, accueil.
- [Activez la carte graphique](transcoding.md) si plusieurs personnes regardent en même temps.
- [Rapportez votre historique](import.md) depuis Plex, Jellyfin ou Spotify.

## Si ça ne marche pas

<details>
<summary>K7 ne trouve aucun fichier dans le dossier</summary>

Vérifiez que la bibliothèque utilise le dossier que K7 voit (`/media/movies`), pas celui de votre machine. Vérifiez ensuite qui peut lire les fichiers : le conteneur tourne avec l'utilisateur `911`. Mettez dans `.env` le `PUID` et le `PGID` du propriétaire de vos médias, puis relancez `docker compose up -d`.

</details>

<details>
<summary>Un film ou un épisode n'est pas reconnu</summary>

Un film a besoin de son année, et un épisode de son numéro. Par exemple :

```text
movies/Nom du film (2019).mkv
series/Nom de la série/Season 01/Nom de la série - S01E01.mkv
music/Artiste/Album/01 - Morceau.flac
```

Bien d'autres noms marchent : voir [Ajouter vos médias](libraries.md).

</details>

<details>
<summary>La page demande un jeton que je ne trouve pas</summary>

Il est réécrit dans les journaux à chaque démarrage tant que le compte n'existe pas. Lancez `docker compose restart k7-server`, puis la ligne `grep` ci-dessus. Si vous avez choisi le jeton dans `.env`, c'est celui-là.

</details>

## Avant de l'ouvrir sur internet

- Placez K7 derrière [un reverse proxy en HTTPS](reverse-proxy.md) et mettez `SECURITY__FORCEHTTPS=true`.
- Renseignez l'adresse publique dans `BaseUrl` : [la fédération et la connexion externe](configuration.md) en ont besoin.
- Prévoyez des [sauvegardes](backup.md) de la base et de `/data`.

Vous n'utilisez pas Docker Compose ? Voir [Unraid](platforms.md#unraid) ou [Kubernetes](platforms.md#kubernetes).
