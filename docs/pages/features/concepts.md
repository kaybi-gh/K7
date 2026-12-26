# Concepts

The principles that guide the design of K7. Each one has consequences on several features, and some exceptions.

## Local first

What K7 knows about the accounts stays on the server.

- Accounts, history, ratings and lists are stored in the database of the server.
- [Suggestions](recommendations.md), statistics and the retrospective are computed on the server.
- K7 sends no usage statistics to its developer. The technical reports of the devices stay on the server.
- The [downloaded titles](downloads.md) play without the server, and without the internet.

| What leaves the server | Purpose |
|---|---|
| Titles and identifiers of the media | Posters, texts, lyrics and trends from the [online databases](metadata.md) |
| Searches in Discover | Results of the online databases |
| Playbacks | [Scrobbling](scrobble.md), for the accounts that link a service |
| Events | [Notifications](alerts.md), if the administrator creates rules |

In the browser, K7 also loads the Cast script from Google, needed for Chromecast.

## Opt-in for what opens or shares

A function that opens the server, shows the activity of an account or gives work to the administrator is off at first.

| Off at first | Decided by |
|---|---|
| Discover, requests, problem reports | Administrator |
| Public links, linked servers, guest account | Administrator |
| Retrospectives and their public links | Administrator |
| Sharing of reviews, lists, history and tastes | Each account |

On from the start:

- the processing that stays on the server, such as thumbnails, openings and theme songs, set for each library;
- the search for lyrics on the internet, set for each library;
- the preview of the K7 links pasted in a messaging app, which shows the title and the picture of the media;
- scrobbling, without effect until an account links a service.

## Default values that each account can replace

The administrator chooses [default values](server-defaults.md) for the interface and playback. Each account can replace them, for all its devices or for one kind of device.

What protects the server or the accounts cannot be replaced: rights, access to the libraries, [parental controls](restrictions.md), limits of transcoding and storage.

## Media first

The interface leaves the space to the posters, the backgrounds and the covers. The controls stay discreet, and an element that does not help find or play a title is left out.

- Media pages use the picture of the title as a background, and can play its theme song.
- The style of the pages, the cards and the players [can be changed](customization.md), to a more compact display for example.

## Files never modified

K7 reads the media without renaming, moving or modifying them. Corrections are saved in its database. Deleting a library from K7 leaves its files in place.

## Automatic, then correctable

K7 identifies, sorts and [links the titles](linked-movies.md) by itself. When the information is not certain, it does not guess: it asks the administrator to check. A manual decision takes precedence over the next automatic updates.

## Original quality first

A file is sent as it is whenever the device can read it, for two reasons:

- **Quality**: the picture and the sound are those of the file, without the loss of a conversion.
- **Load of the server**: sending a file takes few resources. Converting a video uses the processor or the graphics card during playback, and limits the number of people who can watch at the same time.

[Transcoding](conversion.md) is the last resort. It is used when the device cannot read the picture, or when a lower quality is requested, for a slow connection for example. When only the sound or the container is a problem, the picture is not converted.
