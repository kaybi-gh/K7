# Put K7 on the internet

Give the server an address with HTTPS, through a reverse proxy.

::: need
**You need**

- A domain name that points to your server
- A proxy: Caddy, Traefik, nginx, Nginx Proxy Manager, HAProxy, Apache or SWAG
:::

::::: steps

### Tell K7 its address

In `docker-compose.yaml`, uncomment `BaseUrl` and write your address:

```yaml
BaseUrl: https://k7.example.com
```

In `.env`, turn secure connections on:

```ini
SECURITY__FORCEHTTPS=true
```

### Send the traffic to K7

K7 listens on port `7080`.

:::: tabs

::: tab Caddy

```text
k7.example.com {
    reverse_proxy k7-server:7080
}
```

Nothing else: Caddy gets the certificate and sends the right headers.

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

Put these lines on `k7-server`, with the names of your own entry point and certificate resolver. Traefik and K7 must share a Docker network.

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

The `Upgrade` lines are needed for remote control and synced playback. Before nginx 1.25.1, write `listen 443 ssl http2;` and remove `http2 on;`.

:::

::: tab Nginx Proxy Manager

In **Hosts > Proxy Hosts**, choose **Add Proxy Host**:

- **Domain Names**: `k7.example.com`.
- **Scheme**: `http`, even if your address uses HTTPS.
- **Forward Hostname / IP**: `k7-server` when both are in the same Docker network, otherwise the address of the machine.
- **Forward Port**: `7080`.
- **Websockets Support**: on. Without it, remote control and synced playback do not work.
- **SSL** tab: a certificate, then **Force SSL**.

**Block Common Exploits** can stay on.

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

`k7.pem` holds the certificate, then its key. `timeout tunnel` keeps the remote control connections open.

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

Apache 2.4.47 or later is needed, for `upgrade=websocket`.

:::

::: tab SWAG

Create `/config/nginx/proxy-confs/k7.subdomain.conf`, then restart SWAG:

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

SWAG and K7 must share a Docker network.

:::

::::

<details>
<summary>With another proxy</summary>

It has to do four things:

- send the traffic over `http` to port `7080`;
- keep the requested name, in the `Host` header;
- add `X-Forwarded-Proto: https`;
- let WebSocket connections through.

</details>

<details>
<summary>Without opening a port: Tailscale</summary>

On the machine of K7, this command gives an HTTPS address that only your Tailscale devices can open:

```bash
tailscale serve --bg 7080
```

Put the address it shows in `BaseUrl`.

</details>

<details>
<summary>Without opening a port: Cloudflare Tunnel</summary>

The tunnel works, with `http://k7-server:7080` as the service. But the [terms of Cloudflare](https://developers.cloudflare.com/fundamentals/reference/policies-compliances/delivering-videos-with-cloudflare/) limit the video that goes through its network without a dedicated plan. Prefer Tailscale or your own proxy.

</details>

### Close the direct door

Only the proxy should reach K7. When it runs in the same Docker network, remove the `ports` of `k7-server`. When it runs on the machine itself, write `127.0.0.1:7080:7080` instead.

:::::

## Before you share the address

- Keep registration off unless anyone may sign up.
- Turn on two-factor authentication for the administrators.
- Mount your media read only, with `:ro`.
- For a few friends, a private network such as Tailscale or WireGuard is safer than a public address.

## If it does not work

<details>
<summary>Remote control or synced playback does not work</summary>

The proxy blocks WebSocket connections. Turn them on.

</details>

<details>
<summary>Sending a picture or a report fails with a 413 error</summary>

The proxy refuses large uploads. With nginx, raise `client_max_body_size`.

</details>

<details>
<summary>The page reloads forever</summary>

The proxy must send `X-Forwarded-Proto: https`.

</details>

<details>
<summary>Sign-in fails with an antiforgery message in the logs</summary>

Same cause, or `Security__ForceHttps` is on without HTTPS.

</details>

<details>
<summary>A request is refused without a reason</summary>

The proxy replaces the error pages. Leave `/api/` out of that rule.

</details>

<details>
<summary>The proxy is not on a private network</summary>

Add its address to `Security__KnownProxies`.

</details>
