<!-- english: d6302030 -->

# Ouvrir les demandes

Laissez les membres de votre serveur demander des titres, et décidez où ils arrivent.

Les demandes sont éteintes sur un nouveau serveur. Trois réglages les ouvrent.

::::: steps

### Activer Découverte

::: where
Administration > Expérience par défaut > Affichage > Découverte
:::

Un titre se demande depuis sa page, et ces pages font partie de Découverte. Sans elle, personne ne peut envoyer de nouvelle demande.

### Activer les demandes

::: where
Administration > Demandes > Paramètres
:::

Sous **Général**, activez **Demandes** et choisissez les types de médias qu'on peut demander.

### Relier un service (facultatif)

::: where
Administration > Intégrations > Services média
:::

Ajoutez Radarr pour les films, Sonarr pour les séries ou Lidarr pour la musique : son adresse, sa clé API, puis **Tester la connexion**. De retour dans les paramètres des demandes, reliez chaque bibliothèque à un service, un dossier et un profil de qualité.

Sans service, une demande acceptée attend que le titre apparaisse dans une bibliothèque. C'est vous qui ajoutez le fichier.

:::::

> [!IMPORTANT]
> K7 et le service doivent voir les fichiers au même endroit. Si le service écrit dans `/media/movies`, K7 doit aussi les trouver dans `/media/movies`.

## Savoir tout de suite quand un titre arrive (facultatif)

Par défaut, K7 voit le fichier la prochaine fois qu'il regarde le dossier. Le service peut le lui dire directement : ouvrez-le dans **Services média** et suivez **Notification d'import**. La page donne l'adresse et l'en-tête à copier dans une connexion Webhook de Radarr, Sonarr ou Lidarr.

## Décider qui demande, et combien

Dans les paramètres des demandes :

- **Quotas** limite le nombre de demandes sur une période, pour chaque type de média. `0` veut dire sans limite.
- **Droits par défaut** indique ce qu'un compte peut demander, et si ses demandes sont acceptées d'office.

Pour faire une exception, ouvrez **Administration > Membres > Utilisateurs**, puis le compte de la personne.

## Répondre aux demandes

::: where
Administration > Demandes
:::

Un nombre sur votre avatar signale ce qui vous attend. Ouvrez une demande pour l'approuver, ou la refuser avec un motif. Une demande refusée peut encore être approuvée plus tard.

La même page montre les suivis de séries. Un suivi peut attendre votre accord, comme une demande. **Arrêter le suivi** y met fin, sans retirer ce qui est déjà arrivé.

<details>
<summary>Seulement des envies</summary>

Un titre que des personnes gardent dans leurs envies, sans l'avoir demandé, apparaît aussi, avec le nombre de comptes. Vous pouvez ainsi le devancer.

</details>

## Recevoir les signalements

Les membres peuvent vous dire qu'un titre a un mauvais son, de mauvais sous-titres ou la mauvaise affiche.

::: where
Administration > Demandes > Paramètres > Général > Signalement de problèmes
:::

Une fois activé, **Signaler un problème** apparaît dans le menu des titres. Les signalements arrivent avec les demandes. Pour chacun :

- **Marquer comme résolu** : vous avez corrigé le problème.
- **Écarter** : il n'y a rien à faire.
- **Rouvrir** : le problème est revenu.

Vous pouvez ajouter une note, que la personne lit dans **Mes demandes**. Pour retirer ce droit à quelqu'un, ouvrez **Capacités du compte** dans sa fiche.

## Régler Découverte

::: where
Administration > Expérience par défaut > Affichage > Découverte
:::

- **Types de médias suggérés** : chaque type est un onglet de la page.
- **Extraits audio** : 30 secondes par titre, demandées à Deezer avec le nom de l'artiste et de l'album. Coupez-les si vous ne voulez rien envoyer à Deezer.
- **Durée du cache** : plus courte, les listes sont plus fraîches, mais K7 interroge plus souvent les fournisseurs.

Toutes les règles sont dans [Demandes et suivis](../features/requests.md).
