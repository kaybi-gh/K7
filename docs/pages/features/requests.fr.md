<!-- english: 67fc434a -->

# Demandes et suivis

Une demande porte sur un titre absent du serveur et le suit jusqu'à son arrivée. Un suivi crée des demandes automatiquement. La fonction nécessite le droit correspondant sur le compte.

![La page d'une série absente du serveur, avec le bouton Demander](../../../site/src/captures/title-{lang}.jpg)

## Ce qui peut être demandé

Un film, une série ou certaines de ses saisons, un album, ou un artiste.

## États

::: flow
- **En attente** Attend un administrateur
- **Acceptée** Envoyée au service de téléchargement
- **Disponible** Le titre est dans sa bibliothèque
:::

| État | Signification |
|---|---|
| **Recherche en cours** | Le service cherche le titre |
| **Rien trouvé pour l'instant** | Le service continue de surveiller jusqu'à la sortie du titre |
| **Téléchargement** | Le pourcentage et le temps restant sont affichés |
| **Bloqué** | Un administrateur doit intervenir sur le service |
| **Ajout à la bibliothèque** | Le fichier est là, K7 le traite |
| **Refusée** | Le motif est affiché, s'il y en a un |
| **En échec** | Le service a refusé le titre, un administrateur peut réessayer |

La personne est prévenue à l'arrivée du titre.

## Approbation

Une demande attend un administrateur, sauf quand :

- elle vient d'un administrateur ;
- le compte a le droit **Demandes acceptées d'office** pour ce type de média ;
- un compte qui a ce droit rejoint la demande ;
- le nombre de comptes qui veulent le titre atteint le **Seuil d'acceptation**, s'il est réglé.

Un titre refusé une fois attend toujours un administrateur. Une demande qui suit les sorties d'un artiste aussi.

## Demandes communes

Quand un titre est déjà demandé, **Je le veux aussi** ajoute le compte à la demande. Tous sont prévenus du résultat. Seuls les administrateurs voient qui a demandé. Se retirer rend le quota et laisse la demande aux autres.

## Quota

| Demande | Coût |
|---|---|
| Film | 1 film |
| Série | 1 par saison |
| Album, EP, single | 1 album |
| Artiste | 1 artiste, quel que soit le nombre d'albums |

Rejoindre une demande coûte autant. Les administrateurs n'ont pas de quota. Les demandes créées par un suivi ne comptent pas.

## Suivis

| Suivi | Crée une demande pour |
|---|---|
| **Saisons à venir** | Chaque nouvelle saison d'une série |
| **Au fil du visionnage** | La saison suivante, quand il reste deux épisodes ou moins à voir |
| **Nouvelles sorties** | Les sorties d'un artiste, parmi les types choisis |

K7 vérifie une fois par jour. Une série a au plus un suivi de chaque sorte pour tout le serveur.

## Destination

Quand plusieurs bibliothèques peuvent recevoir le titre, la personne en choisit une. Une série déjà présente va toujours dans sa bibliothèque.

## Droits

| Action | Membre | Administrateur |
|---|---|---|
| Demander, rejoindre, suivre | Si le droit est accordé | Oui |
| Annuler une demande en attente | Les siennes | Toutes |
| Approuver, refuser, réessayer | Non | Oui |
| Changer la bibliothèque ou la qualité en approuvant | Non | Oui |

Les invités n'ont pas accès aux demandes.

## Limites

- Un compte sous un profil de restriction ne peut pas faire de demande. Une limite d'âge masque seulement les titres au-dessus de cet âge.
- Sans service relié, K7 ne télécharge rien. La demande reste ouverte jusqu'à ce que le titre apparaisse dans une bibliothèque.
- Désactiver les demandes conserve celles qui existent.
