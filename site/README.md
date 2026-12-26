# K7 website

Landing page (French and English) and documentation, as static files. No Node, no external requests at runtime.

```bash
dotnet run site/build.cs               # build
dotnet run site/build.cs -- --serve    # build, open http://localhost:4177, build again at each change
```

Aspire starts the second one with the rest of K7 (service `k7-site`).

The output is `site/dist`. Every link is relative, so it can be served from the root of a domain or from a folder such as `/k7/`.

Every page has its language in its address: `/en/` or `/fr/`. The same address without it, such as `/docs/screenshots`, sends each visitor to theirs (`src/language.html`), for a link shared with readers of several languages: the language picked in the menu, else the one of the browser, else English.

Addresses have no `.html`: the server finds the file, with the rules of [`nginx.conf`](nginx.conf), repeated in `Serve` (`build.cs`) for this computer. Write links with `.html` as before, the build removes it.

## Hosting

[`site.yml`](../.github/workflows/site.yml) pushes `ghcr.io/kaybi-gh/k7-site` at each release, or by hand from `main`: the pages behind nginx, on port 8080, with nothing to configure. Tags: `latest`, the version, and `sha-...` to go back to a given build.

A push to `main` that changes the pages updates the tag `edge`: the site of the next version, with a line at the top that says so and kept out of search engines. To host it too, add the same service with this tag and an address of its own, such as `edge.k7.kaybi.dev`. To see it here: `K7_SITE_EDGE=true dotnet run site/build.cs`.

Behind Traefik, with `docs.k7.kaybi.dev` as a shortcut to the documentation. The network, the entry point and the certificate resolver are the names of your own setup:

```yaml
services:
  k7-site:
    image: ghcr.io/kaybi-gh/k7-site:latest
    restart: unless-stopped
    networks: [traefik]
    labels:
      - traefik.enable=true
      - traefik.http.services.k7-site.loadbalancer.server.port=8080

      - traefik.http.routers.k7-site.rule=Host(`about.k7.kaybi.dev`)
      - traefik.http.routers.k7-site.entrypoints=websecure
      - traefik.http.routers.k7-site.tls.certresolver=letsencrypt
      - traefik.http.routers.k7-site.service=k7-site

      - traefik.http.routers.k7-docs.rule=Host(`docs.k7.kaybi.dev`)
      - traefik.http.routers.k7-docs.entrypoints=websecure
      - traefik.http.routers.k7-docs.tls.certresolver=letsencrypt
      - traefik.http.routers.k7-docs.service=k7-site
      - traefik.http.routers.k7-docs.middlewares=k7-docs
      - traefik.http.middlewares.k7-docs.redirectregex.regex=.*
      - traefik.http.middlewares.k7-docs.redirectregex.replacement=https://about.k7.kaybi.dev/docs/

networks:
  traefik:
    external: true
```

## What comes from the rest of the repository

| On the site | Source |
|---|---|
| Documentation | `docs/pages/`, `docs/dev/`, `CONTRIBUTING.md` |
| The ten themes and their names | `BuiltInThemes.cs`, `K7ThemePicker.resx` |
| Colors, radii and fonts of the mock-ups | `tokens.css`, `default-dark.css`, `default-light.css` |
| Version | `Directory.Build.props` |

The build fails when a guide links to a file or a heading that does not exist, or when a file in `docs/` is not listed in the menu (top of `build.cs`).

## Writing a documentation page

The docs have one space per reader, each with its own menu (the `spaces` list at the top of `build.cs`):

| Space | Folder | What goes there |
|---|---|---|
| Use | `docs/pages/use/` | How to do something, for anyone with an account |
| Administer | `docs/pages/admin/` | How to install, set up and repair a server |
| Features | `docs/pages/features/` | What a feature does in full: rules, states, roles, limits. No steps, links to the two others |
| Develop | `docs/dev/` | The code, in English only |

`docs/user` and `docs/admin` only hold links to these pages, for the addresses already in use. The site leaves them out.

The titles inside a menu are in `groups`, under the list of pages in `build.cs`.

`docs/pages/features` describes what K7 does: every feature, its rules and its limits. `use` and `admin` say how to use it and set it up, `docs/dev` how it is built. `related` in `build.cs` links the two sides: add a line for a new feature.

Each page has an icon (`icons`), drawn in `src/icons.svg`: the build fails when one is missing. `openings` gives the picture a space opens with, and the pages the docs home links to.

- Two files side by side: `request.md` in English, `request.fr.md` in French. The site puts English under `/en/docs/` and French under `/fr/docs/`.
- A page without a French file shows the English text on the French site, and says so.
- The first line of a French file names the English text it translates. When the English changes, the build prints a warning with the new line to paste, and the page tells the reader until then.
- Drawings are SVG files in `docs/pages/drawings` and `docs/dev/drawings`, placed like a picture. The build writes them into the page: their colors come from the classes in `docs.css`, so they follow the theme.
- One page answers one question. First paragraph: one sentence, also used on the first page of the space.
- Pictures: `../../../site/src/captures/request-{lang}.jpg`, one file per language. The quoted title is the caption.

| Write | To get |
|---|---|
| `::: where` | Where to go in the app |
| `::: need` | What to have at hand |
| `::::: steps` with `###` titles | Numbered steps |
| `:::: tabs` with `::: tab NVIDIA` | A button per case |
| `::: flow` with a list | The states something goes through |
| `::: gallery` | Pictures side by side |
| `> [!TIP]`, `> [!NOTE]` | A tip or a note, outside of the blocks above |
| `<details>` | One problem and its answer, closed |

## Editing the landing page

Show the real app first: captures of K7 or a faithful copy of one of its components, labels included. The movies, series and albums are made up, everywhere, and the same ones come back from one section to the next.

- `src/index.html`: both languages side by side, `[[francais||english]]`. `src/site.js` and `src/site.css` go with it.
- `src/github.html`, `src/languages.html`, `src/top.css`, `src/top.js`: the GitHub badge and the language menu of the top bar, shared with the docs. The browser asks api.github.com for the stars, once a day.
- `src/banner.html`, `src/scenes/salon.svg`, `src/scene.js`: the banner, its drawing, and the story told with it (`view` frames it, `draw` places everything at a given second). `?at=4.5` stops on one moment.
- `src/scenes/`: also the drawings of Requests (`request.svg`) and Federation (`house-you.svg`, `house-friends.svg`, `town.svg`).
- `src/captures/`: every picture of the app, for the landing page and the documentation, French and English. Never edited by hand: [`tools/K7.Demo`](../tools/K7.Demo/README.md#the-site) takes them again after a change to the interface.
  - `tv-*`, `phone-*`: Screens. `site.js` builds these names from the chosen tab, so a search for them finds nothing.
  - `look-*`: Layout. `discover-*`: Discover. `link-child-*`: Parents.
  - `devices.png`: only for the README of the repository.
- `src/img/`: made-up posters, wide pictures and album covers (`film-*`, `back-*`, `cover-*`), from the same tool.
- [DOCS-PLAN.md](DOCS-PLAN.md): shape of a page, and what is left to do.
