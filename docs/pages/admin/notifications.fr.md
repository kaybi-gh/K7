<!-- english: cab9f3f0 -->

# Envoyer des notifications

Recevez un message sur Discord, Telegram ou votre téléphone quand il se passe quelque chose sur le serveur.

::: where
Administration > Intégrations > Notifications
:::

::::: steps

### Créer une règle

Choisissez **Créer une règle**, puis les événements qui vous intéressent.

![Le choix de ce que surveille une règle](../../../site/src/captures/rule-{lang}.jpg)

### Choisir un service

Discord, Telegram, Slack, ntfy, Gotify et Signal sont prêts : K7 remplit le message. Remplacez les parties signalées dans l'adresse, comme `<token>`. Tout autre service qui accepte un webhook marche aussi.

### Tester

Le test envoie un exemple avec des valeurs inventées.

:::::

## Les événements utiles

| Vous voulez savoir quand | Événement |
|---|---|
| Quelqu'un demande un titre | Une demande attend une décision, dans **Demandes et envies** |
| Un titre demandé est arrivé | Le titre demandé est disponible |
| Un nouveau média est prêt, avec son affiche | Le média est prêt |
| Quelqu'un signale un problème | **Problème signalé** |
| Un serveur lié ne répond plus | La connexion d'un serveur lié a changé |
| Une vidéo ne se convertit pas | Un transcodage a échoué |

<details>
<summary>Tous les événements</summary>

- **Médias et bibliothèques** : média prêt, média créé, visibilité d'un média changée, bibliothèque créée ou supprimée, indexation déclenchée, scan terminé, fichier indexé ou retiré.
- **Demandes, envies et problèmes** : demande en attente de validation, acceptée, refusée ou en échec, titre demandé disponible, titre souhaité disponible, problème signalé ou traité.
- **Lecture** : état de lecture changé, lecture terminée.
- **Listes et avis** : playlist, playlist dynamique ou collection créée ou supprimée, playlist modifiée, titre ajouté ou retiré d'une playlist, média noté, critique modifiée ou supprimée.
- **Comptes et appareils** : utilisateur créé ou supprimé, appareil créé, modifié ou supprimé.
- **Sécurité** : clé API créée ou révoquée, mot de passe d'application créé ou révoqué.
- **Santé du serveur** : transcodage échoué, erreur client, AudioMuse indisponible, connexion d'un serveur lié changée, téléchargement prêt.

</details>

## Ne garder que ce qui compte

L'étape **Conditions** filtre les événements. Par exemple : seulement la bibliothèque des films, seulement les notes au-dessus de 8, ou seulement les lectures d'un compte. Les conditions se combinent avec **toutes** ou **au moins une**. Sans condition, la règle envoie tout.

## Éviter trop de messages

- **Regroupement des médias** attend la fin des ajouts, puis envoie un seul message pour toute une saison ou tout un album.
- **Délai entre deux envois** fixe un temps minimum entre deux messages d'une règle.
- Des plages horaires font taire une règle la nuit. Elles suivent l'heure du serveur.

## Écrire son propre message

`{{Name}}` insère une valeur de l'événement. La liste est à côté de l'éditeur. Une valeur peut être traduite :

```text
{{IsOnline|true=en ligne|false=hors ligne|*=inconnu}}
```

<details>
<summary>Le format du message</summary>

Pour un service prêt à l'emploi, K7 écrit le JSON qu'il attend, et vous pouvez l'ajuster. Pour un autre service, choisissez **Titre + Corps**, ou **JSON brut** si vous voulez décider de chaque champ. L'aperçu montre le résultat avec des valeurs inventées.

</details>
