<!-- english: 88c3da26 -->

# Créer des comptes

Ajoutez les personnes qui utiliseront le serveur, et choisissez ce que chacune peut faire.

::: where
Administration > Membres > Utilisateurs
:::

![La liste des utilisateurs, avec la fiche d'un compte](../../../site/src/captures/users-{lang}.jpg)

## Les façons d'avoir un compte

- Vous le créez : **Créer un utilisateur**. Un nom et un mot de passe suffisent.
- Les personnes s'inscrivent : `Authentication__Local__RegistrationEnabled=true`. Désactivé par défaut.
- Elles utilisent le compte d'un autre service : [connexion avec un autre service](oidc.md).
- Elles visitent sans compte : activez le compte **Invité**. Désactivé par défaut.

## Les rôles

| | Invité | Utilisateur | Administrateur |
|---|---|---|---|
| Regarder et écouter | Oui | Oui | Oui |
| Progression, listes, notes | Non | Oui | Oui |
| Partager un titre par lien | Non | Si vous l'autorisez | Oui |
| Supprimer ou déplacer son historique | Non | Si vous l'autorisez | Oui |
| Gérer le serveur | Non | Non | Oui |

**Capacités du compte**, dans la fiche d'un compte, change ces droits un par un.

<details>
<summary>Les 19 droits d'un compte</summary>

Un droit modifié affiche un bouton pour revenir à la valeur du rôle.

- **Lecture** : reprendre la lecture, reporter la progression, transcoder les médias, scrobbler les lectures.
- **Contenu** : noter les médias, créer des playlists, partager par lien public, voir Découverte, faire des demandes, signaler un problème.
- **Historique et statistiques** : voir l'historique, voir les statistiques, supprimer l'historique, réaffecter l'historique.
- **Compte et appareils** : gérer les appareils, modifier les paramètres.
- **Administration** : accéder à l'administration, gérer les bibliothèques, gérer les utilisateurs.

Sans le droit de transcoder, une personne regarde les vidéos en qualité d'origine seulement. Si son appareil ne sait pas lire l'image, K7 le dit au lieu de lancer la vidéo. Le son est toujours converti si besoin.

</details>

## Les gestes courants

- Débloquer un compte après cinq mots de passe faux : **Déverrouiller** dans sa fiche.
- Déconnecter quelqu'un partout : **Fermer toutes les sessions**.
- Voir ses appareils, ou une application trop ancienne : **Administration > Membres > Appareils**.
- Réunir deux comptes d'une même personne : [**Fusionner avec un autre compte**](#fusionner-deux-comptes).
- Donner un nouveau mot de passe : **Réinitialiser le mot de passe**.
- Fermer une bibliothèque à quelqu'un : **Accès aux bibliothèques**.
- Masquer un seul titre à quelqu'un : **Plus > Masquer**, dans le menu de sa carte, puis cochez les comptes.
- Mettre un compte en pause : coupez **Actif** dans sa fiche. Le site web et les applications refusent alors la connexion, et les sessions ouvertes se ferment en une minute environ. Les mots de passe d'application et les clés API ne marchent plus non plus. Tout est gardé, et vous pouvez le rallumer.
- Retirer quelqu'un : **Supprimer le compte**. Sa progression et ses listes partent avec, pour de bon.
- Savoir ce qu'elle a changé dans ses réglages : **Réglages personnalisés**.

Les règles de mot de passe sont dans **Administration > Membres > Authentification**. Par défaut : 10 caractères, avec une majuscule, une minuscule et un chiffre.

## Fusionner deux comptes

La fusion donne tout ce que contient un compte à un autre, puis supprime le premier. Vous décidez de ce qui se passe quand les deux connaissent le même titre :

- **Nombre de lectures** : les additionner, garder le plus élevé ou ignorer.
- **Notes** : garder celle du compte d'arrivée, ou l'écraser.
- **Progression** : garder la plus récente, ou toujours écraser.
- **Playlists** : les transférer ou les supprimer.

> [!WARNING]
> Une fusion ne s'annule pas. [Sauvegardez la base](backup.md) avant.

Pour un enfant, voir [Protéger un enfant](children.md).
