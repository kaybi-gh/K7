# K7 website

Landing page (French and English) and documentation, as static files. No Node, no external requests at runtime.

```bash
dotnet run site/build.cs               # build
dotnet run site/build.cs -- --serve    # build, open http://localhost:4177, build again at each change
```

Aspire starts the second one with the rest of K7 (service `k7-site`).

The output is `site/dist`. Every link is relative, so it can be served from the root of a domain or from a folder such as `/k7/`.

## What comes from the rest of the repository

| On the site | Source |
|---|---|
| Documentation | `docs/`, `CONTRIBUTING.md`, `tools/K7.Import/README.md` |
| The ten themes and their names | `BuiltInThemes.cs`, `K7ThemePicker.resx` |
| Colors, radii and fonts of the mock-ups | `tokens.css`, `default-dark.css`, `default-light.css` |
| Version | `Directory.Build.props` |

The build fails when a guide links to a file or a heading that does not exist, or when a file in `docs/` is not listed in the menu (top of `build.cs`).

## Editing

Show the real app first: captures of K7 or a faithful copy of one of its components, labels included. The movies, series and albums are made up, everywhere, and the same ones come back from one section to the next.

- `src/index.html`: both languages side by side, `[[francais||english]]`. `src/site.js` and `src/site.css` go with it.
- `src/github.html`, `src/top.css`, `src/top.js`: the GitHub badge and the language menu of the top bar, shared with the docs. The browser asks api.github.com for the stars, once a day.
- `src/banner.html`, `src/scenes/salon.svg`, `src/scene.js`: the banner, its drawing, and the story told with it (`view` frames it, `draw` places everything at a given second). `?at=4.5` stops on one moment.
- `src/scenes/`: also the drawings of Requests (`request.svg`) and Federation (`house-you.svg`, `house-friends.svg`, `town.svg`).
- `src/captures/`: every picture of the app, French and English.
  - `tv-*`, `phone-*`: Screens. `site.js` builds these names from the chosen tab, so a search for them finds nothing.
  - `look-*`: Layout. `discover-*`: Discover. `link-child-*`: Parents.
- `src/img/`: made-up posters, wide pictures and album covers (`film-*`, `back-*`, `cover-*`).
- [DOCS-PLAN.md](DOCS-PLAN.md): proposal to reshape the documentation.
