# Reshaping the documentation

Status: proposal. Nothing in `docs/` has been restructured yet.

## What is wrong today

The content is accurate and detailed. It is hard to find and hard to read.

- **Few, very long pages.** `operating.md` is 20,500 words, `discovery.md` 18,500, `guide.md` 17,900.
- **Very long blocks.** One block of `operating.md` holds 5,800 words without a blank line. `guide.md` has 30 blocks over 120 words, `discovery.md` 42.
- **Sections named after the software, not the task.** "Administration UI" alone is 12,900 words. It covers users, public links, requests, background tasks, webhooks, scrobbling and AudioMuse.
- **Readers are mixed.** User pages explain exceptions and internals. Someone who only wants to request a series reads them all.
- **A small drift.** The README quick start only mentions `POSTGRES_PASSWORD`, while the install guide also asks for `SECURITY__APIKEYS__HASHSECRET`.

## Target

One page answers one question, in 300 to 900 words. `docs/` stays the only source, and pages keep working on GitHub.

| Group | Pages |
|---|---|
| Start | What K7 is, Install in ten minutes, First library, Invite the family |
| Watch and listen | Apps and devices, Video player, Music and lyrics, Offline, Casting and remote control, Watch together, External music apps |
| Make it yours | Themes, Home and navigation, Media pages and cards, Playlists and collections |
| People and privacy | Accounts and sign-in, Shared profiles, Children and guardians, What you share, Public links, Retrospective |
| Discover | Find titles, Wishes, Request and follow, Report a problem |
| Run a server | Configuration reference, Reverse proxy, OIDC, File naming, Metadata, Subtitles and lyrics, Transcoding, Memory sizing, Backup, Upgrade |
| Connect | Federation, Radarr Sonarr and Lidarr, Webhooks, Scrobbling, AudioMuse, Import |
| Fix it | One entry per symptom |
| Develop | Current `docs/dev` pages, with `discovery.md` and `video-playback.md` split |

## Shape of a page

1. One sentence: what you can do after reading.
2. Where to find it in the app (`Settings -> ...`).
3. The steps, or one table of settings.
4. "Good to know": limits and exceptions, one bullet each.
5. Links to the next page. Internals go to `docs/dev`.

## Order of work

Each step is one commit that stands alone.

1. **Fix the drift** listed above.
2. **Split `operating.md`.** It is the largest gain. Move text first, without rewriting it.
3. **Split `guide.md`** the same way.
4. **Rewrite the ten most useful pages** in the shape above: Install, First library, File naming, Transcoding, Reverse proxy, Federation, Request and follow, What you share, Themes, Video player.
5. **Split `discovery.md` and `video-playback.md`.** Separate how it works today from the history of fixes.
6. **Add screenshots** from `tools/K7.Demo` to the user pages.

When a heading moves, update the links the build reports. Links from outside (GitHub issues, app hints) need a look too: search `src/` for `docs/` before each split.

## To decide

- **French documentation.** The app defaults to French, the docs are English only. Translating the Start group first would cover most needs; translating everything doubles the upkeep.
- **Versions.** The site shows the docs of the current branch. Per-version docs are not worth it at this size.
