<!-- english: 71d8554a -->

# Musique

Le lecteur de musique lit des morceaux, des albums, des playlists et des radios. Il conserve une file d'attente par appareil et affiche les paroles.

![Le lecteur de musique sur une télé](../../../site/src/captures/tv-music-{lang}.jpg)

## Radios

Une radio ajoute des morceaux à la file sans fin, à partir d'un point de départ.

| Radio | Contenu |
|---|---|
| **Découverte aléatoire** | Morceaux jamais écoutés ni notés |
| **Genre** | Morceaux au hasard d'un genre |
| **Nouveautés** | Derniers morceaux ajoutés, pas encore écoutés |
| **Time Capsule** | Morceaux écoutés un an plus tôt |
| Artiste d'un morceau | Morceaux de l'artiste et d'artistes proches |
| Genre d'un morceau | Morceaux du même genre |

Avec AudioMuse AI, un programme séparé qui analyse le son des morceaux :

| Radio | Contenu |
|---|---|
| **Découverte similaire** | Morceaux proches des favoris, pas encore notés |
| **Chemin sonore** | Enchaînement progressif d'un morceau à un autre |
| **Similaire à** un morceau | Morceaux au son proche |
| **Recherche intelligente** | Morceaux qui correspondent à une description ou à des paroles |

## Paroles

Les paroles viennent des tags du fichier, puis du fichier `.lrc` placé à côté, puis de [LRCLIB](https://lrclib.net). Les paroles synchronisées suivent la lecture. Un administrateur peut les corriger, et couper la recherche en ligne pour une bibliothèque.

## File d'attente

- La file et la position sont conservées à la fermeture de l'application. La lecture reprend en pause.
- Lancer une vidéo suspend la musique, qui revient ensuite.
- **Mes sessions** liste les files des appareils du compte, pour les reprendre ou les supprimer.
- Une file écoutée jusqu'au bout est supprimée.

## Hit-parade

Un classement des morceaux les plus écoutés sur une année, une saison, un mois ou des dates choisies. **Moi** porte sur le compte, **Serveur** sur tous les comptes.

Un morceau compte comme écouté à la moitié de sa durée, ou après quatre minutes. Le seuil se règle dans **Lecture audio**.

## Réglages du son

| Réglage | Portée |
|---|---|
| Normalisation du volume, fondu enchaîné, qualité | Compte |
| **Fondu adapté à chaque morceau**, selon le silence en fin de morceau | Compte |
| **Lire des morceaux similaires à la fin de la file d'attente**, avec AudioMuse AI | Compte |
| Égaliseur, préampli, limiteur | Appareil |

**Gapless** enchaîne les morceaux d'un album sans interruption. **Minuterie** arrête la lecture après un délai, ou à la fin du morceau.

## Visualiseur

Le lecteur en plein écran peut afficher des barres animées sur la pochette, tracées à partir du son du morceau. Il s'active dans le menu à trois points. Les télés ne l'ont pas.

## Commandes du système

Le morceau en cours et ses commandes apparaissent dans les commandes média du téléphone, y compris sur l'écran verrouillé, et dans celles du navigateur quand il en a.

## Android Auto

Android Auto donne accès à l'accueil, à la bibliothèque, aux playlists, aux téléchargements et aux radios.

## Limites

- Un album n'affiche que les morceaux qui ont un fichier sur le serveur.
- Un morceau sans paroles dans le fichier ni sur LRCLIB n'en affiche pas.
- Un appareil lit une seule file à la fois.
