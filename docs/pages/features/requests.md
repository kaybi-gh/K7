# Requests and follows

A request asks for a title missing from the server and tracks it until it arrives. A follow creates requests automatically. The function needs the matching right on the account.

![The page of a series that is not on the server, with the Request button](../../../site/src/captures/title-{lang}.jpg)

## What can be requested

A movie, a series or some of its seasons, an album, or an artist.

## States

::: flow
- **Pending** Waits for an administrator
- **Approved** Sent to the download service
- **Available** The title is in its library
:::

| State | Meaning |
|---|---|
| **Searching** | The service looks for the title |
| **Nothing found yet** | The service keeps watching until the title is released |
| **Downloading** | Percentage and remaining time are shown |
| **Stuck** | An administrator has to step in on the service |
| **Being added to the library** | The file is there, K7 processes it |
| **Declined** | The reason is shown, if there is one |
| **Failed** | The service refused the title, an administrator can try again |

The person is notified when the title arrives.

## Approval

A request waits for an administrator, except when:

- it comes from an administrator;
- the account has the right **Accepted at once** for this kind of media;
- an account with this right joins the request;
- the number of accounts that want the title reaches the **Approval threshold**, when it is set.

A title declined once always waits for an administrator. So does a request that follows the releases of an artist.

## Joint requests

When a title is already requested, **I want it too** adds the account to the request. Everyone is notified of the result. Only administrators see who asked. Withdrawing gives the quota back and leaves the request to the others.

## Quota

| Request | Cost |
|---|---|
| Movie | 1 movie |
| Series | 1 per season |
| Album, EP, single | 1 album |
| Artist | 1 artist, whatever the number of albums |

Joining a request costs the same. Administrators have no quota. Requests created by a follow do not count.

## Follows

| Follow | Creates a request for |
|---|---|
| **Upcoming seasons** | Each new season of a series |
| **While watching** | The next season, when two episodes or fewer are left to watch |
| **New releases** | The releases of an artist, of the chosen kinds |

K7 checks once a day. A series has at most one follow of each kind for the whole server.

## Destination

When several libraries can receive the title, the person chooses one. A series already on the server always goes to its own library.

## Rights

| Action | Member | Administrator |
|---|---|---|
| Request, join, follow | If the right is granted | Yes |
| Cancel a pending request | Their own | All |
| Approve, decline, try again | No | Yes |
| Change the library or the quality when approving | No | Yes |

Guests have no access to requests.

## Limits

- An account under a restriction profile cannot make requests. An age limit only hides the titles above that age.
- Without a linked service, K7 downloads nothing. The request stays open until the title appears in a library.
- Turning requests off keeps the existing ones.
