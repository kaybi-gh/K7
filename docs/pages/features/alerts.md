# Notifications

A notification rule sends a message to an external service when an event occurs on the server. Rules are managed by the administrator.

![Choosing what a rule watches](../../../site/src/captures/rule-{lang}.jpg)

## Composition of a rule

| Element | Role |
|---|---|
| Events | What triggers the rule |
| Conditions | Which events are kept |
| Service | Where the message is sent |
| Message | Title and body |

## Events

| Family | Examples |
|---|---|
| Media and libraries | Title ready, scan finished, file added or removed |
| Requests, wishes and problems | To approve, approved, declined, failed, available, problem reported or handled |
| Playback | Started, stopped, finished |
| Lists and reviews | List created, title rated |
| Accounts, devices and security | User, device or key created or removed |
| Server | Conversion failed, linked server or AudioMuse unavailable |

## Services

Discord, Telegram, Slack, ntfy, Gotify, Signal, and any service that accepts a webhook.

## Conditions and grouping

- A condition can limit the rule to a library, an account or a minimum rating.
- The episodes of a season added together give a single message.
- A cooldown can separate two messages.
- Quiet hours suspend the messages.

## Message

The title and the body contain values of the event, which can be translated. The JSON can also be written by hand. A preview and a test use sample values.

## Limits

- Members do not have rules. They are informed of their own requests and reports in K7.
- Quiet hours follow the time zone of the server.
