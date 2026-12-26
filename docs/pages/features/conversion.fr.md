<!-- english: 3c9f3cb1 -->

# Transcodage

Le transcodage convertit une vidéo pendant la lecture, quand l'appareil ne sait pas lire le fichier d'origine.

![Deux flux actifs : un envoyé tel quel, un converti](../../../site/src/captures/streams-{lang}.jpg)

## Modes de traitement

| Mode | Image | Son, conteneur | Charge |
|---|---|---|---|
| **Direct** | D'origine | D'origine | Faible |
| **Transmux** | D'origine | Convertis si besoin | Faible |
| **Transcode** | Convertie | Convertis si besoin | Élevée |

Le mode est choisi à chaque lecture, d'après les formats que l'appareil déclare.

## Motifs de conversion de l'image

- Format non pris en charge par l'appareil, ou définition trop haute.
- Qualité plus basse demandée dans le lecteur ou dans les réglages.
- Sous-titres en image que l'appareil ne sait pas afficher : ils sont incrustés dans l'image.

Quand une vidéo HDR est convertie pour un écran sans HDR, ses couleurs peuvent être adaptées.

## Encodeurs

| Matériel | Technologie |
|---|---|
| Intel | VAAPI, Quick Sync |
| AMD | VAAPI |
| NVIDIA | NVENC |
| Sans carte graphique | Processeur |

Les formats de sortie sont H.264 et HEVC. Les encodeurs sont testés au démarrage du serveur. Seuls ceux qui fonctionnent sont proposés.

## Limites fixées par l'administrateur

- Nombre de conversions simultanées.
- Espace disque utilisé.
- Avance prise sur la lecture.
- Droit de transcoder de chaque compte, et réglage de chaque bibliothèque.

Sans autorisation, les vidéos se lisent en qualité d'origine uniquement. Le son peut toujours être converti.

## Avec un serveur lié

Le serveur qui possède le fichier décide lequel des deux le convertit. Par défaut, c'est le serveur de la personne qui regarde. Voir [Serveurs liés](federation.md).

## Limites

- Sans carte graphique, convertir une vidéo 4K, ou plusieurs vidéos à la fois, est lent sur la plupart des machines.
- Quand l'appareil ne sait pas lire l'original et que le transcodage n'est pas autorisé, un message d'erreur remplace la lecture.
- Un lien public ne suit que le réglage de la bibliothèque.
