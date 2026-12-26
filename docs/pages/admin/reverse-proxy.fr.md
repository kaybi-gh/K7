<!-- english: 8db50a09 -->

# Ouvrir K7 sur internet

Donnez au serveur une adresse en HTTPS, grâce à un reverse proxy.

::: need
**Il vous faut**

- Un nom de domaine qui pointe vers votre serveur
- Un proxy : Caddy, Traefik, nginx, Nginx Proxy Manager, HAProxy, Apache ou SWAG
:::

::::: steps

### Dire à K7 son adresse

Dans `docker-compose.yaml`, décommentez `BaseUrl` et écrivez votre adresse :

```yaml
BaseUrl: https://k7.example.com
```

Dans `.env`, activez les connexions sécurisées :

```ini
SECURITY__FORCEHTTPS=true
```

### Envoyer le trafic vers K7

K7 écoute sur le port `7080`.

:::: tabs

::: tab Caddy

```text
k7.example.com {
    reverse_proxy k7-server:7080
}
```

Rien d'autre : Caddy obtient le certificat et envoie les bons en-têtes.

:::

::: tab Traefik

```yaml
labels:
  - traefik.enable=true
  - traefik.http.routers.k7.rule=Host(`k7.example.com`)
  - traefik.http.routers.k7.entrypoints=websecure
  - traefik.http.routers.k7.tls.certresolver=letsencrypt
  - traefik.http.services.k7.loadbalancer.server.port=7080
```

Mettez ces lignes sur `k7-server`, avec les noms de votre point d'entrée et de votre résolveur. Traefik et K7 doivent partager un réseau Docker.

:::

::: tab nginx

```nginx
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 443 ssl;
    http2 on;
    server_name k7.example.com;

    ssl_certificate     /etc/ssl/k7/fullchain.pem;
    ssl_certificate_key /etc/ssl/k7/privkey.pem;

    client_max_body_size 20m;

    location / {
        proxy_pass http://127.0.0.1:7080;
        proxy_http_version 1.1;
        proxy_set_header Host              $host;
        proxy_set_header X-Forwarded-For   $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade           $http_upgrade;
        proxy_set_header Connection        $connection_upgrade;
        proxy_read_timeout 1h;
        proxy_buffering off;
    }
}
```

Les lignes `Upgrade` servent à la télécommande et à la lecture synchronisée. Avant nginx 1.25.1, écrivez `listen 443 ssl http2;` et retirez `http2 on;`.

:::

::: tab Nginx Proxy Manager

Dans **Hosts > Proxy Hosts**, choisissez **Add Proxy Host** :

- **Domain Names** : `k7.example.com`.
- **Scheme** : `http`, même si votre adresse est en HTTPS.
- **Forward Hostname / IP** : `k7-server` si les deux sont dans le même réseau Docker, sinon l'adresse de la machine.
- **Forward Port** : `7080`.
- **Websockets Support** : activé. Sans lui, la télécommande et la lecture synchronisée ne marchent pas.
- Onglet **SSL** : un certificat, puis **Force SSL**.

**Block Common Exploits** peut rester activé.

:::

::: tab HAProxy

```haproxy
defaults
    mode http
    timeout connect 5s
    timeout client  5m
    timeout server  5m

frontend https
    bind :443 ssl crt /etc/ssl/k7/k7.pem
    http-request set-header X-Forwarded-Proto https
    option forwardfor
    use_backend k7 if { hdr(host) -i k7.example.com }

backend k7
    timeout tunnel 1h
    server k7 127.0.0.1:7080
```

`k7.pem` contient le certificat puis sa clé. `timeout tunnel` garde ouvertes les connexions de la télécommande.

:::

::: tab Apache

```bash
a2enmod ssl proxy proxy_http proxy_wstunnel headers
```

```apache
<VirtualHost *:443>
    ServerName k7.example.com

    SSLEngine on
    SSLCertificateFile    /etc/ssl/k7/fullchain.pem
    SSLCertificateKeyFile /etc/ssl/k7/privkey.pem

    ProxyPreserveHost On
    ProxyTimeout 3600
    RequestHeader set X-Forwarded-Proto "https"

    ProxyPass        / http://127.0.0.1:7080/ upgrade=websocket
    ProxyPassReverse / http://127.0.0.1:7080/
</VirtualHost>
```

Il faut Apache 2.4.47 ou plus récent, pour `upgrade=websocket`.

:::

::: tab SWAG

Créez `/config/nginx/proxy-confs/k7.subdomain.conf`, puis redémarrez SWAG :

```nginx
server {
    listen 443 ssl;
    server_name k7.*;

    include /config/nginx/ssl.conf;
    client_max_body_size 20m;

    location / {
        include /config/nginx/proxy.conf;
        include /config/nginx/resolver.conf;
        set $upstream_app k7-server;
        set $upstream_port 7080;
        set $upstream_proto http;
        proxy_pass $upstream_proto://$upstream_app:$upstream_port;
    }
}
```

SWAG et K7 doivent partager un réseau Docker.

:::

::::

<details>
<summary>Avec un autre proxy</summary>

Il doit faire quatre choses :

- envoyer le trafic en `http` vers le port `7080` ;
- garder le nom demandé, dans l'en-tête `Host` ;
- ajouter `X-Forwarded-Proto: https` ;
- laisser passer les connexions WebSocket.

</details>

<details>
<summary>Sans ouvrir de port : Tailscale</summary>

Sur la machine de K7, cette commande donne une adresse HTTPS que seuls vos appareils Tailscale peuvent ouvrir :

```bash
tailscale serve --bg 7080
```

Mettez l'adresse qu'elle affiche dans `BaseUrl`.

</details>

<details>
<summary>Sans ouvrir de port : Cloudflare Tunnel</summary>

Le tunnel marche, avec `http://k7-server:7080` comme service. Mais les [conditions de Cloudflare](https://developers.cloudflare.com/fundamentals/reference/policies-compliances/delivering-videos-with-cloudflare/) limitent la vidéo qui passe par son réseau sans offre dédiée. Préférez Tailscale ou votre propre proxy.

</details>

### Fermer l'accès direct

Seul le proxy doit joindre K7. Quand il tourne dans le même réseau Docker, retirez les `ports` de `k7-server`. Quand il tourne sur la machine elle-même, écrivez plutôt `127.0.0.1:7080:7080`.

:::::

## Avant de donner l'adresse

- Laissez l'inscription coupée, sauf si tout le monde peut s'inscrire.
- Activez l'authentification à deux facteurs pour les administrateurs.
- Montez vos médias en lecture seule, avec `:ro`.
- Pour quelques amis, un réseau privé comme Tailscale ou WireGuard est plus sûr qu'une adresse publique.

## Si cela ne marche pas

<details>
<summary>La télécommande ou la lecture synchronisée ne marche pas</summary>

Le proxy bloque les connexions WebSocket. Activez-les.

</details>

<details>
<summary>L'envoi d'une image ou d'un rapport échoue avec une erreur 413</summary>

Le proxy refuse les gros envois. Avec nginx, augmentez `client_max_body_size`.

</details>

<details>
<summary>La page se recharge sans fin</summary>

Le proxy doit envoyer `X-Forwarded-Proto: https`.

</details>

<details>
<summary>La connexion échoue avec un message antiforgery dans les journaux</summary>

Même cause, ou `Security__ForceHttps` est activé sans HTTPS.

</details>

<details>
<summary>Une demande est refusée sans motif</summary>

Le proxy remplace les pages d'erreur. Laissez `/api/` en dehors de cette règle.

</details>

<details>
<summary>Le proxy n'est pas sur un réseau privé</summary>

Ajoutez son adresse à `Security__KnownProxies`.

</details>
