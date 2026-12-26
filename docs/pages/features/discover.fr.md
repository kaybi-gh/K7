<!-- english: 2f2a4089 -->

# Découverte et envies

Découverte liste des films, des séries et de la musique absents du serveur. Un titre peut y être gardé comme envie ou demandé. La page est désactivée tant que l'administrateur ne l'active pas.

![La page Découverte](../../../site/src/captures/discover-{lang}.jpg)

## Lignes

La page a un onglet par type de média. Les titres déjà présents sur le serveur en sont exclus.

| Onglet | Lignes |
|---|---|
| Films, séries | **Tendances absentes du serveur**, **Prochaines sorties**, titres proches d'un titre vu, titres d'une personne suivie, d'un genre apprécié, **Recommandé par Trakt** |
| Musique | **Nouveautés de vos artistes**, artistes proches de ceux écoutés, **Discographies à compléter**, albums et artistes du moment |

**Parcourir par genre** commence par les genres les plus lus sur le serveur. **Recommandé par Trakt** demande un compte Trakt relié.

## Recherche

La recherche porte sur tous les types de médias. **Parcourir** ouvre une grille avec des filtres par genre, année et sortie. La recherche accepte aussi l'adresse d'une page de TMDB, IMDb ou MusicBrainz, ou un identifiant : `tmdb:603`, `imdb:tt0133093`.

## Envie ou demande

| | Envie | Demande |
|---|---|---|
| But | Garder un titre | Le faire ajouter au serveur |
| Envoyée à | Personne | Un administrateur, ou le service de téléchargement |
| Quota | Non | Oui |
| À l'arrivée du titre | Reste dans la collection et devient lisible | Passe à **Disponible** |

Les envies sont gardées dans la collection **Mes envies**. D'autres collections d'envies peuvent être créées, et l'une d'elles est choisie pour le bouton rapide. Les administrateurs voient les envies de tous les comptes. Voir [Demandes et suivis](requests.md).

## Réglages du compte

- Lignes et leur ordre, pour chaque onglet.
- **Langues originales** : limite les suggestions, pas la recherche.
- **Pays de sortie** : sert à décider si un film est sorti.
- Titres disponibles ou demandés : affichés ou masqués.
- Types de médias suggérés.

## Limites

- L'administrateur peut exclure un type de média.
- Une limite d'âge masque les titres au-dessus de cet âge. Un compte sous un profil de restriction n'a pas accès à Découverte.
- Les lignes sont mises à jour environ deux fois par jour.
- Les extraits audio durent 30 secondes, viennent de Deezer et n'existent pas pour tous les albums.
- La musique vient de MusicBrainz, limité à 500 albums par liste.
