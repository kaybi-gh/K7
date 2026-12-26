# Discover and wishes

Discover lists movies, series and music missing from the server. A title can be kept as a wish or requested. The page is off until the administrator turns it on.

![The Discover page](../../../site/src/captures/discover-{lang}.jpg)

## Rows

The page has one tab for each kind of media. Titles already on the server are left out.

| Tab | Rows |
|---|---|
| Movies, series | **Trending, not on the server**, **Coming soon**, titles close to a watched title, titles of a followed person, of a liked genre, **Recommended by Trakt** |
| Music | **New from your artists**, artists close to those played, **Discographies to complete**, trending albums and artists |

**Browse by genre** starts with the genres played most on the server. **Recommended by Trakt** requires a linked Trakt account.

## Search

The search covers every kind of media. **Browse** opens a grid with filters by genre, year and release. The search also accepts the address of a page at TMDB, IMDb or MusicBrainz, or an identifier: `tmdb:603`, `imdb:tt0133093`.

## Wish or request

| | Wish | Request |
|---|---|---|
| Purpose | Keep a title | Have it added to the server |
| Sent to | Nobody | An administrator, or the download service |
| Quota | No | Yes |
| When the title arrives | Stays in the collection and becomes playable | Becomes **Available** |

Wishes are kept in the collection **My wishes**. Other wish collections can be created, and one of them is chosen for the quick button. Administrators see the wishes of every account. See [Requests and follows](requests.md).

## Settings of the account

- Rows and their order, for each tab.
- **Original languages**: limits the suggestions, not the search.
- **Release country**: used to decide if a movie is out.
- Available or requested titles: shown or hidden.
- Suggested kinds of media.

## Limits

- The administrator can leave out a kind of media.
- An age limit hides the titles above that age. An account under a restriction profile has no access to Discover.
- The rows are updated about twice a day.
- Audio previews last 30 seconds, come from Deezer and do not exist for every album.
- Music comes from MusicBrainz, limited to 500 albums per list.
