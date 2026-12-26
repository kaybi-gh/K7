<!-- english: 1b9c5934 -->

# Comprendre un scan

Ce que K7 fait d'un nouveau fichier, quand vous pouvez le lire, et pourquoi le reste vient après.

## Du fichier au titre

![Scan, analyse, création, enrichissement, finition : un fichier est trouvé, puis lisible, visible, complet et confortable à regarder](../drawings/scan-{lang}.svg)

Les étapes se chevauchent : K7 lit les premiers fichiers pendant que le scan parcourt encore le dossier. C'est pourquoi une grande bibliothèque se remplit peu à peu.

Un scan suivant ne traite que ce qui est nouveau ou modifié.

## Quand puis-je le lire ?

**Dès que le fichier a été analysé**, avant l'arrivée de son affiche. L'analyse est rapide : K7 regarde la description du fichier, pas toute la vidéo.

Un titre devient en général visible une fois qu'il est lisible. Si vous en ouvrez un trop tôt, K7 indique qu'il est en cours de préparation et le traite en premier. La page se met à jour toute seule.

> [!NOTE]
> Juste après un scan, une vidéo dont seul le conteneur doit changer peut être transcodée. K7 n'a pas encore repéré les endroits où la découper. Cela disparaît une fois la préparation faite.

## Ce qui se passe ensuite

Aucun de ces traitements n'empêche la lecture :

- **Préparation** : K7 repère les endroits où la vidéo peut être découpée, pour l'envoyer sans transcodage à un appareil qui n'accepte pas son conteneur.
- **Génériques** : K7 compare le son des épisodes d'une saison. Le thème musical de la série est tiré du générique trouvé.
- **Miniatures** de la barre de lecture.
- **Autres images** : fonds, portraits, et copies plus petites de chaque image.
- **Sous-titres** et **paroles**, si vous avez activé leur traitement au scan.
- **Son de la musique**, pour sa forme d'onde et son volume.

La plupart se désactivent pour chaque bibliothèque : voir [Ajouter vos médias](libraries.md#aller-plus-loin).

## Pourquoi dans cet ordre

- **Analyser avant d'afficher.** Sinon, vous verriez des titres impossibles à lire.
- **Les affiches avant les miniatures.** Une bibliothèque se parcourt mieux avec ses affiches. Les miniatures ne servent que pendant la lecture.
- **Les longs traitements en dernier.** Trouver les génériques ou créer les miniatures demande de parcourir des vidéos entières. Placés en premier, ces traitements retiendraient tout le reste pendant des heures.

L'ordre est fixe. Si le travail le plus urgent attend une base en ligne, K7 avance sur autre chose pendant ce temps.

## Les files d'exécution

Chaque file regroupe les tâches qui utilisent la même ressource : le disque, le processeur ou une base en ligne. Une limite évite qu'elles se ralentissent entre elles.

| File | Ce qu'elle fait | Limite au départ |
|---|---|---|
| **Analyse de bibliothèque** | Liste les fichiers d'un dossier | 1 |
| **Analyse de conteneur** | Rend les fichiers lisibles | 4 |
| **Métadonnées** | Crée les titres, cherche les textes et les images | 8 |
| **Préparation ffmpeg** | Prépare les vidéos, extrait les sous-titres | 1 |
| **Analyse de média** | Génériques, thèmes musicaux, son de la musique | 1 |
| **Extraction d'images** | Miniatures, images tirées d'une vidéo | 1 |
| **Traitement d'images** | Copies plus petites des images | 2 |
| **Fédération** | Échanges avec les serveurs liés | 1 |
| **Téléchargements hors ligne** | Convertit les vidéos à télécharger | 1 |

**Nombre de workers** fixe combien de tâches avancent en même temps, toutes files confondues : 3 au départ.

## Régler pendant un gros import

::: where
Administration > Santé > Tâches d'arrière-plan
:::

Ouvrez les réglages de la page.

- **Le serveur peine, ou la lecture saccade** : mettez **Analyse de média** et **Extraction d'images** à `0`. Les titres continuent d'arriver. Remettez les limites ensuite : les tâches ont attendu. Laissez **Préparation ffmpeg** active, elle évite des transcodages.
- **La machine a de la marge** : augmentez **Nombre de workers** peu à peu.
- **Les affiches tardent** : les bases en ligne limitent les requêtes. Augmenter les limites n'y change pas grand-chose.

> [!WARNING]
> À `0`, **Analyse de conteneur** rend les nouveaux fichiers impossibles à lire, et **Métadonnées** empêche les nouveaux titres d'apparaître.

Une tâche a échoué, ou un titre reste incomplet ? Voir [Garder le serveur en forme](maintenance.md).
