<!-- english: 5546136d -->

# Santé du serveur

L'administration présente l'activité du serveur, les anomalies de la bibliothèque et les tâches d'arrière-plan.

![La page Diagnostic](../../../site/src/captures/diagnostics-{lang}.jpg)

## Tableau de bord

Il affiche en temps réel les comptes en ligne, les flux en cours, le processeur et la mémoire de la machine avec la part de K7, et le débit des lectures. Pour chaque disque, une barre donne la part de chaque bibliothèque, des fichiers de K7 et de l'espace libre. Chaque flux indique le compte, l'appareil, le mode de lecture et le motif de transcodage.

## Diagnostic

Une barre donne la part des titres en ordre. Les anomalies sont en deux groupes : celles qui attendent l'administrateur, et celles que K7 répare sur demande.

| Anomalie | Réparation |
|---|---|
| Affiche, textes ou distribution manquants, identifiant introuvable | Nouvelle recherche chez les fournisseurs |
| Fichier non analysé, miniatures, chapitres, thème, génériques ou analyse du son manquants | Nouveau traitement du fichier |
| Fichier sans titre | Nouvelle tentative de création du titre |
| Doublons | Fusion, en une fois ou vers la fiche choisie |
| Nom de fichier non reconnu | À la main |
| Album à vérifier | Décision de l'administrateur |
| Titre sans fichier, dossier inaccessible | Hors de K7 : fichiers, disque ou droits d'accès |

Les quatre premières se réparent depuis K7, pour un titre ou pour tous. Une réparation ne garantit pas un résultat : un titre peut être absent de tous les fournisseurs.

## Tâches d'arrière-plan

Les tâches s'exécutent par ordre de priorité : rendre les fichiers lisibles, afficher les titres, puis les miniatures et les génériques. Le nombre de tâches simultanées se règle, et chaque type peut être mis en pause.

Une tâche en échec est relancée, avec un délai plus long à chaque fois. Quand un fournisseur limite les requêtes, K7 attend le délai indiqué.

| Tâche | Conservée dans la liste |
|---|---|
| Terminée | 7 jours |
| En échec | 30 jours |

## Données disponibles

- **Historique** : lectures de tous les comptes, invités compris.
- **Statistiques** : heures, titres, appareils, résolutions, motifs de transcodage.
- **Appareils** : applications utilisées, et celles plus anciennes que le serveur.
- **Rapports** : rapports techniques envoyés par les appareils.

## Limites

- K7 n'a pas de sauvegarde intégrée. La base de données et le dossier de données se sauvegardent avec des outils externes.
- Une base de données ne peut être utilisée que par un serveur K7 à la fois.
