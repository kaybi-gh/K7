<!-- english: d1eee844 -->

# Films liés à une série

K7 relie une série à ses films quand TheTVDB donne le lien. Cela concerne surtout les animés, dont les films sont souvent listés parmi les épisodes spéciaux.

## Origine du lien

- TheTVDB liste le film comme épisode spécial de la série et donne son numéro chez TMDb.
- L'épisode spécial dure au moins 40 minutes, ou sa durée est inconnue.
- Le lien est lu lors d'une mise à jour complète des informations de la série.

Aucun lien n'est deviné à partir des titres.

## Films liés

La page de la série affiche une ligne **Films liés**, dans l'ordre des épisodes spéciaux.

| Film | Affiché |
|---|---|
| Présent sur le serveur, comme film ou comme épisode spécial | Oui, avec sa progression et son état « vu » |
| Absent du serveur | Seulement si le compte a accès aux films de Découverte |
| Au-dessus de la limite d'âge du compte | Non |

## Film rangé dans les épisodes spéciaux

Quand le fichier se trouve parmi les épisodes spéciaux, [Découverte](discover.md) considère le film comme présent :

| Compte | Résultat |
|---|---|
| Peut voir la série | Le film ouvre l'épisode spécial et ne peut pas être demandé |
| Ne peut pas voir la série | Le film peut être demandé, sans acceptation automatique. L'administrateur voit **Déjà en spécial** et décide |

Cela évite d'ajouter deux fois le même film.

## Limites

- Un film sans lien chez TheTVDB n'apparaît pas dans la ligne.
- Le lien s'affiche sur la page de la série, pas sur celle du film.
- Les fichiers et le type du titre ne changent pas : un spécial reste un épisode, un film reste un film. Un film présent sous les deux formes garde deux progressions séparées.
- Pour une série ajoutée avant cette fonction, **Rafraîchir les métadonnées** crée les liens.
