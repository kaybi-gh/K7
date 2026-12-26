# Link two servers

Watch what is on the server of a friend, and let them watch what is on yours, without copying files.

::: where
Administration > Integrations > Federation
:::

::: need
**You need, on both servers**

- Federation turned on. It is off by default
- An address the other server can reach, set in `BaseUrl`
:::

::::: steps

### Send the request

On your server, choose **Request access** and enter the address of the other one.

### Accept it on the other side

The other administrator sees your request. They check the address, then accept.

> K7 sends the access keys to that address. Refuse a request whose address you do not know.

### Choose the libraries

In **Peer settings**, tick the **Shared libraries**. **Automatically share new libraries** also sends the ones you add later.

:::::

The libraries you receive appear next to yours. Choose who sees them with **Access**, as for any library.

## Who converts the videos

When a device cannot play a file as it is, one of the two servers has to convert it. By default, it is the server of the person who watches. You can choose the other way in **Peer settings**, on the server that owns the files.

## Reviews and lists

Linking servers shares no personal content. An administrator opens each kind of content in the federation settings, then each person decides in [their own settings](../use/privacy.md).

## Stop

Revoke the server in the list. Its libraries leave yours, and yours leave its.

## If the other server cannot be reached

- Open its address from your server: `docker compose exec k7-server curl -I https://their-address`.
- Check that federation is on for both.
- On a home network without HTTPS, set `Security__Federation__AllowInsecurePeerHttp=true`.

The rules are in [Linked servers](../features/federation.md).
