<!-- english: ee7d0fbd -->

# Identification des médias

L'identification donne à chaque fichier son titre : un film, un épisode ou un morceau. Elle s'appuie sur le nom des fichiers et des dossiers, sur les tags et sur les bases en ligne.

## Ce qui est lu

| Type | Lu | Rôle du dossier |
|---|---|---|
| Film | Titre et année | Remplace le nom du fichier quand celui-ci n'a pas d'année |
| Série | Série, saison, épisode, année | Donne la série et la saison quand le nom du fichier ne les a pas |
| Musique | Tags, puis noms | Un dossier est un album |

Les mentions de qualité et de version, comme `1080p` ou `BluRay`, sont ignorées.

## Identification d'une série

Les règles s'appliquent dans cet ordre :

1. **Fichiers du même dossier.** Un nouvel épisode rejoint la série déjà identifiée dans son dossier.
2. **Numéro dans le nom du dossier.** `[tvdbid-456]`, `[tmdbid-123]` ou `[imdbid-tt0903747]` désigne la série.
3. **Recherche.** TMDb et TheTVDB sont comparés par titre, année et popularité.

Des orthographes proches de la série dans un même dossier sont traitées comme une seule série.

## Numérotation des épisodes

TheTVDB et TMDb ne numérotent pas toujours les épisodes de la même façon. K7 garde la numérotation qui correspond le mieux aux fichiers. L'autre base complète ce qui manque : notes, distribution, images. Les réglages d'une bibliothèque peuvent en imposer une.

Un épisode spécial n'est repris de la seconde base que si sa durée correspond au fichier.

## Identification d'un album

K7 utilise les identifiants MusicBrainz des tags, puis les tags, puis le nom des dossiers, et compare la liste des morceaux avec les fichiers.

| Correspondance | Résultat |
|---|---|
| Complète | Toutes les informations sont appliquées |
| Partielle | Noms des fichiers, pochette trouvée en ligne, album à vérifier |
| Aucune | Informations des fichiers, album à vérifier |

Quand un album a plusieurs éditions, la plus proche des fichiers est utilisée.

## Plusieurs fichiers pour un titre

Les fichiers identifiés comme le même film ou le même épisode sont regroupés sous un seul titre. Pour un film, le fichier se choisit [avant la lecture](playback.md#version-dun-titre).

## Correction

Un administrateur peut corriger un titre, un seul fichier, un épisode ou toute une bibliothèque.

| Action | Portée |
|---|---|
| **Ré-identifier** | Le titre |
| **Ré-identifier ce fichier** | Un fichier |
| **Choisir l'épisode** | Un épisode, parmi ceux des bases |
| **Réidentifier les fichiers** | Tous les fichiers de la bibliothèque |

Les données des comptes passent sur le titre corrigé : progression, état « vu », historique, notes, critiques, playlists, collections et titres masqués.

Une décision prise sur un album est définitive : ni un scan ni **Réidentifier les fichiers** ne la change. **Relancer l'identification automatique** l'annule.

## Limites

- Un film sans année n'est pas identifié. Il est listé dans le diagnostic.
- Le numéro dans le nom d'un dossier n'est lu que pour les séries.
- Pour les films et les séries, **Réidentifier les fichiers** repart des noms. Il peut remplacer une correction faite à la main.
