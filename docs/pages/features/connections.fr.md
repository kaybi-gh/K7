<!-- english: 9364811f -->

# Services connectés

K7 peut échanger des données avec des services externes. Tous sont facultatifs.

## Services pris en charge

| Service | Rôle |
|---|---|
| **Radarr, Sonarr, Lidarr** | Recherche et téléchargement des titres demandés |
| **AudioMuse AI** | Analyse du son de la musique, pour les radios, les recherches et les playlists |
| **Applications OpenSubsonic** | Lecture de la musique dans Symfonium, Feishin et d'autres |
| **Last.fm, ListenBrainz, Trakt, BetaSeries** | [Scrobbling](scrobble.md) |
| **Discord, Telegram, ntfy et d'autres** | [Notifications](alerts.md) |
| **OpenID Connect** | [Connexion](sign-in.md) avec un compte externe |

## Services de téléchargement

Chaque bibliothèque est associée à un service, un dossier et une qualité. Une demande approuvée est envoyée au service, et K7 suit son état jusqu'à l'ajout du titre. Le service peut prévenir K7 à l'arrivée d'un fichier.

## OpenSubsonic

- Un mot de passe d'application, distinct de celui du compte, identifie l'application.
- Les notes sont communes avec K7.
- Les lectures rejoignent l'historique quand l'application les signale.

## API et clés

K7 a une API HTTP, documentée sur chaque serveur. Une clé y donne accès, avec une portée : lecture, écriture ou administrateur. Une clé peut avoir une date d'expiration, et être révoquée à tout moment.

## Limites

- AudioMuse AI est un programme séparé, à installer à côté de K7. La première analyse d'une grande bibliothèque est longue.
- Sans Radarr, Sonarr ni Lidarr, K7 ne télécharge rien. Les fichiers sont ajoutés à la main.
- OpenSubsonic ne couvre que la musique.
