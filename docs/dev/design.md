# Design

UI constraints for shared Blazor clients. Code layout: [Client code layout](ui-layout.md).

## Audience

Small private installs: the owner plus family/friends. Same people on desktop, phone, and TV (remote / 10-foot). No cloud SaaS assumptions.

## Look and feel

- Dark mode is the default (warm near-black canvas). Light mode is a first-class theme, not a harsh invert.
- Surface chrome uses `--color-text` and `--color-accent-text` (a darker copper that meets WCAG AA on `--color-bg`). Copy over artwork uses `--color-text-on-media` on dark scrims. In light theme media heroes (desktop, mobile, and TV) use beige `--color-bg` scrims at the same opacities as dark, so logo, meta, and overview use `--color-text` like section titles.
- Media artwork (posters, covers, stills) carries the UI. Chrome stays quiet; do not decorate over the content.
- Ambient color (player backdrop, album hero blur) comes from the media when possible, not from a fixed brand palette.
- Accent is copper via `--color-accent` (`#d9b060` in both default themes; other themes and the user's accent override set their own). Never hard-code palette hex in components. Hex in this doc is a token reference only.
- Fonts: Epilogue for headings, Manrope for body (`--font-heading` / `--font-body`). Do not use Inter/Roboto/Arial or monospace as a style gimmick.

## Loading

Page shells (home, explore feeds, movie, serie, season, episode, person, music artist, music album) use **skeletons** that match the layout. The home skeleton takes the shape of the home layout (`IHomeFeedStore.SkeletonRows`: the layout being loaded, else the previous one, kept on the device under `HomeSkeletonShape` with the id of its user so it is there when the app opens): a banner row holds the place of its banner and a landscape row shows wide placeholders. A `MediaCard` skeleton follows the card style of the user (hidden title or subtitle, details line, hover effect). The skeleton of `ListPageView` uses the boxes of the loaded header (title, subtitle, facts, rating, actions), so nothing moves when the page arrives, and the edge line of the clean cut or the outline of the banner only comes with the artwork. Season loading off TV is that skeleton with rows of the height of an episode (`LoadingContent`). TV season loading keeps the compact hero plus backdrop carousel. Person loading reuses the person hero shell (2:3 portrait, bio, filmography below the fold) so phone, desktop, and TV breakpoints match the loaded page. Library browse (`/library-groups/{id}`) shows a **CSS spinner** until the first page is ready, then MediaCards. Poster decode on those cards uses the CSS spinner, not a skeleton. That spinner stops as soon as its image has loaded, and TV shows none (the surface color is the placeholder): a hidden infinite animation still ticks every frame, and ~150 of them on Home cost a 32-bit TV box ~20 ms of style work per frame. A placeholder must have the exact height of what replaces it: put the bars inside the real text elements (`.media-card-title`, the `h6` of a carousel) with a height of `1lh`, never a height of their own, because the text size of the system changes the height of the real text. On TV the shelves sit on the bottom of the screen, so a few pixels of difference move the whole strip: `VerticalCarousel` gives every shelf the same grid cell until its script is ready, with no fixed or maximum height. A row that waits shows the shape it will have (`CarouselRowLoadHelper.SkeletonVariant`: covers for music). `MediaHeroSkeleton` follows the paddings and gaps of the page it stands for (`DetailLayout` with `OverviewLines`, 0 for a page that may have no text, `SeasonTvLayout`, the default for an episode): change both together. A hidden real chip or button gives a row its height, and the `HeaderActions` of a `Carousel` skeleton do the same for its header. `HomeTvHero` keeps the room of the logo and of two overview lines even when the item has none, and the Explore hero opens on the first shelf only (`ExploreTvFocusContext`), so a shelf that loads earlier does not show its title first. `theme.js` loads the text fonts at startup, so titles do not change width on the first page that uses a weight. **Spinners** stay for inline waits: saving, search, player buffering, dialogs, and admin jobs.

**Going back** finds a page as it was left. Hub pages (home, explore, library, discover) stay mounted (`FeedHubPageHost`, which switches in the render of the layout so no empty frame shows between the two pages). Every other page is built again, and `K7.PagePosition` (`navigation.js`) puts back its scroll, the position of its carousels and the focused card, on back and forward only; a key, a click or a scroll stops it. Give the cards of a row a stable `ElementId`: that is how the card is found. When a title is in several rows of a hub page, the card it was opened from wins (`K7.findCard`). Pages with a `K7SettingsSplit` are left out: it handles its own focus.

**Carousels with a mouse** (`carousel.js`): a horizontal wheel, or Shift and the wheel, moves the row. A click counts even while the row moves; only a drag of more than 8 px cancels it.

**Up and down between carousels** leave the carousel of arrival still. `placeSlidingCarouselsAtTarget` (`navigation.js`) puts sliding tracks where they are going before the next element is looked for, so focus does not land on a card further in the other row, and `scrollCarouselForArrival` scrolls only when the focused card is cut. Left does not scroll either while the card before is already on screen.

TV (`html.platform-tv`) never uses `backdrop-filter`: a global rule in `app.css` removes it, so blurred surfaces fall back to their tinted background. Media cards only promote the title marquee to a compositor layer while it scrolls. Code that runs on every carousel scroll frame (Embla `scroll`) reads no layout and writes the DOM only when a value changed: a read after Embla moves the track forces a style and layout pass per frame.

Hero backdrops (`MediaPageBackdrop`, TV home hero, TV season stills) decode fully then fade in. They stay at Medium (1920 CSS px) on typical TV viewports so Movie/Serie reuse the image already shown on Home / Explore instead of decoding a 4K original on the UI thread. Season episode stills follow the same Medium budget so D-pad focus does not decode full-resolution JPEGs. Rapid D-pad waits about 200 ms after focus settles before fetching the next hero JPEG, and cancels the in-flight decode. Title and meta follow focus immediately. Person backdrops rotate on a timer. Filmography hover and D-pad do not swap them. The person hero uses the person portrait, or a billed role portrait when the person has none. On TV Home and Explore, D-pad does not re-render the feed. The TV season page applies episode focus (hero, backdrop, cast) without a page render either. Carousel rows mount all MediaCards once shown. TV vertical shelves grow a mounted range (never unmount a visited row) and only Blazor-render when a new shelf must appear. Explore row components stay alive so feeds prefetch before the shelf is shown. FeedHub keep-alive is unchanged, but a parked hub page uses `content-visibility: hidden`: it keeps its DOM, scroll and last layout while style, layout and paint skip it (parked Home and library browse were most of the DOM behind a media page). Spatial navigation runs its filter (parked page, open layer) before it measures a candidate. On TV an open menu does not set `pointer-events` on the whole page (an inherited property: every menu open and close restyled the page). Delayed initial focus does not jump back to the first MediaCard. A held D-pad key steps a carousel focus one card per painted frame, and the track follows it in one continuous movement (Embla keeps its velocity when the target changes, with a shorter duration than a press) that joins the scroll of the first press. Repeats that queue behind a busy frame are dropped, so the row stops when the key is released. The deferred scroll a focus schedules is skipped once that card has lost focus: during a hold they queued behind input and walked the track back over every card after release. A movie or serie card leaves the backdrop it knows in `MediaBackdropMemory` when it is opened: the page shows it from its first render, behind the skeleton, and keeps the same `MediaPageBackdrop` when the details arrive, so the image is not decoded again. Do not move it inside the loading switch. A picture that memory already holds is shown without a fade. The episode focused on a TV season page is remembered by its place in the series (`RememberEpisode`), as its page has no other id before the server answers.

On a TV the top bar is see-through, so `MediaPageBackdrop` is a `fixed` box over the whole screen with the crop of the TV home hero (`center 20%`): the picture does not move from the home page to a media page. The banner style keeps its frame inside the page. The immersive season page keeps the picture of the series on screen and fades the one of the episode over it (`--media-backdrop-fade`).

Library browse episode stills use the same tile height as posters (wider 16:9 cells, not the same width). Stills never sit in a single full-width column: two is the minimum, and compact viewports cap at two (posters may still use three). Library browse on TV uses at most eight poster columns (larger tiles than a 10-column 1080p row) and Small posters (200 px) in the virtual grid. Virtualize overscan is four rows. Image warmup is the mounted window plus a short lookahead, not whole cached pages. First paint is a CSS spinner until the first page is ready, then MediaCards. Empty tiles only show when the network lags behind the mounted window. D-pad prefetches a couple of pages ahead of focus (mouse-wheel already advances Virtualize, which fetches that window). Fast scroll does not cancel in-flight pages. Jumping A to Z cancels out-of-range fetches and only fetches that range. When a page arrives, empty tiles become MediaCards in place. D-pad walks the catalog by row index so unloaded tiles can take focus. A press does not move again while the next row is still mounting (up to 700 ms). A held key glides instead: a drawn stand-in of the grid (empty tiles with their titles, the focus ring, and a scrollbar that moves with it) moves without mounting rows, slower for the first second (to reach a near letter) and faster after three, and the grid lands on the row reached when the key is released. The stand-in stays until that row has focus, so the grid never shows a jump or an empty frame. It leaves the jump index uncovered. When the list is sorted by title, the jump index letter of the focused title is lit, while gliding and while moving one row at a time, so the position reads in one place at any speed (no separate letter bubble). It only leaves the grid for the toolbar / navbar when the list is already at the top. D-pad focus does not re-render the page or steal scroll from the grid. `K7VirtualGrid` keys its rows by row index: Virtualize reuses row elements by position, so unkeyed rows recreated every mounted card on each scrolled row. With `Items` (no provider) it also waits for the first width measure before drawing rows: before it the column count came from a zero width and every tile was drawn about three times too large. Tiles have the same size in a collection as in a library: 160 px wide at least, they grow until one more column fits. Only phones get smaller ones: a low window on a computer keeps 160 px (`VirtualGridLayout`), and the header above the grid of a collection does not count as a short screen (`gridHeight` in `browseView.js`). Discover Browse, collections (detail and My space) and playlists (`/playlists`, My space) use the same TV cap of eight columns.

Tables (`K7DataTable`) have no frame and no stripes: a faded 1 px `--color-border-subtle` hairline separates the rows, drawn on the first cell (a `::before` on the `tr` counts as one more cell and shifts the columns). Small tables outside the component use `.k7-table`. Three rules keep virtualization right. The rendered row height must equal `RowHeight` (on TV: `TvRowHeight`, or at least 64 px), so long text is cut, never wrapped past it. The titles stand on no band: the head takes the background of the page (`--k7-data-table-head-bg`, `-image`, `-filter`; `.list-page` sets them for its colored pages) and the lines fade under it. A row under the pointer or focused looks like a line of tracks (8% of `--color-text`). While rows load or a glide runs, ghost lines stand in for them, in the placeholders and in the spacers of Virtualize: `PictureWidth` gives them the picture of the first column. In a library or a collection sorted by title, the letters scroll the table too (`BrowseView.ScrollTableTo`, `K7DataTable.ScrollToItemIndexAsync`). The blocks of the statistics page have no lines at all, neither between them nor between their rows: space and a faded accent line under each title tell them apart. A `K7Menu` inside a row takes `Lazy="true"`: Virtualize measures the text of a closed menu too, takes the rows for much taller than they are and leaves the screen empty after a jump. A width in pixels is scaled up on TV with the text. `GlideItemLabel` turns on the same glide as the grids when an arrow key is held: titles only, then the real rows on release. A table that fits on screen does not glide. `navigation.js` reaches the links and the menu of a row with Left and Right, and Left comes back to the row (`handleTableRowNav`). Do not refresh `Virtualize` from the first render: it then skips the request for the real height and keeps ghost lines when the first page is already there. When a page is costly for the server, read the rows through `PagedListLoader` after a short pause (`AdminDiagnosticsDetailsPanel`): Virtualize cancels its request at every step of a scroll, and the server is flooded. In a history, `LibraryTableMediaTitle.Parent` makes the picture open the album or the series, and `SubtitleHref` the artist or the season.

Charts are plain HTML, CSS and SVG, with no charting library: `K7BarChart` (one value per bar, the highest in the accent colour), `K7ShareBar` (parts of a whole: the accent, `--color-chart-2` to `--color-chart-4`, then the neutral `--color-chart-other`), `K7AreaChart` (a live curve). Statistics have no frame and no line between rows: `StatsSection` puts a faded accent line under each title, and the room between the blocks tells them apart. `ChartTip` gives the value of a mark on hover and on focus. Every bar, share and row is `focusable`, on every device: without a stop, the arrow keys and a remote control cannot go further down the page. A chart is a single Tab stop. `TasteDomainCard` (taste profile) is not a chart to study: an upright bar with five genres at most written next to their parts, a few names, and no figure except the number of titles of a genre on hover and on focus. `StatsCoverGrid` has the ring, the zoom or the lift of the media and person cards. `ShareItem.Tone` keeps the colour of an entity that comes back (music, movies, series) whatever its rank.

Library filter and sort overlays stay hidden until JS has written their position. C# owns `--placed` and `--teleported` on `K7Select` / `K7Menu` so a later render cannot wipe those classes and hide an open panel. They are not re-anchored on later renders (submenu, filter apply). On TV they open under the toolbar control. `K7Menu` runs one placement at a time: a render that arrived while the first placement was still awaiting JS ran it again, took `--placed` off the menu already on screen, and a long press on a card made the menu blink once. Its anchor, portal and position go in one interop call (`K7.placeMenuDropdown`): each call is a round trip, about 50 ms apart on a TV box, before the menu shows. In carousels, the focus that the first key press defers by 10 ms is dropped when held-key repeats have already moved on (it pulled focus back several cards). The search submenus of the library filters (actor, studio, artist, genres, similar artists) use `K7SearchSelect` with `Inline`: the hints are a plain option list under the field, loaded when the submenu opens and filtered while typing, so the remote moves from the field to a hint like to any menu row. The dropdown of the default mode only opened in edit mode and closed as soon as focus left the field. Focus inside menus and dialogs does not scroll the browse page. Media card overflow menus use a fixed width (title ellipsizes) so carousel cards do not open panels of different sizes. If the menu would clip the top of the page (first browse row), it opens below the trigger instead.

Component catalog: [developing.md - DesignSystem](developing.md#designsystem). Brand SVGs: [`branding/`](../../branding/).

## Theme tokens

Themes are a product surface, and they are data, never CSS. A theme is nine colors on a dark or light base (`ThemePaletteDto` in `K7.Shared/Theming`): background, surface, secondary surface, text, secondary text, muted text, accent, text on accent, accent for text. `ThemeCssBuilder` derives every other color token from those and writes them on the root element over the base stylesheet (`K7.applyAppearance`). Only validated `#rrggbb` values and fixed strings are written, so a shared theme file cannot inject CSS.

- **Base themes** (`default-dark`, `default-light`) are the two stylesheets in `src/Clients/Shared/UI/wwwroot/css/themes/`. `data-theme` on `<html>` is always one of the two, so `[data-theme="default-light"]` rules cover every light theme. Hex lives only there and in `BuiltInThemes`.
- **Built-in themes** (`BuiltInThemes`) and **custom themes** (made in the editor or imported as a `k7-theme` JSON file, stored with the user's appearance preferences) layer their palette over a base.
- **Server themes** (`ServerThemes`, server setting `ServerThemes`) are custom themes made by an administrator under Admin -> Default experience -> Display -> Theme and language. Same palette and file format, ids prefixed `server-`. They travel in `ServerInfoDto.ServerThemes`, show in every account's theme picker, and can be the server default theme. Deleting the default one puts the default back on `default-dark`.
- Every palette must pass `ThemePaletteValidator` (WCAG AA for text and accent, 3:1 for muted text). Built-in themes are covered by a test; the editor and the import refuse a palette that fails.
- **Appearance preferences** (`AppearancePreferencesDto`, user setting `Appearance`): theme, optional accent override, text size, corner style, plus an optional set per device type (desktop, phone, tablet, TV). They follow the account. The last look is cached in `localStorage` so `theme.js` restores it before Blazor starts. The preferences themselves are also copied to the device with the id of their user (`AppearanceCache`, key `AppearancePreferencesCache`, with the card style of the server): `MainLayout` applies the copy of the last user at start, so cards open in the right style and the home asks for the right feed before the server answers. The server answer replaces the copy.
- The mini music player has two slots, in `AppNav` and in the bottom dock of `MainLayout`; each copy shows when its media query matches (`MiniPlayerSlots`). By default the bar takes wide screens and the dock takes phones. The appearance setting `MiniPlayer` (`MiniPlayerPlacement`, per device type, set up on the music player page and part of the music player settings: it follows the server defaults with them, see the skins below) can give every width to the dock: the bar slot then stays empty (it still pushes search and the profile to the right), `app-shell--player-bottom` is set on the shell, and on wide screens the dock copy renders as a playback bar (`MiniMusicPlayer` parameter `Bar`): the floating card of the phone, with the position along its lower edge, rounded by its corners, and the cover at the same distance from the three edges around it. The controls look like those of the full screen player and stand on the right, with shuffle and repeat, and the time ends the left side, to balance the volume and the stars of the right one; container queries add the volume (740 px) and the stars (880 px), then put the controls in the middle (960 px). Its seek bar works like the one of the full screen player (same cut, line handle only while the position changes), but its focus ring goes around the whole card, since the line is one of its edges. The card does not clip, for the handle to go over: only the line is rounded (`.mini-player-progress-line`). The block of the track opens the full screen player, except the cover and the artist, which are links to the album and the artist (read from the track when the queue does not name the album, absent on shared links, no focus stop on TV). As on a phone, the pages run behind the card and end with a spacer of `--k7-mini-player-clearance`, so a horizontal scrollbar stays at the bottom of the page. A TV and the settings pages, with their save bar, keep the room free instead (`.app-main` bottom padding while something plays).
- Albums, playlists and collections share one frame, `ListPageView`: a header, then the titles, and a reduced bar (small cover, name, main actions) once the header has scrolled away. Its look comes from `MediaPageSkinDto` through `SkinClasses.ListPage`: `Simple`, faded picture, clean cut or banner. Behind it, `Background` (`MediaPageBackground`) is a wash of the dominant color of the cover (the default, like the page of a movie), the plain theme, or the blurred cover. The picture of the header keeps its shape on any of them. A mosaic has no dominant color: with the wash its blurred pictures stand back instead. A collection has no `Simple`, and keeps its own scroller for the virtual grid (`OwnScroller`). `playlistDetailShell.js` then reduces its header from the scroller of the view on screen, sends the wheel and the finger from the header to that scroller, and brings the header back when more is asked for at the top. Wide cards in a grid start at `MediaCardLayout.BrowseBackdropWidth`, which gives about the size of a carousel. The facts, description and rules of the header read like the overview of a movie. Lines are `MediaListRow`: no line between them, no table header, stars only on a rated line and on the active one, and none on phones, where the rating is in the menu of the line. With a remote or a keyboard, right goes from the line to its stars, then to its menu, and up or down stays on the same control of the next line (`handleListRowNav` in `navigation.js`: spatial navigation does not look inside the element that has focus). The order of a playlist is set in `EditPlaylistDialog`, not on the page.
- The hairline between two lines (`list-page.css`: 1 px of `--color-border-subtle` that fades on both sides) is shared by the lists of titles and tracks, the index of a `K7SettingsSplit` (`K7SettingsNavItem`, `K7EntityRow`) and the first level of the open sidebar of settings and admin. An unfolded group has one under its entry, none between its own. The collapsed rail and the first line under a heading have none. In these menus it goes away on both sides of the chosen or focused line, whose frame stands alone. A new list adds its selector there.
- The styles of the header of `ListPageView` share their vertical rhythm, so nothing moves when the setting changes live: `--list-header-top` and `--list-header-bottom` are split between padding, line and margin, and on a phone `--list-phone-title` gives where the title starts, the picture of each style taking what is above it.
- The page of a season uses the same frame off TV (`MediaPageKind.Season`): the header style is the one set for the page of its series, with its backdrop and always its color, and no cover. The height set for the series does not apply. `TitleContent` holds the logo of the series and the title, which is also the menu of the seasons. Lines are `EpisodeListItem`; a phone leaves out the synopsis and the stars. The grid setting changes the episodes, not the header. A TV keeps its immersive page (`season-tv`), which shares none of this.
- The page of a person on a phone (`person-page--portrait` in `media-hero.css`): with the faded style their picture alone fills the top. With the clean cut and the banner a picture cut on an edge would cut the face, so the whole portrait stands with the name on one block of its color, the artwork of their titles passing behind. Under the name, `Occupation` says what they do, from the departments of their roles (`PersonOccupations`): plain text, in the form of the gender the catalog knows and in neutral words when it knows none. The wash takes the color of the artwork on screen and follows it when it changes (`PersonPageView.ApplyBackdrop`): both fade together over `--media-backdrop-fade`, once the picture is loaded, and the picture that leaves stays whole under the new one so nothing flashes between them; the faded style on a phone shows no artwork and takes the color of the portrait (`PictureColor`), as does a person without artwork. Without a picture the page keeps the artwork.
- The list view of a library or a collection (`LibraryListItem`, `ExternalTitleListItem`) looks like the lines of a playlist: a wide picture for videos, a square one for music, stars on the rated lines and on the one being pointed at. They are links in `LibraryBrowseListRow`, which My space uses too.
- The most played tracks (`TopTracks`) are three cards, then two columns of lines, 11 at most: a line that would leave a hole is dropped (`FullCount`). Phones get one list, and so do the lines when the block is narrower than 900 px; under 1100 px they lose their stars, so the titles stay readable. The hit parade shows the same block in full (`Whole`, 51 tracks asked for). `Shelf` is the version for a TV feed, 7 tracks, no taller than a row of posters.
- Sort and filter buttons carry their own icon (`K7Select.Icon`, the funnel) instead of the caret; the selects of a form keep the caret. On phones a browse toolbar holds on one line: the display choices go in its menu (`BrowseView.MobileMenuEnabled`). The button of that menu shows the current view, or three dots when the page adds entries of its own to it. What a list shows (shared items, hidden ones) is never a switch in the toolbar: it is a ticked entry (`K7MenuItem.Checked`) in `BrowseView.OptionsContent`, a menu beside the views, or a section of that same menu on phones. The A-Z index never squeezes its letters: under 20 px each it scrolls (`jumpIndex.js`) with the wheel, the focus or the finger that drags it, and fades at the end that hides some. A collection on a phone has every control on that line (sort, edit, view, more), and none in its header. An icon alone in a `K7ButtonGroup` is 20 px: thinner sizes blur on a screen at 100%. The grid has a choice of pictures, posters or landscape, for movies and series only (`BrowseView.GalleryTemplate`): it is one more pair of buttons beside the views, shown only with the grid, and a section of the menu on phones. `BrowseViewMode.Gallery` is that grid with wide pictures, not a view of its own: the text stays under the picture, centered, as with posters.
- The full screen music player (`FullScreenMusicPlayer`) has a layout of its own up to 768 px on a screen at least 500 px high, and under 480 px on any screen (`PhoneQuery`, the only place with these sizes: the styles read the `fullscreen-player--phone` class, never a media query on the width, so the layout and the buttons change in the same render and no half-changed state shows), in pages of the height of the screen: the player, then the queue (`MusicPlayerQueue` with `Compact`), reached with a scroll. Keep the player page light: the cover, the title, artist and album, the stars, the progress, the transport, and three quiet buttons at the bottom. The cover takes the height the rest leaves and the gaps follow the height of the screen, so nothing is cut at 360x640 and the transport stays about a fifth of the screen above the bottom. The header names a radio, a queue or a playlist; the album and the artist stand under the title already. The centered layout of wide screens shares its sizes and gaps (`--player-*` variables): the transport stands at the same height, over the volume instead of the three buttons, so nothing moves when a window goes from one to the other. The transport has one look on every device: a large play button, solid previous and next, quiet shuffle and repeat, stars that take the color of the controls too, and an accent that is a lighter tint of the cover color. Everywhere, `PlayerAccentCss` lightens the color of a dark cover until the play button and its icon can be told apart: use `--player-accent` with `--player-on-accent`, never the raw color. Other screens are side by side, phones on their side included, and keep the queue and lyrics buttons in the header. The title is under the cover, or over it with the `AudioTitle` setting, whatever the progress style, on phones and in the centered layout; side by side ignores the setting, and centers the title on the controls when the cover is round. On every device, the ring skins open the ring at the top for the times (`WaveformRing.OpeningFor`, wider for a long track so the ends stay close to the text) and have no other seek bar. Their outline, selected or under the pointer, follows the ring and its opening (`WaveformRing.OutlinePath`). The plain ring is drawn as two SVG arcs: a mask made again at each move of the pointer blinks. `SkinPreview` draws both layouts in the settings: change its sketch along with the player.
- **Skins** of media pages and players are appearance settings too (`AppearanceSettingsDto`: `MediaPageHero` (faded, clean cut, banner), `MediaPageHeroSize` (full page is the immersive page, half, third), `SeasonPage` (`SeasonPageLayout`: the episodes of a season as a list or a grid; a TV always shows the immersive page with its carousel, and is the only device to; `SkinClasses.SeasonLayout` resolves it for a device and `SeasonLayouts` lists what a device can show), `MediaPagePoster`, `MediaPageOverrides` (a kind of page, `MediaPageKind`, with a `MediaPageSkinDto` of its own; `PageSkin(kind)` resolves it and `MediaPageRoutes.KindOf` tells the kind of the page on screen: the page of a title out of the catalog takes the kind of the page it will get, so `discover/movies/{id}` is a movie page and `music/artists/{id}` and `discover/artists/{id}` are both `Artist`; a new kind goes at the end of the enum, which is stored as a key), `MediaPageLists`, `MediaPageGridMore`, `Audio*`, `Video*`, per device type like the rest; pages Settings -> Experience -> Display -> Media pages / Music player / Video player are `AppearanceSettingsPanel` with another `Section`). The server has defaults for them (`ServerInfoDto.DefaultSkins`, stored by `PUT /api/admin/settings/skins`, edited with the same panel in `ServerDefaults` mode). Like the preferences of an account they are one shared set plus a set per device type that has its own (`ServerSkinsDto`; `ServerInfoDto.DefaultSkinsByDevice` carries the device sets next to the shared one, and a value stored before that, the shared set alone, still reads): the client takes the set of its device type (`ThemeService.ServerSkins`). The same sets carry the default look an administrator can set: the corners (followed until the user picks theirs, `CornerStyleOwn` or any style that is not the standard one) and, for a device type only, a theme that replaces the default theme of the server (`DefaultTheme`, stored on its own because older apps read it; null follows it). Accent and text size have no server default on purpose: a server theme carries the accent, and the text size is for each user. The language is not per device: on both sides it sits in the second panel of the appearance page, shown first (`ExtraFirst`). Each part (media pages, music player, video player) follows them as a whole until the user sets it up (`MediaPagesOwn` and its two siblings, or any value that is not the built-in one), and `ThemeService.Settings` is the merged result (`WithServerSkins`). The settings panel only offers what the device being set up can show. A skin is never a second copy of a component: it is a class on the same markup, computed by `SkinClasses` (`media-pages--hero-cut|banner`, `media-pages--size-half|third` and `media-pages--poster` on the app shell, which combine freely; the banner turns `.media-hero-main` into a rounded card that is a window onto the backdrop, which stays behind the page: a frame of the page color drawn as its shadow hides the rest, `fullscreen-player--*` on the music player, `video-controls--*` on the video controls), and the default adds no class. Rules for a new one: style it in the "Skins" block at the end of the stylesheet of the component, keep phones and TV working (media page variants are styled twice in `media-hero.css`: from 600 px for wide screens and TV, and under it for the stacked page of phones; on TV a grid is walked in reading order by `handleCarouselNav`, which skips the cards a limited grid hides, the carousels kept in the hero zones stay carousels, and `K7.TvDetailScroll.belowOffset` is where its "below" zone starts whatever the height and margins of the hero), and add the class to `SkinClassesTests`. Each kind of page has settings of its own, there is no "all pages" in the app: the `MediaPage*` members of `AppearanceSettingsDto` only hold what was stored before, and `SettleMediaPages` copies them into each page at the first change. The rows of a page are `MediaPageRows` (`MediaPageSkinDto.RowsOf(kind)`): each is shown or not (`Shows`) and a carousel or a grid (`IsGrid`; until a row is picked, all follow the older `Lists`). A page tests `Shows` before it draws a row and names it on its `Carousel` (`Row`). A page that reads these settings holds an `AppearanceWatch`, or it keeps the old look until it is opened again: the layout does not draw it again when they change here or on another device. The settings are `MediaPageSettings`, in `AppearanceSettingsPanel`, on the page named in the address (`?page=album`): its choices are pictures (`K7PictureChoice` with `SkinSketch`, a few large shapes, never a small copy of the page), and a change made for all devices reaches the types of device that showed the same page. Sections of a media page are wrapped in `MediaSections`; a `Carousel` inside it shows as a grid when the setting of its row says so (its `Grid` parameter, Embla is then not started; `GridRows` limits it to its first lines, `carousel.js` `limitGrid` hides the cards after them and shows the "show more" button); the optional poster is `MediaHeroPoster`; a `PersonCard` takes the hover effect of the common card style, like a `MediaCard`; the waveform is drawn by `WaveformBar` along the seek bar and by `WaveformRing` around the cover, both in the two styles of `AudioWaveformStyle` (lines or one solid shape). They are masks on an inner element, never on the slider itself: a mask would also cut its focus ring and its handle. The progress and the volume of the video player take the color of the media (`PlayerAccentCss.VideoProgress`: backdrop, else poster, of the series for an episode), lightened like the music player, or the accent of the theme; white while the color loads. The web overlay sets `--video-accent`, the native one `NativeSeekBar.ProgressColor`, from the same helper: no color of their own. The played part and the rest of a seek bar touch each other at rest, music and video, unlike `K7Slider`; all of them open around the handle (4 px on each side of its middle, rounded ends) while it shows. The video bar does it with a mask on `.seekbar-cut`, the native one (`NativeSeekBar`) by drawing each bar in two parts. A seek bar never changes height in the flow of the page. The handle is the line of `K7Slider`, turned to the center on a ring, shown only while the position is being changed (and under the pointer on the video bar, where it goes with the preview); the focus ring goes then. The times of a ring follow its curve in the opening and carry it on (`WaveformRing.TimesRadius`): on the baseline of the waveform, or with the plain line through the middle of their digits. `SkinPreview` is the sketch shown with those settings: give it the new option too. The navigation settings have theirs, `CustomNavPreview` (in `CustomNavLayoutFields`, so the personal page and the server default both show it): every page of the interface settings draws what it changes. It takes the device the settings are for (`Device`): a phone is drawn upright with the stacked page phones keep, and options that do not reach a device (wide-screen variants on phones, everything on TV) are not drawn. The native player (`NativeVideoPlayerOverlay.ApplySkin`) follows the video layout, the middle controls and the progress color.
- A sheet of facts (`IndexedFilesDialog`) is text in columns, not chips: what tells the versions apart as the title, the facts on one line under it, then one part per kind of track with the same columns in each. Values are written for people (`1080p`, `48 kHz`, `SRT`), never as the analysis gives them (`_1080p`, `48000 Hz`, `subrip`), and an unknown value is left out instead of showing 0. A dialog that only shows something has no footer: the close button is enough.
- The lines of a list (tracks, playlists, libraries, episodes, top tracks) are told apart by a hairline of 1 px in `--color-border-subtle` that fades out on both sides (`list-page.css`). No plain rule and no line around the list: it would look like a table.
- The settings of the media pages and of the two players share `SkinSettingsFrame` (a preview that stays in view between `SettingsDevicePicker`, the devices by their icons, and `SettingsDeviceNote`, whose settings these are and their reset; theme and language uses the same two, and its reset only touches the look of the picked devices) and `SkinSettingsSection` (a titled card). A choice that changes the drawing of the page is a `K7PictureChoice` with a `SkinSketch`; showing or hiding one thing stays a switch. A choice never hides, locks or changes another one: when stored values only work together, the settings offer them as one choice. `AudioPlayerChoices` does it for the music player, over the values that stay stored apart: layout (with the place of the title), cover (square, round, round with the progress around it) and progress (waveform in lines, solid, or bar), and the differences with the server use the same choices. Only the type of device changes what a line offers: a phone, always centered, just places the title. In the sketches and in `SkinPreview` a picture is a neutral tone taken from the text color, never a hue of its own: the accent color only marks what is picked or what takes the accent of the theme. Like the pages, a player changed for all devices also changes on the types of device that showed the same one.
- The title block of a hero always holds in it (`media-hero.css`): on wide screens the logo takes the room the text leaves, down to 4 rem, a low window shows fewer lines of the overview and no tagline, and past that the hero grows and the page scrolls. A phone held sideways (480 px high or less) gets a tighter block of its own, at the end of the file: logo of 2.75 rem, smaller margins and buttons, so the buttons stay on screen. On an upright phone, a full page is one too: the artwork goes down to the bottom of the screen with the three styles and the title block stands on it, over a veil drawn on `.media-hero-main` (the page color, `--media-wash-color`, with the three styles; the clean cut and the banner end nearer `--color-bg`, so their edge stands out). At half or a third the artwork stops above the title block, and the clean cut and the banner carry the veil under the logo on `.media-hero-backdrop-zone`, not on the backdrop: the backdrop goes on behind the title block, and so did its veil. On wide screens a soft veil of the same color stands behind the title block itself (`.media-hero::before`, movies, series and episodes): the scrims of the backdrop are narrower than the overview. It ends with the title block, which stands above the sections: past it, it would darken their first heading. The three styles share one geometry, so nothing moves up or down when the setting changes: same height, paddings and first section. The card of the banner is drawn inside the box of the hero (`--media-card-margin`), never by giving the hero margins of its own; its text only starts further right. The portrait of a person on a phone is the exception, its styles are different compositions. The card of a banner has a thin outline, `1px solid var(--color-border-subtle)`, on media pages and list pages alike: its veil has the color of the page. Never give `.media-hero-main` a height its content cannot push.
- Text size scales the root font size (type tokens are in `rem`) through the `--k7-text-scale` factor: it multiplies the base size of the platform (larger on TV) and never replaces it. A fixed `px` size next to `rem` text (cover, button) stops matching it on TV: size both in `rem`. On Android TV the font size of the system is a second factor (`--k7-system-text-scale`): the host turns the text zoom of the WebView off, because it enlarges text and not the boxes around it, and sends the factor in the user agent (`TelevisionLayout.TextScaleMarker`, read by `tv-layout.js`). Corner style overrides the `--radius-*` scale. Keep new sizes in `rem` and radii on the tokens so both keep working.
- The rules below (copper accent, no pure `#000` / `#fff`) describe the two default themes. Other themes may use their own accent, and the Black theme uses a true black background for OLED screens.

Override the names below, not component CSS.

**Surfaces:** `--color-bg`, `--color-surface`, `--color-surface-2`, `--color-drawer`, `--color-overlay`

**Brand:** `--color-primary` / `--color-primary-hover` / `--color-on-primary` are the shared brand gold (`#d9b060` / `#e8c878`) in both default themes, and follow the accent elsewhere. `--color-accent` and `--color-accent-hover` match that gold. `--color-accent-text` is the darker copper for labels on light surfaces.

**Text:** `--color-text`, `--color-text-secondary`, `--color-text-muted`, `--color-text-on-media`, `--color-text-on-media-muted`, `--color-text-on-media-accent`

**Feedback:** `--color-success`, `--color-error`, `--color-warning`, `--color-info` are for text and icons. Filled chips and buttons use `--color-success-fill`, `--color-error-fill`, `--color-warning-fill` with `--color-on-fill` (same dark ink as `--color-on-primary`).

**Media heroes:** `--media-scrim` (black in dark, `--color-bg` in light) and `--media-copy-shadow` (tight scrim shadow in dark, `none` in light). `--media-watched-chip` is the watched badge on posters (dark translucent overlay in dark, translucent `--color-surface` in light). Artwork overlays such as poster titles and video chrome may keep a real black shadow. `#000` masks stay as masks.

**Elevation:** `--shadow-color` plus `--shadow-sm` through `--shadow-xl` (`color-mix` of `--shadow-color`)

Type, space, and radius stay in `tokens.css` (Open Props-style scales, not the package). Everything that can stand on one line of controls (`K7Button`, `K7ButtonGroup`, `K7TextField`, `K7Select`, the filter button) has the same corners, `--radius-md`; `--radius-sm` is for what sits inside them. A focused field shows one ring, the one around it, and its border does not take the accent color under it. With a real keyboard a focused `K7TextField` takes the text at once: the arrows go through it until the first character, which starts the edit mode (`editOnTyping`, `navigation.js`). On a touch screen a tap starts it. On a TV only OK does, because the focus alone would open the on-screen keyboard: the field says so (`k7-input-hint`). OK on a button that is only there to search (the magnifier of the navigation, the search of the settings: `SEARCH_OPENERS`) counts for the `Autofocus` field it leads to; coming back to that page does not.

## Rules

1. Prefer artwork and playback over chrome. Drop UI that does not help find or play media.
2. No neon, glow, decorative gradients, or cyan/purple "AI" accents.
3. Desktop, mobile, and couch each need a real interaction model - do not only scale down the desktop layout.
4. Colors, spacing, and type that matter go through design tokens (themes are a product feature).
5. WCAG AA minimum: contrast, keyboard/spatial focus, semantic controls. Keep core features available on small screens.

### Reviews

`MediaReviewCard` draws a review everywhere. On the page of a title it shows the author, with the emoji as a badge
on the avatar, in the carousel or the grid the settings ask for. On the page of an author (a profile, **My reviews**)
`LeadingContent` puts the picture of the title in place of the author, and `Row` makes it a line of a list; media
pages never use the line. Its background is translucent, because a media page takes the colour of its artwork.
When the account hides the reviews of what it has not watched, `HidesSpoilers` hides the text and the emoji (an emoji
can give an ending away) and keeps the rating; the card keeps its height when it shows them.

## Home rows

A home row has a display type (`HomeRowDisplayType`, saved in the layout: only add values at the end), in two
families the row dialog asks for in two steps: a carousel (`Carousel` for posters and covers, the default, or
`Landscape` for 16:9 cards) or a banner (`Featured` contained, `FeaturedBleed` edge to edge; `IsBanner()`).
`HomeRowDisplay` picks the items and the card variant for both `HomeView` and `HomeLayoutPreview`, so the
preview never drifts from the page. `HomeLayoutPreview` is only fetched and drawn once it comes on screen (it weighs as much as the home page), and on TV not while the focus is still in the index: drawing it holds up the arrows (`firstVisible.js`). It is live: it re-reads the rows on every render of the settings
page, and only fetches a row again when what it lists changed (scope, sort, size), so reordering, hiding or
restyling is instant. It is a reduced picture (`zoom: 0.6`) and `inert`: editing happens in the list.

- Landscape cards use `MediaCardViewModel.LandscapeUrl` (backdrop, or still for an episode, at card size).
  Every card of the row stays 16:9: an item without landscape art shows its poster or cover, cropped.
- A banner row renders `HomeHero` with the first items that have a backdrop (no music), as many as the page
  size of the row asks for (3 to 15 in the dialog, 15 at most). The logo of a media (`LogoUrl`) replaces its
  title, which stays as the text alternative and comes back if the logo fails to load. The TV home hero
  (`HomeTvHero`) does the same. It is a row
  like the others: its place in the list, its libraries and its sort are the user's choice. Switching titles
  is manual (dots) unless the row sets `AutoAdvanceSeconds` (off by default). Auto-advance pauses on hover and
  on keyboard focus (a key released inside the banner; a click that leaves the focus behind does not hold it), shows a pause button, and does not run under `prefers-reduced-motion` or on a hidden page
  (`js/home-hero.js`, a module loaded on the first tick). While it waits, the active dot is a track that
  fills for the same duration and pauses with the same state (`home-hero--holding`). The banner itself is an arrow-key target (`focusable`,
  `tabindex="-1"`) that relays the focus to its button: the button sits in a corner, and spatial navigation
  only looks straight up or down, so the banner was skipped from the row below. A change of title
  cross-fades: the previous artwork fades out underneath and is gone, so a partly transparent banner never
  shows two pictures. Its veil is the one of media pages: a light side scrim, and the
  dominant color of the artwork (`MediaCardViewModel.BackdropColor`, 24% over the page color) under the copy and along the bottom. The TV hero does the same. On TV,
  or with nothing to feature, the row shows as posters. Banner rows ask for the detailed feed (overview).
  The bleed style drops the margins and the radius, lets the artwork and its scrim run past the banner, behind the
  top of the next row (rows are stacked each above the one before, `.home-row`; the banner keeps its own place so its buttons stay clickable), with a long eased mask that fades to
  nothing (the page shows through: painting `--color-bg` there left a visible edge), and raises its copy above the stretch that fades out (same on-media text tokens as the contained style). When it
  is the first thing on the page it cancels the top padding of the page. With the shortcuts row of the custom navigation above it,
  it still starts at the very top: the row leaves the flow and sits on the artwork, over a scrim of the page color (`HomeView.razor.css`).
- A home has no banner or one banner, always first (`HomeLayoutRules`): `HomeRowList` snaps it back to the top
  and the row dialog does not offer the banner when another row is one, both validators refuse anything else,
  and `HomeLayoutSanitizer` fixes stored layouts when they are read.
- `HomeRowList` edits the rows (order, visibility, add, edit, delete) for a personal home and for the server
  default. Each row shows two summary lines built by `HomeRowSummary` with the labels of the dialog. The banner row is locked
  (`K7SortableList.IsLocked`: a pin instead of a handle). Adding a row offers `HomeRowPresets`: the smart rows
  of the default home, whose titles are translated keys and whose sorts the dialog does not list.

## Media cards

Card style is a user preference (`MediaCardPreferencesDto` in `AppearancePreferencesDto.Cards`, null to follow
the server) with a server default (server setting `DefaultCardStyle`, sent in `ServerInfoDto.DefaultCards`,
edited under Admin -> Default experience -> Display -> Media cards). `ThemeService.EffectiveCards` is the user's style,
else the server default. `MediaCardStylePanel` edits both. A style is a common
`MediaCardStyleDto` plus optional styles for movies, series and music (`CardMediaGroup`). A style says whether
the title and subtitle show, which details show (`CardDetailField`), where they go (`CardDetailPlacement`:
line under the card, badges on the artwork, badges on hover) and the hover effect (`CardHoverStyle`).

- `MainLayout` cascades a `MediaCardStyleContext` around the page area. `MediaCard` takes it as a cascading
  parameter and resolves its style from the kind of media, so no page passes anything. No context (default
  preferences, tests, cards outside the layout) means the default card. TV applies it too: its shelves
  measure their rows, so taller or shorter cards fit; only the virtual library grid has a row height in code,
  which adds the details line when the style has one.
- A new context instance is cascaded only when the card preferences changed, and it is part of
  `MediaCard.RenderState`: a theme change does not re-render every card.
- Details come from `MediaCardDetails`, in a fixed order, keeping only what the item has. Overview, runtime,
  rating and genres only travel with the detailed home feed: `HomeView` asks for it through
  `IHomeFeedStore.SetDetailedAsync` when `NeedsDetailedFeed` is true, and Explore rows (`HomeFeedCarouselRow`) do
  the same, so accounts with default cards keep the light feed. Library grids ask for them the same way (`QueryMediasRequest.IncludeCardDetails`, filled by
  `LiteMediaCardDetailsService` with three queries per page, cached with the page). Without the flag the
  browse query and its cache key are unchanged, and TV never sets it (its grid shows the year only). A details line under the card adds
  18px to the fixed footer height of the grid.
- The hover effect applies to the pointer and to keyboard focus, and zoom and lift replace the accent outline
  in both cases: the effect is then the focus indicator. A selected card and a card with its menu open keep the
  outline, and so does focus under `prefers-reduced-motion`, where there is no movement to show it. Badges on hover stay visible on touch screens. Both respect `prefers-reduced-motion`.
- Badges use `--media-watched-chip` and `--color-text-on-media`, like the watched badge.

## Settings pages

Long settings pages must not turn into one tall scroll (painful with a remote) nor stretch
controls across a wide screen:

- `K7SettingsSplit` + `K7SettingsNavItem`: an index (icon, title, short description of what the
  section is for) and one sub-page at a time. Side by side once the content area
  reaches about 52rem (window of 1100px with the page sidebar open, 900px with it folded), so on TV too. Below that
  it behaves like a menu: the index, then the sub-page as its own screen with a back link and
  the page header hidden. Each sub-page has its own route (`/settings/video-playback/{section}`).
  `Extra` (with `ExtraTitle`) adds a second panel under the sub-page for settings that sit there
  but are about something else, e.g. the codecs under the identity of a device.
- Pages that stay separate components can still share one index: `InterfaceSettingsSplit` wraps
  the appearance (theme, accent, text size, corners, own themes, language), media cards, media pages and player pages (personal
  and admin) and the rows of Home and Discover, under `/settings/interface` and `/admin/interface`: how the app looks
  and what its pages show. `NavigationSettingsSplit` does the same for the ways to reach a page (the cards of
  Explore and My Space, the shortcuts), under `/settings/navigation` and
  `/admin/navigation`. The former addresses redirect
  because saved shortcuts point at them. Reset to defaults is per sub-page.
  The index is the same on both sides, in the same order (`InterfaceSettingsSplitTests`, `NavigationSettingsSplitTests`): a
  setting that moves on the personal side moves on the admin side too. Theme songs are a
  sub-page of the video playback settings, personal and admin (the former
  `/interface/theme-songs` addresses redirect there).
  A page that moves leaves its former address to `AdminMovedPages` or `SettingsMovedPages`, which redirect.
- Explore and My Space are pages of cards an account can arrange (`CardPage`). `CardPageCards` has the
  keys and `Arrange`, `CardPageCatalog` the look of the cards K7 puts there: the pages and
  `CardPageFields` (personal and admin) both use them, so a new card is added there. A card without
  an entry in the stored layout comes last: never write a layout that drops the cards it does not offer
  (`CardPageEditModel.Kept`). Added cards are the items of custom navigation (`CustomNavCard`).
  Libraries and Discover are large cards (`CategoryCardVariant.Cover`), everything else is a line. `CardRows`
  shares the rows: no lone card and no hole, except that a line under large cards keeps the width of the card
  above it. There is no choice of shape or width. `CardTones` keeps the hue of a chosen color and sets its
  lightness. The picture keeps its own colors: the color only rises behind the text, and stops under the outline
  (`background-clip: padding-box`). A card is drawn with its color, icon and title first, then its picture fades in once decoded. A library without a text of its own shows its number of titles, counted by the usual media query
  with a page of one, so what an account may not see is not counted. A large card without a chosen picture shows
  a backdrop picked by the server among the titles the account sees that are rated for every audience (`BackdropPicker`): the first title of a
  group, the last one added for Discover (`GET /api/discovery/card`). Their look is edited in one place,
  `ExploreCardDialog`, opened from the admin settings of Explore: it saves at once, apart from the arrangement.
- A sub-page of one or two settings joins its neighbours: `VideoSettingsSections` and
  `AudioSettingsSections` list the sub-pages, and the groups each shows in its own panel (`Panels`).
  `Resolve` keeps the former address of a group working. Transcoding is a setting of the
  server, not a default of the accounts, so it is a page of its own (`/admin/transcoding`).
  A save bar that belongs to one sub-page goes on `settings-form-page--section-actions`, which
  hides it while the index is shown alone.
- The admin menu has two parts: Monitoring (what an administrator comes back to) and Configuration
  (what is set once). No "Advanced" entry: a technical setting goes on the page of its subject, in
  a `K7AdvancedSettings`, which folds it until the device asks for advanced options. List its ids
  in `AdvancedSettings`: a link or a search result that points at one unfolds them.
- The personal menu has the same shape: General (the account, the device), then Configuration with the
  groups Experience, Social and Integrations. The pages both sides have (display, audio, video) keep the
  same names, icons, sub-pages and order, first in Experience. The other groups follow what each side is for and
  do not have to match. A page goes under its subject, never under where it is stored: downloads are
  in Experience although only the device keeps them.
- `SettingOverridesDialog` (Account) compares the account with the server. `DeviceSettingsDialog`
  (My device) lists what only this device stores: a new `PreferenceKeys` a person sets goes there.
- `VisibleContentSplit` shares one index between the libraries and the hidden titles. A personal page that
  moves leaves its former address to `SettingsMovedPages`, which redirects. `PlayerLookNavItem` leads from
  the audio and video pages to the look of the player, which is set in Display.
- Keyboard and remote: OK on a group of the sidebar opens it and goes to its first page. The page sidebar, the index of a `K7SettingsSplit` and its detail are
  zones (`navigation.js`). The action bar belongs to the detail, and the page header to the zone the focus came up from. Arrows do not leave the zone of the focus. OK on an entry goes into what
  it opens, Escape comes back to the entry (also when the index is hidden and the sub-page was
  opened from elsewhere), and only the sidebar goes back in the history or up
  to the top menu. Zones come from the markup: a page has nothing to declare. A `K7SettingsSplit` on a page without a sidebar
  (My requests) has the index and detail zones too, without the dimming. While the keyboard
  or a remote drives the page, `data-nav-zone` on `<html>` dims the other zones, except their open entry, and shows the keys
  that work (`layout.css`): for a moment on a computer, always on TV, never with the mouse. They sit in the middle of the action bar; on TV a page without one gives them a line of their own. OK never
  lands on **Follow the server** first. An entry of an index the arrows stop on opens beside it, the focus staying in the index: not in narrow
  windows, nor while something in the page carries `data-unsaved` (`K7SettingsActionBar` sets it). A link to another page of the menu that sits in the content
  takes `data-zone-link`, so the focus goes into the page it opens (on the visible `[data-zone-start]` first, when there is one). A page opened from another one
  of the same entry (the diagnostics details) marks its back arrow with `data-zone-back`: Escape goes back to the page before, on the line that was left, and only then to the sidebar. A control reached with the keys shows with
  its whole line, above the save bar (`scroll-margin-block` in `layout.css`).
- Each sub-page is a page of its own, drawn again when the arrows reach its entry: nothing around the detail may
  move meanwhile, and the focus returns to the entry it was last on, which may be ahead of the page. Entries of an index that depend on the server start from the last answer
  (`SettingsPageMemory`, kept on the device per account like the snapshots of My space and Explore), and a `K7SettingsActionBar` stays while the page loads, its reset disabled.
  The appearance pages edit a copy of what `ThemeService` holds (`HasUserPreferences`, `CopyPreferences`): the hub
  keeps it up to date, so there is nothing to load. Opening one writes the theme again only when the look differs (`ThemeService.ShowFor`): it restyles the whole document.
- `SettingsSearchDialog` (Ctrl+K in both menus) searches `SettingsCatalog`: every page, and the
  settings worth finding by name. A new page goes in `Pages`. A new setting gets a `SettingId` made
  of its resource type and label key (`AdminTranscodingPanel.EncoderMode`) on its `K7SettingRow`,
  and its key in `Settings`: `SettingsCatalogTests` compares both. Other words people type go in
  `SettingsKeywords.resx`, in both languages. `#setting-{id}` at the end of an address scrolls to
  the row and lights it.
- Personal settings and their server defaults mirror each other: same entry name, same
  sub-pages, same keys (`/settings/video-playback/subtitles` and
  `/admin/video-playback/subtitles`). `SettingsMirrorLink` in the page header jumps to the
  counterpart on the same sub-page (pairs listed in `SettingsMirror`). The link towards the
  admin only shows to accounts with `CanAccessAdmin`. Register a new pair when adding a
  settings page that has server defaults.
- Admin lists of items (users, devices, restriction profiles, notification rules) use the same
  shell instead of a table: `K7EntityRow` lines as the index (visual, title, secondary line,
  state chips), the selected item's sheet as the detail, at its own address
  (`/admin/users/{id}`). The sheet shows fields as `K7SettingRow`s and what can be done as
  `K7SheetAction` lines whose badges say what is already set. Row menus and inline controls
  move to the sheet, so every action is reachable with a remote. Libraries and library groups
  follow the same shell: the scan of a library is an action of its sheet.
- An admin list that can grow reads its rows as it scrolls: `K7EntityVirtualList` in the index,
  `StickyDetail` on `K7SettingsSplit` so that the sheet stays in view. Filters go in the
  address and in `IPageFilterStorage`. `AdminDevicesPanel` is the model.
- `.k7-dialog-paper` has a `--color-border-subtle` outline. Its header and its footer are told apart by the faded
  hairline of the lists (a gradient, not a border), and so are the rows and the sections inside: no line in a
  dialog uses `--color-border`.
- Dialogs use the same rows as pages: a form dialog is a list of `K7SettingRow`s (label and
  hint on the left, control on the right, `Stacked` for multi-line text, editors and lists,
  `Required` to keep the asterisk the field's own label used to show). A dialog that picks
  users or items is a search field over a `K7CheckboxList` with avatar or icon, name and a
  secondary line. Viewers, help texts, picker grids and confirmations are not forms and stay
  as they are.
- A right click anywhere on a line of a list opens the menu of its three dots
  (`navigation.js`). A menu always stays whole on the screen: without room above or below, it
  slides over its button. Too high for the screen, it scrolls: an end that hides entries fades out under an
  arrow, and a mouse on the arrow, or a click or a tap, scrolls the menu (`_followMenuScroll` in `navigation.js`).
- A right click with a mouse opens a menu at the pointer, flipped when it would leave the window. The three
  dots keep it under their button, phones show a floating card, and TV keeps the corner of the card.
- An open menu or select follows its button when the window changes size, and becomes the card of the phones below
  600 px, or the other way round (`_replaceOpenOverlays` in `navigation.js`).
- On phones every menu and select is a floating card at the bottom: `--k7-sheet-gap` (tokens.css) keeps it clear of
  the edges of the screen and of the bottom bar, and its rows keep a little air so that the focus ring is whole.
- The menu of the avatar (`AppNav`): the avatar and the name open the profile, the wheel opens the settings, then
  the entries in blocks told apart by the faded hairline, then what acts on the account as outlined buttons. The tint
  behind the avatar (`--account-tint`) is the main color of its picture (`AvatarDominantColor`) or the color of its
  letter. A shared profile without a picture blends the colors of its first two members (`--account-tint-end`).
  It is painted on the card itself, under its outline, so that the outline takes the tint too.
- In an app, "Quit" opens `QuitDialog`: close K7 (`IAppExitService`, not offered on iOS) or sign out, which removes
  the profile from the device. Picking a line is the answer. A browser only has "Sign out", without a dialog.
- Action menus (card context menus, "..." menus) share one structure: `K7MenuSection`s in a
  fixed order - play (one `Primary` entry at most), then go to, my state and add to, then manage and
  more, destructive (`Danger`, always last). A label says what happens: "Continue the series", not "Play".
  Sections draw their own separators, so no raw divider in a menu; an empty one takes no room.
- A menu stays short: one line per subject. `K7SubMenu` opens the choices of a line beside the menu, or in
  place of it on a phone, and Back returns to that line; one is open at a time. Right opens it and the arrow that points
  to the menu leaves it. Its `Value` shows the current state without opening it (the rating). `K7MenuAction` is a small
  square button (light fill, subtle outline) for what an icon says alone, in the header (`HeaderActions`: share) or at the end of a line
  (`k7-menu-split`: play from the beginning). A menu has no close button: outside, Escape and Back close it.
  On the way out, `K7.closeMenuDropdown` fades a picture of the menu and hides the real one at once, because the real one
  moves back in the page and loses its lines while it closes. Not on TV, where it just goes.
- The media menus are made of the same parts: `ShareMenuAction`, `MediaGoToMenu`, `MediaRatingMenu`, `MediaAddToMenu`,
  `MediaMoreMenu`. `MediaCardContextMenu` (cards, episode lines, history), `TrackContextMenu` and `MediaPageMenu` (pages of
  movie, series, season, episode, album, artist, with "Manage the page" for administrators) only arrange them.
  "Hide" is one entry: it acts at once, except for an administrator, who chooses for whom in
  `ExcludeMediaForUsersDialog`, themselves included.
- `K7SettingRow`: one setting per line, label and hint on the left, compact control on the right.
  Sliders and text fields go in a `settings-field-group` between rows.
- `K7Slider`: one filled bar for every slider, volume of the players included. The bar is drawn by
  `.k7-slider-track`, the native input on top stays see-through and keeps the pointer, the keys and the
  accessibility. The ring follows the bar, selected or under the pointer; the handle takes its place only
  while the value is being changed. Enter or OK keeps the change, Escape or Back puts the previous value back
  (`restoreRangeValue` in `navigation.js`). `Origin` fills from a middle (gain), `Vertical` stands the bar on end. A player only
  sets `--slider-accent`, `--slider-rest` and `--slider-handle-color`; it never restyles `.k7-range`. `Muted`
  keeps the bar at its value without its color; a volume moved by someone goes through `SetUserVolume`
  (`UserVolumeExtensions`), which brings the sound back.
- `K7OptionList`: short single choices shown in full instead of a select.
- Saving follows one rule. Personal settings save on change, with no Save or Cancel: the page
  shows a `K7SaveIndicator` (spinner from the first pending edit to the end of the request, then
  a round check) beside **Reset to defaults**, in the split footer (`SaveState`) or in
  `K7SettingsActionBar` with `AutoSave`. `SettingsAutoSaveSession` holds the logic (debounce,
  state, flush when leaving the page). Server defaults in the admin keep the explicit Save and
  Cancel of `K7SettingsActionBar`, since they reach every account. `AppearanceSettingsPanel` in
  `ServerDefaults` mode follows that rule too: it saves nothing on its own, the host page calls
  `SaveChangesAsync` or `CancelChanges` from its bar, a reset waits for Save like any change, and
  what is only being tried shows on the device of the administrator until Cancel or leaving the
  page. A lone admin switch (link
  previews) saves on change too: a Save bar for one switch is more ceremony than safety. Forms that need a deliberate
  confirmation (password, PIN, account creation) keep their own button.
- Rows shared by a personal page and its admin defaults live in one fields component that takes
  the section key (`VideoPlayerSettingsFields`, `TrackSelectionSettingsFields`,
  `AudioPlayerExperienceSettingsFields`).

Video and audio playback (settings and admin) are the reference implementations.

## Avoid

- Glassmorphism, gradient text, identical card grids, nested cards, hero-metric dashboards
- Bounce/elastic easing; gray text on colored backgrounds; pure `#000` / `#fff`
- Using `--color-accent` for labels on light surfaces (too light). Use `--color-accent-text`. Filled rating stars keep `--color-accent` so they stay gold in both themes.
- Falling back to `#fff` when a text token is missing
- Hiding primary actions behind mobile-only overflow menus when desktop shows them plainly
- `X:has(Y) Z` rules where `Z` is common on a page (card titles, image spinners, table cells): with them, any DOM change re-checks every `Z` (about 75 ms a frame on a TV box with a few such rules). Put a class on `X` from the component, or use a sibling selector
