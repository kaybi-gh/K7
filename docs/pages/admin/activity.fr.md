<!-- english: af9755b4 -->

# Voir qui regarde

Suivez les lectures en cours, comprenez pourquoi une vidéo est convertie et corrigez l'historique.

## En ce moment

::: where
Administration > Tableau de bord
:::

![Deux flux actifs : un envoyé tel quel, un converti](../../../site/src/captures/streams-{lang}.jpg)

Chaque flux montre la personne, l'appareil et ce que fait le serveur pour elle :

::: flow
- **Direct** Le fichier est envoyé tel quel
- **Transmux** Seul le conteneur change
- **Transcode** L'image ou le son est converti
:::

Seule la conversion de l'image demande beaucoup de travail au serveur.

Ouvrez le flux pour lire la raison :

<details>
<summary>Codec vidéo, codec audio ou conteneur non supporté</summary>

Utiliser l'application installée plutôt que le navigateur : elle lit plus de formats.

</details>

<details>
<summary>Incrustation des sous-titres</summary>

Choisir des sous-titres en texte, ou une autre piste.

</details>

<details>
<summary>Qualité réduite</summary>

La personne a choisi une qualité plus basse, ou ses réglages l'ont fait.

</details>

<details>
<summary>Résolution non supportée</summary>

Normal sur un écran petit ou ancien.

</details>

Si beaucoup de vidéos sont converties, activez [votre carte graphique](transcoding.md).

## Après coup

- **Activité > Historique** : qui a lu quoi, quand, sur quel appareil, et comment le fichier a été envoyé. L'image ouvre l'album ou la série. Le menu en bout de ligne propose les actions habituelles, plus **Réaffecter** et **Supprimer**.
- **Activité > Statistiques** : les titres, les heures, les appareils et les raisons des conversions.
- **Membres > Appareils** : quelles applications sont utilisées, et lesquelles sont plus anciennes que le serveur.

<details>
<summary>Ce que montrent les statistiques</summary>

- Le temps de lecture par jour, par heure et par jour de la semaine, pour tout le monde ou pour une personne, et qui regarde et écoute le plus. Choisissez une personne pour ouvrir son historique sur la même période.
- Les films, séries, artistes, albums et titres les plus lus, et les titres les plus passés.
- Les résolutions, les langues du son et des sous-titres, et les raisons des conversions.
- **Demandes et envies** : le délai moyen avant l'arrivée d'un titre, les comptes qui demandent le plus, chacun avec un lien vers ses demandes, et les **Titres les plus attendus**.

</details>

<details>
<summary>Faire le tri dans les appareils</summary>

**Appareils** filtre par type, système, version ou source d'installation. **Pas à jour** ne garde que les applications plus anciennes que le serveur. La fiche d'un appareil liste les formats qu'il sait lire, ce qui explique bien des conversions.

Supprimer un appareil le déconnecte : il devra se reconnecter. Vous pouvez en choisir plusieurs à la fois.

</details>

## Corriger l'historique

Quelqu'un a regardé avec le mauvais profil ? Dans l'historique, **Réaffecter** déplace la lecture de son profil vers un profil partagé, ou l'inverse. Vous pouvez aussi supprimer une ligne ou plusieurs.

Les membres peuvent le faire pour leur propre historique si vous l'autorisez, dans **Capacités du compte**.

> [!NOTE]
> Dites aux personnes du serveur que les administrateurs voient cet historique. Leurs avis et leurs goûts restent privés tant qu'elles ne les partagent pas.
