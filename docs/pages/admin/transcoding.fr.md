<!-- english: 9439a050 -->

# Transcodage matériel

Laissez votre carte graphique convertir les vidéos, pour que le processeur reste libre.

::: where
Administration > Transcodage
:::

## En avez-vous besoin ?

La plupart du temps, K7 envoie le fichier tel quel et rien n'est converti. Il ne convertit la vidéo que si l'appareil ne sait pas lire le format, ou si quelqu'un choisit une qualité plus basse.

Sans carte graphique, c'est le processeur qui travaille. Cela convient pour une lecture de temps en temps. Avec plusieurs lectures, ou en 4K, cela devient lent.

## L'activer

Ajoutez les lignes de votre carte au service `k7-server` dans `docker-compose.yaml`.

:::: tabs

::: tab Intel ou AMD

```yaml
devices:
  - /dev/dri:/dev/dri
```

K7 accède ainsi à la carte par VAAPI. Les pilotes sont déjà dans l'image de K7.

:::

::: tab NVIDIA

Installez d'abord NVIDIA Container Toolkit sur la machine, puis ajoutez :

```yaml
gpus: all
environment:
  NVIDIA_VISIBLE_DEVICES: all
  NVIDIA_DRIVER_CAPABILITIES: compute,utility,video
```

`video` est obligatoire. Sans lui, la carte est visible mais ne peut pas encoder.

:::

::: tab Pas de carte

Rien à ajouter. K7 utilise le processeur, et **Mode encodeur** peut rester sur **Automatique**.

:::

::::

Recréez ensuite le conteneur. K7 ne cherche les cartes qu'au démarrage.

```bash
docker compose up -d --force-recreate k7-server
```

## Vérifier que ça marche

Ouvrez **Administration > Transcodage**. **Encodeurs matériels détectés** ne liste que ceux qui ont réussi un vrai test. **Tester l'encodeur** en lance un.

![La page Transcodage avec le mode encodeur et les encodeurs trouvés](../../../site/src/captures/transcoding-{lang}.jpg "Les encodeurs trouvés sont en bas de la page.")

| Dans la liste | Votre carte |
|---|---|
| `h264_vaapi`, `hevc_vaapi` | Intel ou AMD |
| `h264_qsv`, `hevc_qsv` | Intel Quick Sync |
| `h264_nvenc`, `hevc_nvenc` | NVIDIA |

## Limiter le travail

- **Tonemapping HDR vers SDR** : garde de bonnes couleurs quand une vidéo HDR va sur un écran sans HDR.
- **Transcodes simultanés max.** : nombre de conversions en même temps. `0` veut dire sans limite.
- **Quota temporaire (Mo)** : taille du dossier de conversion. `0` veut dire sans limite.
- **Segments d'avance encodeur** : avance que prend K7 sur la lecture. Plus elle est grande, plus c'est fluide, avec plus de travail d'un coup.

## Interdire la conversion

Vous pouvez éviter toute conversion de l'image, par exemple sur une petite machine :

- pour une bibliothèque, avec l'option **Transcodage** dans ses réglages,
- pour une personne, avec le droit de transcoder dans [son compte](accounts.md).

Il suffit que l'un des deux soit coupé. Les vidéos se lisent alors en qualité d'origine seulement, et celles que l'appareil ne sait pas lire affichent un message. Le son, lui, est toujours converti si besoin.

Un changement est pris en compte en moins d'une minute. Un lien public suit seulement le réglage de la bibliothèque.

## Si ça ne marche pas

<details>
<summary>Aucun encodeur détecté avec une carte Intel ou AMD</summary>

1. Vérifiez que `/dev/dri` existe sur la machine : `ls /dev/dri` doit montrer un fichier `renderD`.
2. Lancez `docker compose exec k7-server vainfo`. Une erreur ici veut dire que le pilote n'arrive pas jusqu'au conteneur.
3. Si l'erreur parle de permissions, ajoutez les groupes `video` et `render` de la machine avec `group_add`.

</details>

<details>
<summary>Le test affiche "Cannot load libcuda.so.1"</summary>

Le conteneur ne voit pas la carte NVIDIA. Monter `/dev/dri` ne suffit pas pour NVIDIA : utilisez les lignes de l'onglet **NVIDIA**, et vérifiez que Container Toolkit est installé.

</details>

<details>
<summary>La lecture reste bloquée</summary>

Mettez **Mode encodeur** sur **Logiciel uniquement** le temps de trouver la cause. Les vidéos se lisent à nouveau, avec le processeur.

</details>

Quand K7 convertit une vidéo, et quand il ne le fait pas, est expliqué dans [Lecture vidéo](../features/playback.md#modes-de-lecture).
