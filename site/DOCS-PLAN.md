# The documentation

How the pages are written, and what is left to do. Where the files are: [README.md](README.md).

## Shape of a page

One page answers one question. It is made to be read on the site, not on GitHub.

Pages of Use and Administer:

1. One sentence: what you can do after reading.
2. Where to find it in the app (`::: where`).
3. The steps, or one table of settings.
4. What to do when it does not work.
5. Links to the next page. Internals go to `docs/dev`.

Pages of Features: one sentence, a picture, links to the pages that say how, what it changes for the reader, then the rules and the limits folded under "Go further". A table only when two things are really compared.

Use the names shown in the app, in each language. Pictures only show invented media.

## Left to do

- **Links from outside.** The app, the README and the compose file still point to GitHub. They change once the site is online. `docs/user` and `docs/admin` can go later, when the installed versions no longer use them.
- **Developer pages.** They were split by subject but not rewritten. Several still mix how it works today with the history of fixes.
- **Versions.** The site shows the docs of the current branch. Per-version docs are not worth it at this size.
