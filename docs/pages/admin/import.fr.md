<!-- english: 3f861864 -->

# Importer depuis un autre serveur média

Rapportez votre historique, vos notes et vos playlists depuis Plex, Jellyfin, Tautulli, Tracearr ou Spotify.

| Source | Historique | Notes | Playlists |
|---|---|---|---|
| **Plex** | Ce qui a été vu, sans la date de chaque lecture | Oui | Oui |
| **Jellyfin** | Ce qui a été vu, sans la date de chaque lecture | Les favoris | Oui |
| **Tautulli** | Chaque lecture | Non | Non |
| **Tracearr** 2.0 ou plus | Chaque lecture | Non | Non |
| **Spotify** | Depuis les fichiers que vous demandez à Spotify | Titres aimés | Oui |

Vos fichiers ne bougent pas : indiquez à K7 les mêmes dossiers.

> [!WARNING]
> Un import ne s'annule pas. [Sauvegardez la base de données](backup.md) avant : la restaurer est la seule façon propre de revenir en arrière.

::::: steps

### Scanner d'abord vos bibliothèques

L'import retrouve ainsi vos titres dans K7.

### Essayer sans écrire

`--dry-run` montre ce qui serait importé, et pour qui.

```bash
docker run --rm -it ghcr.io/kaybi-gh/k7-import:latest \
  --source plex \
  --source-url http://192.168.1.10:32400 \
  --source-api-key "votre-jeton-plex" \
  --k7-url http://192.168.1.10:7080 \
  --dry-run
```

L'outil affiche un code. Ouvrez l'adresse qu'il donne, saisissez le code et connectez-vous en administrateur.

### Relier les comptes

Sinon, chaque personne reçoit un compte temporaire, à fusionner ensuite dans **Membres > Utilisateurs**.

```bash
--user-mapping "john:john" --user-mapping "jane:janet"
```

`--auto-map-users` relie les comptes qui portent le même nom.

### Importer

Lancez la même commande sans `--dry-run`.

:::::

## Où trouver la clé

<details>
<summary>Plex</summary>

Sur [app.plex.tv](https://app.plex.tv), ouvrez un film, puis **Obtenir des infos > Voir le XML**. La clé suit `X-Plex-Token=` dans l'adresse.

</details>

<details>
<summary>Jellyfin</summary>

Tableau de bord, puis Clés API.

</details>

<details>
<summary>Tautulli</summary>

Settings, puis Web Interface.

</details>

<details>
<summary>Tracearr</summary>

Settings, puis General.

</details>

<details>
<summary>Spotify</summary>

Aucune pour l'historique : demandez vos données sur [votre compte](https://www.spotify.com/account/privacy/), puis utilisez `--spotify-data-dir`.

</details>

## Les options utiles

- `--include history` : n'importe que cela. Aussi `ratings`, `playlists`.
- `--only-match-existing` : ignore les titres que K7 n'a pas. Par défaut, il les crée sans fichier.
- `--users` : n'importe que ces personnes.
- `--report rapport.txt` : écrit la liste complète dans un fichier.

Les profils Plex Home, la correspondance des dossiers et toutes les options sont dans la [référence de l'outil](../../../tools/K7.Import/README.md), en anglais.
