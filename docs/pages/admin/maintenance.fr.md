<!-- english: ccd97626 -->

# Garder le serveur en forme

Voyez ce qui tourne, corrigez ce qui manque et donnez à K7 la mémoire qu'il lui faut.

## Ce qui se passe maintenant

- **Tableau de bord** : flux, processeur, mémoire, espace disque libre.
- **Activité > Historique** : qui a lu quoi, invités compris.
- **Activité > Statistiques** : à quoi sert le serveur, sur une période.
- **Santé > Tâches d'arrière-plan** : ce que fait K7, et ce qui attend.
- **Santé > Diagnostic** : ce qui ne va pas dans les médias.
- **Santé > Rapports** : les rapports envoyés par les appareils.

Qui regarde, et pourquoi une vidéo est convertie, est dans [Voir qui regarde](activity.md).

## Corriger les médias

Ouvrez **Diagnostic**. Chaque problème a un niveau : erreur, avertissement ou information. **Tout corriger** lance la réparation d'un type de problème. Le résultat n'est pas garanti : un titre peut n'exister chez aucun fournisseur.

![La page Diagnostic](../../../site/src/captures/diagnostics-{lang}.jpg)

<details>
<summary>Fichier non rattaché</summary>

K7 n'a pas reconnu le fichier. Ré-identifiez-le.

</details>

<details>
<summary>Identifiant externe manquant</summary>

Le titre est là, mais inconnu d'un fournisseur.

</details>

<details>
<summary>Identification d'album à vérifier</summary>

K7 hésite entre plusieurs albums. Choisissez-en un.

</details>

<details>
<summary>Doublons</summary>

Deux entrées pour le même titre. K7 peut les fusionner.

</details>

<details>
<summary>Chapitres, thèmes ou génériques manquants</summary>

Du confort. La lecture marche.

</details>

<details>
<summary>Tous les problèmes que K7 repère</summary>

**Les fichiers**

- **Chemin inaccessible** : K7 n'atteint plus le dossier. Vérifiez le montage et les droits, il ne peut pas le réparer.
- **Fichier hors catalogue**, **Fichiers non identifiés** : le fichier n'est rattaché à aucun titre.
- **Métadonnées fichier manquantes** : le fichier n'a pas encore été analysé, il ne peut pas être lu.
- **Fichiers manquants** : le titre est là, mais plus son fichier.
- **Segments HLS manquants** : un calcul qui accélère le démarrage de certaines vidéos.

**Les titres**

- **Images manquantes**, **Métadonnées manquantes** : une affiche ou des genres absents.
- **Métadonnées obsolètes** : la dernière mise à jour est trop ancienne.
- **Identifiant externe manquant** : le titre n'est relié à aucun fournisseur.
- **Doublon**, **Doublon suspecté** : deux entrées pour la même chose. K7 garde la plus complète et y transfère la progression.

**La musique**

- **Identification d'album à vérifier** : à trancher vous-même, album par album.
- **Membres manquants** : un groupe sans ses membres.
- **Analyse audio manquante** : AudioMuse n'a pas encore écouté le titre.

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

Le dossier de conversion, `/data/transcoding`, peut être vidé sans risque. Sa taille maximale se règle dans **Transcodage**.

## Si un dossier disparaît

Quand un disque n'est pas monté, K7 garde les titres et prévient dans les journaux. Il ne prend jamais un dossier vide pour une suppression. Pour tout retirer vraiment, supprimez la bibliothèque.
