<!-- english: 202dc5a9 -->

# Connecter d'autres services

Préparez Last.fm et Trakt pour tout le monde, et laissez AudioMuse suggérer de la musique.

## Last.fm et Trakt

::: where
Administration > Intégrations > Scrobbling
:::

Chaque personne relie son propre compte, mais ces deux services demandent d'abord une clé pour le serveur.

| Service | Où créer la clé | Ce qu'il faut copier |
|---|---|---|
| **Last.fm** | [last.fm/api/account/create](https://www.last.fm/api/account/create) | API key et secret |
| **Trakt** | [trakt.tv/oauth/applications](https://trakt.tv/oauth/applications) | Client ID et secret |

La clé Last.fm affiche aussi les artistes similaires sur les pages des artistes. Les autres services ne demandent rien de votre part. **Activer le scrobbling** coupe tout d'un coup pour le serveur.

Vos propres webhooks peuvent joindre un service du réseau du serveur, comme `http://yamtrack:8000`. Pour les autres comptes, activez **Webhooks des utilisateurs vers le réseau local**. Ne le faites que si vous leur faites confiance : ils peuvent alors envoyer des requêtes à tous les services de ce réseau.

## AudioMuse AI

[AudioMuse AI](https://github.com/NeptuneHub/AudioMuse-AI) écoute votre musique et trouve les titres qui se ressemblent. Il tourne à côté de K7, sur votre propre machine.

::::: steps

### Créer une clé dans K7

Dans **Administration > Intégrations > Clés API**. Une clé de lecture suffit. Choisissez une clé d'écriture seulement si AudioMuse doit créer des playlists lui-même.

### Ajouter K7 dans AudioMuse

Choisissez le type **Navidrome**, saisissez l'adresse de K7 (port `7080`) et collez la clé dans **API key**. Laissez le nom d'utilisateur et le mot de passe vides.

### Relier K7 à AudioMuse

::: where
Administration > Intégrations > AudioMuse AI
:::

Activez-le, saisissez l'adresse d'AudioMuse, puis testez la connexion.

:::::

**Analyser la nouvelle musique automatiquement** lance une analyse quelque temps après l'arrivée du dernier fichier. La première couvre toute la bibliothèque et peut être longue.

Une fois prêt, tout le monde a des radios similaires, une recherche par description et des playlists créées à partir d'une phrase. Voir [Musique](../features/music.md).

## Radarr, Sonarr et Lidarr

Ils reçoivent les titres que les gens demandent. Voir [Ouvrir les demandes](requests-setup.md).

## Vos propres scripts

**Clés API** crée des clés pour l'API de K7, à envoyer dans l'en-tête `X-Api-Key`. La portée fixe les droits d'une clé : **Read** a ceux d'un invité, **Write** ceux d'un utilisateur, **Admin** ceux d'un administrateur. Choisissez la plus basse qui suffit, et supprimez les clés qui ne servent plus.
