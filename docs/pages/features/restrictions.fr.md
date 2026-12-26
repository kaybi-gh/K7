<!-- english: 586d6a87 -->

# Contrôle parental

Le contrôle parental limite les titres qu'un compte peut voir. Les limites sont appliquées par le serveur, sur tous les appareils.

![Un téléphone demande pour qui connecter la télé](../../../site/src/captures/link-child-{lang}.jpg)

## Types de limites

| | Limite d'âge | Profil de restriction |
|---|---|---|
| Se fonde sur | Date de naissance et classification du titre | Règles fixées par l'administrateur |
| Évolue avec le temps | À chaque anniversaire | Non |
| S'applique à | Films, séries | Films, séries, musique |
| Découverte et demandes | Les titres au-dessus de l'âge sont masqués | Indisponibles |

Les deux peuvent s'appliquer au même compte.

## Effet sur un titre

Un titre interdit est absent de l'accueil, de la recherche et des suggestions. Il n'est pas affiché comme verrouillé.

## Classifications

Les classifications des différents pays sont converties en âge. Un titre sans classification, ou avec une classification inconnue, est masqué. Une option affiche les titres sans classification.

Une classification peut aussi être un âge, de 0 à 21, comme `10` ou `10+`. Un administrateur peut en saisir un à la place de la classification officielle, dans **Modifier les métadonnées**. K7 ne récupère pas les âges conseillés par d'autres sites.

## Règles d'un profil de restriction

Une règle porte sur un champ : classification, genre, studio, chaîne, langue originale, acteur ou artiste. Le profil masque un titre qui correspond à une règle, ou à toutes. Une règle sur la classification ne s'applique pas à la musique, qui n'en a pas.

## Tuteur

Un tuteur est un compte qui peut connecter les appareils d'un enfant depuis son propre téléphone, sans le mot de passe de l'enfant.

| Action | Tuteur |
|---|---|
| Connecter un appareil pour l'enfant | Oui. Le PIN de l'enfant est demandé, s'il y en a un |
| Connaître ou changer le mot de passe | Non |
| Changer les limites | Seulement s'il est administrateur |

L'enfant ne peut pas retirer son tuteur. Retirer un tuteur ne ferme pas les sessions déjà ouvertes.

## Limites

- Seul un compte local avec le rôle **Utilisateur** peut avoir un tuteur.
- Un [profil partagé](shared-profiles.md) suit ses propres limites, pas celles de la personne qui lance la lecture.
- Sur un appareil commun, les profils sans PIN sont accessibles à l'enfant.
