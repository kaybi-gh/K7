# Create accounts

Add the people who will use the server, and choose what each of them may do.

::: where
Administration > Members > Users
:::

![The list of users, with the page of an account](../../../site/src/captures/users-{lang}.jpg)

## Ways to get an account

- You create it: **Create user**. A name and a password are enough.
- People sign up themselves: `Authentication__Local__RegistrationEnabled=true`. Off by default.
- They use an account of another service: [sign-in with another service](oidc.md).
- They visit without an account: turn on the **Guest** account. Off by default.

## Roles

| | Guest | User | Administrator |
|---|---|---|---|
| Watch and listen | Yes | Yes | Yes |
| Progress, lists, ratings | No | Yes | Yes |
| Share a title by link | No | If you allow it | Yes |
| Delete or move their history | No | If you allow it | Yes |
| Manage the server | No | No | Yes |

**Account capabilities**, in the sheet of an account, changes these rights one by one.

<details>
<summary>The 19 rights of an account</summary>

A changed right shows a button to go back to the value of the role.

- **Playback**: resume playback, report playback progress, transcode media, scrobble playback.
- **Content**: rate media, create playlists, share through public links, see Discover, make requests, report a problem.
- **History and statistics**: view history, view statistics, delete history, reassign history.
- **Account and devices**: manage devices, modify settings.
- **Administration**: access admin, manage libraries, manage users.

Without the right to transcode, a person watches videos in original quality only. If their device cannot read the picture, K7 says so instead of starting the video. The sound is still converted when needed.

</details>

## Everyday tasks

- Unlock an account after five wrong passwords: **Unlock** in its sheet.
- Disconnect someone everywhere: **Sign out every session**.
- See their devices, or an app that is too old: **Administration > Members > Devices**.
- Join two accounts of one person: [**Merge with another account**](#merge-two-accounts).
- Give a new password: **Reset password**.
- Close a library to someone: **Library access**.
- Hide a single title from someone: **More > Hide**, in the menu of its card, then tick the accounts.
- Pause an account: turn off **Active** in its sheet. The website and the apps then refuse the sign-in, and open sessions close within about a minute. App passwords and API keys stop working too. Everything is kept, and you can turn it back on.
- Remove someone: **Delete the account**. Their progress and lists go with it, for good.
- Know what they changed in their settings: **Customized settings**.

Password rules are in **Administration > Members > Authentication**. By default: 10 characters, with an uppercase letter, a lowercase letter and a digit.

## Merge two accounts

A merge gives everything one account holds to another, then deletes the first. You decide what happens when both know the same title:

- **Play count**: add them up, keep the highest or ignore.
- **Ratings**: keep the one of the target account, or overwrite it.
- **Progress**: keep the most recent, or always overwrite.
- **Playlists**: reassign or delete them.

> [!WARNING]
> A merge cannot be undone. [Back up the database](backup.md) first.

For a child, see [Protect a child](children.md).
