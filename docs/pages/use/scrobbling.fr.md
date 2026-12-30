<!-- english: 14b68040 -->

# Suivre vos lectures ailleurs

Envoyez ce que vous regardez et écoutez dans K7 vers Last.fm, ListenBrainz, Trakt et d'autres.

::: where
Paramètres > Intégrations > Scrobbling
:::

Ces services tiennent le journal de vos lectures, quelle que soit l'application. Le leur envoyer s'appelle le scrobbling.

Ajoutez une destination, puis suivez sa page :

| Service | Ce qu'il reçoit | Ce qu'il vous faut |
|---|---|---|
| **Last.fm** | La musique | Un compte. L'administrateur prépare la connexion |
| **ListenBrainz** | La musique | Votre [jeton](https://listenbrainz.org/settings/) |
| **Trakt** | Les films et les épisodes | Un compte. L'administrateur prépare la connexion |
| **Yamtrack, Floppy, Ryot** | Les films et les épisodes | L'adresse de webhook donnée par le service |
| **BetaSeries** | Les films et les épisodes, une fois finis | Votre [jeton](https://www.betaseries.com/compte/plex) |
| **Webhook** | Ce que vous choisissez | L'adresse de votre service |

Les comptes que vous reliez restent les vôtres.

## Choisir ce qui part

- **Types à scrobbler** : les films, les épisodes ou la musique.
- **Envoyer le now playing** : montre aussi ce que vous lisez en ce moment, pas seulement ce que vous avez fini.

<details>
<summary>Écrire son propre webhook</summary>

Avec **Webhook**, vous choisissez les moments à envoyer : lecture, pause, arrêt, progression et titre terminé. Chacun a son propre message en JSON, avec un aperçu et la liste des valeurs disponibles.

Les modèles tout prêts, comme Yamtrack ou Ryot, remplissent ces messages pour vous.

</details>

## Bon à savoir

- Avec un [profil partagé](watch-together.md), chaque membre reçoit la lecture sur ses propres comptes.
- La musique écoutée hors ligne est envoyée au retour de la connexion.
- Relier Trakt ajoute aussi ses recommandations aux vôtres, pour les titres présents sur le serveur.
- Si votre Yamtrack ou un autre service tourne sur le même réseau que le serveur, l'administrateur doit peut-être l'autoriser d'abord.
- Si la page est absente, l'administrateur a coupé le scrobbling pour le serveur ou pour votre compte.
