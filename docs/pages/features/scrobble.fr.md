<!-- english: 4e342394 -->

# Scrobbling

Le scrobbling envoie les lectures d'un compte vers des services de suivi externes.

## Destinations

| Service | Médias | Envoi |
|---|---|---|
| **Last.fm** | Musique | En cours, puis terminé |
| **ListenBrainz** | Musique | En cours, puis terminé |
| **Trakt** | Films, épisodes | En cours, puis terminé |
| **BetaSeries** | Films, épisodes | Terminé |
| **Yamtrack, Floppy, Ryot** | Films, épisodes | Par un webhook préconfiguré |
| **Webhook** | Au choix | Aux événements choisis |

## Règles

- Les destinations appartiennent à un compte et ne sont pas visibles des autres. Un compte peut en avoir plusieurs.
- Chaque destination reçoit les types choisis : films, épisodes, musique.
- Avec un [profil partagé](shared-profiles.md), une lecture est envoyée aux destinations de chaque membre.
- La musique écoutée hors ligne est envoyée quand l'appareil retrouve le réseau.
- Une lecture dans une application de musique externe est envoyée si cette application la signale.

## Webhook personnalisé

Les événements disponibles sont la lecture, la pause, l'arrêt, la progression et le titre terminé. Chacun a son message JSON, construit à partir d'une liste de valeurs, avec un aperçu.

## Données reçues de Trakt

Un compte Trakt relié ajoute ses recommandations aux [suggestions](recommendations.md), pour les titres présents sur le serveur, et une ligne à [Découverte](discover.md).

## Limites

- Last.fm et Trakt demandent une clé créée par l'administrateur pour le serveur.
- L'administrateur peut couper le scrobbling pour le serveur ou pour un compte.
- Un webhook joint Internet. Seuls ceux des administrateurs joignent aussi le réseau local du serveur, sauf si l'administrateur l'autorise pour tous.
- Un webhook part en POST ou en PUT, et les redirections ne sont pas suivies.
