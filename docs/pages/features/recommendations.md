# Tastes and suggestions

K7 computes a taste profile for each account from its plays and ratings, and uses it to suggest unwatched titles of the library. The computation is done on the server.

## Taste profile

| Signal | Effect on the genres, studios, actors and artists of the title |
|---|---|
| Title finished | Increases their weight |
| Rating of 8 out of 10 or more | Increases it further |
| Rating below 4 out of 10 | Decreases it |
| Album whose tracks are skipped | Decreases it |
| Video opened then left quickly | None |

**My profile** sums it up on two cards, video and music: the favorite genres, then a few directors, actors, artists and studios, and the favorite decades. It is private by default and can be [shared](social.md).

## Suggestion rows

| Row | Content |
|---|---|
| **Movies and series for you**, **Music for you** | Titles never played, close to the profile |
| **Because you watched** | Titles close to the last movie or series finished |
| **Because you like** | Titles of the most distinctive genre of the profile, with at least three titles behind it |
| **You might also like** | Similar titles, at the bottom of a page |
| **Popular on this server** | Titles finished by most people in the last 30 days |
| **Trending this week** | Titles of the library most watched in the world |

## Plays of the other accounts

The titles other people finished after the same title are taken into account, from two people on. Their identity is not shown.

## Trakt

With a linked Trakt account, its recommendations are added to those of K7. Without a linked account, K7 does not contact Trakt.

## Limits

- With few plays, the rows are short or absent.
- When **Count what I play in the server activity** is off, the plays of the account do not feed the common rows.
- Hidden titles and titles the account may not see are never suggested.
