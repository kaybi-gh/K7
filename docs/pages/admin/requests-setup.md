# Turn on requests

Let the people on your server ask for titles, and decide where the titles go.

Requests are off on a new server. Three settings open them.

::::: steps

### Turn on Discover

::: where
Administration > Default experience > Display > Discover
:::

People ask for a title from its page, and those pages belong to Discover. Without it, nobody can send a new request.

### Turn on Requests

::: where
Administration > Media requests > Settings
:::

Under **General**, turn on **Requests** and choose the kinds of media people may ask for.

### Link a service (optional)

::: where
Administration > Integrations > Media services
:::

Add Radarr for movies, Sonarr for series or Lidarr for music: its address, its API key, then **Test connection**. Back in the request settings, link each library to a service, a folder and a quality profile.

Without a service, an approved request waits until the title appears in a library. You add the file yourself.

:::::

> [!IMPORTANT]
> K7 and the service must see the files under the same path. If the service writes in `/media/movies`, K7 must also find them in `/media/movies`.

## Know at once when a title arrives (optional)

By default, K7 sees the file at its next look at the folder. The service can tell it directly: open the service in **Media services** and follow **Import notification**. It gives the address and the header to copy into a Webhook connection of Radarr, Sonarr or Lidarr.

## Decide who may ask, and how much

In the request settings:

- **Quotas** limits the number of requests over a period, for each kind of media. `0` means no limit.
- **Default rights** says what an account may ask for, and whether its requests are accepted at once.

To make an exception for one person, open **Administration > Members > Users**, then their account.

## Answer the requests

::: where
Administration > Media requests
:::

A number on your avatar tells you when something waits for you. Open a request to approve it, or decline it with a reason. A declined request can still be approved later.

The same page shows the follows of series. A follow can wait for your approval, like a request. **Stop the follow** ends it, without removing what already arrived.

<details>
<summary>Wishes only</summary>

A title people keep in their wishes, without having requested it, shows too, with the number of accounts. You can get ahead of them.

</details>

## Receive problem reports

Members can tell you that a title has the wrong sound, bad subtitles or the wrong poster.

::: where
Administration > Media requests > Settings > General > Problem reports
:::

Once it is on, **Report a problem** appears in the menu of titles. The reports arrive with the requests. For each one:

- **Mark as resolved**: you fixed the problem.
- **Dismiss**: there is nothing to do.
- **Reopen**: the problem came back.

You can add a note, which the person reads in **My requests**. To take this right away from someone, open **Account capabilities** in their sheet.

## Set up Discover

::: where
Administration > Default experience > Display > Discover
:::

- **Suggested kinds of media**: each kind is a tab of the page.
- **Audio previews**: 30 seconds of each track, asked from Deezer with the names of the artist and the album. Turn them off if you want to send nothing to Deezer.
- **Cache duration**: shorter, the lists are fresher, but K7 asks the providers more often.

All the rules are in [Requests and follows](../features/requests.md).
