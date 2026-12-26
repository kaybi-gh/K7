<!-- english: 04a9f568 -->

# Comptes et connexion

Un compte identifie une personne sur le serveur. Il a un rôle, des droits, un ou plusieurs moyens de connexion, et une session par appareil.

![La liste des utilisateurs, avec la fiche d'un compte](../../../site/src/captures/users-{lang}.jpg)

## Moyens de connexion

| Moyen | Description |
|---|---|
| Nom et mot de passe | Avec le code d'une application d'authentification, si la double authentification est activée |
| OpenID Connect | Par un service externe, comme Authentik ou Pocket ID |
| QR code | Un appareil affiche un code, un téléphone déjà connecté l'approuve |
| Invité | Sans compte, si le serveur le permet |

## Rôles et droits

Il existe trois rôles : **Invité**, **Utilisateur** et **Administrateur**. Chacun donne des valeurs par défaut à dix-neuf droits, que l'administrateur peut changer pour chaque compte. Par exemple : supprimer son historique, faire des demandes, partager par lien, transcoder, gérer les bibliothèques.

Tous les invités partagent le même compte. Un invité peut lire des titres, mais n'a ni progression, ni liste, ni note, ni demande.

## Profils d'un appareil

L'écran des profils liste les comptes connectés sur l'appareil. Un PIN peut protéger un profil. **Je suis le seul utilisateur de cet appareil** passe cet écran.

## Sécurité

- Après cinq mots de passe faux, la connexion est bloquée pendant 15 minutes. Un administrateur peut la débloquer.
- Les règles des mots de passe sont fixées par l'administrateur. Par défaut : 10 caractères, avec une majuscule, une minuscule et un chiffre.
- Des codes de récupération remplacent l'application d'authentification. Chacun sert une fois.
- Chaque session peut être fermée depuis un autre appareil.

## États d'un compte

| État | Connexion | Données |
|---|---|---|
| **Actif** | Autorisée | Conservées |
| **Désactivé** | Refusée | Conservées |
| **Supprimé** | Impossible | Supprimées définitivement |

Une personne peut fermer son propre compte, ce qui le désactive. Un administrateur peut le rouvrir.

## Fusion de comptes

Deux comptes peuvent être fusionnés. Les lectures, les notes, la progression et les playlists sont réunies. La fusion est irréversible.

## Comptes d'un service externe

Le compte est créé à la première connexion, sauf si l'administrateur l'a désactivé. K7 ne relie jamais deux comptes à cause d'une adresse e-mail commune : le lien se fait depuis les paramètres du compte.

## Limites

- La double authentification ne concerne que les comptes avec un mot de passe K7.
- Désactiver un compte ferme ses sessions ouvertes en une minute environ.
- Le volume, les options vidéo, les téléchargements et les filtres appartiennent à l'appareil, pas au compte.
