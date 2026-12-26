# Send notifications

Get a message on Discord, Telegram or your phone when something happens on the server.

::: where
Administration > Integrations > Notifications
:::

::::: steps

### Create a rule

Choose **Create rule**, then the events that interest you.

![Choosing what a rule watches](../../../site/src/captures/rule-{lang}.jpg)

### Pick a service

Discord, Telegram, Slack, ntfy, Gotify and Signal are ready: K7 fills in the message. Replace the parts marked in the address, such as `<token>`. Any other service that accepts a webhook works too.

### Test it

The test sends an example with made-up values.

:::::

## Useful events

| You want to know when | Event |
|---|---|
| Someone asks for a title | A request waits for approval, in **Requests and wishes** |
| A requested title has arrived | The requested title is available |
| New media is ready, with its poster | **Media ready** |
| Someone reports a problem | **Problem reported** |
| A linked server stops answering | The state of a linked server changed |
| A video fails to convert | A transcode failed |

<details>
<summary>Every event</summary>

- **Media and libraries**: media ready, media created, media visibility changed, library created or deleted, index started, scan completed, file indexed or removed.
- **Requests, wishes and problems**: request waiting for approval, approved, declined or failed, requested title available, wished title available, problem reported or handled.
- **Playback**: playback state changed, playback completed.
- **Lists and reviews**: playlist, dynamic playlist or collection created or deleted, playlist updated, item added to or removed from a playlist, media rated, review updated or removed.
- **Accounts and devices**: user created or deleted, device created, updated or deleted.
- **Security**: API key created or revoked, app password created or revoked.
- **Health of the server**: transcode failed, client error, AudioMuse unavailable, connection of a linked server changed, download ready.

</details>

## Keep only what matters

The **Conditions** step filters the events. For example: only the movie library, only ratings above 8, or only the playbacks of one account. Conditions combine with **all** or **any**. Without a condition, the rule sends everything.

## Avoid too many messages

- **Media batching** waits until the additions stop, then sends one message for a whole season or album.
- **Cooldown** sets a minimum time between two messages of a rule.
- Time windows keep a rule quiet at night. They follow the clock of the server.

## Write your own message

`{{Name}}` inserts a value of the event. The list is next to the editor. A value can be translated:

```text
{{IsOnline|true=online|false=offline|*=unknown}}
```

<details>
<summary>The format of the message</summary>

For a ready service, K7 writes the JSON it expects, and you can adjust it. For another service, choose **Title + Body**, or **Raw JSON** if you want to decide on every field. The preview shows the result with made-up values.

</details>
