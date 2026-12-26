<!-- english: b62dfdfd -->

# Lecture vidéo

Le lecteur vidéo lit les films et les épisodes du serveur, choisit les pistes et la qualité, et enregistre la progression du compte.

## Modes de lecture

| Mode | Quand | Effet |
|---|---|---|
| **Direct** | L'appareil sait tout lire | Le fichier d'origine est envoyé |
| **Transmux** | Le conteneur ou le son n'est pas pris en charge | L'image n'est pas modifiée |
| **Transcode** | L'image n'est pas prise en charge, ou une qualité plus basse est demandée | L'image est [convertie](conversion.md) |

K7 utilise le premier mode possible. Dans le lecteur, **Original** demande la meilleure qualité que l'écran peut afficher, et **Automatique** s'adapte à la connexion et à la charge du serveur.

Quand une vidéo ne démarre pas, le lecteur essaie seul le mode suivant, puis une qualité plus basse. Une erreur s'affiche quand rien ne fonctionne, ou quand le compte ou la bibliothèque n'autorise pas le transcodage.

## Version d'un titre

Quand un film a plusieurs fichiers, sur ce serveur ou sur un [serveur lié](federation.md), **Sélection des pistes** sur sa page choisit le fichier à lire. Chacun est décrit par sa résolution, son audio, son format et sa taille.

## Pistes audio et sous-titres

Les langues préférées s'appliquent à tous les titres. Un changement fait pendant la lecture est retenu pour ce film ou cette série.

![Les réglages des pistes par défaut](../../../site/src/captures/tracks-{lang}.jpg)

Plusieurs doublages dans la même langue sont distingués quand le fichier le précise : VFF, VFQ, VFI.

Les sous-titres ont quatre modes : désactivés, passages étrangers seulement, complets, pour malentendants. La police, la taille et les couleurs se règlent pour les sous-titres en texte.

| Format | Prise en charge |
|---|---|
| Dans la vidéo, `.srt`, `.vtt`, `.ass`, `.ssa` | Affichés par le lecteur |
| PGS (Blu-ray) | Affichés par le navigateur et l'application Android, incrustés dans l'image ailleurs |
| DVD | Incrustés dans l'image, ce qui demande un transcodage |

## Progression et Continuer à regarder

- Un titre entre dans **Continuer à regarder** après environ 5 % de la vidéo. Une vidéo de moins de 5 minutes n'y entre jamais.
- À 90 %, le titre est vu. L'épisode suivant le remplace.
- Après 14 jours sans lecture, le titre quitte la ligne. Sa position est conservée.
- Une série terminée revient quand un nouvel épisode arrive.
- Retirer un titre de la ligne ne change pas son état « vu ».

Ces seuils se règlent dans **Lecture vidéo**.

## Génériques et épisode suivant

| Réglage | Valeurs |
|---|---|
| Génériques | Passage automatique, bouton, ou rien |
| Fin d'un épisode | Compte à rebours de 15 secondes, proposition, ou fermeture |
| Moment de la proposition | À la toute fin, ou au début du générique |
| **Vous regardez toujours ?** | Après 2 à 5 épisodes sans interaction. Désactivé par défaut |

Les génériques sont trouvés en comparant le son des épisodes d'une saison, et en lisant les chapitres. La saison doit compter au moins deux épisodes et un générique qui se répète.

## Miniatures et chapitres

La barre de progression affiche une miniature du moment visé et la position des chapitres. Les miniatures sont disponibles une fois générées par le serveur.

## Affichage et vitesse

| Fonction | Valeurs ou appareils |
|---|---|
| **Vitesse** | De 0,25 à 2 fois |
| **Ratio d'aspect** | Adapter, remplir en rognant, étirer |
| Image dans l'image | Téléphones et tablettes Android et iOS, navigateur |

Sur Android, quitter K7 pendant une vidéo lance l'image dans l'image.

Dans les applications installées, **Statistiques** affiche les détails techniques de la vidéo en cours. Seuls les administrateurs voient cette option, dans les réglages du lecteur.

## Réglages propres à l'appareil

- Son transmis tel quel à un ampli (Dolby, DTS) : Android et iOS.
- Fréquence de l'écran calée sur la vidéo : Android TV.
- Dolby Vision, natif ou en HDR10 : Android TV.

## Lecteur externe sur Windows

K7 peut ouvrir une vidéo dans MPC-HC ou MPC-BE. Le chemin Windows de chaque bibliothèque doit être indiqué, comme `K:\films` pour `/data/movies`. La progression est enregistrée. La lecture synchronisée, le contrôle à distance et le passage des génériques ne sont pas disponibles.
