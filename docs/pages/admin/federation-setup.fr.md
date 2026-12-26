<!-- english: f9d99602 -->

# Relier deux serveurs

Regardez ce qui se trouve sur le serveur d'un ami, et laissez-le regarder ce qui est sur le vôtre, sans copier de fichiers.

::: where
Administration > Intégrations > Fédération
:::

::: need
**Il vous faut, sur les deux serveurs**

- La fédération activée. Elle est désactivée par défaut
- Une adresse que l'autre serveur peut joindre, indiquée dans `BaseUrl`
:::

::::: steps

### Envoyer la demande

Sur votre serveur, choisissez **Demander un accès** et saisissez l'adresse de l'autre.

### L'accepter de l'autre côté

L'autre administrateur voit votre demande. Il vérifie l'adresse, puis accepte.

> K7 envoie les clés d'accès à cette adresse. Refusez une demande dont vous ne connaissez pas l'adresse.

### Choisir les bibliothèques

Dans **Paramètres du pair**, cochez les **Bibliothèques partagées**. **Partager automatiquement les nouvelles bibliothèques** envoie aussi celles que vous ajouterez.

:::::

Les bibliothèques que vous recevez apparaissent à côté des vôtres. Choisissez qui les voit avec **Accès**, comme pour toute bibliothèque.

## Qui convertit les vidéos

Quand un appareil ne peut pas lire un fichier tel quel, l'un des deux serveurs doit le convertir. Par défaut, c'est le serveur de la personne qui regarde. Vous pouvez choisir l'inverse dans **Paramètres du pair**, sur le serveur qui possède les fichiers.

## Avis et listes

Relier des serveurs ne partage aucun contenu personnel. Un administrateur ouvre chaque type de contenu dans les réglages de la fédération, puis chaque personne décide dans [ses propres réglages](../use/privacy.md).

## Arrêter

Révoquez le serveur dans la liste. Ses bibliothèques quittent la vôtre, et les vôtres quittent la sienne.

## Si l'autre serveur ne répond pas

- Ouvrez son adresse depuis votre serveur : `docker compose exec k7-server curl -I https://son-adresse`.
- Vérifiez que la fédération est activée des deux côtés.
- Sur un réseau local sans HTTPS, mettez `Security__Federation__AllowInsecurePeerHttp=true`.

Les règles sont dans [Serveurs liés](../features/federation.md).
