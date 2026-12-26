<!-- english: 61cd2cb4 -->

# Notifications

Une règle de notification envoie un message à un service externe quand un événement se produit sur le serveur. Les règles sont gérées par l'administrateur.

![Le choix de ce que surveille une règle](../../../site/src/captures/rule-{lang}.jpg)

## Composition d'une règle

| Élément | Rôle |
|---|---|
| Événements | Ce qui déclenche la règle |
| Conditions | Quels événements sont retenus |
| Service | Où le message est envoyé |
| Message | Titre et corps |

## Événements

| Famille | Exemples |
|---|---|
| Médias et bibliothèques | Titre prêt, scan terminé, fichier ajouté ou retiré |
| Demandes, envies et problèmes | À approuver, approuvée, refusée, en échec, disponible, problème signalé ou traité |
| Lecture | Démarrée, arrêtée, terminée |
| Listes et avis | Liste créée, titre noté |
| Comptes, appareils et sécurité | Utilisateur, appareil ou clé créés ou retirés |
| Serveur | Conversion en échec, serveur lié ou AudioMuse indisponible |

## Services

Discord, Telegram, Slack, ntfy, Gotify, Signal, et tout service qui accepte un webhook.

## Conditions et regroupement

- Une condition peut limiter la règle à une bibliothèque, un compte ou une note minimale.
- Les épisodes d'une saison ajoutés ensemble donnent un seul message.
- Un délai peut séparer deux envois.
- Des heures de silence suspendent les envois.

## Message

Le titre et le corps contiennent des valeurs de l'événement, qui peuvent être traduites. Le JSON peut aussi être écrit à la main. Un aperçu et un test utilisent des valeurs d'exemple.

## Limites

- Les membres n'ont pas de règles. Ils sont informés de leurs demandes et de leurs signalements dans K7.
- Les heures de silence suivent le fuseau horaire du serveur.
