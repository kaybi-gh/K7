<!-- english: f35e1114 -->

# Importer depuis un autre serveur média

Un outil en ligne de commande copie dans K7 l'historique, les notes et les playlists d'un autre service. Les fichiers des médias ne sont pas déplacés.

## Données par source

| Source | Historique | Notes | Playlists |
|---|---|---|---|
| **Plex** | Titres vus | Oui | Oui |
| **Jellyfin** | Titres vus | Les « J'aime » | Oui |
| **Tautulli** | Chaque lecture, avec sa date | Non | Non |
| **Tracearr** | Chaque lecture, avec sa date | Non | Non |
| **Spotify** | Chaque lecture, d'après les fichiers exportés par Spotify | Titres aimés | Oui |

La position des titres en cours est aussi copiée. Ils apparaissent dans **Continuer à regarder**.

## Correspondance des titres

Un titre est cherché par son identifiant chez les fournisseurs, puis par le chemin de son fichier, puis par son nom. Un titre absent de K7 est créé sans fichier. Une option laisse ces titres de côté.

## Correspondance des comptes

Les comptes de la source sont reliés à ceux de K7 un par un, ou par leur nom. Un compte sans correspondance donne un compte provisoire, qui peut être fusionné ensuite.

## Essai

Un essai liste ce qui serait importé, pour chaque compte, sans rien écrire.

## Limites

- Un import ne peut pas être annulé. La base de données doit être sauvegardée avant.
- Plex et Jellyfin ne fournissent pas la date de chaque lecture. Tautulli et Tracearr les complètent.
- Les playlists intelligentes de Plex ne sont pas importées par défaut.
- L'outil demande un accès administrateur.
