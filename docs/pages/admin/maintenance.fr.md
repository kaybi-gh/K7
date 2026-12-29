<!-- english: 4febe9a1 -->

# Garder le serveur en forme

Voyez ce qui tourne, corrigez ce qui manque et donnez à K7 la mémoire qu'il lui faut.

## Ce qui se passe maintenant

- **Tableau de bord** : flux, processeur, mémoire, ce qui remplit chaque disque.
- **Activité > Historique** : qui a lu quoi, invités compris.
- **Activité > Statistiques** : à quoi sert le serveur, sur une période.
- **Santé > Tâches d'arrière-plan** : ce que fait K7, et ce qui attend.
- **Santé > Diagnostic** : ce qui ne va pas dans les médias.
- **Santé > Rapports** : les rapports envoyés par les appareils.

Qui regarde, et pourquoi une vidéo est convertie, est dans [Voir qui regarde](activity.md).

## Corriger les médias

Ouvrez **Diagnostic**. La barre montre combien de titres sont en ordre. Les problèmes sont en deux groupes :

- **Nécessite votre intervention** : un disque à rebrancher, un titre à identifier, des doublons à trancher.
- **K7 peut le faire seul** : **Tout réparer** lance la réparation d'un type de problème. Le résultat n'est pas garanti : un titre peut n'exister chez aucun fournisseur.

Cliquez sur un problème pour voir ses titres. Les doublons sont montrés ensemble : **Garder celle-ci** réunit les autres sur la fiche choisie. Pour les doublons et les albums, **Décider une par une** pose une question à la fois.

Un élément que vous ne pouvez pas ou ne voulez pas traiter : ouvrez son menu et choisissez **Ignorer**. K7 ne le compte plus et ne le répare pas. **Ignorés**, en bas de la page, les liste, avec **Rétablir**. **Tout ignorer** fait la même chose pour tout un problème.

Le bas de la page résume chaque bibliothèque. Le **?** explique chaque problème.

![La page Diagnostic](../../../site/src/captures/diagnostics-{lang}.jpg)

<details>
<summary>Fichiers non identifiés</summary>

K7 n'a pas reconnu le fichier. Ré-identifiez-le.

</details>

<details>
<summary>Titres non reconnus</summary>

Le titre est là, mais inconnu d'un fournisseur.

</details>

<details>
<summary>Albums à confirmer</summary>

K7 hésite entre plusieurs albums. Choisissez-en un.

</details>

<details>
<summary>Doublons</summary>

Plusieurs fiches pour le même titre. Choisissez celle à garder : les fichiers, les lectures et les avis y sont réunis. Si ce sont deux titres différents, réidentifiez celui qui se trompe.

Un film peut aussi être un épisode d'une série, comme souvent les films d'animation japonais. Les deux se lisent. Gardez les deux, supprimez-en un, ou réunissez les fichiers au même endroit.

</details>

<details>
<summary>Chapitres, thèmes ou génériques manquants</summary>

Du confort. La lecture marche.

</details>

<details>
<summary>Tous les problèmes que K7 repère</summary>

**Les fichiers**

- **Dossiers inaccessibles** : K7 n'atteint plus le dossier. Vérifiez le montage et les droits, il ne peut pas le réparer.
- **Fichiers non identifiés** : le fichier n'est rattaché à aucun titre.
- **Fichiers non analysés** : le fichier n'a pas encore été analysé, il ne peut pas être lu.
- **Fichiers manquants** : le titre est là, mais plus son fichier.
- **Segments HLS manquants** : un calcul qui accélère le démarrage de certaines vidéos.

**Les titres**

- **Images manquantes**, **Métadonnées manquantes** : une affiche ou des genres absents.
- **Métadonnées anciennes** : la dernière mise à jour est trop ancienne.
- **Titres non reconnus** : le titre n'est relié à aucun fournisseur.
- **Doublons**, **Doublons possibles** : deux entrées pour la même chose. K7 garde la plus complète et y transfère la progression.

**La musique**

- **Identification d'album à vérifier** : à trancher vous-même, album par album.
- **Membres manquants** : un groupe sans ses membres.
- **Analyse audio manquante** : K7 n'a pas encore écouté le morceau. Pas de forme d'onde, ni de fondu ou de volume ajustés.

**Le confort**

- **Chapitres non extraits**, **Thème non généré**, **Intro/outro manquant**.

</details>

## Les tâches d'arrière-plan

K7 fait d'abord le plus utile : rendre les fichiers lisibles, puis les afficher, puis le reste. [Comprendre un scan](scan.md) explique cet ordre, les files d'exécution, et comment soulager la machine pendant un gros import.

Quand une base en ligne demande d'attendre, la page montre jusqu'à quand elle est en pause.

<details>
<summary>Une tâche a échoué</summary>

K7 réessaie tout seul, en attendant un peu plus à chaque fois. Ouvrez la tâche pour lire l'erreur, l'annuler ou la supprimer. Les tâches finies restent 7 jours dans la liste, celles en échec 30 jours.

</details>

## La mémoire

K7 garde de la mémoire après un gros scan. C'est normal. Fixez une limite dans `docker-compose.yaml` :

```yaml
k7-server:
  mem_limit: 2g
```

| Serveur | Limite |
|---|---|
| Petite bibliothèque, un essai | `1g` |
| Une maison, un ou deux flux | `2g` |
| Grande bibliothèque, plusieurs personnes | `3g` à `4g` |

Ajoutez environ 1 Go par vidéo convertie en même temps par le processeur. Une carte graphique en demande bien moins. Postgres utilise 256 à 512 Mo de son côté.

## Le disque

**Tableau de bord > Espace disque** montre, pour chaque disque, la place prise par vos bibliothèques et par les fichiers de K7, et ce qui reste. **Autres fichiers** regroupe tout ce que K7 ne gère pas. L'espace libre passe à l'orange sous 20 %, puis au rouge sous 10 %.

K7 compte ses propres fichiers une fois par jour. La flèche ronde les recompte tout de suite.

Le dossier de conversion, `/data/transcoding`, peut être vidé sans risque. Sa taille maximale se règle dans **Transcodage**.

## Si un dossier disparaît

Quand un disque n'est pas monté, K7 garde les titres et prévient dans les journaux. Il ne prend jamais un dossier vide pour une suppression. Pour tout retirer vraiment, supprimez la bibliothèque.
