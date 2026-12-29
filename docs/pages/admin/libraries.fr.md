<!-- english: 5f8df1ef -->

# Ajouter vos médias

Créez une bibliothèque par type de média. K7 s'adapte à la plupart des façons de ranger ses fichiers.

::: where
Administration > Contenu > Bibliothèques
:::

Choisissez **Nouvelle bibliothèque**, le type de média, puis le dossier tel que K7 le voit, par exemple `/media/movies`. Le scan démarre tout seul.

![La fenêtre d'ajout d'une bibliothèque](../../../site/src/captures/library-{lang}.jpg)

## Ce que K7 reconnaît

Vous n'avez sans doute rien à renommer. K7 lit les noms les plus courants, dont ceux de Radarr, Sonarr et Lidarr, et laisse de côté la qualité, le codec et le nom du groupe. L'organisation des dossiers est libre.

:::: tabs

::: tab Films

Il faut **le titre, puis l'année**, dans le nom du fichier ou dans celui de son dossier. Tout ceci marche :

```text
Nom du film (2019).mkv
Nom du film - 2019.mkv
Nom.du.film.2019.1080p.BluRay.x264.mkv
Nom du film (2019)/film.mkv
Action/Nom du film (2019).mkv
```

Sans année, K7 ne reconnaît pas le film.

:::

::: tab Séries

Il faut **un numéro d'épisode** dans le nom du fichier. Le nom de la série et la saison peuvent venir du fichier ou des dossiers. Tout ceci marche :

```text
Nom de la série/Saison 1/Nom de la série - S01E01 - Pilote.mkv
Nom de la série/Saison 1/01 - Pilote.mkv
Nom de la série/1x01.mkv
Nom.de.la.série.S01E01.1080p.WEB.mkv
[Groupe] Nom de l'animé - 12 [1080p].mkv
```

- Un dossier de saison peut s'appeler `Saison 1`, `Season 01` ou `S01`. Les épisodes spéciaux vont dans `Specials`, ou s'appellent `S00E01`.
- Deux séries ont le même nom ? Ajoutez l'année au dossier : `Nom de la série (2023)`.
- Pour lever tout doute, ajoutez-y son numéro : `[tvdbid-456]`, `[tmdbid-123]` ou `[imdbid-tt0903747]`.
- Un fichier qui contient deux épisodes, comme `S01E01E02`, est rangé au premier.

:::

::: tab Musique

**Un dossier est un album.** K7 se sert d'abord des tags rangés dans les fichiers. Les noms complètent ce qui manque. Tout ceci marche :

```text
Artiste/Album/01 - Titre.flac
Artiste/Album (1998)/CD2/01 Titre.flac
Artiste - Album/Titre.flac
Artiste - 1998 - Album/1-06 Titre.flac
```

Des morceaux posés en vrac à la racine sont réunis par leurs tags.

:::

::::

Un fichier que K7 n'a pas compris apparaît dans **Administration > Santé > Diagnostic**, sous **Fichiers non identifiés**. Renommez-le : le scan suivant le reprend.

## Ajouter des sous-titres, des paroles ou une pochette

Posez-les à côté du média, avec ces noms. K7 les lit et ne les modifie jamais.

```text
/media/movies/Nom du film (2019)/
  Nom du film (2019).mkv
  Nom du film (2019).fr.srt          sous-titres
  Nom du film (2019).fr.forced.srt   passages étrangers seulement
  Nom du film (2019).fr.sdh.srt      pour malentendants
  theme.mp3                          musique de sa page

/media/music/Artiste/Album/
  01 - Titre.flac
  01 - Titre.lrc                     paroles
  cover.jpg                          pochette
```

<details>
<summary>Les autres noms acceptés</summary>

- Sous-titres : `.srt`, `.vtt`, `.ass` et `.ssa`.
- Pochette : `cover`, `folder` ou `front`, en `.jpg` ou `.png`. Celle rangée dans les fichiers marche aussi.
- Musique d'une page : `theme.mp3`, pour un film comme pour une série.

K7 ne lit pas les fichiers `.nfo`.

</details>

## Voir arriver les nouveaux fichiers

Vous n'avez rien à faire : **Surveillance en temps réel** ajoute un fichier dès qu'il arrive, et **Scan périodique (heures)** parcourt tout le dossier, toutes les 6 heures au départ. [Comprendre un scan](scan.md) indique quand un nouveau titre devient lisible.

> [!NOTE]
> Sur un partage réseau (NFS, SMB), la surveillance ne marche souvent pas. Comptez sur le scan périodique.

## Aller plus loin

Les réglages de départ conviennent à la plupart des serveurs. Chacun se change par bibliothèque.

<details>
<summary>Les textes et les affiches</summary>

**Langue des métadonnées** choisit leur langue, et **Langue de secours** sert quand un texte n'existe pas. **Rafraîchissement des métadonnées (jours)** les met à jour à ce rythme.

</details>

<details>
<summary>Le confort dans le lecteur vidéo</summary>

- **Détection d'intros** trouve les génériques, pour les passer.
- **Génération des miniatures de la barre de lecture** montre une image quand on se déplace.
- **Extraction des chapitres** marque les chapitres du fichier sur la barre.
- **Pré-extraction des sous-titres au scan** les affiche sans attente, mais lit chaque vidéo en entier.

</details>

<details>
<summary>La musique</summary>

- **Génération du thème** crée la musique de la page d'une série à partir de son générique.
- **Télécharger les paroles manquantes via internet** les cherche quand quelqu'un les ouvre.
- **Téléchargement automatique des paroles au scan** les cherche sans attendre.

</details>

<details>
<summary>Choisir qui voit la bibliothèque</summary>

Ouvrez **Accès**, dans son menu.

</details>

<details>
<summary>Réunir plusieurs bibliothèques sous une carte</summary>

**Contenu > Groupes de bibliothèques** réunit des bibliothèques du même type, par exemple deux disques de films, sous une seule carte d'**Explorer**.

L'apparence de la carte se règle dans **Navigation > Explorer**, avec le crayon de la carte : image, couleur, description, icône et **Action au clic**, qui ouvre les **Suggestions** ou le **Catalogue**. Chaque personne peut changer ce dernier choix pour elle.

Sans choix de votre part, la carte montre le fond du premier titre tout public du groupe, prend sa couleur et indique le nombre de titres. Si aucun titre n'est classé tout public, la carte montre son icône. L'image, la couleur et le texte de la carte **Découverte** se règlent au même endroit.

</details>

<details>
<summary>Lancer un travail à la main</summary>

Le menu de la bibliothèque relance un scan, rafraîchit les métadonnées ou réidentifie les fichiers. Pour les paroles et les sous-titres, activez l'option dans les réglages de la bibliothèque : K7 propose alors de traiter aussi les fichiers déjà là. Le travail se suit dans **Santé > Tâches d'arrière-plan**.

</details>

<details>
<summary>Retirer une bibliothèque</summary>

**Supprimer la bibliothèque** enlève ses titres de K7. Vos fichiers restent où ils sont.

</details>

Un titre a la mauvaise affiche ? Voir [Corriger un titre](fix-titles.md).
