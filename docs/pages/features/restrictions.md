# Parental controls

Parental controls limit the titles an account can see. The limits are applied by the server, on every device.

![A phone asking for whom the TV should be signed in](../../../site/src/captures/link-child-{lang}.jpg)

## Kinds of limits

| | Age limit | Restriction profile |
|---|---|---|
| Based on | Date of birth and age rating of the title | Rules set by the administrator |
| Changes over time | On every birthday | No |
| Applies to | Movies, series | Movies, series, music |
| Discover and requests | Titles above the age are hidden | Not available |

Both can apply to the same account.

## Effect on a title

A forbidden title is absent from the home page, the search and the suggestions. It is not shown as locked.

## Age ratings

The ratings of the different countries are converted to an age. A title without a rating, or with an unknown rating, is hidden. An option shows the titles without a rating.

A rating can also be an age, from 0 to 21, such as `10` or `10+`. An administrator can enter one in place of the official rating, in **Edit metadata**. K7 does not retrieve the ages advised by other sites.

## Rules of a restriction profile

A rule concerns one field: content rating, genre, studio, network, original language, actor or artist. The profile hides a title that matches one rule, or all of them. A rule about ratings does not apply to music, which has none.

## Guardian

A guardian is an account that can sign in the devices of a child from their own phone, without the password of the child.

| Action | Guardian |
|---|---|
| Sign in a device for the child | Yes. The PIN of the child is requested, if there is one |
| Know or change the password | No |
| Change the limits | Only if they are an administrator |

The child cannot remove their guardian. Removing a guardian does not close the sessions already open.

## Limits

- Only a local account with the **User** role can have a guardian.
- A [shared profile](shared-profiles.md) follows its own limits, not those of the person who starts playback.
- On a shared device, the profiles without a PIN are accessible to the child.
