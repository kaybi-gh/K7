# Sign-in with another service

Let people use the account they already have at Authentik, Pocket ID, Zitadel, Authelia, Keycloak or another OpenID Connect service.

::: need
**You need**

- K7 at a public address with HTTPS, set in `BaseUrl`
- The right to add an application in your service
:::

::::: steps

### Create the application in your service

Choose **OAuth2 / OpenID Connect**, with a confidential client. Enter these two addresses, with your own domain:

```text
https://k7.example.com/api/authentication/callback/login/oidc
https://k7.example.com/api/authentication/callback/logout/oidc
```

The first is for sign-in, the second for sign-out. Note the client ID, the client secret and the address of the issuer.

The details for the most common services:

:::: tabs

::: tab Authentik

1. In **Applications > Applications**, choose **New Application**. Name it `K7`, with the slug `k7`.
2. Take the type **OAuth2/OpenID Provider**, with a **Confidential** client.
3. In **Redirect URIs**, add the sign-in address in **Strict** mode. Since Authentik 2026.5, add the sign-out one too, with the type **Post Logout**.
4. Choose a signing key, create the application, then copy the client ID and the secret.

In K7:

```yaml
Authentication__Oidc__Authority: https://auth.example.com/application/o/k7/
Authentication__Oidc__DisplayName: Authentik
```

:::

::: tab Pocket ID

1. In **Administration > Clients**, choose **Add client**, with a secret, not a public client.
2. Paste the sign-in address in **Callback URLs** and the sign-out one in **Logout callback URLs**.
3. Copy the **Client ID** and the **Client secret**, which shows only once.
4. In the **Access** tab, choose the groups that may enter, or **All users**.

In K7:

```yaml
Authentication__Oidc__Authority: https://id.example.com
Authentication__Oidc__DisplayName: Pocket ID
```

:::

::: tab Zitadel

1. In your project, create an application of the type **Web**.
2. As the authentication method, choose **POST**: this is how K7 sends its secret.
3. Paste the sign-in address in **Redirect URIs** and the sign-out one in **Post Logout URIs**.
4. Copy the **Client ID** and the **Client Secret** shown at the end.

In K7:

```yaml
Authentication__Oidc__Authority: https://zitadel.example.com
Authentication__Oidc__DisplayName: Zitadel
```

:::

::: tab Authelia

Create a secret. The command shows the password, for K7, and its digest, for Authelia:

```bash
docker run --rm authelia/authelia authelia crypto hash generate pbkdf2 --variant sha512 --random --random.length 72 --random.charset rfc3986
```

Add K7 to the configuration of Authelia:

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

The last line is needed: without it, Authelia refuses the secret of K7.

In K7:

```yaml
Authentication__Oidc__Authority: https://auth.example.com
Authentication__Oidc__DisplayName: Authelia
```

:::

::: tab Keycloak

1. In your realm, open **Clients**, then **Create client**. Keep the type **OpenID Connect** and give the ID `k7`.
2. Turn on **Client authentication** and keep **Standard flow**.
3. Paste the sign-in address in **Valid redirect URIs** and the sign-out one in **Valid post logout redirect URIs**.
4. Copy the secret from the **Credentials** tab.

In K7:

```yaml
Authentication__Oidc__Authority: https://keycloak.example.com/realms/home
Authentication__Oidc__DisplayName: Keycloak
```

:::

::::

### Give them to K7

Add to the `environment` of `k7-server`:

```yaml
BaseUrl: https://k7.example.com
Authentication__Oidc__Enabled: "true"
Authentication__Oidc__Authority: https://auth.example.com/application/o/k7/
Authentication__Oidc__ClientId: k7
Authentication__Oidc__ClientSecret: the-secret
Authentication__Oidc__DisplayName: Authentik
```

`Authority` is the address of the issuer, copied exactly, with its final slash if it has one. `DisplayName` is the text of the button.

### Restart

```bash
docker compose up -d
```

The sign-in page shows the new button.

:::::

## Create the administrator with this service

On a new server, the setup page shows **Create admin account with** followed by the name of your service. It asks for no setup token.

> [!WARNING]
> The first person to sign in this way becomes the administrator. Until it is done, let only yourself use the K7 application in your service.

## Choose who can enter

- **A new account at the first sign-in**: nothing, this is the default.
- **Only the accounts you already created**: `Authentication__Oidc__AutomaticAccountCreation: "false"`.
- **No more K7 passwords**: `Authentication__Local__SignInEnabled: "false"`.

> [!WARNING]
> Check that the new sign-in works with an administrator before turning K7 passwords off. If both are off, nobody can enter.

## Accounts that already exist

K7 never links two accounts because they share an email address. Each person links theirs from the web version, in **Settings > Account**.

## If it does not work

<details>
<summary>The service accepts the sign-in, then K7 shows an error</summary>

The service expects the secret in another way. K7 sends it with POST, `client_secret_post`, when the service allows it.

</details>

<details>
<summary>The service refuses the address</summary>

The two addresses above, and `BaseUrl`, must match exactly.

</details>

<details>
<summary>A message about non-HTTPS endpoints</summary>

The proxy must send `X-Forwarded-Proto: https`. See [Reverse proxy](reverse-proxy.md).

</details>

<details>
<summary>A new person is refused</summary>

Automatic account creation is off.

</details>

<details>
<summary>Everybody is refused</summary>

The client secret, or the clock of the server.

</details>
