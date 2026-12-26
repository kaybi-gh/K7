<!-- english: 1cebf646 -->

# Lecture synchronisée

Une session de lecture synchronisée lit le même titre à la même position sur plusieurs appareils, chacun avec son compte.

## Déroulement d'une session

- La lecture démarre quand tous les appareils sont prêts.
- La pause, la position et le changement de titre s'appliquent à tous les appareils.
- Un appareil décalé de plus de deux secondes est ramené à la position commune.
- Un participant qui rejoint plus tard démarre à la position en cours.
- La session a une file commune, une discussion et des réactions. Elles sont supprimées avec elle.

## Invitations

| Personne invitée | Moyen | Condition |
|---|---|---|
| Compte du serveur | Notification dans K7 | Invitations autorisées pour le compte et l'appareil |
| Personne sans compte | Lien, puis choix d'un pseudo | Invités acceptés par le serveur et par l'invitation |

## Droits dans la session

| Action | Participant | Créateur |
|---|---|---|
| Lecture, pause, position, titre suivant | Oui | Oui |
| Ajouter à la file | Oui | Oui |
| Retirer de la file | Non | Oui |
| Créer le lien d'invitation | Non | Oui |
| Exclure un participant | Non | Oui |

## Différence avec un profil partagé

En lecture synchronisée, chaque participant garde sa progression. Un [profil partagé](shared-profiles.md) a une seule progression pour plusieurs personnes devant le même écran.

## Limites

- La session se ferme quand tous les participants sont partis, ou après 30 minutes sans activité.
- Elle ne survit pas à un redémarrage du serveur.
- Elle n'est pas disponible avec MPC-HC et MPC-BE.
