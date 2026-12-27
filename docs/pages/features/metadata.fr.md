<!-- english: 19cd27f3 -->

# Affiches et informations

K7 identifie les fichiers et ajoute les affiches, les textes, la distribution et les paroles à partir de bases en ligne. Les fichiers des médias ne sont jamais modifiés.

![La page d'un film, avec son affiche, son fond et sa distribution](../../../site/src/captures/look-movie-2-{lang}.jpg)

## Sources

| Source | Usage |
|---|---|
| **TMDb** | Films, séries, personnes |
| **TheTVDB** | Séries, surtout la numérotation des épisodes |
| **MusicBrainz**, **Cover Art Archive** | Artistes, albums, pochettes |
| **LRCLIB** | Paroles |

Aucune clé n'est nécessaire. Pour une série, TMDb et TheTVDB se complètent : l'un donne la numérotation, l'autre ajoute les notes, la distribution et les images qui manquent. La façon dont un fichier trouve son titre est décrite dans [Identification des médias](identification.md).

## Langue

Les textes sont dans la langue de la bibliothèque. Quand un texte manque, la langue de secours est utilisée, l'anglais par défaut.

## Image d'un épisode

Quand aucune base n'a d'image pour un épisode, K7 en crée une à partir de la vidéo. Il évite le générique de début, celui de fin et les images noires. Un administrateur peut aussi la demander dans **Modifier les métadonnées**.

## Modifications manuelles

Un administrateur peut changer tout texte ou toute image dans **Modifier les métadonnées**. Un champ verrouillé n'est pas écrasé par les mises à jour.

## Thèmes musicaux et bandes-annonces

- **Thème** : le fichier `theme.mp3` du dossier ou, pour une série, un extrait tiré du générique. Il se lance sur la page du titre et s'arrête quand une vidéo démarre. Il peut être coupé pour un compte, ou rendu muet sur un appareil, dans **Lecture vidéo**, **Thème musical**.
- **Bande-annonce** : disponible quand TMDb ou TheTVDB en a une. Elle se lit dans K7, ou dans l'application YouTube quand **Ouvrir les bandes-annonces dans YouTube** est activé. Android TV utilise toujours l'application YouTube quand elle est installée.

## Liens entre les titres

- Chaque personne de la distribution a une page avec ses films, ses séries et ses albums.
- La page d'un film ou d'une série propose des titres similaires.
- La ligne **Aussi de** liste les autres titres du réalisateur d'un film, ou du créateur d'une série. Il en faut au moins deux sur le serveur.
- Une série liste ses [films liés](linked-movies.md).
- Un artiste liste les membres du groupe et les artistes similaires.

## Limites

- Les épisodes spéciaux ne sont pas numérotés de la même façon dans toutes les bases. Une erreur se corrige à la main.
- MusicBrainz accepte environ une requête par seconde : la première identification d'une grande bibliothèque de musique est longue.
