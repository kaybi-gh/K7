# Accounts and sign-in

An account identifies a person on the server. It has a role, rights, one or more ways to sign in, and one session for each device.

![The list of users, with the page of an account](../../../site/src/captures/users-{lang}.jpg)

## Ways to sign in

| Way | Description |
|---|---|
| Name and password | With an authenticator app code, if two-factor authentication is on |
| OpenID Connect | Through an external service, such as Authentik or Pocket ID |
| QR code | A device shows a code, a phone already signed in approves it |
| Guest | Without an account, if the server allows it |

## Roles and rights

There are three roles: **Guest**, **User** and **Administrator**. Each gives default values to nineteen rights, which the administrator can change for each account. For example: delete their history, make requests, share by link, transcode, manage libraries.

All guests share the same account. A guest can play titles, but has no progress, lists, ratings or requests.

## Profiles of a device

The profile screen lists the accounts signed in on the device. A PIN can protect a profile. **I am the only user on this device** skips this screen.

## Security

- After five wrong passwords, sign-in is locked for 15 minutes. An administrator can unlock it.
- The password policy is set by the administrator. By default: 10 characters, with an uppercase letter, a lowercase letter and a digit.
- Recovery codes replace the authenticator app. Each works once.
- Each session can be closed from another device.

## States of an account

| State | Sign-in | Data |
|---|---|---|
| **Active** | Allowed | Kept |
| **Disabled** | Refused | Kept |
| **Deleted** | Impossible | Deleted for good |

A person can close their own account, which disables it. An administrator can open it again.

## Merging accounts

Two accounts can be merged. Plays, ratings, progress and playlists are combined. The merge cannot be undone.

## Accounts from an external service

The account is created at the first sign-in, unless the administrator turned this off. K7 never links two accounts because of a common email address: the link is made from the settings of the account.

## Limits

- Two-factor authentication only concerns accounts with a K7 password.
- Disabling an account closes its open sessions within about a minute.
- Volume, video options, downloads and filters belong to the device, not to the account.
