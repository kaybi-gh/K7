<!-- english: 01bf987f -->

# Concepts

Les principes qui guident la conception de K7. Chacun a des conséquences sur plusieurs fonctions, et quelques exceptions.

## Local d'abord

Ce que K7 sait des comptes reste sur le serveur.

- Les comptes, l'historique, les notes et les listes sont stockés dans la base de données du serveur.
- Les [suggestions](recommendations.md), les statistiques et la rétrospective sont calculées sur le serveur.
- K7 n'envoie aucune statistique d'usage à son développeur. Les rapports techniques des appareils restent sur le serveur.
- Les [titres téléchargés](downloads.md) se lisent sans le serveur, et sans internet.

| Ce qui sort du serveur | But |
|---|---|
| Titres et identifiants des médias | Affiches, textes, paroles et tendances des [bases en ligne](metadata.md) |
| Recherches dans Découverte | Résultats des bases en ligne |
| Lectures | [Scrobbling](scrobble.md), pour les comptes qui relient un service |
| Événements | [Notifications](alerts.md), si l'administrateur crée des règles |

Dans le navigateur, K7 charge aussi le script Cast de Google, nécessaire au Chromecast.

## Activation volontaire de ce qui ouvre ou partage

Une fonction qui ouvre le serveur, montre l'activité d'un compte ou donne du travail à l'administrateur est désactivée au départ.

| Désactivé au départ | Décidé par |
|---|---|
| Découverte, demandes, signalements | Administrateur |
| Liens publics, serveurs liés, compte invité | Administrateur |
| Rétrospectives et leurs liens publics | Administrateur |
| Partage des avis, des listes, de l'historique et des goûts | Chaque compte |

Activé dès le départ :

- les traitements qui restent sur le serveur, comme les miniatures, les génériques et les thèmes musicaux, réglables par bibliothèque ;
- la recherche de paroles sur internet, réglable par bibliothèque ;
- l'aperçu des liens K7 collés dans une messagerie, qui montre le titre et l'image du média ;
- le scrobbling, sans effet tant qu'un compte ne relie pas de service.

## Des valeurs par défaut que chaque compte peut remplacer

L'administrateur choisit des [valeurs par défaut](server-defaults.md) pour l'interface et la lecture. Chaque compte peut les remplacer, pour tous ses appareils ou pour un type d'appareil.

Ce qui protège le serveur ou les comptes ne peut pas être remplacé : droits, accès aux bibliothèques, [contrôle parental](restrictions.md), limites de transcodage et de stockage.

## Les médias au premier plan

L'interface laisse la place aux affiches, aux fonds et aux pochettes. Les contrôles restent discrets, et un élément qui n'aide ni à trouver ni à lire un titre est écarté.

- Les pages des médias utilisent l'image du titre en fond, et peuvent jouer son thème musical.
- Le style des pages, des cartes et des lecteurs [peut être changé](customization.md), pour un affichage plus compact par exemple.

## Des fichiers jamais modifiés

K7 lit les médias sans les renommer, les déplacer ni les modifier. Les corrections sont enregistrées dans sa base de données. Supprimer une bibliothèque de K7 laisse ses fichiers en place.

## Automatique, puis corrigeable

K7 identifie, classe et [relie les titres](linked-movies.md) tout seul. Quand l'information n'est pas sûre, il ne devine pas : il demande une vérification à l'administrateur. Une décision manuelle l'emporte sur les mises à jour automatiques suivantes.

## La qualité d'origine d'abord

Un fichier est envoyé tel quel dès que l'appareil sait le lire, pour deux raisons :

- **La qualité** : l'image et le son sont ceux du fichier, sans la perte d'une conversion.
- **La charge du serveur** : envoyer un fichier demande peu de ressources. Convertir une vidéo occupe le processeur ou la carte graphique pendant la lecture, et limite le nombre de personnes qui peuvent regarder en même temps.

Le [transcodage](conversion.md) est le dernier recours. Il sert quand l'appareil ne sait pas lire l'image, ou quand une qualité plus basse est demandée, pour une connexion lente par exemple. Quand seul le son ou le conteneur pose problème, l'image n'est pas convertie.
