<!-- english: 33635239 -->

# Bibliothèques

Une bibliothèque associe un dossier du serveur à un type de média : films, séries ou musique. K7 lit ses fichiers sans les renommer ni les modifier.

![La fenêtre d'ajout d'une bibliothèque](../../../site/src/captures/library-{lang}.jpg)

## Traitement d'un fichier

::: flow
- **Trouvé** Par la surveillance du dossier ou par un scan
- **Lisible** Le contenu du fichier est analysé
- **Visible** Le titre est identifié et rejoint la bibliothèque
- **Complet** Affiche et textes, puis miniatures et génériques
:::

Un titre ouvert avant la fin de son traitement devient prioritaire.

## Reconnaissance des noms

| Type | Nécessaire | Source acceptée |
|---|---|---|
| Film | Titre et année | Nom du fichier ou de son dossier |
| Série | Numéro d'épisode | La série et la saison peuvent venir des dossiers |
| Musique | Un dossier par album | Les tags des fichiers d'abord |

Les règles, et la correction d'une erreur, sont dans [Identification des médias](identification.md).

Les sous-titres, paroles, pochettes et thèmes musicaux placés à côté des médias sont aussi utilisés.

## Réglages d'une bibliothèque

- Langue des textes, langue de secours, fréquence des mises à jour.
- Détection des génériques, miniatures, chapitres, sous-titres extraits d'avance.
- Paroles venues d'internet, thèmes musicaux tirés du générique.
- Autorisation de transcoder les vidéos.
- Comptes qui peuvent y accéder.

## Groupes de bibliothèques

Un groupe présente plusieurs bibliothèques du même type sous une seule carte, avec son titre, son icône, son image et sa couleur.

## Fichiers déplacés ou supprimés

| Événement | Résultat |
|---|---|
| Fichier déplacé dans la bibliothèque | Le titre est conservé |
| Fichier supprimé | Le titre quitte la bibliothèque. S'il a été vu, noté ou mis dans une liste, il reste dans l'historique, sans lecture |
| Dossier inaccessible, disque non monté | Rien n'est supprimé |
| Bibliothèque supprimée | Ses titres sont retirés de K7, les fichiers restent |

## Limites

- Un film sans année n'est pas identifié. Il est listé dans le diagnostic.
- Un fichier qui contient deux épisodes est rangé sous le premier.
- Les fichiers `.nfo` ne sont pas lus.
- Sur un partage réseau, les nouveaux fichiers ne sont souvent détectés que par le scan périodique, toutes les 6 heures par défaut.
