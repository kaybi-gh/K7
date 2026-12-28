<!-- english: 3a4bc968 -->

# Goûts et suggestions

K7 calcule un profil de goûts pour chaque compte à partir de ses lectures et de ses notes, et s'en sert pour suggérer des titres non vus de la bibliothèque. Le calcul se fait sur le serveur.

## Profil de goûts

| Signal | Effet sur les genres, studios, acteurs et artistes du titre |
|---|---|
| Titre terminé | Augmente leur poids |
| Note de 8 sur 10 ou plus | L'augmente davantage |
| Note inférieure à 4 sur 10 | Le diminue |
| Album dont les morceaux sont passés | Le diminue |
| Vidéo ouverte puis quittée rapidement | Aucun |

**Mon profil** le résume sur deux cartes, vidéos et musique : les genres préférés, puis quelques réalisateurs, acteurs, artistes et studios, et les décennies préférées. Il est privé par défaut et peut être [partagé](social.md).

## Lignes de suggestions

| Ligne | Contenu |
|---|---|
| **Films et séries pour vous**, **Musique pour vous** | Titres jamais lus, proches du profil |
| **Parce que vous avez regardé** | Titres proches du dernier film ou de la dernière série terminés |
| **Parce que vous aimez** | Titres du genre le plus distinctif du profil, avec au moins trois titres derrière |
| **Vous aimerez aussi** | Titres similaires, en bas d'une page |
| **Populaire sur ce serveur** | Titres terminés par le plus de personnes ces 30 derniers jours |
| **Tendances de la semaine** | Titres de la bibliothèque les plus regardés dans le monde |

## Lectures des autres comptes

Les titres que d'autres personnes ont terminés après le même titre sont pris en compte, à partir de deux personnes. Leur identité n'est pas affichée.

## Trakt

Avec un compte Trakt relié, ses recommandations s'ajoutent à celles de K7. Sans compte relié, K7 ne contacte pas Trakt.

## Limites

- Avec peu de lectures, les lignes sont courtes ou absentes.
- Quand **Compter mes lectures dans l'activité du serveur** est coupé, les lectures du compte n'alimentent pas les lignes communes.
- Les titres masqués et ceux que le compte ne peut pas voir ne sont jamais suggérés.
