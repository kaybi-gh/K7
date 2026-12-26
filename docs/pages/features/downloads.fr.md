<!-- english: 2171b71d -->

# Téléchargements

Un téléchargement copie un titre sur l'appareil, pour le lire sans le serveur. La fonction n'existe que dans les applications installées.

## Contenus téléchargeables

Film, épisode, album, artiste et playlist. Pour une vidéo, la piste audio et les sous-titres sont choisis avant. Le fichier d'origine est copié, sauf si la piste audio choisie doit être convertie.

## États d'un téléchargement

::: flow
- **En attente** Le titre attend son tour
- **Préparation** Le serveur prépare le fichier
- **Téléchargement** La progression est affichée
- **Téléchargé** Le titre se lit sans le serveur
:::

## Lecture sans connexion

- Quand le serveur ne répond pas, l'application propose les titres téléchargés.
- La progression et les notes sont enregistrées sur l'appareil, puis envoyées à la prochaine ouverture du profil en ligne.
- La musique écoutée hors ligne est alors aussi envoyée aux destinations de [scrobbling](scrobble.md).

## Cache automatique

Pendant la lecture, l'application stocke les prochains morceaux de la file. Leur nombre se règle séparément pour le Wi-Fi et pour les données mobiles.

## Stockage et réseau

| Réglage | Effet |
|---|---|
| Stockage max téléchargements | Limite des téléchargements |
| Stockage max cache | Limite du cache, vidé automatiquement |
| Téléchargements en Wi-Fi, en données mobiles | Autorisés ou non |

Vider le cache ne supprime jamais les téléchargements.

## Limites

- Les téléchargements appartiennent à l'appareil. Ils ne sont pas copiés sur les autres appareils du compte.
- Sur Android, les téléchargements continuent en arrière-plan. Forcer l'arrêt de l'application annule ceux en cours.
- Quand un ensemble est interrompu, les fichiers déjà complets sont conservés.
