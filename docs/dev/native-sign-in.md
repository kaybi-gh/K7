# Sign-in of the native apps

How the installed apps sign in through a browser, and the failures seen so far.

## Native Windows login hangs

After a login attempt, grep server logs for `Auth ` and `Native auth`.

Typical sequence for a healthy native login:

1. `GET /connect/authorize` -> `location welcome` or `sign-in` (cookie missing)
2. `POST /sign-in` -> `returnUrl local-authorize` and `location local-authorize`
3. `GET /connect/authorize` -> `location loopback` (`locationHost localhost:port`), `auth-complete` (Windows / Android / iOS after native login), or `custom-scheme` only on older builds
4. `POST /connect/token` -> 200, `grant authorization_code`, `client k7-native`
5. `GET /auth/complete` -> 200 (Windows and older loopback clients). The page says the tab can be closed and opens `k7://callback/login`
6. Client breadcrumbs: `login-start` -> `challenge-ready` -> `loopback` -> `authenticate-ready` -> `persist-ok` -> `login-complete`

How to read a stuck attempt:

- `POST /sign-in` with `returnUrl empty` or `location home`: the authorize ReturnUrl was lost (web home, not native callback)
- Authorize 302 to `welcome`/`sign-in` after password: the session cookie did not stick
- Token 200 but no `loopback` / no `/auth/complete`: the system browser never hit `http://localhost:port/`
- `login-timeout` in client breadcrumbs: the app waited 3 minutes for the loopback callback
- `login-complete authenticated` while the Welcome spinner stays: hang is in the MAUI WebView after tokens

On the Windows PC, the client also writes `%TEMP%\k7-auth.log` (and a copy under the app data directory). That file is the source of `Native auth` lines if the POST to `/api/diagnostics/auth-trace` was blocked.

## Android native login 500 with MFA: invalid anti-forgery token

Symptom in logs on `POST /sign-in` (or `/sign-in/two-factor`):

`This form is being accessed with an invalid anti-forgery token` then often
`ExceptionHandlerOptions produced a 404 status response` and HTTP 500.

Browser and Windows app work. Android Custom Tabs fail. Deleting the device or reinstalling the app does not help (failure is during the browser sign-in before tokens exist).

- Server should not turn that into 500 (auth-flow logging must not read an invalid form, and the exception handler recovers with a sign-in reload)
- Empty antiforgery **400** on auth POSTs is converted to a GET reload (`AuthFormBadRequestRecovery`)
- Antiforgery + Identity / 2FA cookies use `SameSite=Lax` so Custom Tabs keep them across authorize to sign-in
- Auth SSR pages omit `blazor.web.js` (plain HTML forms only)
- After MFA, authorize should land on `/auth/complete` then open `k7://` (not stay on the web home). Look for `location auth-complete` in Auth logs
- Confirm Android app Base URL is the same `https://` host as the working browser login
- Confirm reverse proxy sends `X-Forwarded-Proto: https` when `Security__ForceHttps=true`
- Auth logs include `antiforgery ok|invalid` and `https True|False` on the failing POST
- Confirm `Paths:Config` / `dataprotection-keys` is on a persistent volume if cookies also fail after container recreate

## Native Windows login stays on /sign-in

The Windows app opens the system browser. After a successful password sign-in the server must redirect back to `/connect/authorize?...` (that URL is in `ReturnUrl`). Current builds then send the tab to `/auth/complete` (same close message as TV device login) and that page opens `k7://callback/login`. If the browser never leaves `/sign-in?ReturnUrl=/connect/authorize...`, the app keeps spinning.

A successful handoff writes `protocol-file` or `activated` then `protocol` then `authenticate-ready` then `login-complete` in `%LOCALAPPDATA%\K7\com.k7.maui\Data\k7-auth.log`. `login-start` then `challenge-ready` then a new `appdata=` line and nothing else means a second process started and never gave the code back to the waiting Sign in window.

- Current Windows builds register `k7://` under the current user (`HKCU\SOFTWARE\Classes\k7`) at startup. Older builds waited on `http://localhost:{port}/` instead. The server still accepts both.
- Use the same URL scheme the browser can store cookies on. `Security__ForceHttps=true` (default) issues Secure / `__Host-` cookies: they work on `https://` and on `http://localhost`, but **not** on `http://192.168.x.x` or other LAN hosts. Sample Compose sets `Security__ForceHttps=false` for plain HTTP on :7080.
- Behind a TLS proxy, keep `ForceHttps=true` and send `X-Forwarded-Proto: https`. Nginx Proxy Manager does this by default when Force SSL is on and the proxy host is on a private IP (`TrustPrivateProxies`).
- **Nginx Proxy Manager "Block Common Exploits":** can stay on. That rule 403s a raw `param=http://` (including `redirect_uri=http://localhost:{port}/` on older Windows clients). Current K7 re-encodes those authorize redirects. The `k7://` callback avoids that hop.
