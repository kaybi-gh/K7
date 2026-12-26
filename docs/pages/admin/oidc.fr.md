<!-- english: 80c2254f -->

# Connexion avec un autre service

Laissez les personnes utiliser le compte qu'elles ont déjà chez Authentik, Pocket ID, Zitadel, Authelia, Keycloak ou un autre service OpenID Connect.

::: need
**Il vous faut**

- K7 à une adresse publique en HTTPS, indiquée dans `BaseUrl`
- Le droit d'ajouter une application dans votre service
:::

::::: steps

### Créer l'application dans votre service

Choisissez **OAuth2 / OpenID Connect**, avec un client confidentiel. Saisissez ces deux adresses, avec votre domaine :

```text
https://k7.example.com/api/authentication/callback/login/oidc
https://k7.example.com/api/authentication/callback/logout/oidc
```

La première sert à la connexion, la seconde à la déconnexion. Notez l'identifiant du client, son secret et l'adresse de l'émetteur (issuer).

Le détail pour les services les plus courants :

:::: tabs

::: tab Authentik

1. Dans **Applications > Applications**, choisissez **New Application**. Donnez-lui le nom `K7` et le slug `k7`.
2. Prenez le type **OAuth2/OpenID Provider**, avec un client **Confidential**.
3. Dans **Redirect URIs**, ajoutez l'adresse de connexion en mode **Strict**. Depuis Authentik 2026.5, ajoutez aussi celle de déconnexion, avec le type **Post Logout**.
4. Choisissez une clé de signature, créez l'application, puis copiez l'identifiant et le secret.

Dans K7 :

```yaml
Authentication__Oidc__Authority: https://auth.example.com/application/o/k7/
Authentication__Oidc__DisplayName: Authentik
```

:::

::: tab Pocket ID

1. Dans **Administration > Clients**, choisissez **Add client**, avec un secret et non un client public.
2. Collez l'adresse de connexion dans **Callback URLs** et celle de déconnexion dans **Logout callback URLs**.
3. Copiez le **Client ID** et le **Client secret**, qui ne s'affiche qu'une fois.
4. Dans l'onglet **Access**, choisissez les groupes qui peuvent entrer, ou **All users**.

Dans K7 :

```yaml
Authentication__Oidc__Authority: https://id.example.com
Authentication__Oidc__DisplayName: Pocket ID
```

:::

::: tab Zitadel

1. Dans votre projet, créez une application de type **Web**.
2. Comme méthode d'authentification, choisissez **POST** : c'est ainsi que K7 envoie son secret.
3. Collez l'adresse de connexion dans **Redirect URIs** et celle de déconnexion dans **Post Logout URIs**.
4. Copiez le **Client ID** et le **Client Secret** affichés à la fin.

Dans K7 :

```yaml
Authentication__Oidc__Authority: https://zitadel.example.com
Authentication__Oidc__DisplayName: Zitadel
```

:::

::: tab Authelia

Créez un secret. La commande affiche le mot de passe, pour K7, et son empreinte, pour Authelia :

```bash
docker run --rm authelia/authelia authelia crypto hash generate pbkdf2 --variant sha512 --random --random.length 72 --random.charset rfc3986
```

Ajoutez K7 à la configuration d'Authelia :

```yaml
identity_providers:
  oidc:
    clients:
      - client_id: k7
        client_name: K7
        client_secret: '$pbkdf2-sha512$...'
        authorization_policy: two_factor
        redirect_uris:
          - https://k7.example.com/api/authentication/callback/login/oidc
        scopes: [openid, profile, email]
        token_endpoint_auth_method: client_secret_post
```

La dernière ligne est nécessaire : sans elle, Authelia refuse le secret de K7.

Dans K7 :

```yaml
Authentication__Oidc__Authority: https://auth.example.com
Authentication__Oidc__DisplayName: Authelia
```

:::

::: tab Keycloak

1. Dans votre realm, ouvrez **Clients**, puis **Create client**. Gardez le type **OpenID Connect** et donnez l'identifiant `k7`.
2. Activez **Client authentication** et gardez **Standard flow**.
3. Collez l'adresse de connexion dans **Valid redirect URIs** et celle de déconnexion dans **Valid post logout redirect URIs**.
4. Copiez le secret dans l'onglet **Credentials**.

Dans K7 :

```yaml
Authentication__Oidc__Authority: https://keycloak.example.com/realms/home
Authentication__Oidc__DisplayName: Keycloak
```

:::

::::

### Les donner à K7

Ajoutez dans `environment` de `k7-server` :

```yaml
BaseUrl: https://k7.example.com
Authentication__Oidc__Enabled: "true"
Authentication__Oidc__Authority: https://auth.example.com/application/o/k7/
Authentication__Oidc__ClientId: k7
Authentication__Oidc__ClientSecret: le-secret
Authentication__Oidc__DisplayName: Authentik
```

`Authority` est l'adresse de l'émetteur, copiée telle quelle, avec sa barre finale si elle en a une. `DisplayName` est le texte du bouton.

### Redémarrer

```bash
docker compose up -d
```

La page de connexion affiche le nouveau bouton.

:::::

## Créer l'administrateur avec ce service

Sur un nouveau serveur, la page d'installation affiche **Créer le compte admin avec** suivi du nom de votre service. Elle ne demande pas de jeton.

> [!WARNING]
> La première personne qui se connecte ainsi devient administrateur. En attendant, soyez la seule personne autorisée sur l'application K7 dans votre service.

## Choisir qui peut entrer

- **Un nouveau compte à la première connexion** : rien, c'est le réglage par défaut.
- **Seulement les comptes que vous avez déjà créés** : `Authentication__Oidc__AutomaticAccountCreation: "false"`.
- **Plus de mots de passe K7** : `Authentication__Local__SignInEnabled: "false"`.

> [!WARNING]
> Vérifiez que la nouvelle connexion marche avec un administrateur avant de couper les mots de passe K7. Si les deux sont coupés, personne ne peut entrer.

## Les comptes qui existent déjà

K7 ne relie jamais deux comptes parce qu'ils ont la même adresse e-mail. Chaque personne relie le sien depuis la version web, dans **Paramètres > Mon compte**.

## Si cela ne marche pas

<details>
<summary>Le service accepte la connexion, puis K7 affiche une erreur</summary>

Le service attend le secret d'une autre façon. K7 l'envoie en POST, `client_secret_post`, quand le service le permet.

</details>

<details>
<summary>Le service refuse l'adresse</summary>

Les deux adresses ci-dessus et `BaseUrl` doivent correspondre exactement.

</details>

<details>
<summary>Un message sur « non-HTTPS endpoints »</summary>

Le proxy doit envoyer `X-Forwarded-Proto: https`. Voir [Reverse proxy](reverse-proxy.md).

</details>

<details>
<summary>Une nouvelle personne est refusée</summary>

La création automatique de compte est coupée.

</details>

<details>
<summary>Tout le monde est refusé</summary>

Le secret du client, ou l'heure du serveur.

</details>
